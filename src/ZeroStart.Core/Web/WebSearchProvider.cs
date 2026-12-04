using ZeroStart.Core.Localization;
using ZeroStart.Core.Shortcuts;
using System.Diagnostics;
using ZeroStart.Core.Clipboard;
using ZeroStart.Core.Search;
using ZeroStart.Core.Settings;

namespace ZeroStart.Core.Web;

/// <summary>Fallback: "Buscar «texto» en {motor por defecto}". Los motores con keyword los resuelve <see cref="QuicklinksProvider"/>.</summary>
public sealed class WebSearchProvider : ISearchProvider
{
    public const string SectionName = "Web";

    private readonly SettingsStore _settings;
    private readonly IClipboardWriter _clipboard;
    private readonly ShortcutMap _map;
    private readonly Action<ProcessStartInfo> _start;

    public WebSearchProvider(SettingsStore settings, IClipboardWriter clipboard, Action<ProcessStartInfo>? startProcess = null, ShortcutMap? map = null)
    {
        _settings = settings;
        _clipboard = clipboard;
        _map = map ?? ShortcutMap.Default;
        _start = startProcess ?? (psi => Process.Start(psi)?.Dispose());
    }

    public string Id => "web";
    public IReadOnlyList<string> Prefixes => [];
    public bool ParticipatesInGlobalSearch => true;
    public double Weight => 0.5;
    public int MaxResults => 2;
    public bool IsFallback => true;

    public ValueTask<IReadOnlyList<SearchResult>> QueryAsync(Query q, CancellationToken ct)
    {
        string text = q.Text;
        if (string.IsNullOrWhiteSpace(text)) return ValueTask.FromResult<IReadOnlyList<SearchResult>>([]);

        var web = _settings.Current.Web;
        WebEngine? engine = web.Engines.FirstOrDefault(e => string.Equals(e.Name, web.DefaultEngine, StringComparison.OrdinalIgnoreCase))
                            ?? web.Engines.FirstOrDefault();
        string? url = engine is null ? null : WebUrl.Build(engine.UrlTemplate, text);
        if (engine is null || url is null) return ValueTask.FromResult<IReadOnlyList<SearchResult>>([]);

        var result = WebResults.Create("web:" + engine.Name + ":" + text, L.T($"Buscar «{text}» en {engine.Name}", $"Search “{text}” on {engine.Name}"),
            WebUrl.Host(url), SectionName, 0.3, url, _clipboard, _start, _map);
        return ValueTask.FromResult<IReadOnlyList<SearchResult>>([result]);
    }
}

internal static class WebResults
{
    public const string Glyph = "\uE774";

    public static SearchResult Create(string id, string title, string subtitle, string section, double score, string url,
        IClipboardWriter clipboard, Action<ProcessStartInfo> start, ShortcutMap map) =>
        new(id, title, subtitle, IconRef.FromGlyph(Glyph), section, score,
        [
            new ResultAction(L.T("Abrir en el navegador", "Open in browser"), new Shortcut(false, false, false, "Enter"),
                _ => { start(new ProcessStartInfo(url) { UseShellExecute = true }); return Task.CompletedTask; }),
            new ResultAction(L.T("Copiar URL", "Copy URL"), map.For(ShortcutIds.CopyExtra), _ => clipboard.SetTextAsync(url)),
        ]);
}
