using ZeroStart.Core.Localization;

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

    /// <summary>El nombre por defecto (español, el que se guarda) de un nombre para mostrar en inglés; los demás nombres vuelven tal cual.</summary>
    public static string CanonicalName(string name)
    {
        foreach (var (es, en) in EnglishNames)
            if (string.Equals(en, name, StringComparison.OrdinalIgnoreCase)) return es;
        return name;
    }

    /// <summary>
    /// Nombre para mostrar. Los nombres por defecto se guardan en español (settings, overrides, orden) y solo se traducen acá,
    /// al mostrarlos; las categorías personalizadas se muestran tal cual.
    /// </summary>
    public static string DisplayName(string name)
    {
        if (!L.IsEnglish) return name;
        foreach (var (es, en) in EnglishNames)
            if (string.Equals(es, name, StringComparison.OrdinalIgnoreCase)) return en;
        return name;
    }

    private static readonly (string Es, string En)[] EnglishNames =
    [
        ("Desarrollo", "Development"), ("Juegos", "Games"), ("Internet", "Internet"), ("Multimedia", "Media"),
        ("Productividad", "Productivity"), ("Creatividad", "Creativity"), ("Sistema", "System"), ("Otros", "Other"),
    ];

    /// <summary>Glifo de la categoría; las personalizadas usan el de carpeta.</summary>
    public static string GlyphFor(string name)
    {
        name = CanonicalName(name);
        foreach (var c in Default)
            if (string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)) return c.Glyph;
        return "";
    }
}
