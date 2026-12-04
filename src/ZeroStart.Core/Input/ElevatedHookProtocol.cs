using System.Globalization;
using System.Security;
using System.Text;

namespace ZeroStart.Core.Input;

/// <summary>
/// Protocolo y datos puros del ayudante elevado de la tecla Windows (sin Win32).
/// Líneas UTF-8 terminadas en '\n'. Ayudante → app: <c>hello &lt;protocolo&gt; &lt;versión&gt;</c> y luego <c>tap</c> por cada toque de Win.
/// App → ayudante: <c>go</c> (instalar el hook). Nada más.
/// </summary>
public static class ElevatedHookProtocol
{
    public const int Version = 1;

    public const string TapLine = "tap";
    public const string GoLine = "go";

    /// <summary>Argumentos de línea de comandos de los tres modos del exe que no abren la UI.</summary>
    public const string HookArg = "--elevated-hook";
    public const string InstallArg = "--install-elevated-hook";
    public const string UninstallArg = "--uninstall-elevated-hook";
    /// <summary>Modos para el instalador de ZeroStart (proceso normal): actualizar o quitar el ayudante si está instalado.</summary>
    public const string UpdateArg = "--update-elevated-hook";
    public const string RemoveArg = "--remove-elevated-hook";

    /// <summary>Tarea programada bajo demanda (sin disparadores) que arranca el ayudante con el token elevado del usuario.</summary>
    public const string TaskName = @"\ZeroStart\ElevatedHook";

    /// <summary>Nombre del exe instalado y carpetas relativas a Archivos de programa.</summary>
    public const string InstalledExeName = "ZeroStart.exe";
    private const string ProductFolder = "ZeroStart";
    private const string HelperFolder = "ElevatedHook";

    /// <summary>Versión de la app (major.minor.build) que el ayudante informa en el hello.</summary>
    public static string AppVersion
    {
        get
        {
            var v = typeof(ElevatedHookProtocol).Assembly.GetName().Version;
            return v is null ? "0.0.0" : $"{v.Major}.{v.Minor}.{v.Build}";
        }
    }

    public static string PipeName(int sessionId) => "ZeroStart.ElevatedHook." + sessionId.ToString(CultureInfo.InvariantCulture);

    public static string FormatHello(int protocol, string appVersion)
        => "hello " + protocol.ToString(CultureInfo.InvariantCulture) + " " + appVersion;

    /// <summary>
    /// Interpreta "hello &lt;protocolo&gt; &lt;versión&gt;" (exactamente dos argumentos, protocolo entero positivo, versión sin espacios).
    /// No decide si el protocolo es el soportado: eso lo ve quien llama.
    /// </summary>
    public static bool TryParseHello(string? line, out int protocol, out string appVersion)
    {
        protocol = 0;
        appVersion = "";
        if (string.IsNullOrEmpty(line) || line.Length > 128) return false;
        var parts = line.Split(' ');
        if (parts.Length != 3 || parts[0] != "hello" || parts[2].Length == 0) return false;
        if (!int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int p) || p <= 0) return false;
        foreach (char c in parts[2])
            if (char.IsControl(c) || char.IsWhiteSpace(c)) return false;
        protocol = p;
        appVersion = parts[2];
        return true;
    }

    public static bool IsTap(string? line) => line == TapLine;
    public static bool IsGo(string? line) => line == GoLine;

    /// <summary>%ProgramFiles%\ZeroStart\ElevatedHook (carpeta protegida por administrador).</summary>
    public static string InstallDirectory(string programFiles) => Path.Combine(programFiles, ProductFolder, HelperFolder);

    public static string InstalledExePath(string programFiles) => Path.Combine(InstallDirectory(programFiles), InstalledExeName);

    /// <summary>
    /// true solo si <paramref name="processPath"/> es exactamente el exe instalado (comparación de rutas completas sin
    /// distinguir mayúsculas; sin "..", sin enlaces simbólicos resueltos: lo que importa es el nombre canónico del proceso).
    /// </summary>
    public static bool IsInstalledExe(string? processPath, string programFiles)
    {
        if (string.IsNullOrWhiteSpace(processPath) || string.IsNullOrWhiteSpace(programFiles)) return false;
        try
        {
            string actual = Path.GetFullPath(processPath);
            string expected = Path.GetFullPath(InstalledExePath(programFiles));
            return string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    /// <summary>
    /// XML de la tarea programada (declaración UTF-16): bajo demanda, token interactivo del usuario con el nivel más alto
    /// disponible, una sola instancia, sin límite de tiempo, sin condiciones de batería.
    /// </summary>
    public static string TaskXml(string userSid, string exePath)
    {
        string sid = SecurityElement.Escape(userSid) ?? "";
        string exe = SecurityElement.Escape(exePath) ?? "";
        var sb = new StringBuilder();
        sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-16\"?>");
        sb.AppendLine("<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">");
        sb.AppendLine("  <Principals>");
        sb.AppendLine("    <Principal id=\"Author\">");
        sb.AppendLine("      <UserId>" + sid + "</UserId>");
        sb.AppendLine("      <LogonType>InteractiveToken</LogonType>");
        sb.AppendLine("      <RunLevel>HighestAvailable</RunLevel>");
        sb.AppendLine("    </Principal>");
        sb.AppendLine("  </Principals>");
        sb.AppendLine("  <Settings>");
        sb.AppendLine("    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>");
        sb.AppendLine("    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>");
        sb.AppendLine("    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>");
        sb.AppendLine("    <AllowStartOnDemand>true</AllowStartOnDemand>");
        sb.AppendLine("    <Enabled>true</Enabled>");
        sb.AppendLine("    <Hidden>false</Hidden>");
        sb.AppendLine("    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>");
        sb.AppendLine("    <Priority>4</Priority>");
        sb.AppendLine("  </Settings>");
        sb.AppendLine("  <Actions Context=\"Author\">");
        sb.AppendLine("    <Exec>");
        sb.AppendLine("      <Command>" + exe + "</Command>");
        sb.AppendLine("      <Arguments>" + HookArg + "</Arguments>");
        sb.AppendLine("    </Exec>");
        sb.AppendLine("  </Actions>");
        sb.AppendLine("</Task>");
        return sb.ToString();
    }
}
