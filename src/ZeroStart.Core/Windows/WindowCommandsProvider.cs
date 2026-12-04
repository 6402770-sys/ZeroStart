using ZeroStart.Core.Localization;
using ZeroStart.Core.Shortcuts;
using System.Globalization;
using ZeroStart.Core.Search;

namespace ZeroStart.Core.Windows;

/// <summary>
/// Comandos de gestión de la ventana objetivo (la que tenía el foco antes de abrir el launcher). Prefijo "&gt;" y
/// búsqueda global, como <c>SystemCommandsProvider</c>.
/// </summary>
public sealed class WindowCommandsProvider : ISearchProvider
{
    public static string SectionName => L.T("Comandos", "Commands");
    public const int GlobalResults = 5;
    public const int PrefixedResults = 50;

    private const float GlobalMinScore = 0.45f;
    private readonly ShortcutMap _map;

    private sealed record Item(WindowCommand Command, PreparedText[] Prepared);

    private readonly IWindowService _windows;
    private readonly Func<nint> _target;
    private readonly Item[] _items;

    /// <param name="windows">Servicio nativo de ventanas.</param>
    /// <param name="target">HWND de la ventana objetivo (0 = ninguna). En la app es PreviousWindowTracker.Hwnd.</param>
    public WindowCommandsProvider(IWindowService windows, Func<nint> target, ShortcutMap? map = null)
    {
        _windows = windows;
        _target = target;
        _map = map ?? ShortcutMap.Default;
        _items = WindowCommandCatalog.All
            .Select(c => new Item(c, [PreparedText.Create(c.Title), .. c.Aliases.Select(PreparedText.Create)])).ToArray();
    }

    public string Id => "windowcmds";
    public IReadOnlyList<string> Prefixes => _map.Prefixes(ShortcutIds.PrefixCommands);
    public bool ParticipatesInGlobalSearch => true;
    public double Weight => 0.9;
    public int MaxResults => GlobalResults;
    public int MaxResultsFor(Query q) => q.Prefix is null ? GlobalResults : PrefixedResults;
    public bool IsFallback => false;

    public ValueTask<IReadOnlyList<SearchResult>> QueryAsync(Query q, CancellationToken ct)
    {
        bool prefixed = q.Prefix is not null;
        string nq = FuzzyMatcher.NormalizeQuery(q.Text);
        if (nq.Length == 0 && !prefixed) return ValueTask.FromResult<IReadOnlyList<SearchResult>>([]);

        string subtitle = Subtitle();
        var list = new List<SearchResult>();
        if (nq.Length == 0)
        {
            var sorted = _items.OrderBy(i => i.Command.Title, StringComparer.Create(L.Culture, true)).ToList();
            for (int i = 0; i < sorted.Count; i++) list.Add(ToResult(sorted[i].Command, subtitle, 0.9 - i * 0.001));
            return ValueTask.FromResult<IReadOnlyList<SearchResult>>(list);
        }

        float min = prefixed ? 0.01f : GlobalMinScore;
        foreach (var item in _items)
        {
            float best = 0;
            foreach (var p in item.Prepared)
            {
                float s = FuzzyMatcher.Score(nq, p);
                if (s > best) best = s;
            }
            if (best >= min) list.Add(ToResult(item.Command, subtitle, best));
        }
        list.Sort((a, b) => b.Score.CompareTo(a.Score));
        return ValueTask.FromResult<IReadOnlyList<SearchResult>>(list);
    }

    private string Subtitle()
    {
        nint h = _target();
        if (h != 0 && _windows.IsAlive(h))
        {
            string? title = _windows.GetTitle(h);
            if (!string.IsNullOrWhiteSpace(title)) return L.T("Ventana: ", "Window: ") + title;
        }
        return L.T("Ventana anterior", "Previous window");
    }

    private SearchResult ToResult(WindowCommand c, string subtitle, double score) =>
        new("cmd:" + c.Id, c.Title, subtitle, IconRef.FromGlyph(c.Glyph), SectionName, score,
        [
            new ResultAction(L.T("Aplicar", "Apply"), new Shortcut(false, false, false, "Enter"), _ => Task.Run(() => Run(c))),
        ]);

    private void Run(WindowCommand c)
    {
        nint h = _target();
        if (h == 0 || !_windows.IsAlive(h)) return;
        c.Run(_windows, h);
    }
}
