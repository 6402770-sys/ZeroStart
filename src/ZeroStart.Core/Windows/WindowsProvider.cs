using ZeroStart.Core.Localization;
using ZeroStart.Core.Shortcuts;
using ZeroStart.Core.Search;

namespace ZeroStart.Core.Windows;

/// <summary>
/// Cambiar entre ventanas abiertas (prefijo "w "). La enumeración se cachea como snapshot de 1,5 s (se valida por
/// timestamp al consultar: no hay timers). Fuzzy sobre "título + nombre de la app".
/// </summary>
public sealed class WindowsProvider : ISearchProvider
{
    public static string SectionName => L.T("Ventanas", "Windows");
    public const int GlobalResults = 3;
    public const int PrefixedResults = 30;
    public const int GlobalMinChars = 2;
    public const long SnapshotTtlMs = 1500;
    public const string FallbackGlyph = "";

    private const float GlobalMinScore = 0.5f;
    private readonly ShortcutMap _map;

    private sealed record Entry(WindowInfo Info, PreparedText Prepared);

    private readonly IWindowService _windows;
    private readonly Func<long> _nowMs;
    private readonly object _gate = new();
    private Entry[] _snapshot = [];
    private long _snapshotAt;
    private bool _fresh;

    /// <param name="windows">Servicio nativo de ventanas.</param>
    /// <param name="nowMs">Reloj monotónico en ms. Null = Environment.TickCount64; inyectable para tests.</param>
    public WindowsProvider(IWindowService windows, Func<long>? nowMs = null, ShortcutMap? map = null)
    {
        _windows = windows;
        _map = map ?? ShortcutMap.Default;
        _nowMs = nowMs ?? (() => Environment.TickCount64);
    }

    public string Id => "windows";
    public IReadOnlyList<string> Prefixes => _map.Prefixes(ShortcutIds.PrefixWindows);
    public bool ParticipatesInGlobalSearch => true;
    public double Weight => 0.85;
    public int MaxResults => GlobalResults;
    public int MaxResultsFor(Query q) => q.Prefix is null ? GlobalResults : PrefixedResults;
    public bool IsFallback => false;

    private Entry[] Snapshot()
    {
        lock (_gate)
        {
            long now = _nowMs();
            if (!_fresh || now - _snapshotAt >= SnapshotTtlMs || now < _snapshotAt)
            {
                _snapshot = _windows.Enumerate()
                    .Select(w => new Entry(w, PreparedText.Create(w.Title + " " + w.AppName))).ToArray();
                _snapshotAt = now;
                _fresh = true;
            }
            return _snapshot;
        }
    }

    private void Invalidate()
    {
        lock (_gate) _fresh = false;
    }

    public ValueTask<IReadOnlyList<SearchResult>> QueryAsync(Query q, CancellationToken ct)
    {
        bool prefixed = q.Prefix is not null;
        string nq = FuzzyMatcher.NormalizeQuery(q.Text);
        if (!prefixed && nq.Length < GlobalMinChars) return ValueTask.FromResult<IReadOnlyList<SearchResult>>([]);

        var entries = Snapshot();
        int limit = prefixed ? PrefixedResults : GlobalResults;
        var list = new List<SearchResult>();

        if (nq.Length == 0)
        {
            // Orden Z; el score decrece para conservarlo.
            for (int i = 0; i < entries.Length && list.Count < limit; i++) list.Add(ToResult(entries[i].Info, 0.9 - i * 0.001));
            return ValueTask.FromResult<IReadOnlyList<SearchResult>>(list);
        }

        float min = prefixed ? 0.01f : GlobalMinScore;
        var scored = new List<(Entry E, float Score)>();
        foreach (var e in entries)
        {
            float s = FuzzyMatcher.Score(nq, e.Prepared);
            if (s >= min) scored.Add((e, s));
        }
        // OrderByDescending es estable: los empates conservan el orden Z.
        foreach (var (e, s) in scored.OrderByDescending(x => x.Score).Take(limit)) list.Add(ToResult(e.Info, s));
        return ValueTask.FromResult<IReadOnlyList<SearchResult>>(list);
    }

    private SearchResult ToResult(WindowInfo w, double score)
    {
        nint h = w.Hwnd;
        return new SearchResult("win:" + h, w.Title, w.AppName,
            string.IsNullOrEmpty(w.ExePath) ? IconRef.FromGlyph(FallbackGlyph) : IconRef.FromPath(w.ExePath),
            SectionName, score,
            [
                new ResultAction(L.T("Cambiar a ventana", "Switch to window"), new Shortcut(false, false, false, "Enter"),
                    _ => Task.Run(() => _windows.Activate(h))),
                new ResultAction(L.T("Maximizar", "Maximize"), _map.For(ShortcutIds.LauncherSecondary),
                    _ => Task.Run(() => { _windows.Activate(h); _windows.Maximize(h); })),
                new ResultAction(L.T("Cerrar ventana", "Close window"), _map.For(ShortcutIds.WindowClose),
                    _ => Task.Run(() => { _windows.Close(h); Invalidate(); })),
            ]);
    }
}
