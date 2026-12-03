using System.Globalization;
using FluentAssertions;
using ZeroStart.Core.Clipboard;
using ZeroStart.Core.Search;
using ZeroStart.Core.Settings;
using ZeroStart.Core.Snippets;

namespace ZeroStart.Core.Tests.Snippets;

public sealed class SnippetsProviderTests : IDisposable
{
    private sealed class FakePaste : IPasteService
    {
        public List<(string Text, bool Restore)> Pasted { get; } = [];
        public Task PasteTextAsync(string text, bool restoreOriginal = false) { Pasted.Add((text, restoreOriginal)); return Task.CompletedTask; }
        public Task PasteTextToForegroundAsync(string text, bool restoreOriginal = false, Action? beforePaste = null) => Task.CompletedTask;
        public Task PasteImageAsync(string pngPath, bool restoreOriginal = false) => Task.CompletedTask;
        public Task PasteFilesAsync(IReadOnlyList<string> paths, bool restoreOriginal = false) => Task.CompletedTask;
        public Task CopyAsync(ClipboardEntry entry) => Task.CompletedTask;
    }

    private sealed class FakeWriter : IClipboardWriter
    {
        public List<string> Set { get; } = [];
        public Task SetTextAsync(string text) { Set.Add(text); return Task.CompletedTask; }
    }

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "zs-snip-" + Guid.NewGuid().ToString("N"));
    private readonly FakePaste _paste = new();
    private readonly FakeWriter _writer = new();
    private readonly SettingsStore _store;

    public SnippetsProviderTests() => _store = new SettingsStore(Path.Combine(_dir, "settings.json"));

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private SnippetsProvider Provider(params Snippet[] snippets)
    {
        _store.Update(s => s with { Snippets = snippets });
        return new SnippetsProvider(_store, _paste, _writer, () => "CB", () => new DateTime(2026, 3, 7, 9, 5, 0),
            CultureInfo.GetCultureInfo("en-US"));
    }

    private static Query Global(string t) => new(t, t);
    private static Query Prefixed(string t) => new("!" + t, t, SearchPrefixes.Snippets);

    [Fact]
    public void Metadata()
    {
        var p = Provider();
        p.Prefixes.Should().Equal("!");
        p.ParticipatesInGlobalSearch.Should().BeTrue();
        p.IsFallback.Should().BeFalse();
        p.MaxResultsFor(Global("x")).Should().Be(3);
        p.MaxResultsFor(Prefixed("x")).Should().Be(30);
    }

    [Fact]
    public async Task PrefixEmpty_ListsAllUpTo30_InOrder()
    {
        var p = Provider(Enumerable.Range(1, 40).Select(i => new Snippet("Snip " + i, ";k" + i, "texto")).ToArray());
        var r = await p.QueryAsync(Prefixed(""), default);
        r.Should().HaveCount(30);
        r.Select(x => x.Title).Should().Equal(Enumerable.Range(1, 30).Select(i => "Snip " + i));
        r.Should().OnlyContain(x => x.Section == "Snippets");
        r.Select(x => x.Score).Should().BeInDescendingOrder();
    }

    [Fact]
    public async Task Global_NeedsTwoChars()
    {
        var p = Provider(new Snippet("Correo", ";mail", "a@b.c"));
        (await p.QueryAsync(Global("c"), default)).Should().BeEmpty();
        (await p.QueryAsync(Global("co"), default)).Should().HaveCount(1);
    }

    [Fact]
    public async Task Global_MaxThree()
    {
        var p = Provider(Enumerable.Range(1, 10).Select(i => new Snippet("Correo " + i, ";m" + i, "x")).ToArray());
        (await p.QueryAsync(Global("correo"), default)).Should().HaveCount(3);
    }

    [Fact]
    public async Task Fuzzy_MatchesNameAndKeyword()
    {
        var p = Provider(new Snippet("Firma", ";sig", "Saludos"), new Snippet("Otro", ";zzz", "x"));
        var byName = await p.QueryAsync(Prefixed("firma"), default);
        byName.Should().ContainSingle().Which.Title.Should().Be("Firma");
        var byKw = await p.QueryAsync(Prefixed("sig"), default);
        byKw.Should().ContainSingle().Which.Title.Should().Be("Firma");
        (await p.QueryAsync(Prefixed("qqqq"), default)).Should().BeEmpty();
    }

    [Fact]
    public async Task NoSnippets_Empty()
    {
        var p = Provider();
        (await p.QueryAsync(Prefixed(""), default)).Should().BeEmpty();
    }

    [Fact]
    public async Task TitleSubtitleIconAndActions()
    {
        var p = Provider(new Snippet("Correo", ";mail", "\n  hola@ejemplo.com  \nsegunda línea"));
        var r = (await p.QueryAsync(Prefixed(""), default)).Single();
        r.Title.Should().Be("Correo");
        r.Subtitle.Should().Be(";mail · hola@ejemplo.com");
        r.Icon.Should().Be(IconRef.FromGlyph("E70B"));
        r.Id.Should().Be("snippet:;mail");
        r.Actions.Select(a => a.Title).Should().Equal("Pegar", "Copiar");
        r.Actions[0].Shortcut!.Key.Should().Be("Enter");
        r.Actions[0].Shortcut!.Ctrl.Should().BeFalse();
        r.Actions[1].Shortcut!.Ctrl.Should().BeTrue();
        r.Actions.Should().OnlyContain(a => !a.Destructive);
    }

    [Fact]
    public void Subtitle_TruncatedTo60()
    {
        string s = SnippetsProvider.SubtitleFor(new Snippet("n", ";k", new string('x', 200)));
        s.Should().Be(";k · " + new string('x', 59) + "…");
        s[5..].Length.Should().Be(60);
    }

    [Fact]
    public async Task Paste_ExpandsAndRestoresOriginal()
    {
        var p = Provider(new Snippet("Hola", ";h", "hola {date} {time} {clipboard}"));
        var r = (await p.QueryAsync(Prefixed(""), default)).Single();
        await r.Actions[0].Execute(new ActionContext());
        _paste.Pasted.Should().Equal(("hola 3/7/2026 09:05 CB", true));
    }

    [Fact]
    public async Task Copy_UsesClipboardWriterWithExpandedText()
    {
        var p = Provider(new Snippet("Hola", ";h", "x {clipboard}"));
        var r = (await p.QueryAsync(Prefixed(""), default)).Single();
        await r.Actions[1].Execute(new ActionContext());
        _writer.Set.Should().Equal("x CB");
        _paste.Pasted.Should().BeEmpty();
    }
}
