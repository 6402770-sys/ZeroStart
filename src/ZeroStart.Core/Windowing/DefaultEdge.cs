namespace ZeroStart.Core.Windowing;

/// <summary>Elige el borde donde abre la launcher cuando nadie la ancla (tecla Windows, tray, show).</summary>
public static class DefaultEdge
{
    /// <summary>
    /// Reserva solo arriba (workArea.Top &gt; monitor.Top, workArea.Bottom == monitor.Bottom) → Top; solo abajo
    /// (workArea.Bottom &lt; monitor.Bottom, sin reserva arriba) → Bottom. Con reserva en ambos o en ninguno: el último borde
    /// recibido por toggle-at, o Bottom si nunca llegó uno.
    /// </summary>
    public static AnchorEdge Choose(int monitorTop, int monitorBottom, int workTop, int workBottom, AnchorEdge? lastEdge)
    {
        bool top = workTop > monitorTop;
        bool bottom = workBottom < monitorBottom;
        if (top && !bottom) return AnchorEdge.Top;
        if (bottom && !top) return AnchorEdge.Bottom;
        return lastEdge ?? AnchorEdge.Bottom;
    }
}
