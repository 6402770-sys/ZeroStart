namespace ZeroStart.Core.Search;

/// <summary>Actions[0] es la acción por defecto (Enter).</summary>
public sealed record SearchResult(
    string Id,
    string Title,
    string? Subtitle,
    IconRef Icon,
    string Section,
    double Score,
    IReadOnlyList<ResultAction> Actions);

public sealed record SearchResults(IReadOnlyList<SearchResult> Items);
