using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using ZeroStart.App.Icons;
using ZeroStart.App.Settings;
using ZeroStart.App.ViewModels;
using ZeroStart.App.Visuals;
using ZeroStart.Core.Appearance;
using ZeroStart.Core.Apps;
using ZeroStart.Core.Calc;
using ZeroStart.Core.Clipboard;
using ZeroStart.Core.Commands;
using ZeroStart.Core.Files;
using ZeroStart.Core.Icons;
using ZeroStart.Core.Search;
using ZeroStart.Core.Settings;
using ZeroStart.Core.Shell;
using ZeroStart.Core.Shortcuts;
using ZeroStart.Core.Snippets;
using ZeroStart.Core.Startup;
using ZeroStart.Core.Storage;
using ZeroStart.Core;
using ZeroStart.Core.Input;
using ZeroStart.Core.Web;
using ZeroStart.Core.Windows;
using ZeroStart.Platform.Clipboard;
using ZeroStart.Platform.Input;
using ZeroStart.Platform.Power;
using ZeroStart.Platform.Startup;
using ZeroStart.App.Onboarding;
using ZeroStart.Platform.Shell;
using ZeroStart.Platform.WindowManagement;
using ZeroStart.Platform.Windowing;

namespace ZeroStart.App;

public partial class App : Application
{
    private Mutex? _mutex;
    private CancellationTokenSource? _cts;
    private ServiceProvider? _services;
    private HookThread? _hookThread;
    private KeyboardHook? _keyboardHook;
    private GlobalHotkeyService? _hotkeys;
    private ClipboardListener? _clipboardListener;
    private SnippetExpander? _snippetExpander;
    private ElevatedHookService? _elevatedHook;
    private bool _startedWithHardware;
    private string _alternateHotkey = "";

    private const int AlternateHotkeyId = 1;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Tras un reinicio propio (--restarted) el proceso anterior todavía puede estar cerrándose: se espera el mutex hasta 5 s.
        bool restarted = e.Args.Contains(AppRestart.RestartedArg, StringComparer.OrdinalIgnoreCase);
        _mutex = new Mutex(false, @"Local\ZeroStart.SingleInstance");
        bool isFirst;
        try { isFirst = _mutex.WaitOne(restarted ? AppRestart.MutexWait : TimeSpan.Zero); }
        catch (AbandonedMutexException) { isFirst = true; } // el proceso anterior murió sin soltarlo: ahora es nuestro
        if (!isFirst)
        {
            ShowPipe.TrySignalRunningInstance();
            _mutex.Dispose();
            _mutex = null;
            Shutdown();
            return;
        }

        AppPaths.EnsureCreated();

        // Mantenimiento de zerostart.db (quitar las tablas de archivos de antes de F4c, quick_check, rescate si está
        // corrupta) en el pool, ya. Database.Open() espera esa barrera: nadie abre conexiones mientras se migra o se
        // reemplaza el archivo. Con la base sana y migrada cuesta milisegundos; la primera vez tras F4c, un par de segundos
        // en segundo plano (nunca en el hilo UI, que no abre la base).
        var userDb = new Database();
        userDb.SetReadyGate(Task.Run(() => UserDatabaseMaintenance.Run(AppPaths.DatabaseFile, StorageLog.Write)));

        var sc = new ServiceCollection();
        sc.AddSingleton(_ => userDb); // con fábrica: el contenedor lo dispone al salir (cierra la conexión ociosa)
        sc.AddSingleton(_ => new FilesDatabase(AppPaths.FilesDatabaseFile, StorageLog.Write));
        sc.AddSingleton<SettingsStore>();
        sc.AddSingleton(sp => new ThemeSyncService(sp.GetRequiredService<SettingsStore>(), AppPaths.ThemeFile, Dispatcher)); // IDisposable: el contenedor libera el watcher al salir
        sc.AddSingleton(sp => new ShortcutMap(sp.GetRequiredService<SettingsStore>()));
        sc.AddSingleton<BackendLoader>();
        sc.AddSingleton<IconImageCache>();
        sc.AddSingleton(sp => new AppearanceService(sp.GetRequiredService<SettingsStore>().Current.General, _startedWithHardware, Dispatcher));
        sc.AddSingleton<AppRestart>();
        sc.AddSingleton(sp => new ElevatedHookService(sp.GetRequiredService<SettingsStore>(), Dispatcher));
        sc.AddSingleton<LauncherViewModel>();
        AddServices(sc);
        sc.AddSingleton<LauncherWindow>();
        sc.AddSingleton<TrayService>();
        sc.AddSingleton<TrimService>();
        sc.AddSingleton<SettingsService>();
        sc.AddSingleton<ISettingsLauncher>(sp => sp.GetRequiredService<SettingsService>());
        _services = sc.BuildServiceProvider();
        // Se crea acá, en el hilo UI: captura su contexto para Propiedades y el menú real (si lo creara primero el hilo del
        // pool que arma los providers, no tendría a quién volver).
        _services.GetRequiredService<IShellItemActions>();

