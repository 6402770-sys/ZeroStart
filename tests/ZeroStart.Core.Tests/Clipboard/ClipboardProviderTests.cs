using FluentAssertions;
using ZeroStart.Core.Clipboard;
using ZeroStart.Core.Search;

namespace ZeroStart.Core.Tests.Clipboard;

public sealed class ClipboardProviderTests : ClipboardTestBase
{
    private sealed class FakePaste : IPasteService
    {
        public List<string> Calls { get; } = [];
        public Task PasteTextAsync(string text, bool restoreOriginal = false) { Calls.Add("text:" + text); return Task.CompletedTask; }
        public Task PasteTextToForegroundAsync(string text, bool restoreOriginal = false, Action? beforePaste = null) { Calls.Add("fg:" + text); return Task.CompletedTask; }
        public Task PasteImageAsync(string pngPath, bool restoreOriginal = false) { Calls.Add("image"); return Task.CompletedTask; }
        public Task PasteFilesAsync(IReadOnlyList<string> paths, bool restoreOriginal = false) { Calls.Add("files:" + paths.Count); return Task.CompletedTask; }
        public Task CopyAsync(ClipboardEntry entry) { Calls.Add("copy:" + entry.Id); return Task.CompletedTask; }
    }

    private readonly FakePaste _paste = new();

    private ClipboardProvider Provider() => new(Store, _paste, () => Now);
    private static Query Global(string t) => new(t, t);
    private static Query Prefixed(string t) => new("cb " + t, t, SearchPrefixes.Clipboard);
    private async Task<IReadOnlyList<SearchResult>> Run(Query q) => await Provider().QueryAsync(q, CancellationToken.None);

    [Fact]
    public void Metadata()
    {
        var p = Provider();
        p.Id.Should().Be("clipboard");
        p.Prefixes.Should().Equal("cb ");
        p.ParticipatesInGlobalSearch.Should().BeTrue();
        p.IsFallback.Should().BeFalse();
        p.MaxResultsFor(Global("abc")).Should().Be(3);
        p.MaxResultsFor(Prefixed("")).Should().Be(50);
    }

    [Fact]
    public async Task Prefixed_Empty_Returns50Latest()
    {
        for (int i = 0; i < 60; i++) AddText("item " + i);
        var r = await Run(Prefixed(""));
        r.Should().HaveCount(50);
        r[0].Title.Should().Be("item 59");
        r.Select(x => x.Score).Should().BeInDescendingOrder();
    }

    [Fact]
    public async Task Prefixed_WithText_UpTo50Matches()
    {
        for (int i = 0; i < 60; i++) AddText("foo " + i);
        AddText("bar");
        (await Run(Prefixed("FOO"))).Should().HaveCount(50);
        (await Run(Prefixed("bar"))).Should().ContainSingle();
    }

    [Fact]
    public async Task Global_RequiresThreeChars_AndCapsAtThree()
    {
        for (int i = 0; i < 6; i++) AddText("hola " + i);
        (await Run(Global("ho"))).Should().BeEmpty();
        (await Run(Global(""))).Should().BeEmpty();
        (await Run(Global("hol"))).Should().HaveCount(3);
    }

    [Fact]
    public void Titles()
    {
        string P(string s) => Path.Combine("C:", "d", s);
        var p = Provider();
        string T(ClipboardEntry e) => p.ToResult(e, 1, Now).Title;

        T(AddText("\n  \n  primera linea  \nsegunda")).Should().Be("primera linea");
        string t = T(AddText(new string('x', 200)));
        t.Should().HaveLength(80).And.EndWith("…");
        T(AddText(new string('y', 80))).Should().HaveLength(80).And.NotContain("…");
        T(AddImage("i1", 1920, 1080)).Should().Be("Imagen 1920×1080");
        T(Store.Add(NewClipboardEntry.ForFiles([P("a.txt")], "f1", null))).Should().Be("a.txt");
        T(Store.Add(NewClipboardEntry.ForFiles([P("a.txt"), P("b.txt")], "f2", null))).Should().Be("2 archivos");
    }

    [Fact]
    public void Result_SubtitleIconPreviewAndActionOrder()
    {
        var e = AddText("hola", "chrome.exe");
        Now = Now.AddMinutes(5);
        var r = Provider().ToResult(Store.Search("", 1)[0], 1, Now);

        r.Section.Should().Be("Portapapeles");
        r.Subtitle.Should().Be("chrome · hace 5 min");
        r.Icon.Should().Be(IconRef.FromGlyph("E8C8"));
        r.Preview!.Text.Should().Be("hola");
        r.Preview.Meta.Should().Equal("Copiado de chrome", "hace 5 min", "4 caracteres");
        r.Actions.Select(a => a.Title).Should().Equal("Pegar", "Copiar", "Fijar", "Eliminar");
        r.Actions[0].Shortcut.Should().Be(new Shortcut(false, false, false, "Enter"));
        r.Actions[1].Shortcut.Should().Be(new Shortcut(true, false, false, "Enter"));
        r.Actions[2].Shortcut.Should().Be(new Shortcut(true, true, false, "P"));
        r.Actions[3].Shortcut.Should().Be(new Shortcut(true, false, false, "Backspace"));
        r.Actions[3].Destructive.Should().BeTrue();
        r.Actions.Take(3).Should().OnlyContain(a => !a.Destructive);
        e.Id.Should().Be(Store.Search("", 1)[0].Id);

        Provider().ToResult(Store.Search("", 1)[0] with { Pinned = true }, 1, Now).Actions[2].Title.Should().Be("Desfijar");
        AddImage("im", 30, 40);
        Provider().ToResult(Store.Search("", 1)[0], 1, Now).Icon.Should().Be(IconRef.FromGlyph("EB9F"));
    }

    [Fact]
    public async Task Actions_PasteCopyPinDelete()
    {
        var e = AddText("contenido");
        var r = (await Run(Prefixed("")))[0];

        await r.Actions[0].Execute(new ActionContext());
        await r.Actions[1].Execute(new ActionContext());
        _paste.Calls.Should().Equal("text:contenido", "copy:" + e.Id);

        await r.Actions[2].Execute(new ActionContext());
        Store.Search("", 1)[0].Pinned.Should().BeTrue();

        await r.Actions[3].Execute(new ActionContext());
        Store.Search("", 10).Should().BeEmpty();
    }
}
