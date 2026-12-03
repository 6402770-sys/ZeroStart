using ZeroStart.Core.Search;

namespace ZeroStart.Core.Tests.Search;

internal sealed class FakeProvider(string id, Func<Query, CancellationToken, ValueTask<IReadOnlyList<SearchResult>>> query) : ISearchProvider
{
    public string Id { get; } = id;
    public IReadOnlyList<string> Prefixes { get; init; } = [];
    public bool ParticipatesInGlobalSearch { get; init; } = true;
    public double Weight { get; init; } = 1.0;
    public int MaxResults { get; init; } = 10;
    public bool IsFallback { get; init; }
    public List<Query> Received { get; } = [];

    public ValueTask<IReadOnlyList<SearchResult>> QueryAsync(Query q, CancellationToken ct)
    {
        lock (Received) Received.Add(q);
        return query(q, ct);
    }

    public static FakeProvider Fixed(string id, params SearchResult[] results) =>
        new(id, (_, _) => new ValueTask<IReadOnlyList<SearchResult>>(results));

    public static SearchResult R(string id, string section, double score) =>
        new(id, id, null, IconRef.None, section, score, []);
}
