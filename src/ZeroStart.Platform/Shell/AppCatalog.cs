using System.Diagnostics;
using ZeroStart.Core.Apps;
using ZeroStart.Core.Search;

namespace ZeroStart.Platform.Shell;

/// <summary>
/// Catálogo de apps desde shell:AppsFolder, en memoria. Carga al arrancar en un hilo STA aparte. Se refresca cuando:
/// (1) cambian los .lnk de las dos carpetas Programs del menú Inicio (FileSystemWatcher, agrupado 2 s), o
/// (2) <see cref="RefreshIfStale"/> (la App lo llama al mostrar el launcher) y pasaron más de 10 min.
/// No se usan los eventos de PackageCatalog (instalación/desinstalación MSIX): traerían la proyección WinRT
/// (assemblies y memoria extra) solo para un caso que cubre el refresco por antigüedad.
/// <see cref="Changed"/> se dispara en un hilo del pool: la App lo marshala.
/// </summary>
public sealed class AppCatalog : IAppCatalog, IDisposable
{
    public const string IdPrefix = "app:";
    private static readonly TimeSpan Coalesce = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(10);

    private readonly CategoryResolver _resolver;
    private readonly List<FileSystemWatcher> _watchers = [];
    private readonly Timer _timer;
    private readonly object _lock = new();
    private IReadOnlyList<AppEntry> _apps = [];
    private long _lastRefreshTicks;
    private int _refreshing;
    private bool _disposed;

    public AppCatalog(CategoryResolver? resolver = null)
    {
        _resolver = resolver ?? CategoryResolver.Default;
        _timer = new Timer(_ => _ = RefreshAsync(), null, Timeout.Infinite, Timeout.Infinite);
    }

    public IReadOnlyList<AppEntry> Apps => _apps;

    public event Action? Changed;

    /// <summary>Se completa con la primera carga (útil para tests y mediciones).</summary>
    public Task Ready { get; private set; } = Task.CompletedTask;

    /// <summary>Duración de la última enumeración + categorización.</summary>
    public TimeSpan LastLoadTime { get; private set; }

    /// <summary>Carga inicial y arranque de los watchers. Retorna enseguida.</summary>
    public void Start()
    {
        Ready = RefreshAsync();
        foreach (var root in StartMenuFolders.Roots())
        {
            if (!Directory.Exists(root)) continue;
            try
            {
                var w = new FileSystemWatcher(root, "*.lnk")
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite,
                    InternalBufferSize = 16 * 1024,
                };
                w.Created += OnFsEvent; w.Deleted += OnFsEvent; w.Renamed += OnFsEvent; w.Changed += OnFsEvent;
                w.EnableRaisingEvents = true;
                _watchers.Add(w);
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
            {
                Debug.WriteLine("AppCatalog watcher: " + ex.Message);
            }
        }
    }

    /// <summary>Refresca si el último refresco tiene más de 10 minutos (llamar al mostrar el launcher).</summary>
    public void RefreshIfStale()
    {
        if (_disposed) return;
        long age = Environment.TickCount64 - Interlocked.Read(ref _lastRefreshTicks);
        if (age > StaleAfter.TotalMilliseconds) _ = RefreshAsync();
    }

    private void OnFsEvent(object sender, FileSystemEventArgs e)
    {
        if (_disposed) return;
        // Un solo disparo, se re-arma mientras sigan llegando eventos (instaladores generan ráfagas).
        try { _timer.Change(Coalesce, Timeout.InfiniteTimeSpan); } catch (ObjectDisposedException) { }
    }

    private async Task RefreshAsync()
    {
        if (Interlocked.Exchange(ref _refreshing, 1) == 1) return; // ya hay uno en curso
        try
        {
            var sw = Stopwatch.StartNew();
            var shellApps = await AppsFolderEnumerator.EnumerateAsync().ConfigureAwait(false);
            var folders = await Task.Run(StartMenuFolders.Build).ConfigureAwait(false);
            var list = Build(shellApps, folders);
            sw.Stop();
            LastLoadTime = sw.Elapsed;
            Interlocked.Exchange(ref _lastRefreshTicks, Environment.TickCount64);
            bool changed;
            lock (_lock)
            {
                changed = !SameApps(_apps, list);
                _apps = list;
            }
            if (changed) Changed?.Invoke();
        }
        catch (Exception ex)
        {
            Debug.WriteLine("AppCatalog refresh: " + ex);
        }
        finally { Interlocked.Exchange(ref _refreshing, 0); }
    }

    private IReadOnlyList<AppEntry> Build(IReadOnlyList<ShellApp> shellApps, Dictionary<string, string> folders)
    {
        var list = new List<AppEntry>(shellApps.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var a in shellApps)
        {
            string? folder = a.IsPackaged ? null : StartMenuFolders.Lookup(folders, a.Name);
            if (CategoryResolver.ShouldSkip(folder)) continue;

            string id = IdPrefix + a.ParsingName;
            // Mismo nombre y mismo destino (acceso del equipo + del usuario): una sola entrada.
            string dedupe = FuzzyMatcher.NormalizeQuery(a.Name) + "|" + (a.TargetPath ?? a.Aumid ?? a.ParsingName).ToLowerInvariant();
            if (!seen.Add(dedupe)) continue;

            string category = _resolver.Resolve(new AppDescriptor(id, a.Name, a.TargetPath, a.Aumid ?? a.ParsingName, folder));
            list.Add(new AppEntry(id, a.Name, category, IconRef.FromAumid(a.ParsingName), PreparedText.Create(a.Name),
                a.TargetPath, a.IsPackaged));
        }
        list.Sort(static (x, y) => string.Compare(x.Name, y.Name, StringComparison.CurrentCultureIgnoreCase));
        return list;
    }

    private static bool SameApps(IReadOnlyList<AppEntry> a, IReadOnlyList<AppEntry> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
            if (a[i].Id != b[i].Id || a[i].Category != b[i].Category || a[i].TargetPath != b[i].TargetPath) return false;
        return true;
    }

    public void Dispose()
    {
        _disposed = true;
        _timer.Dispose();
        foreach (var w in _watchers) w.Dispose();
        _watchers.Clear();
    }
}
