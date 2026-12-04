using Microsoft.Win32;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace ZeroStart.App.Settings;

/// <summary>Tema de la app: "System" lee AppsUseLightTheme una vez al aplicar (sin watcher).</summary>
public static class ThemeService
{
    public static bool IsDark(string? theme) => theme switch
    {
        "Light" => false,
        "Dark" => true,
        _ => !SystemAppsUseLightTheme(),
    };

    private static bool SystemAppsUseLightTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int v && v != 0;
        }
        catch { return false; }
    }

    /// <summary>Aplica el tema a los recursos de Wpf.Ui con el acento de Windows y sus variantes para ese tema (en claro, los textos de acento
    /// usan los tonos oscuros; sin esto quedaba el celeste del tema oscuro, con contraste 1,8:1). Devuelve true si es oscuro.</summary>
    public static bool Apply(string? theme)
    {
        bool dark = IsDark(theme);
        ApplicationThemeManager.Apply(dark ? ApplicationTheme.Dark : ApplicationTheme.Light, WindowBackdropType.None, updateAccent: true);
        return dark;
    }
}
