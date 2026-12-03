using FluentAssertions;
using ZeroStart.Core.Search;
using ZeroStart.Core.Windows;

namespace ZeroStart.Core.Tests.Windows;

public sealed class WindowProvidersTests
{
    private sealed class FakeWindows : IWindowService
    {
        public List<WindowInfo> Windows { get; set; } = [];
        public HashSet<nint> Dead { get; } = [];
        public int EnumerateCalls;
        public List<string> Calls { get; } = [];
        public IReadOnlyList<WindowInfo> Enumerate() { EnumerateCalls++; return Windows.ToList(); }
        public bool IsAlive(nint h) => !Dead.Contains(h);
        public string? GetTitle(nint h) => Windows.FirstOrDefault(w => w.Hwnd == h)?.Title;
        public void Apply(nint h, WindowLayout l) => Calls.Add($"apply:{l}:{h}");
        public void Maximize(nint h) => Calls.Add($"max:{h}");
        public void Minimize(nint h) => Calls.Add($"min:{h}");
        public void Restore(nint h) => Calls.Add($"restore:{h}");
        public void ToggleTopmost(nint h) => Calls.Add($"top:{h}");
        public void MoveToNextMonitor(nint h) => Calls.Add($"next:{h}");
        public void Close(nint h) => Calls.Add($"close:{h}");
        public void Activate(nint h) => Calls.Add($"activate:{h}");
    }

    private readonly FakeWindows _svc = new();
    private long _now = 10_000;

    private static WindowInfo W(int h, string title, string app, string? exe = "C:\\x\\a.exe") => new(h, title, 1, exe, app);
    private WindowsProvider Provider() => new(_svc, () => _now);
    private static Query Global(string t) => new(t, t);
    private static Query Prefixed(string t) => new("w " + t, t, SearchPrefixes.Windows);

