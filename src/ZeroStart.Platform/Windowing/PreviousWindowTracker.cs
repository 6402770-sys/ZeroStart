using Windows.Win32;
using Windows.Win32.Foundation;

namespace ZeroStart.Platform.Windowing;

/// <summary>
/// Recuerda la ventana que estaba en primer plano justo antes de mostrar el launcher (a ella vuelve el pegado de
/// portapapeles/snippets y la reutiliza T10).
/// </summary>
public sealed unsafe class PreviousWindowTracker
{
    private long _hwnd;

    /// <summary>HWND capturado (0 = ninguno).</summary>
    public nint Hwnd => (nint)Interlocked.Read(ref _hwnd);

    /// <summary>Captura el primer plano actual salvo que sea la propia ventana (<paramref name="ownHwnd"/>).</summary>
    public void Capture(nint ownHwnd)
    {
        var fg = PInvoke.GetForegroundWindow();
        if (fg.IsNull || (nint)fg.Value == ownHwnd) return;
        Interlocked.Exchange(ref _hwnd, (nint)fg.Value);
    }

    /// <summary>La ventana capturada sigue existiendo.</summary>
    public bool IsAlive
    {
        get
        {
            nint h = Hwnd;
            return h != 0 && PInvoke.IsWindow(new HWND(h));
        }
    }
}
