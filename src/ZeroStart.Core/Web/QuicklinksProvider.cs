using ZeroStart.Core.Localization;
using ZeroStart.Core.Shortcuts;
using System.Diagnostics;
using ZeroStart.Core.Clipboard;
using ZeroStart.Core.Search;
using ZeroStart.Core.Settings;

namespace ZeroStart.Core.Web;

/// <summary>Quicklinks del usuario y motores con keyword ("yt gatos"). No es fallback.</summary>
public sealed class QuicklinksProvider : ISearchProvider
{
    public const string SectionName = "Quicklinks";
    private const float MinScore = 0.4f;

    private readonly SettingsStore _settings;
    private readonly IClipboardWriter _clipboard;
    private readonly ShortcutMap _map;
    private readonly Action<ProcessStartInfo> _start;

    public QuicklinksProvider(SettingsStore settings, IClipboardWriter clipboard, Action<ProcessStartInfo>? startProcess = null, ShortcutMap? map = null)
    {
        _settings = settings;
        _clipboard = clipboard;
        _map = map ?? ShortcutMap.Default;
        _start = startProcess ?? (psi => Process.Start(psi)?.Dispose());
    }

    public string Id => "quicklinks";
    public IReadOnlyList<string> Prefixes => [];
    public bool ParticipatesInGlobalSearch => true;
    public double Weight => 1.0;
    public int MaxResults => 3;
    public bool IsFallback => false;

    private readonly record struct Entry(string Name, string Keyword, string Template);

    public ValueTask<IReadOnlyList<SearchResult>> QueryAsync(Query q, CancellationToken ct)
    {
        string text = q.Text;
        if (string.IsNullOrWhiteSpace(text)) return ValueTask.FromResult<IReadOnlyList<SearchResult>>([]);

        var s = _settings.Current;
        var entries = new List<Entry>();
        foreach (var l in s.Quicklinks) entries.Add(new Entry(l.Name, l.Keyword, l.UrlTemplate));
        foreach (var e in s.Web.Engines)
            if (!string.IsNullOrWhiteSpace(e.Keyword)) entries.Add(new Entry(e.Name, e.Keyword!, e.UrlTemplate));

        // "kw resto": keyword exacta + espacio + argumentos.
        int sp = text.IndexOf(' ');
        if (sp > 0)
        {
            string kw = text[..sp];
            string rest = text[(sp + 1)..].Trim();
            var hits = new List<SearchResult>();
            foreach (var e in entries)
            {
                if (!string.Equals(e.Keyword, kw, StringComparison.OrdinalIgnoreCase) || rest.Length == 0) continue;
                string? url = WebUrl.Build(e.Template, rest);
                if (url is null) continue;
                string title = WebUrl.HasPlaceholder(e.Template) ? L.T($"Buscar «{rest}» en {e.Name}", $"Search “{rest}” on {e.Name}") : L.T($"Abrir {e.Name}", $"Open {e.Name}");
                hits.Add(WebResults.Create($"quicklink:{e.Name}:{rest}", title, WebUrl.Host(url), SectionName, 0.97, url, _clipboard, _start, _map));
            }
            if (hits.Count > 0) return ValueTask.FromResult<IReadOnlyList<SearchResult>>(hits);
        }

        // Sin argumentos: coincidencia difusa con nombre o keyword → abre la URL base.
        string nq = FuzzyMatcher.NormalizeQuery(text);
        var results = new List<SearchResult>();
        foreach (var e in entries)
        {
            float score = Math.Max(
                FuzzyMatcher.Score(nq, PreparedText.Create(e.Name)),
                FuzzyMatcher.Score(nq, PreparedText.Create(e.Keyword)));
            if (score < MinScore) continue;
            string? url = WebUrl.BaseUrl(e.Template);
            if (url is null) continue;
            results.Add(WebResults.Create($"quicklink:{e.Name}", e.Name, WebUrl.Host(url), SectionName, score, url, _clipboard, _start, _map));
        }
        results.Sort((a, b) => b.Score.CompareTo(a.Score));
        return ValueTask.FromResult<IReadOnlyList<SearchResult>>(results);
    }
}
