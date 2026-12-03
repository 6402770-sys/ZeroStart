using Windows.Win32;
using Windows.Win32.Foundation;
using ZeroStart.Core.Windows;

namespace ZeroStart.Platform.WindowManagement;

/// <summary><see cref="IWindowService"/> sobre Win32 (EnumWindows + <see cref="WindowArranger"/>).</summary>
public sealed class WindowService : IWindowService
{
    private readonly WindowArranger _arranger = new();

    public IReadOnlyList<WindowInfo> Enumerate() => WindowEnumerator.Enumerate();
    public bool IsAlive(nint hwnd) => hwnd != 0 && PInvoke.IsWindow(new HWND(hwnd));
    public string? GetTitle(nint hwnd) => IsAlive(hwnd) ? WindowEnumerator.TitleOf(new HWND(hwnd)) : null;
    public void Apply(nint hwnd, WindowLayout layout) => _arranger.Apply(hwnd, layout);
    public void Maximize(nint hwnd) => _arranger.Maximize(hwnd);
    public void Minimize(nint hwnd) => _arranger.Minimize(hwnd);
    public void Restore(nint hwnd) => _arranger.Restore(hwnd);
    public void ToggleTopmost(nint hwnd) => _arranger.ToggleTopmost(hwnd);
    public void MoveToNextMonitor(nint hwnd) => _arranger.MoveToNextMonitor(hwnd);
    public void Close(nint hwnd) => _arranger.Close(hwnd);
    public void Activate(nint hwnd) => _arranger.Activate(hwnd);
}
