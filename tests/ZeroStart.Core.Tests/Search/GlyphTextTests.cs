using FluentAssertions;
using ZeroStart.Core.Search;

namespace ZeroStart.Core.Tests.Search;

public class GlyphTextTests
{
    [Theory]
    [InlineData("E70B", "")]
    [InlineData("eb9f", "")]
    [InlineData("", "")]
    [InlineData("A", "A")]
    [InlineData("Home", "Home")]
    [InlineData("", "")]
    public void Resolve_converts_only_four_hex_digits(string input, string expected)
        => GlyphText.Resolve(input).Should().Be(expected);
}
