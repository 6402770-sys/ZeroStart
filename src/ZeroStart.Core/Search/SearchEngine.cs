namespace ZeroStart.Core.Search;

public sealed class SearchEngine : ISearchEngine
{
    private const double FrecencyWeight = 0.25;
    private const double BestMatchThreshold = 0.75;

    private readonly ISearchProvider[] _providers;
    private volatile string[] _prefixes;
    private readonly FrecencyStore _frecency;
    private readonly Action<string, Exception>? _log;

    /// <summary>Opcional (mediciones): recibe (providerId, milisegundos) por cada provider. Null = sin costo.</summary>
    public Action<string, double>? ProviderTiming { get; init; }

    /// <param name="log">Recibe (providerId, excepción) cuando un provider falla; el resto de la búsqueda sigue.</param>
    public SearchEngine(IEnumerable<ISearchProvider> providers, FrecencyStore frecency, Action<string, Exception>? log = null,
        ZeroStart.Core.Shortcuts.ShortcutMap? shortcuts = null)
    {
        _providers = providers.ToArray();
        _frecency = frecency;
        _log = log;
        _prefixes = BuildPrefixes();
        // Los providers leen sus prefijos del mismo ShortcutMap: al cambiar, se reconstruye la lista (sin polling).
        if (shortcuts is not null) shortcuts.Changed += () => _prefixes = BuildPrefixes();
    }

    private string[] BuildPrefixes() => _providers.SelectMany(p => p.Prefixes)
        .Where(p => p.Length > 0)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderByDescending(p => p.Length)
        .ToArray();

    public async Task<SearchResults> SearchAsync(string text, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(text)) return SearchResults.Empty;

        var q = Query.Parse(text, _prefixes);
        var selected = new List<ISearchProvider>();
        foreach (var p in _providers)
        {
            if (q.Prefix is null)
            {
                if (p.ParticipatesInGlobalSearch && q.Text.Length > 0) selected.Add(p);
            }
            else if (HasPrefix(p, q.Prefix))
            {
                selected.Add(p);
            }
        }
        if (selected.Count == 0) return SearchResults.Empty;

        var tasks = new Task<IReadOnlyList<SearchResult>>[selected.Count];
        for (int i = 0; i < tasks.Length; i++) tasks[i] = RunProviderAsync(selected[i], q, ct);
        var lists = await Task.WhenAll(tasks).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();

        var all = new List<(SearchResult Result, bool Fallback)>();
        for (int i = 0; i < lists.Length; i++)
        {
            var p = selected[i];
            var scored = new List<SearchResult>(lists[i].Count);
            foreach (var r in lists[i])
                scored.Add(r with { Score = r.Score * p.Weight + FrecencyWeight * _frecency.Boost(r.Id) });
            // OrderBy es estable: a igual score se respeta el orden del provider.
            foreach (var r in scored.OrderByDescending(r => r.Score).Take(Math.Max(0, p.MaxResultsFor(q))))
                all.Add((r, p.IsFallback));
        }
        return Merge(all);
    }

    private static bool HasPrefix(ISearchProvider p, string prefix)
    {
        foreach (var x in p.Prefixes)
            if (string.Equals(x, prefix, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private async Task<IReadOnlyList<SearchResult>> RunProviderAsync(ISearchProvider p, Query q, CancellationToken ct)
    {
        var timing = ProviderTiming;
        long t0 = timing is null ? 0 : System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            return await p.QueryAsync(q, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            try { _log?.Invoke(p.Id, ex); } catch { /* el logger nunca rompe la búsqueda */ }
            return [];
        }
        finally
        {
            if (timing is not null) timing(p.Id, System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
        }
    }

    private static SearchResults Merge(List<(SearchResult Result, bool Fallback)> all)
    {
        if (all.Count == 0) return SearchResults.Empty;

        // Mejor coincidencia: el top no-fallback (fuera de Calculadora) si supera el umbral.
        int best = -1;
        for (int i = 0; i < all.Count; i++)
        {
            var (r, fb) = all[i];
            if (fb || r.Section == SearchSections.Calculator) continue;
            if (best < 0 || r.Score > all[best].Result.Score) best = i;
        }
        SearchResult? bestResult = null;
        if (best >= 0 && all[best].Result.Score >= BestMatchThreshold)
        {
            bestResult = all[best].Result;
            all.RemoveAt(best);
        }

        var groups = new Dictionary<string, SectionAcc>(StringComparer.Ordinal);
        var order = new List<SectionAcc>();
        foreach (var (r, fb) in all)
        {
            if (!groups.TryGetValue(r.Section, out var acc))
            {
                acc = new SectionAcc(r.Section);
                groups[r.Section] = acc;
                order.Add(acc);
            }
            acc.Items.Add(r);
            if (!fb) acc.AllFallback = false;
            if (r.Score > acc.Best) acc.Best = r.Score;
        }

        var sections = new List<SearchSection>(order.Count + 1);
        var calc = order.FirstOrDefault(s => s.Name == SearchSections.Calculator);
        if (calc is not null) sections.Add(calc.ToSection());
        if (bestResult is not null) sections.Add(new SearchSection(SearchSections.BestMatch, [bestResult]));
        foreach (var s in order.Where(s => s != calc && !s.AllFallback).OrderByDescending(s => s.Best))
            sections.Add(s.ToSection());
        foreach (var s in order.Where(s => s != calc && s.AllFallback).OrderByDescending(s => s.Best))
            sections.Add(s.ToSection());
        return new SearchResults(sections);
    }

    private sealed class SectionAcc(string name)
    {
        public string Name { get; } = name;
        public List<SearchResult> Items { get; } = [];
        public bool AllFallback { get; set; } = true;
        public double Best { get; set; } = double.NegativeInfinity;

        public SearchSection ToSection() =>
            new(Name, Items.OrderByDescending(r => r.Score).ToList());
    }
}
