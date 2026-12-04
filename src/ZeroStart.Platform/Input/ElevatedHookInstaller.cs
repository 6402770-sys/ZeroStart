using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;
using System.Text;
using ZeroStart.Core.Input;

namespace ZeroStart.Platform.Input;

public enum HelperOutcome { Ok, Cancelled, Error }

/// <summary>Resultado de pedir instalar/desinstalar el ayudante: Code es el código de salida del proceso elevado (o -1 si no arrancó).</summary>
public readonly record struct HelperResult(HelperOutcome Outcome, int Code)
{
    public static HelperResult Ok => new(HelperOutcome.Ok, 0);
    public static HelperResult Cancelled => new(HelperOutcome.Cancelled, 1223);
    public static HelperResult Error(int code) => new(HelperOutcome.Error, code);
}

/// <summary>
/// Instalación del ayudante elevado de la tecla Windows (ver <see cref="ElevatedHookProtocol"/>): copia del exe en
/// %ProgramFiles%\ZeroStart\ElevatedHook y una tarea programada bajo demanda con el nivel más alto disponible.
/// Los métodos <c>Request*</c>, <see cref="IsInstalled"/> y <see cref="StartHelper"/> corren en el proceso normal (Medium);
/// <see cref="InstallFromElevated"/> y <see cref="UninstallFromElevated"/> corren en el proceso lanzado con "runas".
/// Nada de esto se llama desde el hilo UI sin Task.Run (lanzan procesos y esperan).
/// </summary>
public static class ElevatedHookInstaller
{
    // Códigos de salida del proceso elevado.
    public const int ExitOk = 0;
    public const int ExitNotElevated = 2;
    public const int ExitBadArgs = 3;
    public const int ExitTaskFailed = 4;
    public const int ExitCopyFailed = 5;
    public const int ExitFileLocked = 6;
    public const int ExitBadSource = 7;

    private const int ErrorCancelled = 1223; // ERROR_CANCELLED: el usuario rechazó el UAC
    private static readonly TimeSpan ProcessExitWait = TimeSpan.FromSeconds(5);

    private static string ProgramFiles => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

    /// <summary>Administrador con token dividido corriendo con el token limitado. Si no (usuario estándar, UAC apagado) la opción no está disponible.</summary>
    public static bool CanUse() => ElevationInfo.IsLimitedAdministrator();

    /// <summary>Pide la elevación (UAC) e instala. Corre fuera del hilo que llama.</summary>
    public static Task<HelperResult> RequestInstallAsync()
    {
        string? sid = WindowsIdentity.GetCurrent().User?.Value; // SID del usuario con el token Medium (el elevado puede ser otro en una cuenta ajena)
        if (string.IsNullOrEmpty(sid)) return Task.FromResult(HelperResult.Error(ExitBadArgs));
        return RunElevatedAsync(ElevatedHookProtocol.InstallArg, sid);
    }

    public static Task<HelperResult> RequestUninstallAsync() => RunElevatedAsync(ElevatedHookProtocol.UninstallArg, null);

