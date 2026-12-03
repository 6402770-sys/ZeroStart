using System.Globalization;
using FluentAssertions;
using ZeroStart.Core.Snippets;

namespace ZeroStart.Core.Tests.Snippets;

public sealed class SnippetTemplateTests
{
    private static readonly DateTime Now = new(2026, 3, 7, 9, 5, 0);
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-AR");
    private static readonly CultureInfo Us = CultureInfo.GetCultureInfo("en-US");

    private static string Expand(string t, CultureInfo? c = null, Func<string?>? clip = null) =>
        SnippetTemplate.Expand(t, Now, c ?? Es, clip ?? (() => null));

    [Fact]
    public void Date_UsesShortDateOfCulture()
    {
        Expand("hoy {date}", Es).Should().Be("hoy " + Now.ToString("d", Es));
        Expand("{date}", Us).Should().Be("3/7/2026");
    }

    [Fact]
    public void Time_IsHHmm() => Expand("a las {time}").Should().Be("a las 09:05");

    [Fact]
    public void Clipboard_InsertsTextOrEmpty()
    {
        Expand("[{clipboard}]", clip: () => "hola").Should().Be("[hola]");
        Expand("[{clipboard}]", clip: () => null).Should().Be("[]");
    }

    [Fact]
    public void Clipboard_GetterNotCalledWhenNotNeeded()
    {
        int calls = 0;
        Expand("sin placeholders {date}", clip: () => { calls++; return "x"; });
        Expand("llaves {{clipboard}} escapadas", clip: () => { calls++; return "x"; });
        calls.Should().Be(0);
    }

    [Fact]
    public void Clipboard_GetterCalledOncePerExpansion()
    {
        int calls = 0;
        Expand("{clipboard}-{clipboard}", clip: () => { calls++; return "x"; }).Should().Be("x-x");
        calls.Should().Be(1);
    }

    [Theory]
    [InlineData("{{", "{")]
    [InlineData("}}", "}")]
    [InlineData("{{date}}", "{date}")]
    [InlineData("a {{b}} c", "a {b} c")]
    [InlineData("{{{date}}}", "{FECHA}")]
    public void Escapes(string input, string expected) =>
        Expand(input).Should().Be(expected.Replace("FECHA", Now.ToString("d", Es)));

    [Theory]
    [InlineData("{nombre}")]
    [InlineData("{}")]
    [InlineData("{ date }")]
    [InlineData("{DATE}")]
    [InlineData("abierta {date")]
    [InlineData("suelta } llave")]
    [InlineData("{")]
    [InlineData("}")]
    public void UnknownOrMalformed_StayLiteral(string input) => Expand(input).Should().Be(input);

    [Fact]
    public void NoBraces_ReturnsSameText() => Expand("texto plano\ncon salto").Should().Be("texto plano\ncon salto");

    [Fact]
    public void Mixed()
    {
        Expand("{date} {time} {clipboard} {x} {{ok}}", Us, () => "CB")
            .Should().Be("3/7/2026 09:05 CB {x} {ok}");
    }
}
