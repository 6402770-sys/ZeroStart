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
/// Además de las carpetas del usuario hay raíces secundarias SIN FileSystemWatcher (se refrescan con el rescan diario y
/// "Reindexar"): en modo Liviano, "raíces livianas" (<see cref="LightRoots"/>: Archivos de programa y las otras unidades
/// fijas; solo CARPETAS, hasta <see cref="LightDepth"/> niveles); en modo Completo, todas las unidades fijas completas
/// (archivos y carpetas, sin límite de profundidad; tope <see cref="MaxRowsFull"/> filas).
/// Limitación conocida: .NET puro no puede bajar la prioridad de E/S del hilo (haría falta SetThreadPriority con
/// THREAD_MODE_BACKGROUND_BEGIN, que es Win32 y no va en Core): solo se baja la prioridad de CPU.
/// </summary>
public sealed class FileIndexer : IDisposable
{
    public const int BatchSize = 2000;
    public const int MaxRows = 500_000;

    /// <summary>Tope de filas en modo Completo (todas las unidades).</summary>
    public const int MaxRowsFull = 10_000_000;

    /// <summary>Niveles que se indexan bajo una raíz liviana (la raíz es el nivel 0).</summary>
    public const int LightDepth = 4;
    private const int SweepChunk = 5000;
    private static readonly TimeSpan RescanInterval = TimeSpan.FromHours(24);
    private static readonly TimeSpan MaxEventLatency = TimeSpan.FromSeconds(30);

    private const string MetaGen = "gen";
    private const string MetaLastFullScan = "last_full_scan";
    private const string MetaSignature = "signature";
    private const string MetaMode = "mode";

    // Hidden/System se saltean siempre. Los puntos de reanálisis se saltean solo si son symlinks/junctions de
    // carpeta (riesgo de ciclos, p. ej. perfiles con junctions): los de la nube (OneDrive) tienen el atributo
    // pero LinkTarget == null, y se indexan. Los archivos con ReparsePoint (placeholders de la nube) también.
    private const FileAttributes ScanSkip = FileAttributes.Hidden | FileAttributes.System;

    // Carpetas de sistema que nunca se indexan en el primer nivel de una raíz liviana.
    private static readonly HashSet<string> FixedSystemExclusions = new(StringComparer.OrdinalIgnoreCase)
    {
        "$Recycle.Bin", "System Volume Information", "WindowsApps", "Windows", "ProgramData", "Recovery", "PerfLogs",
        "Config.Msi",
    };

    // Con "Incluir carpetas del sistema" (modo Completo) solo quedan estas, siempre excluidas.
    private static readonly HashSet<string> AlwaysExcluded = new(StringComparer.OrdinalIgnoreCase)
    {
        "$Recycle.Bin", "System Volume Information",
    };

    private const string UpsertSql =
        "INSERT INTO files(path, name, dir, is_dir, size, mtime, root, gen) " +
        "VALUES ($p, $n, $d, $i, $s, $m, $r, $g) " +
        "ON CONFLICT(path) DO UPDATE SET path=excluded.path, name=excluded.name, dir=excluded.dir, " +
        "is_dir=excluded.is_dir, size=excluded.size, mtime=excluded.mtime, root=excluded.root, gen=excluded.gen";

    private readonly FilesDatabase _db;
    private readonly Action<string>? _log;
    private readonly Func<IReadOnlyList<string>>? _lightRoots;
    private readonly Func<IReadOnlyList<string>>? _driveRoots;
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
    private bool _recoverPending;   // borrar files.db y reindexar (corrupción, cambio de modo o "Reindexar" con el índice desactivado)
    private bool _recoverRequested; // el motivo no es corrupción: rehabilita un índice desactivado
    private CancellationTokenSource? _workCts; // token del trabajo en curso: se cancela para soltar la conexión antes de recuperar
    private readonly List<string> _rootScans = [];
    private readonly Queue<string[]> _applyQueue = new();

    private long _count;
    private long _lastGen; // solo lo toca el hilo de trabajo

