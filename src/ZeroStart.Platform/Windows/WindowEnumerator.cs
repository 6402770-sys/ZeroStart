using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.System.Threading;
using Windows.Win32.UI.WindowsAndMessaging;
using ZeroStart.Core.Windows;

namespace ZeroStart.Platform.WindowManagement;

/// <summary>
/// Enumera las ventanas "de Alt+Tab": visibles, sin owner, sin WS_EX_TOOLWINDOW (salvo WS_EX_APPWINDOW), no cloaked,
/// con título y que no sean del propio proceso. Orden Z (EnumWindows va de arriba hacia abajo).
/// </summary>
internal static unsafe class WindowEnumerator
{
    private static readonly ConcurrentDictionary<string, string> AppNames = new(StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<WindowInfo> Enumerate()
    {
        var result = new List<WindowInfo>();
        var gh = GCHandle.Alloc(result);
        try { PInvoke.EnumWindows(&EnumProc, (LPARAM)GCHandle.ToIntPtr(gh)); }
        finally { gh.Free(); }
        return result;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static BOOL EnumProc(HWND h, LPARAM lParam)
    {
        try
        {
            var result = (List<WindowInfo>)GCHandle.FromIntPtr(lParam.Value).Target!;
            if (!IsCandidate(h)) return true;
            string title = TitleOf(h);
            if (title.Length == 0) return true;
            uint pid = 0;
            PInvoke.GetWindowThreadProcessId(h, &pid);
            if (pid == (uint)Environment.ProcessId) return true;
            string? exe = ExePathOf(pid);
            result.Add(new WindowInfo((nint)h.Value, title, pid, exe, AppNameOf(exe)));
        }
        catch (Exception ex) { Debug.WriteLine("WindowEnumerator: " + ex.Message); }
        return true;
    }

    private static bool IsCandidate(HWND h)
    {
        if (!PInvoke.IsWindowVisible(h)) return false;
        if (!PInvoke.GetWindow(h, GET_WINDOW_CMD.GW_OWNER).IsNull) return false;
        int ex = PInvoke.GetWindowLong(h, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        bool tool = (ex & (int)WINDOW_EX_STYLE.WS_EX_TOOLWINDOW) != 0;
        bool app = (ex & (int)WINDOW_EX_STYLE.WS_EX_APPWINDOW) != 0;
        if (tool && !app) return false;
        uint cloaked = 0;
        if (PInvoke.DwmGetWindowAttribute(h, DWMWINDOWATTRIBUTE.DWMWA_CLOAKED, &cloaked, sizeof(uint)).Succeeded && cloaked != 0)
            return false;
        Span<char> cls = stackalloc char[64];
        int n = PInvoke.GetClassName(h, cls);
        return !(n > 0 && cls[..n].SequenceEqual("Progman"));
    }

    public static string TitleOf(HWND h)
    {
        Span<char> buf = stackalloc char[512];
        int n = PInvoke.GetWindowText(h, buf);
        return n > 0 ? new string(buf[..n]) : "";
    }

    private static string? ExePathOf(uint pid)
    {
        using var proc = PInvoke.OpenProcess_SafeHandle(PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (proc.IsInvalid) return null;
        Span<char> buf = stackalloc char[1024];
        uint size = (uint)buf.Length;
        return PInvoke.QueryFullProcessImageName(proc, PROCESS_NAME_FORMAT.PROCESS_NAME_WIN32, buf, ref size)
            ? new string(buf[..(int)size]) : null;
    }

    /// <summary>FileDescription del exe (cacheado por ruta); si no hay, el nombre del archivo sin ".exe".</summary>
    private static string AppNameOf(string? exe)
    {
        if (string.IsNullOrEmpty(exe)) return "";
        return AppNames.GetOrAdd(exe, static path =>
        {
            try
            {
                string? d = FileVersionInfo.GetVersionInfo(path).FileDescription;
                if (!string.IsNullOrWhiteSpace(d)) return d.Trim();
            }
            catch { /* sin recurso de versión */ }
            return Path.GetFileNameWithoutExtension(path);
        });
    }
}
