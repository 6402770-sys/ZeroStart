namespace ZeroStart.Core.Apps;

public sealed record CategoryInfo(string Name, string Glyph);

/// <summary>Categorías por defecto (orden por defecto) y su glifo de Segoe Fluent Icons.</summary>
public static class Categories
{
    public const string Other = "Otros";

    public static IReadOnlyList<CategoryInfo> Default { get; } =
    [
        new("Desarrollo", ""),
        new("Juegos", ""),
        new("Internet", ""),
        new("Multimedia", ""),
        new("Productividad", ""),
        new("Creatividad", ""),
        new("Sistema", ""),
        new(Other, ""),
    ];

    /// <summary>Glifo de la categoría; las personalizadas usan el de carpeta.</summary>
    public static string GlyphFor(string name)
    {
        foreach (var c in Default)
            if (string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)) return c.Glyph;
        return "";
    }
}
