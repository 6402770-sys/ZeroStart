namespace ZeroStart.Core.Appearance;

/// <summary>Colores de una categoría para un tema: color base, tinte de la tarjeta (ya compuesto sobre la superficie) y texto/ícono.</summary>
public sealed record CategoryColors(Rgb Base, double TintAlpha, Rgb Tint, Rgb Foreground);

/// <summary>
/// Paleta de categorías de la launcher (y de la configuración). Tinte = color al 16 % (oscuro) / 12 % (claro) sobre la
/// superficie; texto e ícono = color aclarado 85 % hacia blanco (oscuro) u oscurecido 55 % hacia negro (claro).
/// Las categorías sin color propio (personalizadas) usan gris.
/// </summary>
public static class CategoryPalette
{
    public static readonly Rgb DarkSurface = Rgb.FromHex("#202020");
    public static readonly Rgb LightSurface = Rgb.FromHex("#F3F3F3");
    public static readonly Rgb Fallback = Rgb.FromHex("#8B8B8B");

    private static readonly Dictionary<string, Rgb> Colors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Desarrollo"] = Rgb.FromHex("#8A6CFF"),
        ["Juegos"] = Rgb.FromHex("#3FB950"),
        ["Internet"] = Rgb.FromHex("#4CC2FF"),
        ["Multimedia"] = Rgb.FromHex("#F06A8A"),
        ["Productividad"] = Rgb.FromHex("#F5A623"),
        ["Creatividad"] = Rgb.FromHex("#2EC4B6"),
        ["Sistema"] = Rgb.FromHex("#9AA0A6"),
        ["Accesorios"] = Rgb.FromHex("#7A8CA3"),
        ["Otros"] = Rgb.FromHex("#8B8B8B"),
    };

    public static IReadOnlyDictionary<string, Rgb> Named => Colors;

    public static Rgb ColorOf(string? category) =>
        category is not null && Colors.TryGetValue(Apps.Categories.CanonicalName(category), out var c) ? c : Fallback;

    public static Rgb Surface(bool dark) => dark ? DarkSurface : LightSurface;

    public static CategoryColors For(string? category, bool dark)
    {
        var c = ColorOf(category);
        double alpha = dark ? 0.16 : 0.12;
        var tint = ColorMath.Over(c, Surface(dark), alpha);
        var fg = dark ? ColorMath.TowardWhite(c, 0.85) : ColorMath.TowardBlack(c, 0.55);
        return new CategoryColors(c, alpha, tint, fg);
    }
}