    private static Task<HelperResult> RunElevatedAsync(string mode, string? arg) => Task.Run(async () =>
    {
        string? exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe)) return HelperResult.Error(ExitBadSource);
        try
        {
            var psi = new ProcessStartInfo(exe)
            {
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = Path.GetDirectoryName(exe) ?? "",
            };
            psi.ArgumentList.Add(mode);
            if (arg is not null) psi.ArgumentList.Add(arg);
            using var p = Process.Start(psi);
            if (p is null) return HelperResult.Error(-1);
            await p.WaitForExitAsync().ConfigureAwait(false);
            return p.ExitCode == ExitOk ? HelperResult.Ok : HelperResult.Error(p.ExitCode);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled) { return HelperResult.Cancelled; }
        catch (Exception ex)
        {
            Debug.WriteLine("ElevatedHookInstaller: " + ex);
            return HelperResult.Error(-1);
        }
    });

    /// <summary>La copia protegida existe y la tarea está registrada. Lanza schtasks: llamar fuera del hilo UI.</summary>
    public static bool IsInstalled()
        => File.Exists(ElevatedHookProtocol.InstalledExePath(ProgramFiles)) && RunSchtasks("/Query", "/TN", ElevatedHookProtocol.TaskName) == 0;

    // --- Para el instalador de ZeroStart (proceso normal; piden UAC solo si hay algo que hacer) ----------------------------

    /// <summary>
    /// <c>--update-elevated-hook</c>: si el ayudante está instalado y es de otro build, lo reinstala desde este exe (UAC).
    /// </summary>
    /// <returns>0 si no hacía falta o salió bien; 1223 si se canceló el UAC; si no, el código del proceso elevado.</returns>
    public static int UpdateIfInstalled()
    {
        if (!CanUse() || !IsInstalled()) return ExitOk;
        string? self = Environment.ProcessPath;
        if (string.IsNullOrEmpty(self)) return ExitBadSource;
        try
        {
            string? installed = FileVersionInfo.GetVersionInfo(ElevatedHookProtocol.InstalledExePath(ProgramFiles)).ProductVersion;
            if (string.Equals(installed, FileVersionInfo.GetVersionInfo(self).ProductVersion, StringComparison.Ordinal)) return ExitOk;
        }
        catch (FileNotFoundException) { /* se reinstala */ }
        return ToExitCode(RequestInstallAsync().GetAwaiter().GetResult());
    }

    /// <summary><c>--remove-elevated-hook</c>: si queda algo del ayudante (tarea o carpeta), lo quita (UAC).</summary>
    public static int RemoveIfInstalled()
    {
        bool any = Directory.Exists(ElevatedHookProtocol.InstallDirectory(ProgramFiles))
            || RunSchtasks("/Query", "/TN", ElevatedHookProtocol.TaskName) == 0;
        return any ? ToExitCode(RequestUninstallAsync().GetAwaiter().GetResult()) : ExitOk;
    }

    private static int ToExitCode(HelperResult r) => r.Outcome switch
    {
        HelperOutcome.Ok => ExitOk,
        HelperOutcome.Cancelled => ErrorCancelled,
        _ => r.Code == 0 ? 1 : r.Code,
    };

    /// <summary>Arranca el ayudante con su tarea (el usuario es dueño de la tarea: no pide UAC). Llamar fuera del hilo UI.</summary>
    public static bool StartHelper() => RunSchtasks("/Run", "/TN", ElevatedHookProtocol.TaskName) == 0;

    // --- En el proceso elevado -----------------------------------------------------------------------------------

    /// <returns>Código de salida del proceso: 0 solo si todo salió bien.</returns>
    public static int InstallFromElevated(string sid)
    {
        if (!ElevationInfo.IsElevated()) return ExitNotElevated;
        try { _ = new SecurityIdentifier(sid); }
        catch (Exception ex) when (ex is ArgumentException or SystemException) { return ExitBadArgs; }

        string programFiles = ProgramFiles;
        string? source = Environment.ProcessPath;
        if (string.IsNullOrEmpty(source) || ElevatedHookProtocol.IsInstalledExe(source, programFiles)
            || string.Equals(Path.GetFileNameWithoutExtension(source), "dotnet", StringComparison.OrdinalIgnoreCase))
            return ExitBadSource;

        string dir = ElevatedHookProtocol.InstallDirectory(programFiles);
        string dest = ElevatedHookProtocol.InstalledExePath(programFiles);

        // Si el ayudante está corriendo bloquea el exe: se lo detiene y se espera a que suelte el archivo.
        RunSchtasks("/End", "/TN", ElevatedHookProtocol.TaskName);
        if (!WaitForInstalledProcessesToExit(dest)) return ExitFileLocked;

        try
        {
            Directory.CreateDirectory(dir);
            if (IsSingleFile()) CopyPublished(Path.GetDirectoryName(source)!, dir, source, dest);
            else CopyOutputDirectory(Path.GetDirectoryName(source)!, dir, source, dest); // build normal (desarrollo): todo el directorio
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine("ElevatedHookInstaller copy: " + ex);
            return ExitCopyFailed;
        }

        // El XML se escribe DENTRO de la carpeta protegida (no en %TEMP%, que el usuario puede escribir: otro proceso podría cambiarlo
        // entre la escritura y la lectura de schtasks y registrar una tarea elevada arbitraria).
        string xmlPath = Path.Combine(dir, ".task-" + Guid.NewGuid().ToString("N") + ".xml");
        try
        {
            File.WriteAllText(xmlPath, ElevatedHookProtocol.TaskXml(sid, dest), Encoding.Unicode);
            int code = RunSchtasks("/Create", "/TN", ElevatedHookProtocol.TaskName, "/XML", xmlPath, "/F");
            return code == 0 ? ExitOk : ExitTaskFailed;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine("ElevatedHookInstaller xml: " + ex);
            return ExitTaskFailed;
        }
        finally
        {
            try { File.Delete(xmlPath); } catch { /* best effort */ }
        }
    }

    /// <returns>0 si la tarea y la carpeta ya no existen (o no existían).</returns>
    public static int UninstallFromElevated()
    {
        if (!ElevationInfo.IsElevated()) return ExitNotElevated;

        string programFiles = ProgramFiles;
        string dir = ElevatedHookProtocol.InstallDirectory(programFiles);
        string exe = ElevatedHookProtocol.InstalledExePath(programFiles);

        bool taskExists = RunSchtasks("/Query", "/TN", ElevatedHookProtocol.TaskName) == 0;
        if (taskExists)
        {
            RunSchtasks("/End", "/TN", ElevatedHookProtocol.TaskName);
            if (RunSchtasks("/Delete", "/TN", ElevatedHookProtocol.TaskName, "/F") != 0) return ExitTaskFailed;
        }
        if (!WaitForInstalledProcessesToExit(exe)) return ExitFileLocked;

        try
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            string parent = Path.GetDirectoryName(dir)!;
            if (Directory.Exists(parent) && !Directory.EnumerateFileSystemEntries(parent).Any()) Directory.Delete(parent);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine("ElevatedHookInstaller delete: " + ex);
            return ExitFileLocked;
        }
        return ExitOk;
    }

    // --- Utilidades ----------------------------------------------------------------------------------------------

    /// <summary>true si el exe es un bundle de un solo archivo (el ensamblado principal no tiene ruta en disco).</summary>
