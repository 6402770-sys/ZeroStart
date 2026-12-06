using System.Globalization;

namespace ZeroStart.Core.Windowing;

/// <summary>Borde de la pantalla donde está anclado quien pide la launcher (la barra de tareas de ZeroBar).</summary>
public enum AnchorEdge { Bottom, Top }

/// <summary>Punto de anclaje que ZeroBar contesta a <c>get-start-anchor</c>: borde de la barra y (x, y) en píxeles físicos.</summary>
public sealed record StartAnchor(AnchorEdge Edge, int X, int Y);

/// <summary>Comandos del pipe "ZeroStart.Show" que llevan parámetros, y el pedido/respuesta del anclaje con el pipe "ZeroBar.Control".</summary>
public static class PipeCommand
{
    public const string ToggleAt = "toggle-at";

    /// <summary>Pipe que sirve ZeroBar (SPEC §Pipes de ZeroBar); ZeroStart solo le pide el anclaje.</summary>
    public const string ZeroBarControlPipe = "ZeroBar.Control";

    /// <summary>Línea que ZeroStart le escribe a <see cref="ZeroBarControlPipe"/>; ZeroBar contesta <c>anchor bottom|top x y</c> o <c>none</c>.</summary>
    public const string GetStartAnchor = "get-start-anchor";

    /// <summary>
    /// Parsea <c>toggle-at bottom|top &lt;x&gt; &lt;y&gt;</c> (x, y enteros en píxeles físicos, pueden ser negativos;
    /// el borde sin distinguir mayúsculas). Cualquier otra cosa devuelve false.
    /// </summary>
    public static bool TryParseToggleAt(string? line, out AnchorEdge edge, out int x, out int y)
    {
        edge = AnchorEdge.Bottom; x = y = 0;
        if (line is null) return false;
        var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length == 4 && parts[0] == ToggleAt && TryParsePoint(parts, out edge, out x, out y);
    }

    // Origen: ZeroBar/src/ZeroBar.Core/Ipc/PipeProtocol.cs (TryParseStartAnchorReply)
    /// <summary>
    /// Parsea la respuesta de ZeroBar a <see cref="GetStartAnchor"/>: <c>anchor bottom|top &lt;x&gt; &lt;y&gt;</c> (devuelve true y el
    /// anclaje) o <c>none</c> (devuelve true y <paramref name="anchor"/> null: la barra no tiene botón Zero). Cualquier otra cosa
    /// (línea vacía, comando ajeno, argumentos sobrantes o faltantes) devuelve false y null.
    /// </summary>
    public static bool TryParseAnchorReply(string? line, out StartAnchor? anchor)
    {
        anchor = null;
        if (string.IsNullOrWhiteSpace(line)) return false;
        var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 1) return parts[0].Equals("none", StringComparison.OrdinalIgnoreCase);
        if (parts.Length != 4 || !parts[0].Equals("anchor", StringComparison.OrdinalIgnoreCase)
            || !TryParsePoint(parts, out var edge, out int x, out int y)) return false;
        anchor = new StartAnchor(edge, x, y);
        return true;
    }

    // parts = [verbo, borde, x, y]
    private static bool TryParsePoint(string[] parts, out AnchorEdge edge, out int x, out int y)
    {
        edge = AnchorEdge.Bottom; x = y = 0;
        if (parts[1].Equals("bottom", StringComparison.OrdinalIgnoreCase)) edge = AnchorEdge.Bottom;
        else if (parts[1].Equals("top", StringComparison.OrdinalIgnoreCase)) edge = AnchorEdge.Top;
        else return false;
        const NumberStyles ns = NumberStyles.AllowLeadingSign;
        return int.TryParse(parts[2], ns, CultureInfo.InvariantCulture, out x)
            && int.TryParse(parts[3], ns, CultureInfo.InvariantCulture, out y);
    }
}

/// <summary>Posición de una ventana anclada a un punto de un borde, dentro de un monitor. Todo en píxeles.</summary>
public static class AnchoredPlacement
{
    /// <summary>
    /// Centra la ventana horizontalmente en <paramref name="anchorX"/>; con Bottom su borde inferior queda <paramref name="gap"/>
    /// sobre <paramref name="anchorY"/>, con Top su borde superior queda <paramref name="gap"/> debajo. Luego se clampea dentro de
    /// <c>(areaLeft..areaRight, areaTop..areaBottom)</c>: <paramref name="margin"/> a los lados, vertical sin margen. Si no cabe,
    /// gana el lado izquierdo / superior.
    /// </summary>
    public static (int Left, int Top) Compute(int anchorX, int anchorY, AnchorEdge edge, int width, int height,
        int areaLeft, int areaTop, int areaRight, int areaBottom, int gap, int margin)
    {
        int left = anchorX - width / 2;
        int top = edge == AnchorEdge.Bottom ? anchorY - gap - height : anchorY + gap;
        left = Math.Max(Math.Min(left, areaRight - margin - width), areaLeft + margin);
        top = Math.Max(Math.Min(top, areaBottom - height), areaTop);
        return (left, top);
    }
}
