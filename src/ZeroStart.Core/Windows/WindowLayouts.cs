namespace ZeroStart.Core.Windows;

/// <summary>Rectángulo en píxeles físicos (Right/Bottom exclusivos, como RECT de Win32).</summary>
public readonly record struct PxRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
}

/// <summary>
/// Diferencia entre el rect de la ventana (GetWindowRect) y su borde visible (DWMWA_EXTENDED_FRAME_BOUNDS):
/// grosor del borde invisible a cada lado, en píxeles (normalmente 0 o 7–8 px a izquierda/derecha/abajo).
/// </summary>
public readonly record struct FrameInsets(int Left, int Top, int Right, int Bottom)
{
    public static FrameInsets None => default;

    /// <summary>Calcula los insets a partir del rect de la ventana y del rect visible (DWM).</summary>
    public static FrameInsets From(PxRect window, PxRect visible) =>
        new(visible.Left - window.Left, visible.Top - window.Top, window.Right - visible.Right, window.Bottom - visible.Bottom);
}

/// <summary>Disposiciones geométricas de una ventana dentro del work area de su monitor.</summary>
public enum WindowLayout
{
    LeftHalf,
    RightHalf,
    TopHalf,
    BottomHalf,
    LeftThird,
    CenterThird,
    RightThird,
    LeftTwoThirds,
    RightTwoThirds,
    Center,
}

/// <summary>Geometría pura de layouts (sin Win32). Las divisiones se redondean sin huecos ni solapes entre piezas.</summary>
public static class WindowLayouts
{
    /// <summary>
    /// Rect VISIBLE objetivo para <paramref name="layout"/> dentro de <paramref name="work"/>.
    /// <paramref name="currentVisible"/> solo se usa en <see cref="WindowLayout.Center"/> (conserva el tamaño, recortado al work area).
    /// </summary>
    public static PxRect Visible(WindowLayout layout, PxRect work, PxRect currentVisible)
    {
        int midX = Split(work.Left, work.Width, 1, 2);
        int midY = Split(work.Top, work.Height, 1, 2);
        int third1 = Split(work.Left, work.Width, 1, 3);
        int third2 = Split(work.Left, work.Width, 2, 3);
        return layout switch
        {
            WindowLayout.LeftHalf => new(work.Left, work.Top, midX, work.Bottom),
            WindowLayout.RightHalf => new(midX, work.Top, work.Right, work.Bottom),
            WindowLayout.TopHalf => new(work.Left, work.Top, work.Right, midY),
            WindowLayout.BottomHalf => new(work.Left, midY, work.Right, work.Bottom),
            WindowLayout.LeftThird => new(work.Left, work.Top, third1, work.Bottom),
            WindowLayout.CenterThird => new(third1, work.Top, third2, work.Bottom),
            WindowLayout.RightThird => new(third2, work.Top, work.Right, work.Bottom),
            WindowLayout.LeftTwoThirds => new(work.Left, work.Top, third2, work.Bottom),
            WindowLayout.RightTwoThirds => new(third1, work.Top, work.Right, work.Bottom),
            WindowLayout.Center => Centered(work, currentVisible),
            _ => currentVisible,
        };
    }

    /// <summary>Rect para SetWindowPos: el visible expandido por los insets, de modo que el borde visible quede alineado.</summary>
    public static PxRect ToWindowRect(PxRect visible, FrameInsets insets) =>
        new(visible.Left - insets.Left, visible.Top - insets.Top, visible.Right + insets.Right, visible.Bottom + insets.Bottom);

    /// <summary>Rect de ventana (para SetWindowPos) de un layout: <see cref="Visible"/> + <see cref="ToWindowRect"/>.</summary>
    public static PxRect Compute(WindowLayout layout, PxRect work, PxRect currentVisible, FrameInsets insets) =>
        ToWindowRect(Visible(layout, work, currentVisible), insets);

    /// <summary>
    /// Traslada un rect visible de un monitor a otro conservando posición y tamaño relativos al work area
    /// (escalados al destino); el resultado queda recortado al work area destino.
    /// </summary>
    public static PxRect MoveToWorkArea(PxRect visible, PxRect srcWork, PxRect dstWork)
    {
        if (srcWork.Width <= 0 || srcWork.Height <= 0) return Centered(dstWork, visible);
        int left = dstWork.Left + Scale(visible.Left - srcWork.Left, dstWork.Width, srcWork.Width);
        int top = dstWork.Top + Scale(visible.Top - srcWork.Top, dstWork.Height, srcWork.Height);
        int right = dstWork.Left + Scale(visible.Right - srcWork.Left, dstWork.Width, srcWork.Width);
        int bottom = dstWork.Top + Scale(visible.Bottom - srcWork.Top, dstWork.Height, srcWork.Height);
        return Clip(new PxRect(left, top, Math.Max(right, left + 1), Math.Max(bottom, top + 1)), dstWork);
    }

    /// <summary>Orden estable de monitores: por X y luego por Y del work area. Devuelve índices de la lista original.</summary>
    public static int[] OrderMonitors(IReadOnlyList<PxRect> works)
    {
        var idx = new int[works.Count];
        for (int i = 0; i < idx.Length; i++) idx[i] = i;
        Array.Sort(idx, (a, b) =>
        {
            int c = works[a].Left.CompareTo(works[b].Left);
            if (c == 0) c = works[a].Top.CompareTo(works[b].Top);
            return c != 0 ? c : a.CompareTo(b);
        });
        return idx;
    }

    /// <summary>
    /// Índice (en <paramref name="works"/>) del monitor siguiente al <paramref name="current"/> según
    /// <see cref="OrderMonitors"/>, con wrap. Con un solo monitor devuelve el mismo.
    /// </summary>
    public static int NextMonitor(IReadOnlyList<PxRect> works, int current)
    {
        var order = OrderMonitors(works);
        int pos = Array.IndexOf(order, current);
        if (pos < 0) return order.Length > 0 ? order[0] : current;
        return order[(pos + 1) % order.Length];
    }

    // start + total * num / den con enteros: las piezas contiguas comparten el mismo borde.
    private static int Split(int start, int total, int num, int den) => start + (int)((long)total * num / den);

    private static int Scale(int value, int to, int from) => (int)Math.Round((double)value * to / from, MidpointRounding.AwayFromZero);

    private static PxRect Centered(PxRect work, PxRect visible)
    {
        int w = Math.Min(visible.Width, work.Width);
        int h = Math.Min(visible.Height, work.Height);
        int left = work.Left + (work.Width - w) / 2;
        int top = work.Top + (work.Height - h) / 2;
        return new PxRect(left, top, left + w, top + h);
    }

    private static PxRect Clip(PxRect r, PxRect work)
    {
        int w = Math.Min(r.Width, work.Width);
        int h = Math.Min(r.Height, work.Height);
        int left = Math.Clamp(r.Left, work.Left, work.Right - w);
        int top = Math.Clamp(r.Top, work.Top, work.Bottom - h);
        return new PxRect(left, top, left + w, top + h);
    }
}
