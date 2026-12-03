using FluentAssertions;
using ZeroStart.Core.Settings;
using ZeroStart.Core.Snippets;

namespace ZeroStart.Core.Tests.Snippets;

public sealed class SnippetMatcherTests
{
    private static Snippet S(string kw, string text = "t") => new(kw, kw, text);

    private static SnippetMatcher M(params string[] keywords) => new(keywords.Select(k => S(k)));

    private static Snippet? Type(SnippetMatcher m, string text)
    {
        foreach (char c in text)
        {
            m.Append(c);
            if (m.TryMatch(out var s)) return s;
        }
        return null;
    }

    [Fact]
    public void MatchesSuffix()
    {
        var m = M(";mail");
        Type(m, "hola ;mail")!.Keyword.Should().Be(";mail");
    }

    [Fact]
    public void NoMatchWhenIncomplete()
    {
        var m = M(";mail");
        Type(m, ";mai").Should().BeNull();
    }

    [Fact]
    public void MatchResetsBuffer()
    {
        var m = M(";a1");
        Type(m, ";a1").Should().NotBeNull();
        m.BufferLength.Should().Be(0);
        m.TryMatch(out _).Should().BeFalse();
    }

    [Fact]
    public void CaseSensitive()
    {
        var m = M(";Mail");
        Type(m, ";mail").Should().BeNull();
        m.Reset();
        Type(m, ";Mail").Should().NotBeNull();
    }

    [Fact]
    public void WordBoundary_LetterKeyword_NeedsNonAlnumBefore()
    {
        var m = M("brb");
        Type(m, "abrb").Should().BeNull();
        m.Reset();
        Type(m, "1brb").Should().BeNull();
        m.Reset();
        Type(m, "a brb")!.Keyword.Should().Be("brb");
        m.Reset();
        Type(m, "brb").Should().NotBeNull(); // inicio de buffer
        m.Reset();
        Type(m, "(brb").Should().NotBeNull();
    }

    [Fact]
    public void WordBoundary_SymbolKeyword_NoBoundaryNeeded()
    {
        var m = M(";z");
        Type(m, "abc;z").Should().NotBeNull();
    }

    [Fact]
    public void LongestKeywordWins()
    {
        var m = M("mail", ";mail", "il");
        // Al llegar a "mail" coinciden "mail" (frontera: ";" antes) y ";mail": gana la más larga.
        var s = Type(m, ";mail");
        s.Should().NotBeNull();
        s!.Keyword.Should().Be(";mail");
    }

    [Fact]
    public void LongestKeywordWins_WhenSuffixOfEachOther()
    {
        var m = M(";b", ";;b");
        Type(m, ";;b")!.Keyword.Should().Be(";;b");
    }

    [Fact]
    public void ShorterMatchesWhenLongerDoesNot()
    {
        var m = M(";b", ";;b");
        Type(m, "x;b")!.Keyword.Should().Be(";b");
    }

    [Fact]
    public void Backspace_RemovesLastChar()
    {
        var m = M(";mail");
        Type(m, ";maix").Should().BeNull();
        m.Backspace();
        m.Append('l');
        m.TryMatch(out var s).Should().BeTrue();
        s.Keyword.Should().Be(";mail");
    }

    [Fact]
    public void Backspace_OnEmptyIsSafe()
    {
        var m = M(";mail");
        m.Backspace();
        m.BufferLength.Should().Be(0);
    }

    [Fact]
    public void Reset_ClearsBuffer()
    {
        var m = M(";mail");
        Type(m, ";ma");
        m.Reset();
        Type(m, "il").Should().BeNull();
    }

    [Fact]
    public void BufferIsBounded_AndKeepsMostRecent()
    {
        var m = M(";mail");
        for (int i = 0; i < 500; i++) m.Append('x');
        m.BufferLength.Should().Be(SnippetMatcher.Capacity);
        Type(m, ";mail").Should().NotBeNull();
    }

    [Fact]
    public void BoundaryCharacterBeyondBufferStartIsTreatedAsStart()
    {
        var kw = new string('a', 63);
        var m = new SnippetMatcher([S(kw)]);
        m.SnippetCount.Should().Be(1);
        for (int i = 0; i < 63; i++) m.Append('a');
        m.TryMatch(out _).Should().BeTrue();
    }

    [Fact]
    public void UnusableKeywords_AreIgnored()
    {
        var m = new SnippetMatcher([S(""), S("a b"), S(new string('k', 64)), S(";ok")]);
        m.SnippetCount.Should().Be(1);
    }

    [Fact]
    public void NoSnippets_NeverMatches()
    {
        var m = new SnippetMatcher([]);
        Type(m, "cualquier cosa").Should().BeNull();
    }
}
