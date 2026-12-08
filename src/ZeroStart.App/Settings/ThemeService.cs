using System.Windows.Media;
using Microsoft.Win32;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;
using ZeroStart.Core.Appearance;

namespace ZeroStart.App.Settings;

/// <summary>Tema de la app: "System" lee AppsUseLightTheme una vez al aplicar (sin watcher).</summary>
public static class ThemeService
{
    /// <summary>Acento elegido en el tema compartido (theme.json); nulo = el de Windows.</summary>
    private static Color? _accent;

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

    /// <summary>Efectos de transparencia de Windows (Personalize\EnableTransparency); sin el valor o ante un error cuenta como prendida.</summary>
    public static bool WindowsTransparencyEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return Backdrop.WindowsTransparencyEnabled(key?.GetValue("EnableTransparency") as int?);
        }
        catch { return true; }
    }

    /// <summary>
    /// Fija el acento del tema compartido: "#RRGGBB" válido = ese color; "System", vacío o inválido = el de Windows. No aplica nada:
    /// llamar a <see cref="Apply"/> después. Devuelve true si cambió.
    /// </summary>
    public static bool SetAccent(string? accent)
    {
        Color? next = ZeroTheme.TryNormalizeHexColor(accent, out string hex)
            ? Color.FromRgb(Convert.ToByte(hex[1..3], 16), Convert.ToByte(hex[3..5], 16), Convert.ToByte(hex[5..7], 16))
            : null;
        if (next == _accent) return false;
        _accent = next;
        return true;
    }

    /// <summary>Aplica el tema a los recursos de Wpf.Ui con el acento (el de Windows o el del tema compartido) y sus variantes para ese tema
    /// (en claro, los textos de acento usan los tonos oscuros; sin esto quedaba el celeste del tema oscuro, con contraste 1,8:1).
    /// Devuelve true si es oscuro.</summary>
    public static bool Apply(string? theme)
    {
        bool dark = IsDark(theme);
        var appTheme = dark ? ApplicationTheme.Dark : ApplicationTheme.Light;
        ApplicationThemeManager.Apply(appTheme, WindowBackdropType.None, updateAccent: _accent is null);
        if (_accent is { } c) ApplicationAccentColorManager.Apply(c, appTheme);
        return dark;
    }
}
