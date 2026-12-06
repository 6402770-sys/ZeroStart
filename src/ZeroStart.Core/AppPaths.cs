namespace ZeroStart.Core;

public static class AppPaths
{
    public static string Root { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZeroStart");

    /// <summary>Carpeta compartida de la familia Zero (ZeroBar y ZeroStart): <c>%LOCALAPPDATA%\Zero</c>.</summary>
    public static string SharedRoot { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Zero");

    /// <summary>Tema compartido con ZeroBar (ver <see cref="Appearance.ZeroTheme"/>).</summary>
    public static string ThemeFile { get; } = Path.Combine(SharedRoot, "theme.json");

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
