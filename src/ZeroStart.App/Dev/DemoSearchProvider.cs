using ZeroStart.Core.Apps;
using ZeroStart.Core.Search;

namespace ZeroStart.App.Dev;

// TEMPORAL (T3): providers de demostración sobre el catálogo falso. T5/T7 los reemplazan.
public sealed class DemoSearchProvider(IAppCatalog catalog) : ISearchProvider
{
    public string Id => "apps";
    public IReadOnlyList<string> Prefixes { get; } = [];
    public bool ParticipatesInGlobalSearch => true;
    public double Weight => 1.0;
    public int MaxResults => 8;
    public bool IsFallback => false;

    public ValueTask<IReadOnlyList<SearchResult>> QueryAsync(Query q, CancellationToken ct)
    {
        string nq = FuzzyMatcher.NormalizeQuery(q.Text);
        var list = new List<SearchResult>();
        foreach (var app in catalog.Apps)
        {
            float s = FuzzyMatcher.Score(nq, app.Prepared);
            if (s <= 0) continue;
            list.Add(new SearchResult(app.Id, app.Name, app.Category, app.Icon, "Apps", s,
            [
                new ResultAction("Abrir", null, _ => Task.CompletedTask),
                new ResultAction("Ejecutar como administrador", new Shortcut(true, true, false, "Enter"), _ => Task.CompletedTask),
                new ResultAction("Abrir ubicación del archivo", new Shortcut(true, false, false, "O"), _ => Task.CompletedTask),
            ]));
        }
        return new ValueTask<IReadOnlyList<SearchResult>>(list);
    }
}

public sealed class DemoWebFallbackProvider : ISearchProvider
{
    public string Id => "web-demo";
    public IReadOnlyList<string> Prefixes { get; } = [];
    public bool ParticipatesInGlobalSearch => true;
    public double Weight => 1.0;
    public int MaxResults => 1;
    public bool IsFallback => true;

    public ValueTask<IReadOnlyList<SearchResult>> QueryAsync(Query q, CancellationToken ct)
    {
        IReadOnlyList<SearchResult> r =
        [
            new SearchResult("web:google:" + q.Text, $"Buscar «{q.Text}» en Google", "google.com", IconRef.FromGlyph(""),
                "Web", 0.1, [new ResultAction("Buscar en Google", null, _ => Task.CompletedTask)]),
        ];
        return new ValueTask<IReadOnlyList<SearchResult>>(r);
    }
}