    [Fact]
    public async Task Metadata()
    {
        var p = Provider();
        p.Prefixes.Should().Equal("w ");
        p.ParticipatesInGlobalSearch.Should().BeTrue();
        p.MaxResultsFor(Global("x")).Should().Be(3);
        p.MaxResultsFor(Prefixed("x")).Should().Be(30);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task PrefixEmpty_ListsAllInZOrderUpTo30()
    {
        _svc.Windows = Enumerable.Range(1, 40).Select(i => W(i, "Win " + i, "App")).ToList();
        var r = await Provider().QueryAsync(Prefixed(""), default);
        r.Should().HaveCount(30);
        r.Select(x => x.Title).Should().Equal(Enumerable.Range(1, 30).Select(i => "Win " + i));
        r.Should().OnlyContain(x => x.Section == "Ventanas");
        r.Select(x => x.Score).Should().BeInDescendingOrder();
    }

    [Fact]
    public async Task Global_NeedsTwoCharsAndMax3()
    {
        _svc.Windows = Enumerable.Range(1, 6).Select(i => W(i, "Notas " + i, "Bloc de notas")).ToList();
        (await Provider().QueryAsync(Global("n"), default)).Should().BeEmpty();
        (await Provider().QueryAsync(Global(""), default)).Should().BeEmpty();
        (await Provider().QueryAsync(Global("notas"), default)).Should().HaveCount(3);
    }

    [Fact]
    public async Task Fuzzy_MatchesTitleAndAppName()
    {
        _svc.Windows = [W(1, "Documento 1", "Word"), W(2, "Inbox", "Outlook"), W(3, "ZeroStart repo", "Visual Studio Code")];
        var byApp = await Provider().QueryAsync(Prefixed("outlook"), default);
        byApp.Select(x => x.Title).Should().Contain("Inbox");
        byApp.First().Title.Should().Be("Inbox");
        var byTitle = await Provider().QueryAsync(Global("zerostart"), default);
        byTitle.Should().ContainSingle().Which.Id.Should().Be("win:3");
    }

    [Fact]
    public async Task Result_Shape_TitleSubtitleIconAndActions()
    {
        _svc.Windows = [W(7, "Mi nota", "Bloc de notas", "C:\\Windows\\notepad.exe"), W(8, "Sin exe", "", null)];
        var r = await Provider().QueryAsync(Prefixed(""), default);
        r[0].Title.Should().Be("Mi nota");
        r[0].Subtitle.Should().Be("Bloc de notas");
        r[0].Icon.Should().Be(IconRef.FromPath("C:\\Windows\\notepad.exe"));
        r[1].Icon.Should().Be(IconRef.FromGlyph("\uE737"));
        r[0].Actions.Select(a => a.Title).Should().Equal("Cambiar a ventana", "Maximizar", "Cerrar ventana");
        r[0].Actions[0].Shortcut.Should().Be(new Shortcut(false, false, false, "Enter"));
        r[0].Actions[1].Shortcut.Should().Be(new Shortcut(true, false, false, "Enter"));
        r[0].Actions[2].Shortcut.Should().Be(new Shortcut(true, false, false, "W"));
    }

    [Fact]
    public async Task Actions_CallService()
    {
        _svc.Windows = [W(7, "Mi nota", "Bloc")];
        var r = (await Provider().QueryAsync(Prefixed(""), default))[0];
        await r.Actions[0].Execute(new ActionContext());
        await r.Actions[1].Execute(new ActionContext());
        await r.Actions[2].Execute(new ActionContext());
        _svc.Calls.Should().Equal("activate:7", "activate:7", "max:7", "close:7");
    }

    [Fact]
    public async Task Snapshot_CachedFor1500ms_AndInvalidatedByClose()
    {
        _svc.Windows = [W(1, "Uno", "A")];
        var p = Provider();
        await p.QueryAsync(Prefixed(""), default);
        _now += 1499;
        await p.QueryAsync(Prefixed(""), default);
        _svc.EnumerateCalls.Should().Be(1);
        _now += 1;
        await p.QueryAsync(Prefixed(""), default);
        _svc.EnumerateCalls.Should().Be(2);

        var r = (await p.QueryAsync(Prefixed(""), default))[0];
        await r.Actions[2].Execute(new ActionContext());
        await p.QueryAsync(Prefixed(""), default);
        _svc.EnumerateCalls.Should().Be(3);
    }

    // --- comandos ---

    private nint _target = 42;
    private WindowCommandsProvider Cmds() => new(_svc, () => _target);

    [Fact]
    public async Task Commands_Metadata_AndAllIds()
    {
        var p = Cmds();
        p.Prefixes.Should().Equal(">");
        p.MaxResultsFor(Global("x")).Should().Be(5);
        p.MaxResultsFor(Prefixed("")).Should().Be(50);
        var r = await p.QueryAsync(Prefixed(""), default);
        r.Select(x => x.Id).Should().BeEquivalentTo(new[]
        {
            "window.left-half", "window.right-half", "window.top-half", "window.bottom-half", "window.left-third",
            "window.center-third", "window.right-third", "window.left-two-thirds", "window.right-two-thirds",
            "window.maximize", "window.center", "window.restore", "window.minimize", "window.next-monitor", "window.topmost",
        }.Select(i => "cmd:" + i));
        r.Should().OnlyContain(x => x.Section == "Comandos" && x.Actions.Count == 1);
    }

    [Theory]
    [InlineData("left half", "cmd:window.left-half")]
    [InlineData("maximize", "cmd:window.maximize")]
    [InlineData("next display", "cmd:window.next-monitor")]
    [InlineData("always on top", "cmd:window.topmost")]
    [InlineData("mitad izq", "cmd:window.left-half")]
    [InlineData("tercio central", "cmd:window.center-third")]
    [InlineData("dos tercios derecha", "cmd:window.right-two-thirds")]
    public async Task Commands_FindByTitleOrAlias(string text, string expectedFirst)
    {
        var r = await Cmds().QueryAsync(Global(text), default);
        r.Should().NotBeEmpty();
        r[0].Id.Should().Be(expectedFirst);
    }

    [Fact]
    public async Task Commands_GlobalEmptyReturnsNothing()
        => (await Cmds().QueryAsync(Global(""), default)).Should().BeEmpty();

    [Fact]
    public async Task Commands_SubtitleUsesTargetTitle_AndRunActsOnTarget()
    {
        _svc.Windows = [W(42, "Informe.docx - Word", "Word")];
        var r = await Cmds().QueryAsync(Global("left half"), default);
        r[0].Subtitle.Should().Be("Ventana: Informe.docx - Word");
        r[0].Title.Should().Be("Mitad izquierda");
        await r[0].Actions[0].Execute(new ActionContext());
        _svc.Calls.Should().Equal("apply:LeftHalf:42");
    }

    [Fact]
    public async Task Commands_DeadOrMissingTarget_DoesNothing()
    {
        var r = await Cmds().QueryAsync(Global("maximize"), default);
        _svc.Dead.Add(42);
        await r[0].Actions[0].Execute(new ActionContext());
        _target = 0;
        await r[0].Actions[0].Execute(new ActionContext());
        _svc.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Commands_EachCommandCallsExpectedOperation()
    {
        var all = await Cmds().QueryAsync(Prefixed(""), default);
        foreach (var x in all) await x.Actions[0].Execute(new ActionContext());
        _svc.Calls.Should().HaveCount(15);
        _svc.Calls.Should().Contain(["max:42", "min:42", "restore:42", "top:42", "next:42", "apply:Center:42", "apply:RightTwoThirds:42"]);
    }

    [Fact]
    public void Catalog_IdsUnique_AndAllHaveGlyph()
    {
        WindowCommandCatalog.All.Select(c => c.Id).Should().OnlyHaveUniqueItems();
        WindowCommandCatalog.All.Should().OnlyContain(c => c.Glyph.Length == 1 && c.Aliases.Length > 0);
        WindowCommandCatalog.Find("window.topmost").Should().NotBeNull();
        WindowCommandCatalog.Find("nope").Should().BeNull();
    }
}
