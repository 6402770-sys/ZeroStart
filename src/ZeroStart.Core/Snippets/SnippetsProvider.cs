using ZeroStart.Core.Localization;
using ZeroStart.Core.Shortcuts;
using System.Globalization;
using ZeroStart.Core.Clipboard;
using ZeroStart.Core.Search;
using ZeroStart.Core.Settings;

namespace ZeroStart.Core.Snippets;

/// <summary>
/// Snippets del usuario. Con "!": todos (hasta 30) o los que coinciden (fuzzy sobre nombre y keyword).
/// Sin prefijo: hasta 3 coincidencias y solo con 2 o más caracteres. Pegar usa la ventana previa con
/// restoreOriginal (el portapapeles del usuario se restaura).
/// </summary>
public sealed class SnippetsProvider : ISearchProvider
{
    public const string SectionName = "Snippets";
    public const string IdPrefix = "snippet:";
    public const int PrefixedResults = 30;
    public const int GlobalResults = 3;
    public const int MinGlobalLength = 2;
    public const int SubtitleTextMax = 60;
    private const float MinScore = 0.4f;

    private readonly ShortcutMap _map;

    private readonly SettingsStore _settings;
    private readonly IPasteService _paste;
    private readonly IClipboardWriter _clipboard;
    private readonly Func<string?> _clipboardText;
    private readonly Func<DateTime> _now;
    private readonly CultureInfo _culture;

    /// <param name="clipboardText">Texto actual del portapapeles para <c>{clipboard}</c> (null/vacío si no hay).</param>
    public SnippetsProvider(SettingsStore settings, IPasteService paste, IClipboardWriter clipboard,
        Func<string?>? clipboardText = null, Func<DateTime>? now = null, CultureInfo? culture = null, ShortcutMap? map = null)
    {
        _settings = settings;
        _map = map ?? ShortcutMap.Default;
        _paste = paste;
        _clipboard = clipboard;
        _clipboardText = clipboardText ?? (() => null);
        _now = now ?? (() => DateTime.Now);
        _culture = culture ?? CultureInfo.CurrentCulture;
    }

    public string Id => "snippets";
    public IReadOnlyList<string> Prefixes => _map.Prefixes(ShortcutIds.PrefixSnippets);
    public bool ParticipatesInGlobalSearch => true;
    public double Weight => 0.8;
    public int MaxResults => GlobalResults;
    public int MaxResultsFor(Query q) => q.Prefix is null ? GlobalResults : PrefixedResults;
    public bool IsFallback => false;

    public ValueTask<IReadOnlyList<SearchResult>> QueryAsync(Query q, CancellationToken ct)
    {
        if (ct.IsCancellationRequested) return Empty();
        bool prefixed = q.Prefix is not null;
        if (!prefixed && q.Text.Length < MinGlobalLength) return Empty();

        var snippets = _settings.Current.Snippets;
        if (snippets.Count == 0) return Empty();

        var results = new List<SearchResult>();
        if (prefixed && q.Text.Length == 0)
        {
            for (int i = 0; i < snippets.Count && results.Count < PrefixedResults; i++)
                results.Add(ToResult(snippets[i], 1.0 - i * 0.001));
            return new ValueTask<IReadOnlyList<SearchResult>>(results);
        }

        string nq = FuzzyMatcher.NormalizeQuery(q.Text);
        foreach (var s in snippets)
        {
            float score = Math.Max(
                FuzzyMatcher.Score(nq, PreparedText.Create(s.Name)),
                FuzzyMatcher.Score(nq, PreparedText.Create(s.Keyword)));
            if (score < MinScore) continue;
            results.Add(ToResult(s, score));
        }
        results.Sort((a, b) => b.Score.CompareTo(a.Score));
        int limit = prefixed ? PrefixedResults : GlobalResults;
        if (results.Count > limit) results.RemoveRange(limit, results.Count - limit);
        return new ValueTask<IReadOnlyList<SearchResult>>(results);
    }

    private static ValueTask<IReadOnlyList<SearchResult>> Empty() => new(Array.Empty<SearchResult>());

    private SearchResult ToResult(Snippet s, double score) => new(
        IdPrefix + s.Keyword,
        s.Name,
        SubtitleFor(s),
        IconRef.FromGlyph(""),
        SectionName,
        score,
        [
            new ResultAction(L.T("Pegar", "Paste"), new Shortcut(false, false, false, "Enter"),
                _ => _paste.PasteTextAsync(Expand(s), restoreOriginal: true)),
            new ResultAction(L.T("Copiar", "Copy"), _map.For(ShortcutIds.LauncherSecondary),
                _ => _clipboard.SetTextAsync(Expand(s))),
        ]);

    private string Expand(Snippet s) => SnippetTemplate.Expand(s.Text, _now(), _culture, _clipboardText);

    public static string SubtitleFor(Snippet s)
    {
        string line = "";
        foreach (var raw in (s.Text ?? "").Split('\n'))
        {
            line = raw.Trim();
            if (line.Length > 0) break;
        }
        if (line.Length > SubtitleTextMax) line = line[..(SubtitleTextMax - 1)] + "…";
        return line.Length == 0 ? s.Keyword : s.Keyword + " · " + line;
    }
}
