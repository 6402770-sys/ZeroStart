using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;

namespace ZeroStart.Platform.Windowing;

public static class WindowEffects
{
    /// <summary>Mica oscuro (DWMWA_SYSTEMBACKDROP_TYPE=2) y esquinas redondeadas.</summary>
    public static unsafe void ApplyDarkMicaRounded(nint hwnd)
    {
        var h = new HWND(hwnd);
        int dark = 1;
        PInvoke.DwmSetWindowAttribute(h, DWMWINDOWATTRIBUTE.DWMWA_USE_IMMERSIVE_DARK_MODE, &dark, sizeof(int));
        int backdrop = 2; // DWMSBT_MAINWINDOW (Mica)
        PInvoke.DwmSetWindowAttribute(h, DWMWINDOWATTRIBUTE.DWMWA_SYSTEMBACKDROP_TYPE, &backdrop, sizeof(int));
        int corner = 2; // DWMWCP_ROUND
        PInvoke.DwmSetWindowAttribute(h, DWMWINDOWATTRIBUTE.DWMWA_WINDOW_CORNER_PREFERENCE, &corner, sizeof(int));
    }
}