#pragma warning disable IL3000 // justamente: Location vacío es la señal de single-file
    private static bool IsSingleFile() => string.IsNullOrEmpty(typeof(ElevatedHookInstaller).Assembly.Location);
#pragma warning restore IL3000

    /// <summary>
    /// DLL nativas que el publish deja junto al exe (IncludeNativeLibrariesForSelfExtract=false). El ayudante no las usa (no carga
    /// WPF ni SQLite), pero se copian para que una carga accidental las encuentre en la carpeta protegida y no en el PATH.
    /// Lista cerrada: nunca se copia otra cosa de la carpeta del usuario (una DLL plantada ahí no llega a Archivos de programa).
    /// </summary>
    private static readonly string[] PublishedNativeLibraries =
    [
        "D3DCompiler_47_cor3.dll", "PenImc_cor3.dll", "PresentationNative_cor3.dll",
        "vcruntime140_cor3.dll", "wpfgfx_cor3.dll", "e_sqlite3.dll",
    ];

    private static void CopyPublished(string sourceDir, string destDir, string sourceExe, string destExe)
    {
        foreach (string name in PublishedNativeLibraries)
        {
            string file = Path.Combine(sourceDir, name);
            if (File.Exists(file)) File.Copy(file, Path.Combine(destDir, name), overwrite: true);
        }
        File.Copy(sourceExe, destExe, overwrite: true);
    }

    private static void CopyOutputDirectory(string sourceDir, string destDir, string sourceExe, string destExe)
    {
        foreach (string file in Directory.EnumerateFiles(sourceDir, "*", SearchOption.AllDirectories))
        {
            if (string.Equals(file, sourceExe, StringComparison.OrdinalIgnoreCase)) continue; // se copia aparte con el nombre instalado
            string target = Path.Combine(destDir, Path.GetRelativePath(sourceDir, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
        File.Copy(sourceExe, destExe, overwrite: true);
    }

    /// <summary>Espera (máx. 5 s en total) a que terminen los procesos cuyo exe es <paramref name="exePath"/>.</summary>
    private static bool WaitForInstalledProcessesToExit(string exePath)
    {
        var watch = Stopwatch.StartNew();
        foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exePath)))
        {
            using (p)
            {
                try
                {
                    if (!string.Equals(p.MainModule?.FileName, exePath, StringComparison.OrdinalIgnoreCase)) continue;
                    var left = ProcessExitWait - watch.Elapsed;
                    if (left <= TimeSpan.Zero || !p.WaitForExit(left)) return false;
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { /* ya salió o no se puede leer: no es el nuestro */ }
            }
        }
        return true;
    }

    /// <summary>schtasks.exe de System32 (ruta absoluta: nunca se busca en PATH ni en el directorio actual), oculto. -1 si no arrancó o no terminó en 20 s.</summary>
    private static int RunSchtasks(params string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = Environment.SystemDirectory,
            };
            foreach (string a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            if (p is null) return -1;
            _ = p.StandardOutput.ReadToEndAsync(); // se vacían para que el proceso no se bloquee
            _ = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(20_000))
            {
                try { p.Kill(); } catch { /* ya terminó */ }
                return -1;
            }
            return p.ExitCode;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            Debug.WriteLine("schtasks: " + ex);
            return -1;
        }
    }
}
