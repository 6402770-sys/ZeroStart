using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;

namespace ZeroStart.Platform.Windowing;

public static class WindowEffects
{
    /// <summary>Mica (DWMWA_SYSTEMBACKDROP_TYPE=2), esquinas redondeadas y modo oscuro/claro de la barra (por defecto oscuro).</summary>
    public static unsafe void ApplyDarkMicaRounded(nint hwnd, bool dark = true)
    {
        var h = new HWND(hwnd);
        SetDarkMode(hwnd, dark);
        int backdrop = 2; // DWMSBT_MAINWINDOW (Mica)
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
