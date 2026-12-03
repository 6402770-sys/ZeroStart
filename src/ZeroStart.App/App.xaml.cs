using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ZeroStart.App.Dev;
using ZeroStart.App.Icons;
using ZeroStart.App.ViewModels;
using ZeroStart.Core.Apps;
using ZeroStart.Core.Commands;
using ZeroStart.Core.Icons;
using ZeroStart.Core.Search;
using ZeroStart.Core.Settings;
using ZeroStart.Core.Storage;
using ZeroStart.Core;
using ZeroStart.Core.Input;
using ZeroStart.Platform.Input;

namespace ZeroStart.App;

public partial class App : Application
{
    private Mutex? _mutex;
    private CancellationTokenSource? _cts;
    private ServiceProvider? _services;
    private HookThread? _hookThread;
    private KeyboardHook? _keyboardHook;
    private GlobalHotkeyService? _hotkeys;

    private const int AlternateHotkeyId = 1;

    protected override void OnStartup(StartupEventArgs e)
    {
        // Sin D3D: ahorra decenas de MB de private bytes y la UI es chica (720x600).
        System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        base.OnStartup(e);

        _mutex = new Mutex(true, @"Local\ZeroStart.SingleInstance", out bool isFirst);
        if (!isFirst)
        {
            ShowPipe.TrySignalRunningInstance();
            _mutex.Dispose();
            _mutex = null;
            Shutdown();
            return;
        }

        AppPaths.EnsureCreated();

        var sc = new ServiceCollection();
        sc.AddSingleton<Database>();
        sc.AddSingleton<SettingsStore>();
        sc.AddSingleton<BackendLoader>();
        sc.AddSingleton<IconImageCache>();
        sc.AddSingleton<LauncherViewModel>();
        AddDevFallbacks(sc);
        sc.AddSingleton<LauncherWindow>();
        sc.AddSingleton<TrayService>();
        sc.AddSingleton<TrimService>();
        _services = sc.BuildServiceProvider();

        _services.GetRequiredService<SettingsStore>().Load();
        _services.GetRequiredService<BackendLoader>(); // arranca la carga de frecencia en un hilo del pool
        IconImageCache.Instance = _services.GetRequiredService<IconImageCache>();

        var launcher = _services.GetRequiredService<LauncherWindow>();
        _services.GetRequiredService<TrayService>();
        _services.GetRequiredService<TrimService>();

        _cts = new CancellationTokenSource();
        // Una segunda instancia solo muestra la ventana.
        _ = ShowPipe.RunServerAsync(() => Dispatcher.BeginInvoke(launcher.ShowFromPipe), _cts.Token);

        StartInput(launcher, new KeyboardOptions());

        // Si el proceso muere, que el hook no quede instalado.
        DispatcherUnhandledException += (_, _) => StopInput();
        AppDomain.CurrentDomain.UnhandledException += (_, _) => StopInput();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => StopInput();
    }

    /// <summary>TEMPORAL (T3): fakes registrados solo si no hay implementaciones reales (T5, T7).</summary>
    private static void AddDevFallbacks(IServiceCollection sc)
    {
        if (!sc.Any(d => d.ServiceType == typeof(IAppCatalog)))
        {
            sc.AddSingleton<IAppCatalog, FakeAppCatalog>();
            sc.AddSingleton<ISearchProvider, DemoSearchProvider>();
            sc.AddSingleton<ISearchProvider, DemoWebFallbackProvider>();
        }
        sc.TryAddSingleton<IIconSource, FakeIconSource>();
        sc.TryAddSingleton<IAppLauncher, NoopAppLauncher>();
        sc.TryAddSingleton<IPowerCommands, NoopPowerCommands>();
    }

    private void StartInput(LauncherWindow launcher, KeyboardOptions options)
    {
        // Los callbacks corren en el hilo del hook: solo encolan al Dispatcher y salen.
        Action toggle = () => Dispatcher.BeginInvoke(launcher.Toggle);

        _hookThread = new HookThread();
        _hookThread.Start();

        _keyboardHook = new KeyboardHook(_hookThread, new WinTapStateMachine { Enabled = options.WinKeyEnabled }, toggle);
        _keyboardHook.Start();

        _hotkeys = new GlobalHotkeyService(_hookThread);
        _hotkeys.Register(AlternateHotkeyId, options.Alternate, toggle);
    }

    private void StopInput()
    {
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

    protected override void OnExit(ExitEventArgs e)
    {
        _cts?.Cancel();
        StopInput();
        FlushFrecency();
        _services?.Dispose();
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
