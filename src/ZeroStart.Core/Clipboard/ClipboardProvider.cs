using ZeroStart.Core.Localization;
using ZeroStart.Core.Shortcuts;
using ZeroStart.Core.Search;

namespace ZeroStart.Core.Clipboard;

/// <summary>
/// Historial del portapapeles. Con "cb ": las 50 más recientes (fijadas primero) o hasta 50 coincidencias.
/// Sin prefijo: hasta 3 coincidencias y solo con 3 o más caracteres.
/// </summary>
public sealed class ClipboardProvider : ISearchProvider
{
    public static string SectionName => L.T("Portapapeles", "Clipboard");
    public const string IdPrefix = "clip:";
    public const int PrefixedResults = 50;
    public const int GlobalResults = 3;
    public const int MinGlobalLength = 3;
    public const int TitleMaxLength = 80;

    private readonly ShortcutMap _map;

    private readonly ClipboardStore _store;
    private readonly IPasteService _paste;
    private readonly Func<DateTimeOffset> _clock;

    public ClipboardProvider(ClipboardStore store, IPasteService paste, Func<DateTimeOffset>? clock = null, ShortcutMap? map = null)
    {
        _store = store;
        _paste = paste;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        _map = map ?? ShortcutMap.Default;
    }

    public string Id => "clipboard";
    public IReadOnlyList<string> Prefixes => _map.Prefixes(ShortcutIds.PrefixClipboard);
    public bool ParticipatesInGlobalSearch => true;
    public double Weight => 0.6;
    public int MaxResults => GlobalResults;
    public int MaxResultsFor(Query q) => q.Prefix is null ? GlobalResults : PrefixedResults;
    public bool IsFallback => false;

    public ValueTask<IReadOnlyList<SearchResult>> QueryAsync(Query q, CancellationToken ct)
    {
        if (ct.IsCancellationRequested) return Empty();
        if (q.Prefix is null && q.Text.Length < MinGlobalLength) return Empty();
        return new ValueTask<IReadOnlyList<SearchResult>>(Task.Run(() => Search(q), ct));
    }

    private static ValueTask<IReadOnlyList<SearchResult>> Empty() => new(Array.Empty<SearchResult>());

    internal IReadOnlyList<SearchResult> Search(Query q)
    {
        bool prefixed = q.Prefix is not null;
        int limit = prefixed ? PrefixedResults : GlobalResults;
        var entries = _store.Search(q.Text, limit);
        var now = _clock();
        var results = new List<SearchResult>(entries.Count);
        double top = prefixed ? 1.0 : 0.5;
        for (int i = 0; i < entries.Count; i++)
            results.Add(ToResult(entries[i], top - i * 0.001, now));
        return results;
    }

    public SearchResult ToResult(ClipboardEntry e, double score, DateTimeOffset now)
    {
        string when = RelativeTime.Format(e.LastUsedUtc, now);
        string? app = DisplayApp(e.SourceApp);
        return new SearchResult(
            IdPrefix + e.Id,
            TitleFor(e),
            app is null ? when : app + " · " + when,
            IconRef.FromGlyph(GlyphFor(e.Kind)),
            SectionName,
            score,
            [
                new ResultAction(L.T("Pegar", "Paste"), new Shortcut(false, false, false, "Enter"), _ => PasteAsync(e)),
                new ResultAction(L.T("Copiar", "Copy"), _map.For(ShortcutIds.LauncherSecondary), _ => CopyAsync(e)),
                new ResultAction(e.Pinned ? L.T("Desfijar", "Unpin") : L.T("Fijar", "Pin"), _map.For(ShortcutIds.ClipboardPin),
                    _ => { _store.SetPinned(e.Id, !e.Pinned); return Task.CompletedTask; }),
                new ResultAction(L.T("Eliminar", "Delete"), _map.For(ShortcutIds.ClipboardDelete),
                    _ => { _store.Delete(e.Id); return Task.CompletedTask; }, Destructive: true),
            ])
        {
            Preview = PreviewFor(e, app, when),
        };
    }

    private Task PasteAsync(ClipboardEntry e)
    {
        _store.MarkUsed(e.Id);
        return e.Kind switch
        {
            ClipboardKind.Text => _paste.PasteTextAsync(e.Text ?? ""),
            ClipboardKind.Image when e.ImagePath is { } p => _paste.PasteImageAsync(p),
            ClipboardKind.Files => _paste.PasteFilesAsync(e.Files),
            _ => Task.CompletedTask,
        };
    }

    private Task CopyAsync(ClipboardEntry e)
    {
        _store.MarkUsed(e.Id);
        return _paste.CopyAsync(e);
    }

    internal static string GlyphFor(ClipboardKind k) => k switch
    {
        ClipboardKind.Image => "",
        ClipboardKind.Files => "",
        _ => "",
    };

    internal static string TitleFor(ClipboardEntry e)
    {
        switch (e.Kind)
        {
            case ClipboardKind.Image:
                return L.T($"Imagen {e.Width}×{e.Height}", $"Image {e.Width}×{e.Height}");
            case ClipboardKind.Files:
                return e.Files.Count == 1 ? FileName(e.Files[0]) : L.T($"{e.Files.Count} archivos", $"{e.Files.Count} files");
            default:
                foreach (var raw in (e.Text ?? "").Split('\n'))
                {
                    string line = raw.Trim();
                    if (line.Length == 0) continue;
                    return line.Length <= TitleMaxLength ? line : line[..(TitleMaxLength - 1)] + "…";
                }
                return "";
        }
    }

    private static string FileName(string path)
    {
        string t = path.TrimEnd((char)92, '/');
        int i = t.LastIndexOfAny([(char)92, '/']);
        string n = i >= 0 ? t[(i + 1)..] : t;
        return n.Length > 0 ? n : path;
    }

    private static string? DisplayApp(string? exe)
    {
        if (string.IsNullOrWhiteSpace(exe)) return null;
        return exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? exe[..^4] : exe;
    }

    private static ResultPreview PreviewFor(ClipboardEntry e, string? app, string when)
    {
        var meta = new List<string>(3);
        if (app is not null) meta.Add(L.T("Copiado de ", "Copied from ") + app);
        meta.Add(when);
        switch (e.Kind)
        {
            case ClipboardKind.Image:
                meta.Add($"{e.Width}×{e.Height} px");
                return new ResultPreview(null, e.ImagePath, null, meta);
            case ClipboardKind.Files:
                meta.Add(e.Files.Count == 1 ? L.T("1 archivo", "1 file") : L.T($"{e.Files.Count} archivos", $"{e.Files.Count} files"));
                return new ResultPreview(null, null, e.Files, meta);
            default:
                int n = e.Text?.Length ?? 0;
                meta.Add(n == 1 ? L.T("1 carácter", "1 character") : L.T($"{n} caracteres", $"{n} characters"));
                return new ResultPreview(e.Text, null, null, meta);
        }
    }
}
