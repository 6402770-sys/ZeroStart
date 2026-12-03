using System.IO.Enumeration;
using System.Threading.Channels;
using Microsoft.Data.Sqlite;
using ZeroStart.Core.Settings;
using ZeroStart.Core.Storage;

namespace ZeroStart.Core.Files;

/// <summary>
/// Indexador propio de archivos (SQLite + FTS5 trigram). Sin Everything ni indexadores externos.
/// <list type="bullet">
/// <item>Un único hilo de fondo (<see cref="ThreadPriority.BelowNormal"/>) hace TODA la escritura: escaneo inicial,
/// rescans y aplicación de cambios del watcher. Nace cuando hay trabajo y termina cuando se acaba: en reposo
/// no hay hilo ni polling.</item>
/// <item>Escaneo por niveles (BFS: los rowids chicos son los archivos más superficiales), con poda de nombres
/// excluidos antes de descender. Lotes de 2000 filas por transacción con un comando preparado (UPSERT por ruta).
/// Mark-and-sweep con la columna <c>gen</c>: lo que no se vio en el último escaneo se borra.</item>
/// <item>Un <see cref="FileSystemWatcher"/> por carpeta raíz; los eventos pasan por un Channel y se agrupan: se aplican
/// tras 2 s sin novedades (o a los 30 s como máximo). Overflow del buffer = rescan de esa raíz.</item>
/// <item>Rescan completo si el último tiene más de 24 h o cambiaron carpetas/exclusiones; un Timer de un solo
/// disparo se rearma tras cada escaneo completo.</item>
/// </list>
/// Limitación conocida: .NET puro no puede bajar la prioridad de E/S del hilo (haría falta SetThreadPriority con
/// THREAD_MODE_BACKGROUND_BEGIN, que es Win32 y no va en Core): solo se baja la prioridad de CPU.
/// </summary>
public sealed class FileIndexer : IDisposable
{
    public const int BatchSize = 2000;
    public const int MaxRows = 500_000;
    private const int SweepChunk = 5000;
    private static readonly TimeSpan RescanInterval = TimeSpan.FromHours(24);
    private static readonly TimeSpan MaxEventLatency = TimeSpan.FromSeconds(30);

    private const string MetaGen = "gen";
    private const string MetaLastFullScan = "last_full_scan";
    private const string MetaSignature = "signature";

    // Hidden/System se saltean siempre. Los puntos de reanálisis se saltean solo si son symlinks/junctions de
    // carpeta (riesgo de ciclos, p. ej. perfiles con junctions): los de la nube (OneDrive) tienen el atributo
    // pero LinkTarget == null, y se indexan. Los archivos con ReparsePoint (placeholders de la nube) también.
    private const FileAttributes ScanSkip = FileAttributes.Hidden | FileAttributes.System;

    private const string UpsertSql =
        "INSERT INTO files(path, name, dir, is_dir, size, mtime, root, gen) " +
        "VALUES ($p, $n, $d, $i, $s, $m, $r, $g) " +
        "ON CONFLICT(path) DO UPDATE SET path=excluded.path, name=excluded.name, dir=excluded.dir, " +
        "is_dir=excluded.is_dir, size=excluded.size, mtime=excluded.mtime, root=excluded.root, gen=excluded.gen";

    private readonly Database _db;
    private readonly Action<string>? _log;
    private readonly TimeSpan _quiet;
    private readonly CancellationTokenSource _cts = new();
    private readonly Channel<WatchEvent> _events = Channel.CreateUnbounded<WatchEvent>(
        new UnboundedChannelOptions { SingleReader = true, AllowSynchronousContinuations = false });
    private readonly object _lock = new();
    private readonly bool _ownsGate;

    private volatile Config _config;
    private readonly List<FileSystemWatcher> _watchers = [];
    private Timer? _dailyTimer;
    private Thread? _worker;
    private bool _workerRunning;
    private bool _started;
    private bool _disposed;

