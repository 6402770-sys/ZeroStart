using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using ZeroStart.Core.Appearance;

namespace ZeroStart.Platform.Windowing;

public static class WindowEffects
{
    /// <summary>
    /// Fondo del sistema (DWMWA_SYSTEMBACKDROP_TYPE): Acrílico = TRANSIENTWINDOW (3), Mica = MAINWINDOW (2), Sólido y Transparente = NONE (1).
    /// También esquinas redondeadas y modo oscuro/claro. Se puede llamar de nuevo para cambiar entre Acrílico y Mica en caliente.
    /// </summary>
    public static unsafe void ApplyBackdrop(nint hwnd, BackdropKind kind, bool dark)
    {
        var h = new HWND(hwnd);
        SetDarkMode(hwnd, dark);
        int backdrop = kind switch
        {
            BackdropKind.Acrylic => 3, // DWMSBT_TRANSIENTWINDOW
            BackdropKind.Mica => 2,    // DWMSBT_MAINWINDOW
            _ => 1,                    // DWMSBT_NONE (Sólido y Transparente: en Transparente lo que WPF pinta con alpha deja ver lo de atrás)
        };
        PInvoke.DwmSetWindowAttribute(h, DWMWINDOWATTRIBUTE.DWMWA_SYSTEMBACKDROP_TYPE, &backdrop, sizeof(int));
        int corner = 2; // DWMWCP_ROUND
        PInvoke.DwmSetWindowAttribute(h, DWMWINDOWATTRIBUTE.DWMWA_WINDOW_CORNER_PREFERENCE, &corner, sizeof(int));
    }

    /// <summary>Solo DWMWA_USE_IMMERSIVE_DARK_MODE (cambio de tema en caliente).</summary>
    public static unsafe void SetDarkMode(nint hwnd, bool dark)
    {
        int v = dark ? 1 : 0;
        PInvoke.DwmSetWindowAttribute(new HWND(hwnd), DWMWINDOWATTRIBUTE.DWMWA_USE_IMMERSIVE_DARK_MODE, &v, sizeof(int));
    }
}
