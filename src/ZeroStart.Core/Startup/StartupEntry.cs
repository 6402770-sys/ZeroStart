namespace ZeroStart.Core.Startup;

public enum StartupAction { None, Write, Delete }

/// <summary>Lógica pura del valor Run "ZeroStart" (HKCU\...\Run): qué hacer dado el valor actual y el deseado.</summary>
public static class StartupEntry
{
    public const string ValueName = "ZeroStart";
    public const string BackgroundArg = "--background";

    /// <summary>Comando que se registra: ruta entre comillas + --background.</summary>
    public static string BuildCommand(string exePath) => $"\"{exePath}\" {BackgroundArg}";

    /// <summary>
    /// Write = agregar o actualizar (no existe o difiere), Delete = borrar (existe y no se quiere),
    /// None = ya está como corresponde.
    /// </summary>
    public static StartupAction Decide(string? currentValue, string exePath, bool enabled)
    {
        if (!enabled) return currentValue is null ? StartupAction.None : StartupAction.Delete;
        return string.Equals(currentValue, BuildCommand(exePath), StringComparison.OrdinalIgnoreCase)
            ? StartupAction.None
            : StartupAction.Write;
    }
}