    // Trabajo pendiente para el hilo (todo bajo _lock).
    private bool _initPending;
    private bool _fullScanPending;
    private readonly List<string> _rootScans = [];
    private readonly Queue<string[]> _applyQueue = new();

    private long _count;
    private long _lastGen; // solo lo toca el hilo de trabajo

    /// <param name="db">Base de datos (la migración 2 se aplica al abrirla).</param>
    /// <param name="settings">Carpetas y exclusiones; ver <see cref="ApplySettings"/> para cambiarlas.</param>
    /// <param name="gate">Compuerta de pausa; si es null se crea una propia (disponible en <see cref="Gate"/>).</param>
    /// <param name="log">Diagnóstico (cap de filas, errores de watcher/escaneo).</param>
    /// <param name="quietPeriod">Silencio del watcher antes de aplicar un lote. Por defecto 2 s.</param>
    public FileIndexer(Database db, FilesSettings settings, IndexerGate? gate = null, Action<string>? log = null,
        TimeSpan? quietPeriod = null)
    {
        _db = db;
        _log = log;
        _quiet = quietPeriod ?? TimeSpan.FromSeconds(2);
        _ownsGate = gate is null;
        Gate = gate ?? new IndexerGate();
        _config = Config.From(settings);
        Gate.PausedChanged += OnGatePausedChanged;
    }

    public IndexerGate Gate { get; }

    /// <summary>Estado actual. Paused = hay trabajo en curso pero la compuerta lo frena.</summary>
    public IndexStatus Status
    {
        get
        {
            bool running;
            lock (_lock) running = _workerRunning;
            var state = !running ? IndexerState.Idle : Gate.IsPaused ? IndexerState.Paused : IndexerState.Scanning;
            return new IndexStatus(state, Interlocked.Read(ref _count));
        }
    }

    /// <summary>Se dispara en el hilo del indexador (inicio/fin de trabajo y por cada lote). No bloquear.</summary>
    public event Action<IndexStatus>? StatusChanged;

    /// <summary>Arranca watchers y el trabajo inicial en segundo plano. Retorna enseguida.</summary>
    public void Start()
    {
        lock (_lock)
        {
            if (_started || _disposed) return;
            _started = true;
            StartWatchers(_config);
            _ = Task.Run(() => ConsumeEventsAsync(_cts.Token));
            _initPending = true;
            EnsureWorker();
        }
    }

    /// <summary>Fuerza un rescan completo ya (ej. botón "Reindexar" de Settings).</summary>
    public void Rescan()
    {
        lock (_lock)
        {
            if (_disposed || !_started) return;
            _fullScanPending = true;
            EnsureWorker();
        }
    }

    /// <summary>Aplica nuevas carpetas/exclusiones: reinicia watchers y reescanea si cambió algo.</summary>
    public void ApplySettings(FilesSettings settings)
    {
        var next = Config.From(settings);
        lock (_lock)
        {
            if (_disposed) return;
            bool changed = next.Signature != _config.Signature;
            _config = next;
            if (!_started || !changed) return;
            StopWatchers();
            StartWatchers(next);
            _fullScanPending = true;
            EnsureWorker();
        }
    }

