using Windows.Win32;
using Windows.Win32.Foundation;

namespace ZeroStart.Platform.Windowing;

public static class ForegroundWindow
{
    /// <summary>
    /// Lleva la ventana al frente aunque el disparo venga de segundo plano (bloqueo de primer plano).
    /// Primero SetForegroundWindow; si no alcanza, comparte la cola de entrada con el hilo del foco actual.
    /// </summary>
    public static unsafe void ForceForeground(nint hwnd)
    {
        var target = new HWND(hwnd);
        PInvoke.SetForegroundWindow(target);

        var fg = PInvoke.GetForegroundWindow();
        if (fg == target) return;

        uint fgThread = fg.IsNull ? 0 : PInvoke.GetWindowThreadProcessId(fg, null);
        uint ourThread = PInvoke.GetCurrentThreadId();
        if (fgThread == 0 || fgThread == ourThread)
        {
            PInvoke.BringWindowToTop(target);
            PInvoke.SetForegroundWindow(target);
            return;
        }

        bool attached = PInvoke.AttachThreadInput(fgThread, ourThread, true);
        try
        {
            PInvoke.BringWindowToTop(target);
            PInvoke.SetForegroundWindow(target);
        }
        finally
        {
            if (attached) PInvoke.AttachThreadInput(fgThread, ourThread, false);
        }
    }
}
