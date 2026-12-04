namespace ZeroStart.Core;

public static class AppPaths
{
    public static string Root { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZeroStart");

    public static string SettingsFile { get; } = Path.Combine(Root, "settings.json");
    /// <summary>Datos del usuario (frecencia, portapapeles). Insustituible: se rescata si se corrompe.</summary>
    public static string DatabaseFile { get; } = Path.Combine(Root, "zerostart.db");

    /// <summary>Índice de archivos. Descartable: si se corrompe se borra y se reindexa.</summary>
    public static string FilesDatabaseFile { get; } = Path.Combine(Root, "files.db");

    /// <summary>Eventos de almacenamiento (corrupción, rescate, migración): una línea por evento, rara vez escribe.</summary>
    public static string StorageLogFile { get; } = Path.Combine(Root, "storage.log");
    public static string IconsDir { get; } = Path.Combine(Root, "icons");
    public static string ClipboardDir { get; } = Path.Combine(Root, "clipboard");

    public static void EnsureCreated()
    {
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(IconsDir);
        Directory.CreateDirectory(ClipboardDir);
    }
}
