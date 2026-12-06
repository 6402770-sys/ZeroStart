using System.Globalization;

namespace ZeroStart.Core.Windowing;

/// <summary>Borde de la pantalla donde está anclado quien pide la launcher (la barra de tareas de ZeroBar).</summary>
public enum AnchorEdge { Bottom, Top }

/// <summary>Comandos del pipe "ZeroStart.Show" que llevan parámetros.</summary>
public static class PipeCommand
{
    public const string ToggleAt = "toggle-at";

    /// <summary>
    /// Parsea <c>toggle-at bottom|top &lt;x&gt; &lt;y&gt;</c> (x, y enteros en píxeles físicos, pueden ser negativos;
    /// el borde sin distinguir mayúsculas). Cualquier otra cosa devuelve false.
    /// </summary>
    public static bool TryParseToggleAt(string? line, out AnchorEdge edge, out int x, out int y)
    {
        edge = AnchorEdge.Bottom; x = y = 0;
        if (line is null) return false;
        var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length != 4 || parts[0] != ToggleAt) return false;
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