    /// <param name="db">files.db, el índice descartable (su esquema se crea al abrirla).</param>
    /// <param name="settings">Carpetas y exclusiones; ver <see cref="ApplySettings"/> para cambiarlas.</param>
    /// <param name="gate">Compuerta de pausa; si es null se crea una propia (disponible en <see cref="Gate"/>).</param>
    /// <param name="log">Diagnóstico (cap de filas, errores de watcher/escaneo).</param>
    /// <param name="quietPeriod">Silencio del watcher antes de aplicar un lote. Por defecto 2 s.</param>
    /// <param name="lightRoots">Raíces livianas del modo Liviano (solo carpetas). Null = <see cref="LightRoots.Default"/>; inyectable para tests.</param>
    /// <param name="driveRoots">Unidades que se indexan completas en modo Completo. Null = <see cref="LightRoots.FixedDrives"/>.</param>
    public FileIndexer(FilesDatabase db, FilesSettings settings, IndexerGate? gate = null, Action<string>? log = null,
        TimeSpan? quietPeriod = null, Func<IReadOnlyList<string>>? lightRoots = null,
        Func<IReadOnlyList<string>>? driveRoots = null)
    {
        _db = db;
        _log = log;
        _lightRoots = lightRoots;
        _driveRoots = driveRoots;
        _quiet = quietPeriod ?? TimeSpan.FromSeconds(2);
        _ownsGate = gate is null;
        Gate = gate ?? new IndexerGate();
        _config = Config.From(settings, lightRoots, driveRoots);
        Gate.PausedChanged += OnGatePausedChanged;
        _db.RecoveryRequested += OnRecoveryRequested;
    }

    public IndexerGate Gate { get; }

