using System.Windows.Media;
using ZeroStart.Core.Appearance;

namespace ZeroStart.App.Visuals;

/// <summary>Pinceles congelados de la paleta de categorías (tinte de tarjeta y texto/ícono), con caché por categoría y tema. Reutilizable por la configuración.</summary>
public static class CategoryBrushes
{
    public sealed record Set(Brush Tint, Brush Foreground, Color BaseColor);

    private static readonly Dictionary<(string, bool), Set> Cache = new();

    /// <summary>Solo desde el hilo UI.</summary>
    public static Set For(string? category, bool dark)
    {
        string key = (category ?? "").ToUpperInvariant();
        if (Cache.TryGetValue((key, dark), out var hit)) return hit;
        var c = CategoryPalette.For(category, dark);
        var tint = new SolidColorBrush(Color.FromArgb((byte)Math.Round(c.TintAlpha * 255), c.Base.R, c.Base.G, c.Base.B));
        var fg = new SolidColorBrush(Color.FromRgb(c.Foreground.R, c.Foreground.G, c.Foreground.B));
        tint.Freeze();
        fg.Freeze();
        var set = new Set(tint, fg, Color.FromRgb(c.Base.R, c.Base.G, c.Base.B));
        Cache[(key, dark)] = set;
        return set;
    }
}
