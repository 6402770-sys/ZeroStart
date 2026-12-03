using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace ZeroStart.Platform.Windowing;

public static class MonitorWorkArea
{
    /// <summary>Work area (píxeles físicos) del monitor bajo el cursor y su DPI efectivo.</summary>
    public static (Rectangle WorkArea, uint Dpi) FromCursor()
    {
        PInvoke.GetCursorPos(out var pt);
        var hMon = PInvoke.MonitorFromPoint(pt, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        var info = new MONITORINFO { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<MONITORINFO>() };
        PInvoke.GetMonitorInfo(hMon, ref info);
        uint dpi = 96;
        if (PInvoke.GetDpiForMonitor(hMon, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out var dx, out _).Succeeded)
            dpi = dx;
        var r = info.rcWork;
        return (Rectangle.FromLTRB(r.left, r.top, r.right, r.bottom), dpi);
    }
}

public static class WindowPlacement
{
    /// <summary>
    /// Centra la ventana horizontalmente en el work area del monitor bajo el cursor, con el borde inferior
    /// a <paramref name="bottomMarginDip"/> sobre el borde inferior del work area. Tamaño en DIPs.
    /// </summary>
    public static void PlaceBottomCenterOnCursorMonitor(nint hwnd, double widthDip, double heightDip, double bottomMarginDip)
    {
        var (wa, dpi) = MonitorWorkArea.FromCursor();
        double scale = dpi / 96.0;
        int w = (int)Math.Round(widthDip * scale);
        int h = (int)Math.Round(heightDip * scale);
        int x = wa.Left + (wa.Width - w) / 2;
        int y = wa.Bottom - (int)Math.Round(bottomMarginDip * scale) - h;
        PInvoke.SetWindowPos(new HWND(hwnd), HWND.Null, x, y, w, h,
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
    }
}

public static class WindowCentering
{
    /// <summary>Centra la ventana (tamaño en DIPs) en el work area del monitor bajo el cursor.</summary>
    public static void CenterOnCursorMonitor(nint hwnd, double widthDip, double heightDip)
    {
        var (wa, dpi) = MonitorWorkArea.FromCursor();
        double scale = dpi / 96.0;
        int w = Math.Min((int)Math.Round(widthDip * scale), wa.Width);
        int h = Math.Min((int)Math.Round(heightDip * scale), wa.Height);
        PInvoke.SetWindowPos(new HWND(hwnd), HWND.Null, wa.Left + (wa.Width - w) / 2, wa.Top + (wa.Height - h) / 2, w, h,
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
    }
}
