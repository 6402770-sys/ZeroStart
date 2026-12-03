using System.Diagnostics;
using FluentAssertions;
using Xunit.Abstractions;
using ZeroStart.Core.Search;

namespace ZeroStart.Core.Tests.Search;

public class FuzzyMatcherTests(ITestOutputHelper output)
{
    private static float S(string query, string candidate) =>
        FuzzyMatcher.Score(FuzzyMatcher.NormalizeQuery(query), PreparedText.Create(candidate));

    [Fact]
    public void Initials_VscMatchesVisualStudioCode_Strongly()
    {
        S("vsc", "Visual Studio Code").Should().BeGreaterThanOrEqualTo(0.8f);
        S("vsc", "Visual Studio Code").Should().BeGreaterThan(S("vsc", "Visual Studio 2026"));
        S("vsc", "Visual Studio 2026").Should().Be(0f);
    }

    [Fact]
    public void Initials_BeatScatteredMatch()
    {
        S("vsc", "Visual Studio Code").Should().BeGreaterThan(S("vsc", "Overview of sources"));
        S("vsc", "Overview of sources").Should().BeGreaterThan(0f);
    }

    [Fact]
    public void Code_MatchesLastWord() => S("code", "Visual Studio Code").Should().BeGreaterThan(0.5f);

    [Fact]
    public void Code_ContiguousWord_BeatsChunkJumps()
    {
        S("code", "Visual Studio Code").Should().BeGreaterThanOrEqualTo(0.88f);
        S("code", "Copias de seguridad de Windows").Should().BeLessThan(0.7f).And.BeGreaterThan(0f);
        S("code", "Configuración del sistema").Should().BeLessThan(0.7f).And.BeGreaterThan(0f);
    }

    [Fact]
    public void WordStartContiguous_StaysBelowPrefix()
    {
        S("studio", "Visual Studio").Should().BeLessThan(S("studio", "Studio Code"));
        S("studio", "Visual Studio").Should().BeGreaterThan(S("studio", "Visual Stu dio"));
        S("udio", "Visual Studio").Should().BeLessThan(0.885f); // contigua pero no desde inicio de palabra
    }

    [Fact]
    public void Initials_DoNotPayJumpPenalty()
    {
        S("vscode", "Visual Studio Code").Should().BeGreaterThanOrEqualTo(0.8f);
        S("gc", "Google Chrome").Should().BeGreaterThanOrEqualTo(0.8f);
    }

    [Fact]
    public void Calc_PrefixMatchesCalculadora_NotCalendario()
    {
        S("calc", "Calculadora").Should().BeGreaterThanOrEqualTo(0.9f);
        S("calc", "Calendario").Should().Be(0f);
    }

    [Fact]
    public void Accents_AreIgnored_BothWays()
    {
        S("configuracion", "Configuración").Should().BeGreaterThanOrEqualTo(0.9f);
        S("configuración", "Configuracion").Should().BeGreaterThanOrEqualTo(0.9f);
        S("nino", "Niño").Should().BeGreaterThan(0f);
    }

    [Fact]
    public void CaseInsensitive()
    {
        S("CODE", "visual studio code").Should().Be(S("code", "VISUAL STUDIO CODE"));
        S("CODE", "visual studio code").Should().BeGreaterThan(0f);
    }

    [Fact]
    public void NoMatch_ReturnsZero()
    {
        S("xyz", "Visual Studio Code").Should().Be(0f);
        S("codez", "code").Should().Be(0f);
        S("longerthancandidate", "short").Should().Be(0f);
    }

    [Fact]
    public void EmptyQuery_ReturnsZero()
    {
        S("", "Visual Studio Code").Should().Be(0f);
        S("   ", "Visual Studio Code").Should().Be(0f);
        FuzzyMatcher.Score("a", default).Should().Be(0f);
    }

    [Fact]
    public void Exact_BeatsPrefix_BeatsMiddle()
    {
        float exact = S("studio", "Studio");
        float prefix = S("studio", "Studio Code");
        float middle = S("tud", "Visual Studio");
        exact.Should().Be(1f);
        prefix.Should().BeLessThan(exact).And.BeGreaterThan(middle);
        S("studio", "Visual Studio").Should().BeLessThan(prefix);
    }

    [Fact]
    public void ShorterCandidate_Preferred()
    {
        S("vis", "Visual").Should().BeGreaterThan(S("vis", "Visual Studio Installer"));
        S("stu", "My Studio").Should().BeGreaterThan(S("stu", "My Studio Code Insiders Edition"));
    }

    [Fact]
    public void CamelCaseBoundary_Counts()
    {
        S("hd", "GitHubDesktop").Should().BeGreaterThan(0f);
        S("hd", "GitHubDesktop").Should().BeGreaterThan(S("hd", "Ashdod"));
    }

    [Fact]
    public void Contiguous_BeatsScattered()
    {
        S("stud", "Visual Studio").Should().BeGreaterThan(S("stud", "Sat Tuesday Dance"));
    }

    [Fact]
    public void LongCandidate_UsesPooledBuffer()
    {
        string longName = new string('a', 300) + " target";
        S("target", longName).Should().BeGreaterThan(0f);
    }

    [Fact]
    public void Benchmark_FiveLetterQuery_Over2000Candidates_UnderBudget()
    {
        var rng = new Random(42);
        string[] words = ["Visual", "Studio", "Code", "Calculadora", "Configuración", "Navegador", "Editor", "Office", "Word", "Excel", "Terminal", "Windows"];
        var cands = new PreparedText[2000];
        for (int i = 0; i < cands.Length; i++)
            cands[i] = PreparedText.Create($"{words[rng.Next(words.Length)]} {words[rng.Next(words.Length)]} {words[rng.Next(words.Length)]}");
        string q = FuzzyMatcher.NormalizeQuery("termi");

        float sink = 0;
        for (int w = 0; w < 20; w++) foreach (var c in cands) sink += FuzzyMatcher.Score(q, c); // warm-up (JIT)

        var sw = Stopwatch.StartNew();
        for (int i = 0; i < cands.Length; i++) sink += FuzzyMatcher.Score(q, cands[i]);
        sw.Stop();
        output.WriteLine($"2000 candidates, 5-letter query: {sw.Elapsed.TotalMilliseconds:F3} ms (sink={sink})");
        sw.Elapsed.TotalMilliseconds.Should().BeLessThan(20);
    }
}
