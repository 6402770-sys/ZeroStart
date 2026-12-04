using System.Runtime.CompilerServices;
using ZeroStart.Core.Input;
using ZeroStart.Platform.Input;

namespace ZeroStart.App;

/// <summary>
/// Punto de entrada propio. Los modos del ayudante elevado (<c>--elevated-hook</c>, <c>--install-elevated-hook</c>,
/// <c>--uninstall-elevated-hook</c>) no tocan WPF: el camino normal vive en <see cref="RunWpf"/> con NoInlining, así que compilar
/// <c>Main</c> no carga PresentationFramework. Tampoco pasan por la instancia única (el mutex está en App.OnStartup).
/// </summary>
public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length > 0)
        {
            string mode = args[0];
            if (string.Equals(mode, ElevatedHookProtocol.HookArg, StringComparison.OrdinalIgnoreCase))
                return ElevatedHookHost.Run();
            if (string.Equals(mode, ElevatedHookProtocol.InstallArg, StringComparison.OrdinalIgnoreCase))
                return args.Length == 2 ? ElevatedHookInstaller.InstallFromElevated(args[1]) : ElevatedHookInstaller.ExitBadArgs;
            if (string.Equals(mode, ElevatedHookProtocol.UninstallArg, StringComparison.OrdinalIgnoreCase))
                return ElevatedHookInstaller.UninstallFromElevated();
            // Para el instalador/desinstalador (installer/ZeroStart.iss).
            if (string.Equals(mode, ShowPipe.QuitArg, StringComparison.OrdinalIgnoreCase))
                return ShowPipe.QuitRunningInstance();
            if (string.Equals(mode, ElevatedHookProtocol.UpdateArg, StringComparison.OrdinalIgnoreCase))
                return ElevatedHookInstaller.UpdateIfInstalled();
            if (string.Equals(mode, ElevatedHookProtocol.RemoveArg, StringComparison.OrdinalIgnoreCase))
                return ElevatedHookInstaller.RemoveIfInstalled();
        }
        return RunWpf();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunWpf()
    {
        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}
