namespace ZeroStart.Core;

public static class AppPaths
{
    public static string Root { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZeroStart");

    public static string SettingsFile { get; } = Path.Combine(Root, "settings.json");
    public static string DatabaseFile { get; } = Path.Combine(Root, "zerostart.db");
    public static string IconsDir { get; } = Path.Combine(Root, "icons");
    public static string ClipboardDir { get; } = Path.Combine(Root, "clipboard");

    public static void EnsureCreated()
    {
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(IconsDir);
        Directory.CreateDirectory(ClipboardDir);
    }
}
