using System.Diagnostics;
using Windows.ApplicationModel;
using ZeroStart.Core.Apps;
using ZeroStart.Core.Search;

namespace ZeroStart.Platform.Shell;

/// <summary>
/// Catálogo de apps desde shell:AppsFolder, en memoria. Carga al arrancar en un hilo STA aparte. Se refresca cuando:
/// (1) cambian los .lnk o las carpetas de las dos carpetas Programs del menú Inicio (FileSystemWatchers; un instalador
///     puede crear una carpeta con otro nombre y renombrarla, o moverla ya armada: eso no genera eventos de .lnk),
/// (2) cambian paquetes MSIX/Store (<see cref="PackageCatalog"/>; no crean .lnk), o
/// (3) <see cref="RefreshIfStale"/> (la App lo llama al mostrar el launcher) y pasó más de 1 min.
/// Los eventos (1) y (2) pasan por <see cref="RefreshScheduler"/>: refresca a los 2, 5 y 15 s del último evento porque
/// el shell tarda en listar lo recién instalado, y un refresco pedido durante otro nunca se pierde. Sin eventos no
/// corre nada (sin polling). <see cref="Changed"/> se dispara en un hilo del pool: la App lo marshala.
/// </summary>
public sealed class AppCatalog : IAppCatalog, IDisposable
{
    public const string IdPrefix = "app:";
    // La enumeración tarda ~50-120 ms (medido) y corre en segundo plano al mostrar el launcher: 1 min alcanza de red de seguridad.
    private static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(1);

    private readonly CategoryResolver _resolver;
    private readonly List<FileSystemWatcher> _watchers = [];
    private readonly RefreshScheduler _scheduler;
    private readonly object _lock = new();
    private readonly object _packagesLock = new();
    private PackageCatalog? _packages;
    private IReadOnlyList<AppEntry> _apps = [];
    private long _lastRefreshTicks;
    private bool _disposed;

    public AppCatalog(CategoryResolver? resolver = null)
    {
        _resolver = resolver ?? CategoryResolver.Default;
        _scheduler = new RefreshScheduler(RefreshCoreAsync, ex => Debug.WriteLine("AppCatalog refresh: " + ex));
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
        Ready = _scheduler.RefreshNow();
        foreach (var root in StartMenuFolders.Roots())
        {
            if (!Directory.Exists(root)) continue;
            // Accesos directos: altas, bajas, renombres y cambios de destino.
            AddWatcher(root, "*.lnk", NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite, withChanged: true);
            // Carpetas: una creada, movida o renombrada trae su contenido sin eventos de .lnk (el filtro *.lnk no ve el renombre).
            AddWatcher(root, "*", NotifyFilters.DirectoryName, withChanged: false);
        }
        // MSIX/Store: fuera del hilo de arranque (carga la proyección WinRT).
        _ = Task.Run(SubscribePackages);
    }

    /// <summary>Refresca si el último refresco tiene más de 1 minuto (llamar al mostrar el launcher; corre en segundo plano).</summary>
    public void RefreshIfStale()
    {
        if (_disposed) return;
        long age = Environment.TickCount64 - Interlocked.Read(ref _lastRefreshTicks);
        if (age > StaleAfter.TotalMilliseconds) _ = _scheduler.RefreshNow();
    }

    private void AddWatcher(string root, string filter, NotifyFilters notify, bool withChanged)
    {
        try
        {
            var w = new FileSystemWatcher(root, filter)
            {
                IncludeSubdirectories = true,
                NotifyFilter = notify,
                InternalBufferSize = 16 * 1024,
            };
            w.Created += OnFsEvent; w.Deleted += OnFsEvent; w.Renamed += OnFsEvent;
            if (withChanged) w.Changed += OnFsEvent;
            w.Error += OnWatcherError; // desborde del buffer: se perdieron eventos, se refresca igual
            w.EnableRaisingEvents = true;
            _watchers.Add(w);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            Debug.WriteLine("AppCatalog watcher: " + ex.Message);
        }
    }

    private void OnFsEvent(object sender, FileSystemEventArgs e) => _scheduler.Notify();

    private void OnWatcherError(object sender, ErrorEventArgs e)
    {
        Debug.WriteLine("AppCatalog watcher error: " + e.GetException().Message);
        _scheduler.Notify();
    }

    private void SubscribePackages()
    {
        try
        {
            var catalog = PackageCatalog.OpenForCurrentUser();
            lock (_packagesLock)
            {
                if (_disposed) return;
                catalog.PackageInstalling += OnPackageInstalling;
                catalog.PackageUninstalling += OnPackageUninstalling;
                catalog.PackageUpdating += OnPackageUpdating;
                catalog.PackageStatusChanged += OnPackageStatusChanged;
                _packages = catalog; // la referencia mantiene viva la suscripción
            }
        }
        catch (Exception ex)
        {
            // Sin eventos de paquetes el catálogo igual se actualiza con el refresco por antigüedad.
            Debug.WriteLine("AppCatalog PackageCatalog: " + ex.Message);
        }
    }

    private void UnsubscribePackages()
    {
        lock (_packagesLock)
        {
            if (_packages is not { } c) return;
            _packages = null;
            try
            {
                c.PackageInstalling -= OnPackageInstalling;
                c.PackageUninstalling -= OnPackageUninstalling;
                c.PackageUpdating -= OnPackageUpdating;
                c.PackageStatusChanged -= OnPackageStatusChanged;
            }
            catch (Exception ex) { Debug.WriteLine("AppCatalog PackageCatalog unsubscribe: " + ex.Message); }
        }
    }

    // Solo los eventos "completo": durante la instalación llegan muchos de progreso y la app todavía no está registrada.
    private void OnPackageInstalling(PackageCatalog sender, PackageInstallingEventArgs e) { if (e.IsComplete) _scheduler.Notify(); }
    private void OnPackageUninstalling(PackageCatalog sender, PackageUninstallingEventArgs e) { if (e.IsComplete) _scheduler.Notify(); }
    private void OnPackageUpdating(PackageCatalog sender, PackageUpdatingEventArgs e) { if (e.IsComplete) _scheduler.Notify(); }
    private void OnPackageStatusChanged(PackageCatalog sender, PackageStatusChangedEventArgs e) => _scheduler.Notify();

    /// <summary>Un refresco completo. Lo serializa <see cref="RefreshScheduler"/> (nunca dos a la vez) y atrapa sus excepciones.</summary>
    private async Task RefreshCoreAsync()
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
        _scheduler.Dispose();
        UnsubscribePackages();
        foreach (var w in _watchers) w.Dispose();
        _watchers.Clear();
    }
}
