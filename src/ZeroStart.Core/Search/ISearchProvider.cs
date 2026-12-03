namespace ZeroStart.Core.Search;

public interface ISearchProvider
{
    /// <summary>"apps", "files", "calc", ...</summary>
    string Id { get; }

    /// <summary>Web search: se muestra si no hay nada mejor.</summary>
    bool IsFallback { get; }

    ValueTask<IReadOnlyList<SearchResult>> QueryAsync(Query q, CancellationToken ct);
}
