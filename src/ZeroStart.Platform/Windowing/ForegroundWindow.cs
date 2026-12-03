using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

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

    /// <summary>
    /// ForceForeground para ventanas propias que deben quedar siempre al frente y con foco (configuración): si Windows
    /// no cede el foco (el proceso acaba de ocultar su ventana y perdió el derecho), alterna TOPMOST para subirla al tope
    /// del orden Z y reintenta.
    /// </summary>
    public static void BringToFront(nint hwnd)
    {
        var target = new HWND(hwnd);
        ForceForeground(hwnd);
        if (PInvoke.GetForegroundWindow() == target) return;
        const SET_WINDOW_POS_FLAGS flags = SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_SHOWWINDOW;
        PInvoke.SetWindowPos(target, HWND.HWND_TOPMOST, 0, 0, 0, 0, flags);
        PInvoke.SetWindowPos(target, HWND.HWND_NOTOPMOST, 0, 0, 0, 0, flags);
        ForceForeground(hwnd);
    }
}