        _services.GetRequiredService<SettingsStore>().Load();
        // Tema compartido con ZeroBar (theme.json): si es válido manda sobre Tema/Fondo; va ANTES de decidir el modo de render.
        var themeSync = _services.GetRequiredService<ThemeSyncService>();
        themeSync.SyncAtStartup();
        var general = _services.GetRequiredService<SettingsStore>().Current.General;
        // Idioma: se fija antes de BackendLoader (arma los proveedores en el pool) y de crear ventanas: los catálogos y el XAML lo leen.
        ZeroStart.Core.Localization.L.Set(ZeroStart.Core.Localization.L.Resolve(general.Language, System.Globalization.CultureInfo.CurrentUICulture));
        _services.GetRequiredService<BackendLoader>(); // arranca la carga de frecencia en un hilo del pool
        IconImageCache.Instance = _services.GetRequiredService<IconImageCache>();
        // Modo de render del proceso (se fija acá, antes de crear la primera ventana): Sólido = software (sin D3D: ahorra
        // decenas de MB de private bytes); Acrílico/Mica = hardware, para que el fondo del sistema se vea.
        // Cambiar entre Sólido y los otros pide reiniciar (AppearanceService.RestartRequired + AppRestart).
        _startedWithHardware = Backdrop.NeedsHardware(Backdrop.Parse(general.Backdrop));
        if (!_startedWithHardware)
            System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        var appearance = _services.GetRequiredService<AppearanceService>();
        ThemeService.Apply(general.Theme); // también en oscuro: genera las variantes del acento de Windows para el tema
        _services.GetRequiredService<SettingsStore>().Changed += appearance.Apply;
        themeSync.Start(); // después de appearance: el eco de un cambio desde el archivo ya lo encuentra enganchado
        var launcher = _services.GetRequiredService<LauncherWindow>();
        _services.GetRequiredService<TrayService>();
        _services.GetRequiredService<TrimService>();

        _cts = new CancellationTokenSource();
        // Una segunda instancia solo muestra la ventana.
        _ = ShowPipe.RunServerAsync(
            () => { PerfLog.MarkShowRequest(); Dispatcher.BeginInvoke(launcher.ShowFromPipe); if (KeyboardHook.Diagnostics) Dispatcher.BeginInvoke(WriteKeyLog); },
            () => Dispatcher.BeginInvoke(() => Shutdown()), // "--quit" del instalador/desinstalador
            (edge, x, y) => Dispatcher.BeginInvoke(() => launcher.ToggleAt(edge, x, y)), // "toggle-at" de ZeroBar
            _cts.Token);

        StartInput(launcher);
        StartBackgroundServices(launcher);

        // Iniciar con Windows: se sincroniza al arrancar y en cada cambio (recién después del onboarding).
        var store = _services.GetRequiredService<SettingsStore>();
        SyncStartup(store.Current.General);
        store.Changed += s => SyncStartup(s.General);

