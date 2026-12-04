namespace ZeroStart.Core.Search;

/// <summary>Actions[0] es la acción por defecto (Enter).</summary>
public sealed record SearchResult(
    string Id,
    string Title,
    string? Subtitle,
    IconRef Icon,
    string Section,
    double Score,
    IReadOnlyList<ResultAction> Actions)
{
    /// <summary>Vista previa opcional; null = sin panel de vista previa.</summary>
    public ResultPreview? Preview { get; init; }

    /// <summary>Ruta completa si el resultado es una carpeta que se puede explorar dentro de la launcher (F5d); null si no.</summary>
    public string? FolderPath { get; init; }
}

/// <summary>Sección ordenada de resultados (nombre visible + items).</summary>
public sealed record SearchSection(string Name, IReadOnlyList<SearchResult> Items);

/// <summary>
/// Resultado del motor: secciones en orden de presentación y lista plana (concatenación de los items de las
/// secciones, en el mismo orden; es la que recorren las flechas arriba/abajo).
/// </summary>
public sealed record SearchResults(IReadOnlyList<SearchSection> Sections)
{
    public static SearchResults Empty { get; } = new([]);

    public IReadOnlyList<SearchResult> Items { get; } = Flatten(Sections);

    private static IReadOnlyList<SearchResult> Flatten(IReadOnlyList<SearchSection> sections)
    {
        if (sections.Count == 0) return [];
        var list = new List<SearchResult>();
        foreach (var s in sections) list.AddRange(s.Items);
        return list;
    }
}
