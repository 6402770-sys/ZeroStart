using System.Diagnostics;
using FluentAssertions;
using ZeroStart.Core.Clipboard;
using ZeroStart.Core.Search;
using ZeroStart.Core.Settings;
using ZeroStart.Core.Web;

namespace ZeroStart.Core.Tests.Web;

public sealed class WebProvidersTests : IDisposable
{
    private sealed class Clip : IClipboardWriter
    {
        public string? Text;
        public Task SetTextAsync(string text) { Text = text; return Task.CompletedTask; }
    }

    private readonly string _dir = Directory.CreateTempSubdirectory("zs-web-").FullName;
    private readonly SettingsStore _store;
    private readonly Clip _clip = new();
    private readonly List<ProcessStartInfo> _started = [];

    public WebProvidersTests() => _store = new SettingsStore(Path.Combine(_dir, "settings.json"));

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private WebSearchProvider Web() => new(_store, _clip, psi => _started.Add(psi));
    private QuicklinksProvider Links() => new(_store, _clip, psi => _started.Add(psi));
    private static Query Q(string t) => new(t, t);

    [Fact]
    public void Metadata()
    {
        var w = Web();
        (w.Id, w.IsFallback, w.Weight, w.MaxResults, w.ParticipatesInGlobalSearch).Should().Be(("web", true, 0.5, 2, true));
        var l = Links();
        (l.Id, l.IsFallback, l.Weight, l.MaxResults, l.ParticipatesInGlobalSearch).Should().Be(("quicklinks", false, 1.0, 3, true));
    }

    [Fact]
    public async Task Fallback_encodes_text_and_uses_default_engine()
    {
        var r = (await Web().QueryAsync(Q("c# & .net"), default)).Single();
        r.Title.Should().Be("Buscar «c# & .net» en Google");
        r.Score.Should().Be(0.3);
        r.Section.Should().Be("Web");
        await r.Actions[0].Execute(new ActionContext());
        _started.Single().FileName.Should().Be("https://www.google.com/search?q=c%23%20%26%20.net");
        _started.Single().UseShellExecute.Should().BeTrue();
        await r.Actions[1].Execute(new ActionContext());
        _clip.Text.Should().Be("https://www.google.com/search?q=c%23%20%26%20.net");
        r.Actions[1].Shortcut.Should().Be(new Shortcut(true, true, false, "C"));
    }

    [Fact]
    public async Task Fallback_empty_text_returns_nothing()
    {
        (await Web().QueryAsync(Q(""), default)).Should().BeEmpty();
    }

    [Fact]
    public async Task Fallback_follows_settings_change_and_rejects_bad_scheme()
    {
        _store.Update(s => s with { Web = new WebSettings { DefaultEngine = "DuckDuckGo" } });
        (await Web().QueryAsync(Q("x"), default)).Single().Title.Should().Be("Buscar «x» en DuckDuckGo");

        _store.Update(s => s with { Web = new WebSettings { DefaultEngine = "Evil", Engines = [new("Evil", "javascript:alert('{query}')")] } });
        (await Web().QueryAsync(Q("x"), default)).Should().BeEmpty();
        _store.Update(s => s with { Web = new WebSettings { DefaultEngine = "F", Engines = [new("F", "file:///c:/{query}")] } });
        (await Web().QueryAsync(Q("x"), default)).Should().BeEmpty();
    }

    [Fact]
    public async Task Keyword_routes_to_engine()
    {
        var r = (await Links().QueryAsync(Q("yt gatos"), default)).Single();
        r.Title.Should().Be("Buscar «gatos» en YouTube");
        r.Score.Should().Be(0.97);
        r.Section.Should().Be("Quicklinks");
        await r.Actions[0].Execute(new ActionContext());
        _started.Single().FileName.Should().Be("https://www.youtube.com/results?search_query=gatos");

        var gh = (await Links().QueryAsync(Q("GH zerostart app"), default)).Single();
        await gh.Actions[0].Execute(new ActionContext());
        _started[1].FileName.Should().Be("https://github.com/search?q=zerostart%20app");
    }

    [Fact]
    public async Task Quicklink_without_args_opens_base_url()
    {
        _store.Update(s => s with { Quicklinks = [new Quicklink("Mi Blog", "blog", "https://blog.example.com/search?q={query}")] });
        var r = (await Links().QueryAsync(Q("mi blog"), default)).First();
        r.Title.Should().Be("Mi Blog");
        await r.Actions[0].Execute(new ActionContext());
        _started.Single().FileName.Should().Be("https://blog.example.com/");
    }

    [Fact]
    public async Task Engine_name_without_args_opens_site_root()
    {
        var r = (await Links().QueryAsync(Q("youtube"), default)).First();
        r.Title.Should().Be("YouTube");
        await r.Actions[0].Execute(new ActionContext());
        _started.Single().FileName.Should().Be("https://www.youtube.com/");
    }

    [Fact]
    public async Task Static_quicklink_with_keyword_and_args_opens_url()
    {
        _store.Update(s => s with { Quicklinks = [new Quicklink("Docs", "docs", "https://docs.example.com/home")] });
        var r = (await Links().QueryAsync(Q("docs foo"), default)).Single();
        r.Title.Should().Be("Abrir Docs");
        await r.Actions[0].Execute(new ActionContext());
        _started.Single().FileName.Should().Be("https://docs.example.com/home");
    }

    [Fact]
    public async Task Invalid_quicklink_templates_are_rejected()
    {
        _store.Update(s => s with
        {
            Web = new WebSettings { Engines = [] },
            Quicklinks =
            [
                new Quicklink("Bad JS", "bj", "javascript:alert(1)//{query}"),
                new Quicklink("Bad File", "bf", "file:///c:/{query}"),
                new Quicklink("Bad Cmd", "bc", "calc.exe"),
            ],
        });
        (await Links().QueryAsync(Q("bj hola"), default)).Should().BeEmpty();
        (await Links().QueryAsync(Q("bf hola"), default)).Should().BeEmpty();
        (await Links().QueryAsync(Q("bad"), default)).Should().BeEmpty();
        (await Links().QueryAsync(Q("calc"), default)).Should().BeEmpty();
    }

    [Theory]
    [InlineData("https://a.com/?q={query}", "a b", "https://a.com/?q=a%20b")]
    [InlineData("javascript:alert(1)", "x", null)]
    [InlineData("file:///c:/x", "x", null)]
    [InlineData("ftp://a.com/{query}", "x", null)]
    [InlineData("", "x", null)]
    public void WebUrl_build(string template, string query, string? expected) =>
        WebUrl.Build(template, query).Should().Be(expected);
}