        if (!store.Current.General.OnboardingDone) ShowOnboarding(store, launcher);
        else if (!e.Args.Contains(StartupEntry.BackgroundArg, StringComparer.OrdinalIgnoreCase))
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, launcher.ShowFromPipe);

        // Si el proceso muere, que el hook no quede instalado.
        DispatcherUnhandledException += (_, _) => StopInput();
        AppDomain.CurrentDomain.UnhandledException += (_, _) => StopInput();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => StopInput();
    }

    /// <summary>
    /// Servicios reales. Los providers se registran todos acá (único lugar para sumar/quitar uno): el motor recibe
    /// <c>GetServices&lt;ISearchProvider&gt;()</c>. Apps/Archivos/Calculadora/Comandos/Web/Quicklinks.
    /// </summary>
    private static void AddServices(IServiceCollection sc)
    {
        sc.AddSingleton<IClipboardWriter, WpfClipboardWriter>();
        sc.AddSingleton<PreviousWindowTracker>();
        sc.AddSingleton<IPasteService>(sp => new PasteService(sp.GetRequiredService<PreviousWindowTracker>()));
        sc.AddSingleton(sp =>
        {
            var settings = sp.GetRequiredService<SettingsStore>();
            return new ClipboardStore(sp.GetRequiredService<Database>(), () => settings.Current.Clipboard);
        });
#if DEBUG
        if (Environment.GetEnvironmentVariable("ZS_NOPOWER") == "1") sc.AddSingleton<IPowerCommands, NoPowerCommands>();
        else
#endif
        sc.AddSingleton<IPowerCommands, PowerCommands>();
        sc.AddSingleton<ZeroStart.Core.Commands.ISystemAnimations>(_ => SystemAnimationState.Source);
        sc.AddSingleton<IShellItemActions>(_ => new ShellItemActions());
        sc.AddSingleton<IAppCatalog>(_ => new AppCatalog());
        sc.AddSingleton<IIconSource>(_ => new IconService());
        sc.AddSingleton<IAppLauncher, AppLauncher>();
        sc.AddSingleton(sp => new FileIndexer(sp.GetRequiredService<FilesDatabase>(),
            sp.GetRequiredService<SettingsStore>().Current.Files));

        sc.AddSingleton<ISearchProvider>(sp => new AppsProvider(sp.GetRequiredService<IAppCatalog>(),
            sp.GetRequiredService<IAppLauncher>(), sp.GetRequiredService<SettingsStore>(),
            sp.GetRequiredService<ISettingsLauncher>(), sp.GetRequiredService<ShortcutMap>(),
            sp.GetRequiredService<IShellItemActions>(), sp.GetRequiredService<IClipboardWriter>()));
        sc.AddSingleton<ISearchProvider>(sp => new CalculatorProvider(sp.GetRequiredService<IClipboardWriter>(), null, sp.GetRequiredService<ShortcutMap>()));
        sc.AddSingleton(sp => new FilesProvider(sp.GetRequiredService<FilesDatabase>(),
            sp.GetRequiredService<IClipboardWriter>(), null, sp.GetRequiredService<ShortcutMap>(), sp.GetRequiredService<IShellItemActions>()));
        sc.AddSingleton<ISearchProvider>(sp => sp.GetRequiredService<FilesProvider>());
        sc.AddSingleton(sp => sp.GetRequiredService<FilesProvider>().Actions); // la launcher arma con esto las acciones de los archivos recientes
        sc.AddSingleton<ISearchProvider>(sp => new ClipboardProvider(sp.GetRequiredService<ClipboardStore>(),
            sp.GetRequiredService<IPasteService>(), null, sp.GetRequiredService<ShortcutMap>()));
        sc.AddSingleton<ISearchProvider>(sp => new SystemCommandsProvider(sp.GetRequiredService<IPowerCommands>(), null, null, sp.GetRequiredService<ShortcutMap>()));
        sc.AddSingleton<IWindowService, WindowService>();
        sc.AddSingleton<ISearchProvider>(sp => new WindowsProvider(sp.GetRequiredService<IWindowService>(), null, sp.GetRequiredService<ShortcutMap>()));
        sc.AddSingleton<ISearchProvider>(sp => new WindowCommandsProvider(sp.GetRequiredService<IWindowService>(),
            () => sp.GetRequiredService<PreviousWindowTracker>().Hwnd, sp.GetRequiredService<ShortcutMap>()));
        sc.AddSingleton<ISearchProvider>(sp => new SnippetsProvider(sp.GetRequiredService<SettingsStore>(),
            sp.GetRequiredService<IPasteService>(), sp.GetRequiredService<IClipboardWriter>(), ClipboardText.Read, null, null,
            sp.GetRequiredService<ShortcutMap>()));
        sc.AddSingleton<ISearchProvider>(sp => new QuicklinksProvider(sp.GetRequiredService<SettingsStore>(),
            sp.GetRequiredService<IClipboardWriter>(), null, sp.GetRequiredService<ShortcutMap>()));
        sc.AddSingleton<ISearchProvider>(sp => new WebSearchProvider(sp.GetRequiredService<SettingsStore>(),
            sp.GetRequiredService<IClipboardWriter>(), null, sp.GetRequiredService<ShortcutMap>())); // fallback web (IsFallback = true)
    }

    /// <summary>Catálogo de apps, indexador de archivos (a los 10 s, pausado con el launcher visible) y refresco por antigüedad.</summary>
    private void StartBackgroundServices(LauncherWindow launcher)
    {
        var sp = _services!;
        var catalog = (AppCatalog)sp.GetRequiredService<IAppCatalog>();
        catalog.Start();

        var indexer = sp.GetRequiredService<FileIndexer>();
        sp.GetRequiredService<SettingsStore>().Changed += s => indexer.ApplySettings(s.Files); // compara firma: barato si no cambió
        launcher.IsVisibleChanged += (_, e) =>
        {
            if ((bool)e.NewValue) { indexer.Gate.Pause(); catalog.RefreshIfStale(); }
            else indexer.Gate.Resume();
        };
        // Portapapeles: el listener vive en el hilo UI (ventana message-only); la retención corre una vez, en el pool.
        var clipStore = sp.GetRequiredService<ClipboardStore>();
        _clipboardListener = new ClipboardListener(clipStore, () => sp.GetRequiredService<SettingsStore>().Current.Clipboard);
        _clipboardListener.Start();
        _ = Task.Run(() =>
        {
            try { clipStore.ApplyRetention(); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Clipboard retention: " + ex); }
        });

        var cts = _cts!;
        _ = Task.Delay(TimeSpan.FromSeconds(10), cts.Token).ContinueWith(t =>
        {
            if (!t.IsCanceled) indexer.Start();
        }, TaskScheduler.Default);
    }

    private void StartInput(LauncherWindow launcher)
    {
        var settings = _services!.GetRequiredService<SettingsStore>();
        var general = settings.Current.General;
        // Los callbacks corren en el hilo del hook: solo encolan al Dispatcher y salen.
        Action toggle = () => Dispatcher.BeginInvoke(launcher.Toggle);
        // Con ZS_KEYLOG=1 el toque de Win también guarda el registro del hook (en el hilo UI, con prioridad baja).
        Action winTap = KeyboardHook.Diagnostics
            ? () => { Dispatcher.BeginInvoke(launcher.Toggle); Dispatcher.BeginInvoke(WriteKeyLog, System.Windows.Threading.DispatcherPriority.Background); }
            : toggle;

        _hookThread = new HookThread();
        _hookThread.Start();

        _keyboardHook = new KeyboardHook(_hookThread, new WinTapStateMachine { Enabled = general.WinKeyEnabled }, winTap);
        _keyboardHook.Start();

        // Ayudante elevado de la tecla Windows (opcional): dueño de KeyboardHook.WinKeyEnabled (lo apaga mientras está conectado).
        // Arranca su servidor de pipe y el ayudante en segundo plano solo si el setting y la tecla Win están activos.
        _elevatedHook = _services!.GetRequiredService<ElevatedHookService>();
        _elevatedHook.Attach(_keyboardHook, toggle);

        _hotkeys = new GlobalHotkeyService(_hookThread);
        _services!.GetRequiredService<SettingsService>().Hotkeys = _hotkeys;
        _alternateHotkey = general.AlternateHotkey;
        ApplyAlternate(general.AlternateHotkey, toggle);

        // Atajos de ventanas: se registran al arrancar y en cada cambio de settings.
        var winHotkeys = new WindowHotkeys(_hotkeys, _services!.GetRequiredService<IWindowService>());
        winHotkeys.Apply(settings.Current.Windows);
        settings.Changed += s => winHotkeys.Apply(s.Windows);

        // General: atajo alternativo en caliente (la tecla Win la maneja ElevatedHookService).
        settings.Changed += s =>
        {
            if (s.General.AlternateHotkey != _alternateHotkey)
            {
                _alternateHotkey = s.General.AlternateHotkey;
                ApplyAlternate(_alternateHotkey, toggle);
            }
        };

        // Autoexpansión de snippets: el expander activa/desactiva el sink del hook según los settings.
        _snippetExpander = new SnippetExpander(_keyboardHook, _services!.GetRequiredService<IPasteService>());
        _snippetExpander.Apply(settings.Current);
        settings.Changed += _snippetExpander.Apply;
    }

    /// <summary>Valor Run "ZeroStart" = "exe" --background según el setting. En Debug nunca toca el registro.</summary>
    private static void SyncStartup(GeneralSettings g)
    {
        if (!g.OnboardingDone) return;
        string exe = Environment.ProcessPath ?? "";
        if (exe.Length == 0) return;
#if DEBUG
        System.Diagnostics.Debug.WriteLine($"[startup] Debug: no se toca el registro (LaunchAtStartup={g.LaunchAtStartup}, {StartupEntry.BuildCommand(exe)})");
#else
        try { RunKey.Sync(exe, g.LaunchAtStartup); }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Startup sync: " + ex); }
#endif
    }

    private OnboardingWindow? _onboarding;

    private void ShowOnboarding(SettingsStore store, LauncherWindow launcher)
    {
        _onboarding = new OnboardingWindow(store, _services!.GetRequiredService<ShortcutMap>(), _services!.GetRequiredService<AppearanceService>());
        _onboarding.Closed += (_, _) =>
        {
            _onboarding = null; // se destruye: no queda nada en memoria
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, launcher.ShowFromPipe);
        };
        _onboarding.Show();
        _onboarding.Activate();
        ForegroundWindow.ForceForeground(_onboarding.Handle);
    }

    private void ApplyAlternate(string text, Action toggle)
    {
        if (Hotkey.TryParse(text, out var hk)) _hotkeys!.Register(AlternateHotkeyId, hk, toggle);
        else _hotkeys!.Unregister(AlternateHotkeyId); // vacío o inválido = sin atajo alternativo
    }

    private void StopInput()
    {
        _snippetExpander?.Dispose();
        _hotkeys?.Dispose();
        _keyboardHook?.Dispose();
        _hookThread?.Dispose();
    }

    private void FlushFrecency()
    {
        try
        {
            var loader = _services?.GetService<BackendLoader>();
            if (loader is { Ready.IsCompletedSuccessfully: true })
            {
                var f = loader.Ready.Result.Frecency;
                f.FlushAsync().Wait(500);
                f.DisposeAsync().AsTask().Wait(500);
            }
        }
        catch { /* al salir no importa */ }
    }

    /// <summary>Con ZS_KEYLOG=1, al salir guarda los últimos eventos del hook en %LOCALAPPDATA%\ZeroStart\keylog.txt.</summary>
    private static void WriteKeyLog()
    {
        if (!KeyboardHook.Diagnostics) return;
        try
        {
            var names = new Dictionary<uint, string>();
            string Name(uint pid)
            {
                if (names.TryGetValue(pid, out var n)) return n;
                try { using var p = System.Diagnostics.Process.GetProcessById((int)pid); n = p.ProcessName; }
                catch { n = "?"; }
                return names[pid] = n;
            }
            System.IO.File.WriteAllText(System.IO.Path.Combine(AppPaths.Root, "keylog.txt"), KeyboardHook.DiagnosticsText(Name));
        }
        catch { /* diagnóstico: nunca falla la salida */ }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _elevatedHook?.Dispose(); // primero: cierra el pipe y el ayudante sale
        _cts?.Cancel();
        StopInput();
        WriteKeyLog();
        _clipboardListener?.Dispose();
        FlushFrecency();
        _services?.Dispose();
        try { _mutex?.ReleaseMutex(); } catch (ApplicationException) { /* no era nuestro */ }
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
