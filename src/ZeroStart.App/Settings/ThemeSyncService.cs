using System.IO;
using System.Windows.Threading;
using ZeroStart.App.Visuals;
using ZeroStart.Core.Appearance;
using ZeroStart.Core.Settings;

namespace ZeroStart.App.Settings;

/// <summary>
/// Sincroniza Tema y Fondo de ZeroStart con <c>%LOCALAPPDATA%\Zero\theme.json</c> (compartido con ZeroBar). Las decisiones son de
/// <see cref="ThemeSync"/> (puras); acá solo hay I/O: leer/escribir el archivo, vigilar la carpeta y aplicar el acento.
/// <list type="bullet">
/// <item><see cref="SyncAtStartup"/>: antes de fijar el modo de render. El archivo válido manda; si falta se crea.</item>
/// <item><see cref="Start"/>: engancha <c>SettingsStore.Changed</c> (settings → archivo) y un FileSystemWatcher sobre la carpeta
/// con un debounce de 200 ms (archivo → settings + acento).</item>
/// </list>
/// Sin bucles: cada dirección escribe solo si hay diferencia, y el eco de la propia escritura lee valores iguales y no hace nada.
/// El watcher es por eventos y el timer es de un solo disparo (queda desarmado en reposo).
/// </summary>
public sealed class ThemeSyncService : IDisposable
{
    private const int DebounceMs = 200;

    private readonly SettingsStore _store;
    private readonly string _path;
    private readonly Dispatcher _ui;
    private readonly object _gate = new();
    private FileSystemWatcher? _watcher;
    private Timer? _debounce;
    private volatile bool _disposed;

    public ThemeSyncService(SettingsStore store, string path, Dispatcher ui)
    {
        _store = store;
        _path = path;
        _ui = ui;
    }

    /// <summary>Arranque (hilo UI, tras <c>SettingsStore.Load</c> y antes de leer <c>General.Backdrop</c> para el render).</summary>
    public void SyncAtStartup()
    {
        ThemeSyncPlan plan;
        lock (_gate)
        {
            var status = ZeroTheme.TryRead(_path, out var file);
            plan = ThemeSync.AtStartup(status, file, _store.Current.General);
            Write(plan.WriteFile);
        }
        ThemeService.SetAccent(plan.Accent); // sin Apply: lo hace App justo después
        UpdateSettings(plan);
    }

    /// <summary>Empieza a escuchar (después de que AppearanceService esté enganchado a SettingsStore.Changed).</summary>
    public void Start()
    {
        if (_disposed || _watcher is not null) return;
        _store.Changed += OnSettingsChanged;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            _debounce = new Timer(_ => OnDebounced(), null, Timeout.Infinite, Timeout.Infinite);
            var w = new FileSystemWatcher(Path.GetDirectoryName(_path)!, Path.GetFileName(_path))
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
                IncludeSubdirectories = false,
            };
            w.Changed += (_, _) => Schedule();
            w.Created += (_, _) => Schedule();
            w.Deleted += (_, _) => Schedule();
            w.Renamed += (_, _) => Schedule();
            w.Error += (_, _) => Schedule(); // desborde del buffer: se relee el archivo
            w.EnableRaisingEvents = true;
            _watcher = w;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Sin carpeta compartida accesible: ZeroStart sigue con sus settings (settings → archivo seguirá intentando escribir).
        }
    }

    private void Schedule()
    {
        if (_disposed) return;
        try { _debounce?.Change(DebounceMs, Timeout.Infinite); } catch (ObjectDisposedException) { }
    }

    private void OnDebounced()
    {
        if (_disposed) return;
        try { _ui.BeginInvoke(OnFileChanged); } catch (Exception ex) when (ex is InvalidOperationException) { }
    }

    /// <summary>Archivo → ZeroStart (hilo UI): corrige Tema/Fondo si difieren y aplica el acento.</summary>
    private void OnFileChanged()
    {
        if (_disposed) return;
        ThemeSyncPlan plan;
        lock (_gate)
        {
            var status = ZeroTheme.TryRead(_path, out var file);
            plan = ThemeSync.OnFileChanged(status, file, _store.Current.General);
        }
        if (plan.Accent is not null) AppearanceService.ApplyAccent(plan.Accent);
        UpdateSettings(plan); // dispara Changed → OnSettingsChanged lee el archivo, ya coincide: no escribe
    }

    /// <summary>ZeroStart → archivo: cualquier guardado de settings; solo escribe si Tema o Fondo difieren del archivo.</summary>
    private void OnSettingsChanged(AppSettings s)
    {
        if (_disposed) return;
        lock (_gate)
        {
            var status = ZeroTheme.TryRead(_path, out var file);
            Write(ThemeSync.OnSettingsChanged(status, file, s.General).WriteFile);
        }
    }

    private void UpdateSettings(ThemeSyncPlan plan)
    {
        if (plan.SetTheme is null && plan.SetBackdrop is null) return;
        _store.Update(s => s with
        {
            General = s.General with
            {
                Theme = plan.SetTheme ?? s.General.Theme,
                Backdrop = plan.SetBackdrop ?? s.General.Backdrop,
            },
        });
    }

    private void Write(ZeroTheme? theme)
    {
        if (theme is null) return;
        try { theme.Save(_path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* otra app lo tiene abierto: se reintenta en el próximo cambio */ }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _store.Changed -= OnSettingsChanged;
        _watcher?.Dispose();
        _debounce?.Dispose();
        _watcher = null;
        _debounce = null;
    }
}
