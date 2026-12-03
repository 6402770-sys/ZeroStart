namespace ZeroStart.Core.Windows;

/// <summary>Ventana de nivel superior visible. <see cref="ExePath"/> puede ser null (proceso inaccesible).</summary>
public sealed record WindowInfo(nint Hwnd, string Title, uint Pid, string? ExePath, string AppName);

/// <summary>
/// Operaciones sobre ventanas de otras aplicaciones (la implementa Platform con Win32). Todas ignoran sin
/// excepción las ventanas inexistentes o inaccesibles (p. ej. elevadas por UIPI).
/// </summary>
public interface IWindowService
{
    /// <summary>Ventanas de alto nivel visibles en orden Z (de arriba hacia abajo), sin las del propio proceso.</summary>
    IReadOnlyList<WindowInfo> Enumerate();

    bool IsAlive(nint hwnd);
    string? GetTitle(nint hwnd);

    /// <summary>Aplica un layout geométrico en el work area del monitor de la ventana.</summary>
    void Apply(nint hwnd, WindowLayout layout);
    void Maximize(nint hwnd);
    void Minimize(nint hwnd);

    /// <summary>Vuelve al rect previo si ZeroStart movió la ventana; si no, SW_RESTORE.</summary>
    void Restore(nint hwnd);
    void ToggleTopmost(nint hwnd);
    void MoveToNextMonitor(nint hwnd);
    void Close(nint hwnd);

    /// <summary>Trae la ventana al frente (restaurándola si está minimizada).</summary>
    void Activate(nint hwnd);
}
