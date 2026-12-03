using System.ComponentModel;
using System.Diagnostics;
using Windows.Win32;
using Windows.Win32.UI.Shell;
using ZeroStart.Core.Apps;

namespace ZeroStart.Platform.Shell;

/// <summary>
/// Lanza apps como el Menú Inicio: MSIX con IApplicationActivationManager; Win32 con
/// <c>explorer.exe shell:AppsFolder\{parsingName}</c> (resuelve el acceso directo, AUMID, argumentos y UAC como el
/// Inicio). "Como administrador" solo existe para Win32 con exe conocido (verbo runas sobre el exe).
/// </summary>
public sealed class AppLauncher : IAppLauncher
{
    private readonly StaWorker _com = new("ZeroStart.Launch");

    public Task LaunchAsync(AppEntry app, bool runAsAdmin = false) => Task.Run(async () =>
    {
        PInvoke.AllowSetForegroundWindow(PInvoke.ASFW_ANY);
        string parsing = ParsingName(app);
        try
        {
            if (runAsAdmin && app.HasTargetFile)
            {
                var psi = new ProcessStartInfo(app.TargetPath!) { UseShellExecute = true, Verb = "runas" };
                string? dir = Path.GetDirectoryName(app.TargetPath);
                if (!string.IsNullOrEmpty(dir)) psi.WorkingDirectory = dir;
                Process.Start(psi)?.Dispose();
                return;
            }
            if (app.IsPackaged && await ActivatePackagedAsync(parsing).ConfigureAwait(false)) return;
            Process.Start(new ProcessStartInfo("explorer.exe", "shell:AppsFolder\\" + parsing) { UseShellExecute = false })?.Dispose();
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { /* el usuario canceló el UAC */ }
    });

    public Task OpenLocationAsync(AppEntry app) => Task.Run(() =>
    {
        if (!app.HasTargetFile) return;
        PInvoke.AllowSetForegroundWindow(PInvoke.ASFW_ANY);
        string path = app.TargetPath!;
        if (File.Exists(path))
            Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + path + "\"") { UseShellExecute = false })?.Dispose();
        else if (Path.GetDirectoryName(path) is { Length: > 0 } dir && Directory.Exists(dir))
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + dir + "\"") { UseShellExecute = false })?.Dispose();
    });

    public Task UninstallAsync(AppEntry app) => Task.Run(() =>
    {
        PInvoke.AllowSetForegroundWindow(PInvoke.ASFW_ANY);
        Process.Start(new ProcessStartInfo("ms-settings:appsfeatures") { UseShellExecute = true })?.Dispose();
    });

    private static string ParsingName(AppEntry app) =>
        app.Id.StartsWith(AppCatalog.IdPrefix, StringComparison.Ordinal) ? app.Id[AppCatalog.IdPrefix.Length..] : app.Id;

    private Task<bool> ActivatePackagedAsync(string aumid) => _com.RunAsync(() =>
    {
        unsafe
        {
            IApplicationActivationManager* aam = null;
            try
            {
                if (ApplicationActivationManager.CreateInstance(out aam).Failed || aam is null) return false;
                uint pid;
                fixed (char* a = aumid)
                    aam->ActivateApplication(a, null, ACTIVATEOPTIONS.AO_NONE, &pid);
                return true;
            }
            catch (System.Runtime.InteropServices.COMException) { return false; }
            finally { if (aam is not null) aam->Release(); }
        }
    }, CancellationToken.None);
}
