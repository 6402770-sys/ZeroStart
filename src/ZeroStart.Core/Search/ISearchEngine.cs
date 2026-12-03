namespace ZeroStart.Core.Search;

public interface ISearchEngine
{
    Task<SearchResults> SearchAsync(string text, CancellationToken ct);
}
