using System.Windows;
using Microsoft.Extensions.DependencyInjection;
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
        sc.AddSingleton<LauncherWindow>();
        sc.AddSingleton<TrayService>();
        sc.AddSingleton<TrimService>();
        _services = sc.BuildServiceProvider();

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

    protected override void OnExit(ExitEventArgs e)
    {
        _cts?.Cancel();
        StopInput();
        _services?.Dispose();
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
