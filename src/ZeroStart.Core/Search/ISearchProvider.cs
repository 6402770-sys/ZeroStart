namespace ZeroStart.Core.Search;

public interface ISearchProvider
{
    /// <summary>"apps", "files", "calc", ...</summary>
    string Id { get; }

    /// <summary>
    /// Prefijos que activan este provider en exclusiva (ver <see cref="SearchPrefixes"/>). Vacío = no tiene prefijo.
    /// </summary>
    IReadOnlyList<string> Prefixes { get; }

    /// <summary>Si es true, el provider se consulta también cuando la consulta no tiene prefijo.</summary>
    bool ParticipatesInGlobalSearch { get; }

    /// <summary>Multiplicador del score del provider en el ranking final (1.0 = neutro).</summary>
    double Weight { get; }

    /// <summary>Máximo de resultados que el motor conserva de este provider.</summary>
    int MaxResults { get; }

    /// <summary>Máximo para esta consulta (p. ej. más resultados cuando se usa el prefijo del provider).</summary>
    int MaxResultsFor(Query q) => MaxResults;

    /// <summary>Web search: se muestra si no hay nada mejor (sus secciones van siempre al final).</summary>
    bool IsFallback { get; }

    ValueTask<IReadOnlyList<SearchResult>> QueryAsync(Query q, CancellationToken ct);
}
