using FluentAssertions;
using Microsoft.Data.Sqlite;
using ZeroStart.Core.Search;
using ZeroStart.Core.Storage;
using static ZeroStart.Core.Tests.Search.FakeProvider;

namespace ZeroStart.Core.Tests.Search;

public sealed class SearchEngineTests : IAsyncLifetime
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "zs-se-" + Guid.NewGuid().ToString("N"));
    private FrecencyStore _frecency = null!;

    public Task InitializeAsync()
    {
        _frecency = new FrecencyStore(new Database(Path.Combine(_dir, "t.db")));
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _frecency.DisposeAsync();
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_dir, true); } catch { }
    }

    private SearchEngine Engine(params ISearchProvider[] ps) => new(ps, _frecency);

    [Fact]
    public async Task EmptyQuery_ReturnsEmpty()
    {
        var p = Fixed("a", R("1", "Apps", 0.9));
        var res = await Engine(p).SearchAsync("   ", default);
        res.Sections.Should().BeEmpty();
        res.Items.Should().BeEmpty();
        p.Received.Should().BeEmpty();
    }

    [Fact]
    public async Task SectionsOrdered_CalcFirst_BestMatch_ThenByBestScore_FallbackLast()
    {
        var calc = Fixed("calc", R("c", SearchSections.Calculator, 1.0));
        var apps = Fixed("apps", R("a1", "Aplicaciones", 0.95), R("a2", "Aplicaciones", 0.4));
        var files = Fixed("files", R("f1", "Archivos", 0.6));
        var cmds = Fixed("cmds", R("k1", "Comandos", 0.5));
        var web = new FakeProvider("web", (_, _) => new([R("w1", "Web", 0.99)])) { IsFallback = true };

        var res = await Engine(web, files, cmds, apps, calc).SearchAsync("x", default);

        res.Sections.Select(s => s.Name).Should().Equal(
            SearchSections.Calculator, SearchSections.BestMatch, "Archivos", "Comandos", "Aplicaciones", "Web");
        res.Sections[1].Items.Select(r => r.Id).Should().Equal("a1");
        res.Sections.Single(s => s.Name == "Aplicaciones").Items.Select(r => r.Id).Should().Equal("a2");
        res.Items.Select(r => r.Id).Should().Equal("c", "a1", "f1", "k1", "a2", "w1");
    }

    [Fact]
    public async Task BestMatch_Skipped_WhenBelowThreshold_OrOnlyFallback()
    {
        var apps = Fixed("apps", R("a1", "Aplicaciones", 0.7));
        var web = new FakeProvider("web", (_, _) => new([R("w1", "Web", 0.99)])) { IsFallback = true };
        var res = await Engine(apps, web).SearchAsync("x", default);
        res.Sections.Select(s => s.Name).Should().Equal("Aplicaciones", "Web");
    }

    [Fact]
    public async Task BestMatch_RemovesEmptySection()
    {
        var apps = Fixed("apps", R("a1", "Aplicaciones", 0.9));
        var res = await Engine(apps).SearchAsync("x", default);
        res.Sections.Select(s => s.Name).Should().Equal(SearchSections.BestMatch);
    }

    [Fact]
    public async Task Weight_AndMaxResults_Apply()
    {
        var p = new FakeProvider("a", (_, _) => new([R("1", "S", 0.5), R("2", "S", 0.4), R("3", "S", 0.3)]))
        { Weight = 0.5, MaxResults = 2 };
        var res = await Engine(p).SearchAsync("x", default);
        res.Items.Select(r => r.Id).Should().Equal("1", "2");
        res.Items[0].Score.Should().BeApproximately(0.25, 1e-9);
    }

    [Fact]
    public async Task PrefixRouting_OnlyMatchingProviders_AndTextStripped()
    {
        var apps = Fixed("apps", R("a", "Apps", 0.5));
        var files = new FakeProvider("files", (_, _) => new([R("f", "Archivos", 0.5)]))
        { Prefixes = [SearchPrefixes.Files], ParticipatesInGlobalSearch = false };
        var clip = new FakeProvider("clip", (_, _) => new([R("c", "Portapapeles", 0.5)]))
        { Prefixes = [SearchPrefixes.Clipboard], ParticipatesInGlobalSearch = false };
        var engine = Engine(apps, files, clip);

        var r1 = await engine.SearchAsync("/ informe", default);
        r1.Items.Select(r => r.Id).Should().Equal("f");
        files.Received.Last().Should().Be(new Query("/ informe", "informe", "/"));
        apps.Received.Should().BeEmpty();

        var r2 = await engine.SearchAsync("CB hola", default);
        r2.Items.Select(r => r.Id).Should().Equal("c");
        clip.Received.Last().Text.Should().Be("hola");
        clip.Received.Last().Prefix.Should().Be("cb ");

        var r3 = await engine.SearchAsync("informe", default);
        r3.Items.Select(r => r.Id).Should().Equal("a");
        files.Received.Should().HaveCount(1);

        // "cb" sin espacio no es prefijo: búsqueda global.
        var r4 = await engine.SearchAsync("cb", default);
        r4.Items.Select(r => r.Id).Should().Equal("a");
    }

    [Fact]
    public async Task PrefixProvider_AlsoParticipatesInGlobal_WhenFlagged()
    {
        var calc = new FakeProvider("calc", (_, _) => new([R("c", SearchSections.Calculator, 1)]))
        { Prefixes = [SearchPrefixes.Calculator] };
        var res = await Engine(calc).SearchAsync("2+2", default);
        res.Items.Should().HaveCount(1);
        (await Engine(calc).SearchAsync("=2+2", default)).Items.Should().HaveCount(1);
        calc.Received.Last().Text.Should().Be("2+2");
    }

    [Fact]
    public async Task ProviderException_IsIsolated_AndLogged()
    {
        var bad = new FakeProvider("bad", (_, _) => throw new InvalidOperationException("boom"));
        var badAsync = new FakeProvider("bad2", async (_, _) => { await Task.Yield(); throw new InvalidOperationException("boom2"); });
        var good = Fixed("good", R("g", "Apps", 0.5));
        var logged = new List<string>();
        var engine = new SearchEngine([bad, badAsync, good], _frecency, (id, _) => { lock (logged) logged.Add(id); });

        var res = await engine.SearchAsync("x", default);
        res.Items.Select(r => r.Id).Should().Equal("g");
        logged.Should().BeEquivalentTo("bad", "bad2");
    }

    [Fact]
    public async Task Cancellation_Throws()
    {
        using var cts = new CancellationTokenSource();
        var slow = new FakeProvider("slow", async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return [];
        });
        var task = Engine(slow).SearchAsync("x", cts.Token);
        await cts.CancelAsync();
        await task.Invoking(t => t).Should().ThrowAsync<OperationCanceledException>();

        await Engine(slow).Invoking(e => e.SearchAsync("x", new CancellationToken(true)))
            .Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task Frecency_BreaksTieBetweenEqualMatches()
    {
        var p = Fixed("apps", R("a", "Apps", 0.5), R("b", "Apps", 0.5));
        var engine = Engine(p);
        (await engine.SearchAsync("x", default)).Items.Select(r => r.Id).Should().Equal("a", "b");

        _frecency.Record("b");
        _frecency.Record("b");
        var res = await engine.SearchAsync("x", default);
        res.Items.Select(r => r.Id).Should().Equal("b", "a");
        res.Items[0].Score.Should().BeGreaterThan(res.Items[1].Score);
    }
}
