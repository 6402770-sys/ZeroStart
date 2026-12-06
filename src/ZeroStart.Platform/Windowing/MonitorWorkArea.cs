using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;
using Windows.Win32.UI.WindowsAndMessaging;
using ZeroStart.Core.Windowing;

namespace ZeroStart.Platform.Windowing;

public static class MonitorWorkArea
{
    /// <summary>Work area (píxeles físicos) del monitor bajo el cursor y su DPI efectivo.</summary>
    public static (Rectangle WorkArea, uint Dpi) FromCursor()
    {
        PInvoke.GetCursorPos(out var pt);
        return FromPoint(pt.X, pt.Y);
    }

    /// <summary>Work area (píxeles físicos) del monitor que contiene (o es el más cercano a) el punto y su DPI efectivo.</summary>
    public static (Rectangle WorkArea, uint Dpi) FromPoint(int x, int y)
    {
        var (_, wa, dpi) = MonitorFromPoint(x, y);
        return (wa, dpi);
    }

    /// <summary>Rect del monitor, work area (píxeles físicos) y DPI efectivo del monitor que contiene (o es el más cercano a) el punto.</summary>
    public static (Rectangle Monitor, Rectangle WorkArea, uint Dpi) MonitorFromPoint(int x, int y)
    {
        var pt = new Point(x, y);
        var hMon = PInvoke.MonitorFromPoint(pt, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        var info = new MONITORINFO { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<MONITORINFO>() };
        PInvoke.GetMonitorInfo(hMon, ref info);
        uint dpi = 96;
        if (PInvoke.GetDpiForMonitor(hMon, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out var dx, out _).Succeeded)
            dpi = dx;
        var m = info.rcMonitor;
        var r = info.rcWork;
        return (Rectangle.FromLTRB(m.left, m.top, m.right, m.bottom), Rectangle.FromLTRB(r.left, r.top, r.right, r.bottom), dpi);
    }
}

public static class WindowPlacement
{
    /// <summary>
    /// Posición sin ancla: elige el borde con <see cref="DefaultEdge.Choose"/> según la reserva del work area del monitor bajo el
    /// cursor (o <paramref name="lastEdge"/> si no decide) y centra la ventana horizontalmente a <paramref name="marginDip"/> de ese
    /// borde del work area. Devuelve el borde usado (para elegir la animación). Tamaño en DIPs.
    /// </summary>
    public static AnchorEdge PlaceDefaultOnCursorMonitor(nint hwnd, double widthDip, double heightDip, double marginDip, AnchorEdge? lastEdge)
    {
        PInvoke.GetCursorPos(out var pt);
        var (mon, wa, dpi) = MonitorWorkArea.MonitorFromPoint(pt.X, pt.Y);
        var edge = DefaultEdge.Choose(mon.Top, mon.Bottom, wa.Top, wa.Bottom, lastEdge);
        double scale = dpi / 96.0;
        int w = (int)Math.Round(widthDip * scale);
        int h = (int)Math.Round(heightDip * scale);
        int margin = (int)Math.Round(marginDip * scale);
        int x = wa.Left + (wa.Width - w) / 2;
        int y = edge == AnchorEdge.Top ? wa.Top + margin : wa.Bottom - margin - h;
        PInvoke.SetWindowPos(new HWND(hwnd), HWND.Null, x, y, w, h,
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        return edge;
    }

    /// <summary>
    /// Ancla la ventana (tamaño en DIPs) al punto (x, y) en píxeles físicos, en el monitor que lo contiene: centrada en x y a
    /// <paramref name="gapDip"/> de y (encima con Bottom, debajo con Top), clampeada al work area con ese mismo margen a los lados.
    /// </summary>
    public static void PlaceAnchored(nint hwnd, double widthDip, double heightDip, AnchorEdge edge, int x, int y, double gapDip)
    {
        var (wa, dpi) = MonitorWorkArea.FromPoint(x, y);
        double scale = dpi / 96.0;
        int w = (int)Math.Round(widthDip * scale);
        int h = (int)Math.Round(heightDip * scale);
        int gap = (int)Math.Round(gapDip * scale);
        var (left, top) = AnchoredPlacement.Compute(x, y, edge, w, h, wa.Left, wa.Top, wa.Right, wa.Bottom, gap, gap);
        PInvoke.SetWindowPos(new HWND(hwnd), HWND.Null, left, top, w, h,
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
