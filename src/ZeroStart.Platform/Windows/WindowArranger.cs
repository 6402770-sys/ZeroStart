using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;
using Windows.Win32.UI.WindowsAndMessaging;
using ZeroStart.Core.Windows;
using ZeroStart.Platform.Windowing;

namespace ZeroStart.Platform.WindowManagement;

/// <summary>
/// Mueve/redimensiona ventanas ajenas con Win32. Las fallas (p. ej. ventanas elevadas por UIPI) se ignoran: las
/// llamadas devuelven false y no se propaga ninguna excepción.
/// </summary>
internal sealed unsafe class WindowArranger
{
    private const SET_WINDOW_POS_FLAGS Move = SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE;

    private sealed record Saved(PxRect Original, PxRect LastApplied);

    private readonly Dictionary<nint, Saved> _saved = new();
    private readonly object _gate = new();

    public void Apply(nint hwnd, WindowLayout layout) => Guard(() =>
    {
        var h = new HWND(hwnd);
        if (!PInvoke.IsWindow(h)) return;
        Unminimize(h);
        var mon = PInvoke.MonitorFromWindow(h, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        if (!TryGetMonitor(mon, out var work, out _)) return;
        if (!TryRects(h, out var window, out var visible)) return;
        Remember(hwnd, window);
        var target = WindowLayouts.Visible(layout, work, visible);
        Place(h, target, false);
        Applied(hwnd, h);
    });

    public void Maximize(nint hwnd) => Guard(() =>
    {
        var h = new HWND(hwnd);
        if (PInvoke.IsWindow(h)) PInvoke.ShowWindow(h, SHOW_WINDOW_CMD.SW_MAXIMIZE);
    });

    public void Minimize(nint hwnd) => Guard(() =>
    {
        var h = new HWND(hwnd);
        if (PInvoke.IsWindow(h)) PInvoke.ShowWindow(h, SHOW_WINDOW_CMD.SW_MINIMIZE);
    });

    public void Restore(nint hwnd) => Guard(() =>
    {
        var h = new HWND(hwnd);
        if (!PInvoke.IsWindow(h)) return;
        Saved? s;
        lock (_gate) { _saved.Remove(hwnd, out s); }
        if (PInvoke.IsZoomed(h) || PInvoke.IsIconic(h) || s is null) PInvoke.ShowWindow(h, SHOW_WINDOW_CMD.SW_RESTORE);
        if (s is null) return;
        var r = s.Original;
        PInvoke.SetWindowPos(h, HWND.Null, r.Left, r.Top, r.Width, r.Height, Move);
    });

    public void ToggleTopmost(nint hwnd) => Guard(() =>
    {
        var h = new HWND(hwnd);
        if (!PInvoke.IsWindow(h)) return;
        bool top = (PInvoke.GetWindowLong(h, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE) & (int)WINDOW_EX_STYLE.WS_EX_TOPMOST) != 0;
        PInvoke.SetWindowPos(h, top ? HWND.HWND_NOTOPMOST : HWND.HWND_TOPMOST, 0, 0, 0, 0,
            SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
    });

    public void Close(nint hwnd) => Guard(() =>
    {
        var h = new HWND(hwnd);
        if (PInvoke.IsWindow(h)) PInvoke.PostMessage(h, PInvoke.WM_CLOSE, 0, 0);
    });

    public void Activate(nint hwnd) => Guard(() =>
    {
        var h = new HWND(hwnd);
        if (!PInvoke.IsWindow(h)) return;
        if (PInvoke.IsIconic(h)) PInvoke.ShowWindow(h, SHOW_WINDOW_CMD.SW_RESTORE);
        ForegroundWindow.ForceForeground(hwnd);
    });

    public void MoveToNextMonitor(nint hwnd) => Guard(() =>
    {
        var h = new HWND(hwnd);
        if (!PInvoke.IsWindow(h) || PInvoke.IsIconic(h)) return;
        var monitors = Monitors();
        if (monitors.Count < 2) return;
        var current = PInvoke.MonitorFromWindow(h, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        int cur = monitors.FindIndex(m => m.Handle == (nint)current.Value);
        if (cur < 0) return;
        int next = WindowLayouts.NextMonitor(monitors.Select(m => m.Work).ToList(), cur);
        if (next == cur) return;

        bool wasMaximized = PInvoke.IsZoomed(h);
        if (wasMaximized) PInvoke.ShowWindow(h, SHOW_WINDOW_CMD.SW_RESTORE);
        if (!TryRects(h, out var window, out var visible)) return;
        Remember(hwnd, window);
        var target = WindowLayouts.MoveToWorkArea(visible, monitors[cur].Work, monitors[next].Work);
        Place(h, target, monitors[cur].Dpi != monitors[next].Dpi);
        Applied(hwnd, h);
        if (wasMaximized) PInvoke.ShowWindow(h, SHOW_WINDOW_CMD.SW_MAXIMIZE);
    });

    // --- helpers ---

    private static void Guard(Action a)
    {
        try { a(); }
        catch (Exception ex) { Debug.WriteLine("WindowArranger: " + ex.Message); }
    }

    private static void Unminimize(HWND h)
    {
        if (PInvoke.IsZoomed(h) || PInvoke.IsIconic(h)) PInvoke.ShowWindow(h, SHOW_WINDOW_CMD.SW_RESTORE);
    }

    /// <summary>Coloca el borde VISIBLE en <paramref name="target"/>. Con cambio de DPI repite la llamada (WM_DPICHANGED reescala).</summary>
    private static void Place(HWND h, PxRect target, bool dpiChange)
    {
        if (!TryRects(h, out var window, out var visible)) return;
        var r = WindowLayouts.ToWindowRect(target, FrameInsets.From(window, visible));
        PInvoke.SetWindowPos(h, HWND.Null, r.Left, r.Top, r.Width, r.Height, Move);
        if (!dpiChange || !TryRects(h, out window, out visible)) return;
        r = WindowLayouts.ToWindowRect(target, FrameInsets.From(window, visible));
        PInvoke.SetWindowPos(h, HWND.Null, r.Left, r.Top, r.Width, r.Height, Move);
    }

    /// <summary>Guarda el rect original salvo que la ventana siga exactamente donde la dejó ZeroStart.</summary>
    private void Remember(nint hwnd, PxRect current)
    {
        lock (_gate)
        {
            if (_saved.TryGetValue(hwnd, out var s) && s.LastApplied == current) return;
            if (_saved.Count > 64)
                foreach (var k in _saved.Keys.ToArray())
                    if (!PInvoke.IsWindow(new HWND(k))) _saved.Remove(k);
            _saved[hwnd] = new Saved(current, current);
        }
    }

    private void Applied(nint hwnd, HWND h)
    {
        if (!PInvoke.GetWindowRect(h, out var r)) return;
        lock (_gate)
            if (_saved.TryGetValue(hwnd, out var s))
                _saved[hwnd] = s with { LastApplied = new PxRect(r.left, r.top, r.right, r.bottom) };
    }

    private static bool TryRects(HWND h, out PxRect window, out PxRect visible)
    {
        window = visible = default;
        if (!PInvoke.GetWindowRect(h, out var w)) return false;
        window = new PxRect(w.left, w.top, w.right, w.bottom);
        RECT f;
        visible = PInvoke.DwmGetWindowAttribute(h, DWMWINDOWATTRIBUTE.DWMWA_EXTENDED_FRAME_BOUNDS, &f, (uint)sizeof(RECT)).Succeeded
            ? new PxRect(f.left, f.top, f.right, f.bottom) : window;
        return true;
    }

    private static bool TryGetMonitor(HMONITOR mon, out PxRect work, out uint dpi)
    {
        work = default;
        dpi = 96;
        var info = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        if (!PInvoke.GetMonitorInfo(mon, ref info)) return false;
        work = new PxRect(info.rcWork.left, info.rcWork.top, info.rcWork.right, info.rcWork.bottom);
        if (PInvoke.GetDpiForMonitor(mon, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out uint dx, out _).Succeeded) dpi = dx;
        return true;
    }

    private readonly record struct Mon(nint Handle, PxRect Work, uint Dpi);

    private static List<Mon> Monitors()
    {
        var list = new List<Mon>();
        var gh = GCHandle.Alloc(list);
        try { PInvoke.EnumDisplayMonitors(HDC.Null, (RECT*)null, &MonitorProc, (LPARAM)GCHandle.ToIntPtr(gh)); }
        finally { gh.Free(); }
        return list;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static BOOL MonitorProc(HMONITOR m, HDC dc, RECT* rc, LPARAM lParam)
    {
        try
        {
            var list = (List<Mon>)GCHandle.FromIntPtr(lParam.Value).Target!;
            if (TryGetMonitor(m, out var work, out uint dpi)) list.Add(new Mon((nint)m.Value, work, dpi));
        }
        catch (Exception ex) { Debug.WriteLine("WindowArranger: " + ex.Message); }
        return true;
    }
}