    /// <summary>files.db se corrompió (o se desactivó): cancela el trabajo en curso para que suelte su conexión.</summary>
    private void OnRecoveryRequested()
    {
        lock (_lock)
        {
            if (_disposed) return;
            if (!_db.IsDisabled) _recoverPending = true;
            _workCts?.Cancel();
            if (_started) EnsureWorker();
        }
    }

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
            if (_db.RecoveryPending) _recoverPending = true; // corrupción detectada antes de arrancar (p. ej. al abrir la conexión ociosa)
            EnsureWorker();
        }
    }

    /// <summary>
    /// Fuerza un rescan completo ya (botón "Reindexar" de Settings). Si el índice estaba desactivado por corrupción
    /// repetida, lo rehabilita: borra files.db y reindexa.
    /// </summary>
    public void Rescan()
    {
        lock (_lock)
        {
            if (_disposed || !_started) return;
            if (_db.IsDisabled) { _recoverPending = true; _recoverRequested = true; }
            _fullScanPending = true;
            EnsureWorker();
        }
    }

    /// <summary>Rescan completo del timer diario: igual que <see cref="Rescan"/> pero NO rehabilita un índice desactivado.</summary>
    private void ScheduleDailyScan()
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
        var next = Config.From(settings, _lightRoots, _driveRoots);
        lock (_lock)
        {
            if (_disposed) return;
            bool changed = next.Signature != _config.Signature;
            bool modeChanged = changed && next.ModeKey != _config.ModeKey;
            _config = next;
            if (!_started || !changed) return;
            StopWatchers();
            StartWatchers(next);
            _fullScanPending = true;
            if (modeChanged)
            {
                // Otro modo = otro conjunto de filas: en vez de borrarlas (el archivo no se achica) se recrea files.db.
                _recoverPending = true;
                _recoverRequested = true;
                _workCts?.Cancel();
            }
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
        _db.RecoveryRequested -= OnRecoveryRequested;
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

    private enum Work { Recover, Init, Apply, FullScan, Root }

    private void WorkerMain()
    {
        var appCt = _cts.Token;
        RaiseStatus();
        try
        {
            while (!appCt.IsCancellationRequested)
            {
                Work work;
                CancellationTokenSource workCts;
                lock (_lock)
                {
                    if (_recoverPending) { work = Work.Recover; }
                    else if (_db.IsDisabled)
                    {
                        // Índice desactivado: se descarta todo hasta el próximo arranque o un "Reindexar".
                        _initPending = _fullScanPending = false;
                        _applyQueue.Clear();
                        _rootScans.Clear();
                        _workerRunning = false;
                        break;
                    }
                    else if (_initPending) { _initPending = false; work = Work.Init; }
                    else if (_applyQueue.Count > 0) work = Work.Apply;
                    else if (_fullScanPending) { _fullScanPending = false; work = Work.FullScan; }
                    else if (_rootScans.Count > 0) work = Work.Root;
                    else { _workerRunning = false; break; }
                    _workCts = workCts = CancellationTokenSource.CreateLinkedTokenSource(appCt);
                }
                var ct = workCts.Token;

                try
                {
                    switch (work)
                    {
                        case Work.Recover: RecoverIndex(); break;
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
                catch (OperationCanceledException) when (appCt.IsCancellationRequested) { break; }
                catch (OperationCanceledException) { /* cancelado para recuperar files.db: sigue con lo pendiente */ }
                catch (IndexUnavailableException) { /* recuperación en curso o índice desactivado: el loop lo resuelve */ }
                catch (SqliteException ex) when (Database.IsCorruption(ex))
                {
                    _db.ReportCorruption(ex); // agenda la recuperación (o desactiva el índice si ya se recuperó en esta sesión)
                }
                catch (Exception ex) when (ex is IOException or SqliteException or UnauthorizedAccessException)
                {
                    _log?.Invoke($"FileIndexer: {work} falló: {ex.Message}");
                }
                finally
                {
                    lock (_lock) { _workCts = null; workCts.Dispose(); }
                }
            }
        }
        finally
        {
            lock (_lock) _workerRunning = false;
            RaiseStatus();
        }
    }

    /// <summary>Borra files.db (sin conexiones propias abiertas) y agenda un escaneo completo sobre la base nueva.</summary>
    private void RecoverIndex()
    {
        bool requested;
        lock (_lock)
        {
            requested = _recoverRequested;
            _recoverRequested = false;
            _recoverPending = false;
            _applyQueue.Clear();  // los cambios acumulados apuntaban a filas que ya no existen: el escaneo completo los cubre
            _rootScans.Clear();
            _dailyTimer?.Dispose();
            _dailyTimer = null;
        }
        bool ok = _db.Recover(requested ? RecoveryReason.Requested : RecoveryReason.Corruption);
        Interlocked.Exchange(ref _count, 0);
        _lastGen = 0;
        if (ok) lock (_lock) _fullScanPending = true;
        RaiseStatus();
    }

    private void Initialize(CancellationToken ct)
    {
        using var conn = _db.Open();
        ct.ThrowIfCancellationRequested();

        // Los datos del índice son de otro modo (cambió mientras la app estaba cerrada): se recrea files.db.
        if (GetMeta(conn, MetaMode) is { } storedMode && storedMode != _config.ModeKey)
        {
            lock (_lock) { _recoverPending = true; _recoverRequested = true; _fullScanPending = true; }
            return;
        }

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
            _dailyTimer = new Timer(static s => ((FileIndexer)s!).ScheduleDailyScan(), this, due, Timeout.InfiniteTimeSpan);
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
            SetMeta(conn, MetaMode, cfg.ModeKey); // modo de las filas que se escriben desde ahora (ver Initialize)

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

        foreach (var root in cfg.Roots.Concat(cfg.LightRoots).Concat(cfg.DriveRoots))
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

        using var writer = new RowWriter(this, conn, root, gen, Math.Max(0, cfg.MaxRows - otherRows), otherRows, ct);
        try
        {
            if (cfg.IsLight(root)) WalkLight(root, cfg, writer, ct);
            else Walk(root, cfg, writer, ct, drive: cfg.IsDrive(root));
            writer.Flush();
        }
        catch (OperationCanceledException)
        {
            return ScanResult.Cancelled;
        }

        if (writer.CapReached)
        {
            _log?.Invoke($"FileIndexer: se alcanzó el máximo de {cfg.MaxRows} filas; se detiene el escaneo de '{root}'.");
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

    /// <summary>
    /// Recorrido por niveles desde <paramref name="start"/> (su propia fila la agrega el llamador). Con <paramref name="drive"/>
    /// (raíz de unidad del modo Completo) se aplican además las exclusiones fijas del sistema en el primer nivel y no se
    /// desciende a las carpetas indexadas del usuario (se agregan como fila; las cubre su propio escaneo y su watcher).
    /// </summary>
    private static void Walk(string start, Config cfg, RowWriter writer, CancellationToken ct, bool drive = false)
    {
        var queue = new Queue<string>();
        queue.Enqueue(start);
        while (queue.TryDequeue(out var dir))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                foreach (var e in Enumerate(dir, drive ? cfg.DriveExclusions : cfg.Exclusions, drive && ReferenceEquals(dir, start) ? cfg.TopLevelExclusions : null,
                           drive && cfg.IncludeSystem))
                {
                    string path = Join(dir, e.Name);
                    if (!writer.Add(new FileRow(path, e.Name, dir, e.IsDir, e.Size, e.Mtime))) return;
                    if (e.IsDir && !(drive && cfg.IsFullRoot(path))) queue.Enqueue(path);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Carpeta borrada o inaccesible a mitad del escaneo: se sigue con el resto.
            }
        }
    }

    /// <summary>
    /// Recorrido por niveles de una raíz liviana: solo carpetas, hasta <see cref="LightDepth"/> niveles. Una raíz
    /// completa del usuario que cae adentro se agrega como carpeta pero no se recorre (la cubre su propio escaneo).
    /// </summary>
    private static void WalkLight(string start, Config cfg, RowWriter writer, CancellationToken ct)
    {
        var queue = new Queue<(string Dir, int Depth)>();
        queue.Enqueue((start, 0));
        while (queue.TryDequeue(out var item))
        {
            ct.ThrowIfCancellationRequested();
            int childDepth = item.Depth + 1;
            try
            {
                foreach (var e in EnumerateDirs(item.Dir, cfg.Exclusions, childDepth == 1))
                {
                    string path = Join(item.Dir, e.Name);
                    if (!writer.Add(new FileRow(path, e.Name, item.Dir, true, 0, e.Mtime))) return;
                    if (childDepth < LightDepth && !cfg.IsFullRoot(path)) queue.Enqueue((path, childDepth));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Carpeta borrada o inaccesible a mitad del escaneo: se sigue con el resto.
            }
        }
    }

    private readonly record struct Entry(string Name, bool IsDir, long Size, long Mtime);

    private static FileSystemEnumerable<Entry> EnumerateDirs(string dir, HashSet<string> exclusions, bool topLevel)
    {
        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            RecurseSubdirectories = false,
            ReturnSpecialDirectories = false,
            AttributesToSkip = ScanSkip,
        };
        return new FileSystemEnumerable<Entry>(dir,
            static (ref FileSystemEntry e) => new Entry(e.FileName.ToString(), true, 0, e.LastWriteTimeUtc.ToUnixTimeSeconds()),
            options)
        {
            ShouldIncludePredicate = (ref FileSystemEntry e) =>
                e.IsDirectory
                && !exclusions.GetAlternateLookup<ReadOnlySpan<char>>().Contains(e.FileName)
                && !(topLevel && FixedSystemExclusions.GetAlternateLookup<ReadOnlySpan<char>>().Contains(e.FileName))
                && !((e.Attributes & FileAttributes.ReparsePoint) != 0 && IsLinkDirectory(e.ToFullPath())),
        };
    }

    /// <param name="topLevelFixed">Nombres de carpeta excluidos en este directorio (primer nivel de una unidad); null = ninguno.</param>
    /// <param name="includeHiddenSystemDirs">true = las carpetas ocultas/de sistema se indexan (los archivos ocultos/de sistema siguen salteados).</param>
    private static FileSystemEnumerable<Entry> Enumerate(string dir, HashSet<string> exclusions,
        HashSet<string>? topLevelFixed = null, bool includeHiddenSystemDirs = false)
    {
        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            RecurseSubdirectories = false,
            ReturnSpecialDirectories = false,
            AttributesToSkip = includeHiddenSystemDirs ? FileAttributes.None : ScanSkip,
        };
        return new FileSystemEnumerable<Entry>(dir,
            static (ref FileSystemEntry e) => new Entry(
                e.FileName.ToString(), e.IsDirectory, e.IsDirectory ? 0 : e.Length, e.LastWriteTimeUtc.ToUnixTimeSeconds()),
            options)
        {
            ShouldIncludePredicate = (ref FileSystemEntry e) =>
                !exclusions.GetAlternateLookup<ReadOnlySpan<char>>().Contains(e.FileName)
                && !(topLevelFixed is not null && e.IsDirectory && topLevelFixed.GetAlternateLookup<ReadOnlySpan<char>>().Contains(e.FileName))
                && !(includeHiddenSystemDirs && !e.IsDirectory && (e.Attributes & ScanSkip) != 0)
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
        private readonly HashSet<string> _fullRoots;

        private Config(string[] roots, string[] lightRoots, string[] driveRoots, bool full, bool includeSystem,
            HashSet<string> exclusions, string signature)
        {
            Roots = roots; LightRoots = lightRoots; DriveRoots = driveRoots; IsFullMode = full; IncludeSystem = includeSystem; Exclusions = exclusions; Signature = signature;
            _fullRoots = new HashSet<string>(roots, StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>Raíces del usuario (archivos y carpetas, con watcher).</summary>
        public string[] Roots { get; }

        /// <summary>Raíces livianas (solo carpetas, sin watcher). Solo en modo Liviano.</summary>
        public string[] LightRoots { get; }

        /// <summary>Unidades fijas completas (archivos y carpetas, sin watcher). Solo en modo Completo.</summary>
        public string[] DriveRoots { get; }

        public bool IsFullMode { get; }

        /// <summary>Modo Completo con "Incluir carpetas del sistema": solo rigen las exclusiones de <see cref="AlwaysExcluded"/>.</summary>
        public bool IncludeSystem { get; }

        /// <summary>Carpetas excluidas en el primer nivel de una unidad (modo Completo).</summary>
        public HashSet<string> TopLevelExclusions => IncludeSystem ? AlwaysExcluded : FixedSystemExclusions;

        /// <summary>Tope de filas del índice según el modo.</summary>
        public int MaxRows => IsFullMode ? MaxRowsFull : FileIndexer.MaxRows;

        public HashSet<string> Exclusions { get; }

        /// <summary>Exclusiones del usuario para recorrer unidades (modo Completo); sin "incluir sistema" suma WindowsApps en cualquier nivel (vive en Archivos de programa).</summary>
        public HashSet<string> DriveExclusions => _driveExclusions ??= IncludeSystem ? Exclusions : new HashSet<string>(Exclusions.Append("WindowsApps"), StringComparer.OrdinalIgnoreCase);
        private HashSet<string>? _driveExclusions;
        public string Signature { get; }

        /// <summary>Qué conjunto de filas produce la configuración: "light", "full" o "full+sys". Si cambia, files.db se recrea.</summary>
        public string ModeKey => IsFullMode ? (IncludeSystem ? "full+sys" : "full") : "light";

        private static string? Normalize(string raw)
        {
            string full;
            try { full = Path.GetFullPath(raw); }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return null; }
            if (Path.GetPathRoot(full) != full) full = full.TrimEnd('\\', '/');
            return full;
        }

        public static Config From(FilesSettings s, Func<IReadOnlyList<string>>? lightProvider,
            Func<IReadOnlyList<string>>? driveProvider)
        {
            var roots = new List<string>();
            foreach (var raw in s.ResolveIndexedFolders())
            {
                if (Normalize(raw) is not { } full) continue;
                if (roots.Contains(full, StringComparer.OrdinalIgnoreCase)) continue;
                roots.Add(full);
            }
            // Raíces anidadas dentro de otra raíz son redundantes (y harían pelear a los sweeps).
            var distinct = roots.Where(r => !roots.Any(o => !ReferenceEquals(o, r) && IsUnder(r, o))).ToArray();

            // Raíces secundarias (livianas en modo Liviano; unidades fijas en Completo): la del usuario gana. Una secundaria
            // igual a una del usuario, adentro de una del usuario o adentro de otra secundaria se descarta; si una del usuario
            // cae adentro de una secundaria, el recorrido no la recorre (la cubre su propio escaneo).
            bool isFull = s.ResolveIndexMode() == IndexModes.Full;
            bool includeSystem = isFull && s.IncludeSystemFolders;
            var second = new List<string>();
            foreach (var raw in (isFull ? (driveProvider ?? Files.LightRoots.FixedDrives) : (lightProvider ?? Files.LightRoots.Default))())
            {
                if (string.IsNullOrWhiteSpace(raw) || Normalize(raw) is not { } p) continue;
                if (second.Contains(p, StringComparer.OrdinalIgnoreCase)) continue;
                second.Add(p);
            }
            var secondDistinct = second
                .Where(l => !distinct.Any(f => string.Equals(l, f, StringComparison.OrdinalIgnoreCase) || IsUnder(l, f))
                            && !second.Any(o => !ReferenceEquals(o, l) && IsUnder(l, o)))
                .ToArray();

            var excl = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in s.Exclusions)
                if (!string.IsNullOrWhiteSpace(e)) excl.Add(e.Trim());

            string sig = string.Join('|', distinct.Order(StringComparer.OrdinalIgnoreCase)).ToLowerInvariant()
                + "#" + string.Join('|', excl.Order(StringComparer.OrdinalIgnoreCase)).ToLowerInvariant()
                + (isFull ? (includeSystem ? "#full+sys:" : "#full:") : "#light" + LightDepth + ":") + string.Join('|', secondDistinct.Order(StringComparer.OrdinalIgnoreCase)).ToLowerInvariant();
            return new Config(distinct, isFull ? [] : secondDistinct, isFull ? secondDistinct : [], isFull, includeSystem, excl, sig);
        }

        private static bool IsUnder(string path, string root) =>
            path.Length > root.Length
            && path.StartsWith(root, StringComparison.OrdinalIgnoreCase)
            && (root[^1] == '\\' || path[root.Length] == '\\');

        public bool ContainsRoot(string root) =>
            Roots.Contains(root, StringComparer.OrdinalIgnoreCase) || IsLight(root) || IsDrive(root);

        public bool IsLight(string root) => LightRoots.Contains(root, StringComparer.OrdinalIgnoreCase);

        public bool IsDrive(string root) => DriveRoots.Contains(root, StringComparer.OrdinalIgnoreCase);

        public bool IsFullRoot(string path) => _fullRoots.Contains(path);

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
