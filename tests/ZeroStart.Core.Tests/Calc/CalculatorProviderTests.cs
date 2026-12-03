using System.Globalization;
using FluentAssertions;
using ZeroStart.Core.Calc;
using ZeroStart.Core.Clipboard;
using ZeroStart.Core.Search;
using SearchQuery = ZeroStart.Core.Search.Query;

namespace ZeroStart.Core.Tests.Calc;

public class CalculatorProviderTests
{
    private sealed class FakeClipboard : IClipboardWriter
    {
        public List<string> Written { get; } = [];
        public Task SetTextAsync(string text) { Written.Add(text); return Task.CompletedTask; }
    }

    private static readonly CultureInfo EsAr = new("es-AR");

    private static (CalculatorProvider Provider, FakeClipboard Clip) Make()
    {
        var clip = new FakeClipboard();
        return (new CalculatorProvider(clip, () => EsAr), clip);
    }

    private static async Task<IReadOnlyList<SearchResult>> Query(CalculatorProvider p, string raw)
    {
        var q = Query_.Parse(raw);
        return await p.QueryAsync(q, CancellationToken.None);
    }

    private static class Query_
    {
        public static SearchQuery Parse(string raw) => SearchQuery.Parse(raw, [SearchPrefixes.Calculator]);
    }

    [Fact]
    public void Metadata_matches_contract()
    {
        var (p, _) = Make();
        p.Id.Should().Be("calc");
        p.Prefixes.Should().Equal("=");
        p.ParticipatesInGlobalSearch.Should().BeTrue();
        p.Weight.Should().Be(1.0);
        p.MaxResults.Should().Be(1);
        p.IsFallback.Should().BeFalse();
    }

    [Fact]
    public async Task Math_without_prefix_returns_result()
    {
        var (p, _) = Make();
        var r = (await Query(p, "2 + 2*3")).Should().ContainSingle().Subject;
        r.Id.Should().Be("calc:result");
        r.Title.Should().Be("8");
        r.Subtitle.Should().Be("2 + 2 × 3 =");
        r.Section.Should().Be(SearchSections.Calculator);
        r.Score.Should().Be(1.0);
        r.Icon.Should().Be(IconRef.FromGlyph(""));
        r.Actions.Select(a => a.Title).Should().Equal("Copiar resultado", "Copiar expresión");
    }

    [Theory]
    [InlineData("windows 11")]
    [InlineData("7zip")]
    [InlineData("2048")]
    [InlineData("12/03")]
    [InlineData("hello")]
    [InlineData("")]
    public async Task Non_math_without_prefix_returns_nothing(string raw)
    {
        var (p, _) = Make();
        (await Query(p, raw)).Should().BeEmpty();
    }

    [Fact]
    public async Task Prefix_accepts_bare_number_and_date_like_text()
    {
        var (p, _) = Make();
        (await Query(p, "=42")).Single().Title.Should().Be("42");
        (await Query(p, "= 12/03")).Single().Title.Should().Be("4");
        (await Query(p, "=pi")).Single().Title.Should().Be("3,141592654");
    }

    [Fact]
    public async Task Prefix_with_garbage_returns_nothing()
    {
        var (p, _) = Make();
        (await Query(p, "= hola")).Should().BeEmpty();
        (await Query(p, "=")).Should().BeEmpty();
    }

    [Fact]
    public async Task Conversion_result_uses_current_culture_formatting()
    {
        var (p, _) = Make();
        (await Query(p, "10 km to mi")).Single().Title.Should().Be("6,213711922 mi");

        var us = new CalculatorProvider(new FakeClipboard(), () => new CultureInfo("en-US"));
        (await Query(us, "=12345.5 + 1")).Single().Title.Should().Be("12,346.5");
    }

    [Fact]
    public async Task Default_culture_is_current_culture()
    {
        var old = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = EsAr;
            var p = new CalculatorProvider(new FakeClipboard());
            (await Query(p, "=1/2")).Single().Title.Should().Be("0,5");
        }
        finally { CultureInfo.CurrentCulture = old; }
    }

    [Fact]
    public async Task Actions_copy_result_and_expression()
    {
        var (p, clip) = Make();
        var r = (await Query(p, "=1000*12")).Single();

        r.Actions[0].Shortcut.Should().Be(new Shortcut(false, false, false, "Enter"));
        await r.Actions[0].Execute(new ActionContext());
        await r.Actions[1].Execute(new ActionContext());

        clip.Written.Should().Equal("12.000", "1000 × 12");
        r.Actions.Should().OnlyContain(a => !a.Destructive);
    }

    [Fact]
    public async Task Cancelled_token_returns_nothing_and_never_throws()
    {
        var (p, _) = Make();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var res = await p.QueryAsync(SearchQuery.Parse("2+2", []), cts.Token);
        res.Should().BeEmpty();
    }
}
