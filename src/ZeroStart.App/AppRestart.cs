using System.Diagnostics;
using System.Windows;
using ZeroStart.Core.Startup;

namespace ZeroStart.App;

/// <summary>
/// Reinicia la app (por ejemplo al cambiar entre fondo Sólido y Acrílico/Mica, que cambia el modo de render del proceso).
/// Lanza el mismo exe con <c>--background --restarted</c> y sale; <c>App.OnExit</c> libera el mutex de instancia única y el proceso nuevo
/// lo espera hasta 5 s. Llamar desde el hilo UI.
/// </summary>
public sealed class AppRestart
{
    public const string RestartedArg = "--restarted";
    public static readonly TimeSpan MutexWait = TimeSpan.FromSeconds(5);

    /// <summary>true si pudo lanzar el proceso nuevo (la app se está cerrando); false si no, y la app sigue como estaba.</summary>
    public bool RestartNow()
    {
        string? exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe)) return false;
        try
        {
            var psi = new ProcessStartInfo(exe) { UseShellExecute = false };
            psi.ArgumentList.Add(StartupEntry.BackgroundArg);
            psi.ArgumentList.Add(RestartedArg);
            Process.Start(psi)?.Dispose();
        }
        catch (Exception ex)
        {
            Debug.WriteLine("Restart: " + ex);
            return false;
        }
        Application.Current.Shutdown();
        return true;
    }
}
