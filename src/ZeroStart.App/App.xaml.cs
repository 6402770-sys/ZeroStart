using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using ZeroStart.Core;

namespace ZeroStart.App;

public partial class App : Application
{
    private Mutex? _mutex;
    private CancellationTokenSource? _cts;
    private ServiceProvider? _services;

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
        // Temporal hasta la tarea del hotkey: una segunda instancia alterna la ventana.
        _ = ShowPipe.RunServerAsync(() => Dispatcher.BeginInvoke(launcher.Toggle), _cts.Token);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _cts?.Cancel();
        _services?.Dispose();
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