    public void Dispose()
    {
        Thread? worker;
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            worker = _worker;
            StopWatchers();
            _dailyTimer?.Dispose();
            _dailyTimer = null;
        }
        Gate.PausedChanged -= OnGatePausedChanged;
        _cts.Cancel(); // también despierta al hilo si estaba bloqueado en la compuerta
        _events.Writer.TryComplete();
        if (worker is not null && worker != Thread.CurrentThread) worker.Join(TimeSpan.FromSeconds(5));
        if (_ownsGate) Gate.Dispose();
    }

    // ---------------------------------------------------------------- hilo de trabajo

    private void EnsureWorker() // con _lock
    {
        if (_workerRunning || _disposed) return;
        _workerRunning = true;
        _worker = new Thread(WorkerMain, 512 * 1024)
        {
            IsBackground = true,
            Name = "ZeroStart.FileIndexer",
            Priority = ThreadPriority.BelowNormal,
        };
        _worker.Start();
    }

    private enum Work { Init, Apply, FullScan, Root }

    private void WorkerMain()
    {
        var ct = _cts.Token;
        RaiseStatus();
        try
        {
            while (!ct.IsCancellationRequested)
            {
                Work work;
                lock (_lock)
                {
                    if (_initPending) { _initPending = false; work = Work.Init; }
                    else if (_applyQueue.Count > 0) work = Work.Apply;
                    else if (_fullScanPending) { _fullScanPending = false; work = Work.FullScan; }
                    else if (_rootScans.Count > 0) work = Work.Root;
                    else { _workerRunning = false; break; }
                }

                try
                {
                    switch (work)
                    {
                        case Work.Init: Initialize(ct); break;
                        case Work.Apply: ApplyPending(ct); break;
                        case Work.FullScan: RunFullScan(ct); break;
                        case Work.Root:
                            string root;
                            lock (_lock) { root = _rootScans[0]; _rootScans.RemoveAt(0); }
                            ScanRoot(root, _config, ct);
                            break;
                    }
                }
                catch (OperationCanceledException) { break; }
                catch (Exception ex) when (ex is IOException or SqliteException or UnauthorizedAccessException)
                {
                    _log?.Invoke($"FileIndexer: {work} falló: {ex.Message}");
                }
            }
        }
        finally
        {
            lock (_lock) _workerRunning = false;
            RaiseStatus();
        }
    }

    private void Initialize(CancellationToken ct)
    {
        using var conn = _db.Open();
        ct.ThrowIfCancellationRequested();
        _lastGen = long.TryParse(GetMeta(conn, MetaGen), out var g) ? g : 0;
        Interlocked.Exchange(ref _count, CountRows(conn));

        var cfg = _config;
        bool sameConfig = GetMeta(conn, MetaSignature) == cfg.Signature;
        DateTimeOffset? last = long.TryParse(GetMeta(conn, MetaLastFullScan), out var ts)
            ? DateTimeOffset.FromUnixTimeSeconds(ts) : null;
        var due = last is null ? TimeSpan.Zero : last.Value + RescanInterval - DateTimeOffset.UtcNow;
        if (!sameConfig || due <= TimeSpan.Zero)
        {
            lock (_lock) _fullScanPending = true;
        }
        else
        {
            ArmDailyTimer(due);
        }
    }

    private void ArmDailyTimer(TimeSpan due)
    {
        lock (_lock)
        {
            if (_disposed) return;
            _dailyTimer?.Dispose();
            _dailyTimer = new Timer(static s => ((FileIndexer)s!).Rescan(), this, due, Timeout.InfiniteTimeSpan);
        }
    }

    private bool HasApplyWork()
    {
        lock (_lock) return _applyQueue.Count > 0;
    }

    private void RunFullScan(CancellationToken ct)
    {
        var cfg = _config;
        bool complete = true;

        using (var conn = _db.Open())
        {
            // Filas de carpetas que ya no se indexan o que no existen más.
            var stale = new List<string>();
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT DISTINCT root FROM files";
                using var r = cmd.ExecuteReader();
                while (r.Read())
                {
                    string root = r.GetString(0);
                    if (!cfg.ContainsRoot(root) || !Directory.Exists(root)) stale.Add(root);
                }
            }
            foreach (var root in stale) DeleteRoot(conn, root, ct);
        }

        foreach (var root in cfg.Roots)
        {
            ct.ThrowIfCancellationRequested();
            if (!Directory.Exists(root))
            {
                _log?.Invoke($"FileIndexer: la carpeta '{root}' no existe; se omite.");
                continue;
            }
            if (ScanRoot(root, cfg, ct) == ScanResult.Cancelled) complete = false;
            if (HasApplyWork()) ApplyPending(ct); // entre raíces se aplican los cambios acumulados del watcher
        }

        if (!complete || !ReferenceEquals(cfg, _config)) return; // si la config cambió, ya hay otro rescan pendiente
        using (var conn = _db.Open())
        {
            SetMeta(conn, MetaLastFullScan, DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString());
            SetMeta(conn, MetaSignature, cfg.Signature);
        }
        ArmDailyTimer(RescanInterval);
    }

    private enum ScanResult { Done, CapReached, Cancelled }

    private ScanResult ScanRoot(string root, Config cfg, CancellationToken ct)
    {
        if (!Directory.Exists(root)) return ScanResult.Done;
        using var conn = _db.Open();

        long otherRows;
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT COUNT(*) FROM files WHERE root <> $r";
            cmd.Parameters.AddWithValue("$r", root);
            otherRows = Convert.ToInt64(cmd.ExecuteScalar());
        }
        long gen = _lastGen + 1;
        SetMeta(conn, MetaGen, gen.ToString());
        _lastGen = gen;

        using var writer = new RowWriter(this, conn, root, gen, Math.Max(0, MaxRows - otherRows), otherRows, ct);
        try
        {
            Walk(root, cfg, writer, ct);
            writer.Flush();
        }
        catch (OperationCanceledException)
        {
            return ScanResult.Cancelled;
        }

        if (writer.CapReached)
        {
            _log?.Invoke($"FileIndexer: se alcanzó el máximo de {MaxRows} filas; se detiene el escaneo de '{root}'.");
            Interlocked.Exchange(ref _count, CountRows(conn));
            RaiseStatus();
            return ScanResult.CapReached;
        }

        // Sweep: lo que conserva una generación vieja ya no existe.
        try
        {
            using var del = conn.CreateCommand();
            del.CommandText =
                "DELETE FROM files WHERE id IN (SELECT id FROM files WHERE root = $r AND gen < $g LIMIT " + SweepChunk + ")";
            del.Parameters.AddWithValue("$r", root);
            del.Parameters.AddWithValue("$g", gen);
            int n;
            do
            {
                Gate.WaitIfPaused(ct);
                n = del.ExecuteNonQuery();
            } while (n > 0);
        }
        catch (OperationCanceledException)
        {
            return ScanResult.Cancelled;
        }
        Interlocked.Exchange(ref _count, CountRows(conn));
        RaiseStatus();
        return ScanResult.Done;
    }

    /// <summary>Recorrido por niveles desde <paramref name="start"/> (su propia fila la agrega el llamador).</summary>
    private static void Walk(string start, Config cfg, RowWriter writer, CancellationToken ct)
    {
        var queue = new Queue<string>();
        queue.Enqueue(start);
        while (queue.TryDequeue(out var dir))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                foreach (var e in Enumerate(dir, cfg.Exclusions))
                {
                    string path = Join(dir, e.Name);
                    if (!writer.Add(new FileRow(path, e.Name, dir, e.IsDir, e.Size, e.Mtime))) return;
                    if (e.IsDir) queue.Enqueue(path);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Carpeta borrada o inaccesible a mitad del escaneo: se sigue con el resto.
            }
        }
    }

    private readonly record struct Entry(string Name, bool IsDir, long Size, long Mtime);

    private static FileSystemEnumerable<Entry> Enumerate(string dir, HashSet<string> exclusions)
    {
        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            RecurseSubdirectories = false,
            ReturnSpecialDirectories = false,
            AttributesToSkip = ScanSkip,
        };
        return new FileSystemEnumerable<Entry>(dir,
            static (ref FileSystemEntry e) => new Entry(
                e.FileName.ToString(), e.IsDirectory, e.IsDirectory ? 0 : e.Length, e.LastWriteTimeUtc.ToUnixTimeSeconds()),
            options)
        {
            ShouldIncludePredicate = (ref FileSystemEntry e) =>
                !exclusions.GetAlternateLookup<ReadOnlySpan<char>>().Contains(e.FileName)
                && !(e.IsDirectory && (e.Attributes & FileAttributes.ReparsePoint) != 0 && IsLinkDirectory(e.ToFullPath())),
        };
    }

    /// <summary>true si es una carpeta que es symlink/junction (LinkTarget != null); las de la nube dan false.</summary>
    private static bool IsLinkDirectory(string fullPath)
    {
        try { return new DirectoryInfo(fullPath).LinkTarget is not null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return true; }
    }

    private static bool IsSkipped(string path, FileAttributes attrs)
    {
        if ((attrs & ScanSkip) != 0) return true;
        return (attrs & FileAttributes.Directory) != 0 && (attrs & FileAttributes.ReparsePoint) != 0 && IsLinkDirectory(path);
    }

    private static string Join(string dir, string name) =>
        dir.Length > 0 && dir[^1] == Path.DirectorySeparatorChar ? string.Concat(dir, name) : string.Concat(dir, "\\", name);

    // ---------------------------------------------------------------- escritura

    private readonly record struct FileRow(string Path, string Name, string Dir, bool IsDir, long Size, long Mtime);

    /// <summary>Acumula filas y las escribe de a <see cref="BatchSize"/> por transacción con un comando preparado.</summary>
    private sealed class RowWriter : IDisposable
    {
        private readonly FileIndexer _owner;
        private readonly SqliteConnection _conn;
        private readonly long _budget;
        private readonly long _baseRows;
        private readonly CancellationToken _ct;
        private readonly List<FileRow> _buf = new(BatchSize);
        private readonly SqliteCommand _cmd;
        private readonly SqliteParameter _pPath, _pName, _pDir, _pIsDir, _pSize, _pMtime;
        private long _added;

        public RowWriter(FileIndexer owner, SqliteConnection conn, string root, long gen, long budget, long baseRows,
            CancellationToken ct)
        {
            _owner = owner; _conn = conn; _budget = budget; _baseRows = baseRows; _ct = ct;
            _cmd = conn.CreateCommand();
            _cmd.CommandText = UpsertSql;
            _pPath = _cmd.Parameters.Add("$p", SqliteType.Text);
            _pName = _cmd.Parameters.Add("$n", SqliteType.Text);
            _pDir = _cmd.Parameters.Add("$d", SqliteType.Text);
            _pIsDir = _cmd.Parameters.Add("$i", SqliteType.Integer);
            _pSize = _cmd.Parameters.Add("$s", SqliteType.Integer);
            _pMtime = _cmd.Parameters.Add("$m", SqliteType.Integer);
            _cmd.Parameters.AddWithValue("$r", root);
            _cmd.Parameters.AddWithValue("$g", gen);
            _cmd.Prepare();
        }

        public bool CapReached { get; private set; }

        /// <returns>false si se alcanzó el tope de filas (el llamador debe cortar).</returns>
        public bool Add(in FileRow row)
        {
            if (_added >= _budget) { CapReached = true; return false; }
            _buf.Add(row);
            _added++;
            if (_buf.Count >= BatchSize) Flush();
            return true;
        }

        public void Flush()
        {
            if (_buf.Count == 0) return;
            _owner.Gate.WaitIfPaused(_ct);
            _ct.ThrowIfCancellationRequested();
            using (var tx = _conn.BeginTransaction())
            {
                _cmd.Transaction = tx;
                foreach (var r in _buf)
                {
                    _pPath.Value = r.Path;
                    _pName.Value = r.Name;
                    _pDir.Value = r.Dir;
                    _pIsDir.Value = r.IsDir ? 1L : 0L;
                    _pSize.Value = r.Size;
                    _pMtime.Value = r.Mtime;
                    _cmd.ExecuteNonQuery();
                }
                tx.Commit();
            }
            _cmd.Transaction = null;
            _buf.Clear();
            long approx = _baseRows + _added;
            if (approx > Interlocked.Read(ref _owner._count)) Interlocked.Exchange(ref _owner._count, approx);
            _owner.RaiseStatus();
        }

        public void Dispose() => _cmd.Dispose();
    }

    private void DeleteRoot(SqliteConnection conn, string root, CancellationToken ct)
    {
        using var del = conn.CreateCommand();
        del.CommandText = "DELETE FROM files WHERE id IN (SELECT id FROM files WHERE root = $r LIMIT " + SweepChunk + ")";
        del.Parameters.AddWithValue("$r", root);
        int n;
        do
        {
            Gate.WaitIfPaused(ct);
            n = del.ExecuteNonQuery();
        } while (n > 0);
    }

    private static string? GetMeta(SqliteConnection conn, string key)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT value FROM meta WHERE key = $k";
        cmd.Parameters.AddWithValue("$k", key);
        return cmd.ExecuteScalar() as string;
    }

    private static void SetMeta(SqliteConnection conn, string key, string value)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT INTO meta(key, value) VALUES ($k, $v) ON CONFLICT(key) DO UPDATE SET value = excluded.value";
        cmd.Parameters.AddWithValue("$k", key);
        cmd.Parameters.AddWithValue("$v", value);
        cmd.ExecuteNonQuery();
    }

    private static long CountRows(SqliteConnection conn)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM files";
        return Convert.ToInt64(cmd.ExecuteScalar());
    }

    // ---------------------------------------------------------------- watcher

    private readonly record struct WatchEvent(string Path, string? RescanRoot);

    private void StartWatchers(Config cfg) // con _lock
    {
        foreach (var root in cfg.Roots)
        {
            if (!Directory.Exists(root)) continue;
            try
            {
                var w = new FileSystemWatcher(root)
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName,
                    InternalBufferSize = 64 * 1024,
                };
                int rootLen = root.Length;
                w.Created += (_, e) => OnPath(e.FullPath, rootLen, cfg);
                w.Deleted += (_, e) => OnPath(e.FullPath, rootLen, cfg);
                w.Renamed += (_, e) => { OnPath(e.OldFullPath, rootLen, cfg); OnPath(e.FullPath, rootLen, cfg); };
                w.Error += (_, e) =>
                {
                    _log?.Invoke($"FileIndexer: error del watcher de '{root}': {e.GetException().Message}; se reescanea.");
                    _events.Writer.TryWrite(new WatchEvent(root, root));
                };
                w.EnableRaisingEvents = true;
                _watchers.Add(w);
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException
                                           or PlatformNotSupportedException)
            {
                _log?.Invoke($"FileIndexer: no se pudo vigilar '{root}': {ex.Message}");
            }
        }
    }

    private void StopWatchers() // con _lock
    {
        foreach (var w in _watchers) { w.EnableRaisingEvents = false; w.Dispose(); }
        _watchers.Clear();
    }

    private void OnPath(string path, int rootLen, Config cfg)
    {
        if (path.Length <= rootLen || cfg.IsExcluded(path, rootLen)) return;
        _events.Writer.TryWrite(new WatchEvent(path, null));
    }

    /// <summary>Único consumidor: junta rutas sucias y las entrega al hilo tras el período de silencio.</summary>
    private async Task ConsumeEventsAsync(CancellationToken ct)
    {
        var reader = _events.Reader;
        var dirty = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            while (await reader.WaitToReadAsync(ct).ConfigureAwait(false))
            {
                DateTime first = DateTime.UtcNow;
                Drain(reader, dirty);
                while (dirty.Count > 0)
                {
                    var wait = MaxEventLatency - (DateTime.UtcNow - first);
                    if (wait > _quiet) wait = _quiet;
                    if (wait <= TimeSpan.Zero) break;
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    timeout.CancelAfter(wait);
                    try
                    {
                        if (!await reader.WaitToReadAsync(timeout.Token).ConfigureAwait(false)) break;
                        Drain(reader, dirty);
                    }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                    {
                        break; // silencio cumplido
                    }
                }
                if (dirty.Count > 0)
                {
                    var batch = new string[dirty.Count];
                    dirty.CopyTo(batch);
                    dirty.Clear();
                    lock (_lock)
                    {
                        if (_disposed) return;
                        _applyQueue.Enqueue(batch);
                        EnsureWorker();
                    }
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    private void Drain(ChannelReader<WatchEvent> reader, HashSet<string> dirty)
    {
        while (reader.TryRead(out var ev))
        {
            if (ev.RescanRoot is { } root)
            {
                lock (_lock)
                {
                    if (_disposed) return;
                    if (!_rootScans.Contains(root, StringComparer.OrdinalIgnoreCase)) _rootScans.Add(root);
                    EnsureWorker();
                }
            }
            else dirty.Add(ev.Path);
        }
    }

    // ---------------------------------------------------------------- aplicar cambios del watcher

    private void ApplyPending(CancellationToken ct)
    {
        var all = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        lock (_lock)
        {
            while (_applyQueue.TryDequeue(out var b))
                foreach (var p in b) all.Add(p);
        }
        if (all.Count == 0) return;

        var cfg = _config;
        using var conn = _db.Open();
        var skipCache = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        foreach (var path in all)
        {
            ct.ThrowIfCancellationRequested();
            if (HasAncestorIn(path, all)) continue; // lo cubre el borrado/recorrido del ancestro
            string? root = cfg.FindRoot(path);
            if (root is null) continue;

            FileAttributes attrs;
            try { attrs = File.GetAttributes(path); }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                DeleteSubtree(conn, path, includeSelf: true);
                continue;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue; // no se pudo leer ahora (en uso): lo corrige el próximo rescan
            }

            if (IsSkipped(path, attrs) || AncestorSkipped(path, root, skipCache))
            {
                DeleteSubtree(conn, path, includeSelf: true);
                continue;
            }

            string dir = Path.GetDirectoryName(path) ?? root;
            if ((attrs & FileAttributes.Directory) != 0)
            {
                DeleteSubtree(conn, path, includeSelf: false); // contenido viejo (carpeta recreada o movida)
                var di = new DirectoryInfo(path);
                UpsertOne(conn, root, new FileRow(path, di.Name, dir, true, 0, Unix(di.LastWriteTimeUtc)), ct);
                using var sub = new RowWriter(this, conn, root, _lastGen, long.MaxValue, 0, ct);
                Walk(path, cfg, sub, ct);
                sub.Flush();
            }
            else
            {
                var fi = new FileInfo(path);
                UpsertOne(conn, root, new FileRow(path, fi.Name, dir, false, fi.Length, Unix(fi.LastWriteTimeUtc)), ct);
            }
        }
        Interlocked.Exchange(ref _count, CountRows(conn));
        RaiseStatus();
    }

    private static long Unix(DateTime utc) => new DateTimeOffset(utc, TimeSpan.Zero).ToUnixTimeSeconds();

    private void UpsertOne(SqliteConnection conn, string root, FileRow r, CancellationToken ct)
    {
        Gate.WaitIfPaused(ct);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = UpsertSql;
        cmd.Parameters.AddWithValue("$p", r.Path);
        cmd.Parameters.AddWithValue("$n", r.Name);
        cmd.Parameters.AddWithValue("$d", r.Dir);
        cmd.Parameters.AddWithValue("$i", r.IsDir ? 1L : 0L);
        cmd.Parameters.AddWithValue("$s", r.Size);
        cmd.Parameters.AddWithValue("$m", r.Mtime);
        cmd.Parameters.AddWithValue("$r", root);
        cmd.Parameters.AddWithValue("$g", _lastGen);
        cmd.ExecuteNonQuery();
    }

    /// <summary>Borra la ruta (opcional) y todo lo que cuelga de ella. El rango (P\, P]) usa el índice UNIQUE.</summary>
    private static void DeleteSubtree(SqliteConnection conn, string path, bool includeSelf)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = includeSelf
            ? "DELETE FROM files WHERE path = $p OR (path > $lo AND path < $hi)"
            : "DELETE FROM files WHERE path > $lo AND path < $hi";
        cmd.Parameters.AddWithValue("$p", path);
        cmd.Parameters.AddWithValue("$lo", path + "\\");
        cmd.Parameters.AddWithValue("$hi", path + "]"); // ']' (0x5D) viene justo después de '\' (0x5C)
        cmd.ExecuteNonQuery();
    }

    private static bool HasAncestorIn(string path, HashSet<string> set)
    {
        var span = path.AsSpan();
        var lookup = set.GetAlternateLookup<ReadOnlySpan<char>>();
        int i = span.LastIndexOf('\\');
        while (i > 0)
        {
            if (lookup.Contains(span[..i])) return true;
            i = span[..i].LastIndexOf('\\');
        }
        return false;
    }

    private static bool AncestorSkipped(string path, string root, Dictionary<string, bool> cache)
    {
        string? dir = Path.GetDirectoryName(path);
        while (dir is not null && dir.Length > root.Length)
        {
            if (!cache.TryGetValue(dir, out bool skipped))
            {
                try { skipped = IsSkipped(dir, File.GetAttributes(dir)); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { skipped = true; }
                cache[dir] = skipped;
            }
            if (skipped) return true;
            dir = Path.GetDirectoryName(dir);
        }
        return false;
    }

    // ---------------------------------------------------------------- estado

    private void OnGatePausedChanged(bool _) => RaiseStatus();

    private void RaiseStatus()
    {
        var h = StatusChanged;
        if (h is null) return;
        try { h(Status); } catch { /* un suscriptor roto no frena el indexado */ }
    }

    // ---------------------------------------------------------------- configuración

    private sealed class Config
    {
        private Config(string[] roots, HashSet<string> exclusions, string signature)
        {
            Roots = roots; Exclusions = exclusions; Signature = signature;
        }

        public string[] Roots { get; }
        public HashSet<string> Exclusions { get; }
        public string Signature { get; }

        public static Config From(FilesSettings s)
        {
            var roots = new List<string>();
            foreach (var raw in s.ResolveIndexedFolders())
            {
                string full;
                try { full = Path.GetFullPath(raw); }
                catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { continue; }
                if (Path.GetPathRoot(full) != full) full = full.TrimEnd('\\', '/');
                if (roots.Contains(full, StringComparer.OrdinalIgnoreCase)) continue;
                roots.Add(full);
            }
            // Raíces anidadas dentro de otra raíz son redundantes (y harían pelear a los sweeps).
            var distinct = roots.Where(r => !roots.Any(o => !ReferenceEquals(o, r) && IsUnder(r, o))).ToArray();

            var excl = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in s.Exclusions)
                if (!string.IsNullOrWhiteSpace(e)) excl.Add(e.Trim());

            string sig = string.Join('|', distinct.Order(StringComparer.OrdinalIgnoreCase)).ToLowerInvariant()
                + "#" + string.Join('|', excl.Order(StringComparer.OrdinalIgnoreCase)).ToLowerInvariant();
            return new Config(distinct, excl, sig);
        }

        private static bool IsUnder(string path, string root) =>
            path.Length > root.Length
            && path.StartsWith(root, StringComparison.OrdinalIgnoreCase)
            && (root[^1] == '\\' || path[root.Length] == '\\');

        public bool ContainsRoot(string root) => Roots.Contains(root, StringComparer.OrdinalIgnoreCase);

        public string? FindRoot(string path)
        {
            foreach (var r in Roots)
                if (IsUnder(path, r)) return r;
            return null;
        }

        /// <summary>true si algún segmento de la ruta (relativa a la raíz) es un nombre excluido.</summary>
        public bool IsExcluded(string path, int rootLen)
        {
            var rel = path.AsSpan(rootLen);
            var lookup = Exclusions.GetAlternateLookup<ReadOnlySpan<char>>();
            while (!rel.IsEmpty)
            {
                int i = rel.IndexOfAny('\\', '/');
                var seg = i < 0 ? rel : rel[..i];
                if (!seg.IsEmpty && lookup.Contains(seg)) return true;
                if (i < 0) break;
                rel = rel[(i + 1)..];
            }
            return false;
        }
    }
}
