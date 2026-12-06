using FluentAssertions;
using ZeroStart.Core.Windowing;

namespace ZeroStart.Core.Tests.Windowing;

public sealed class AnchoredPlacementTests
{
    [Theory]
    [InlineData("toggle-at bottom 960 1040", AnchorEdge.Bottom, 960, 1040)]
    [InlineData("toggle-at top 10 40", AnchorEdge.Top, 10, 40)]
    [InlineData("toggle-at BOTTOM -1920 1040", AnchorEdge.Bottom, -1920, 1040)]
    [InlineData("toggle-at Top 5 -7", AnchorEdge.Top, 5, -7)]
    [InlineData("  toggle-at  top  1  2 ", AnchorEdge.Top, 1, 2)]
    public void Parse_valid(string line, AnchorEdge edge, int x, int y)
    {
        PipeCommand.TryParseToggleAt(line, out var e, out var px, out var py).Should().BeTrue();
        (e, px, py).Should().Be((edge, x, y));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("show")]
    [InlineData("toggle-at")]
    [InlineData("toggle-at bottom 10")]
    [InlineData("toggle-at left 10 20")]
    [InlineData("toggle-at bottom 10.5 20")]
    [InlineData("toggle-at bottom 10 abc")]
    [InlineData("toggle-at bottom 10 20 30")]
    [InlineData("TOGGLE-AT bottom 10 20")]
    [InlineData("toggle-at bottom 99999999999 20")]
    public void Parse_invalid(string? line)
        => PipeCommand.TryParseToggleAt(line, out _, out _, out _).Should().BeFalse();

    [Theory]
    [InlineData("anchor bottom 960 1032", AnchorEdge.Bottom, 960, 1032)]
    [InlineData("anchor top -1500 52", AnchorEdge.Top, -1500, 52)]
    [InlineData("  ANCHOR   Top +5 -7 \r", AnchorEdge.Top, 5, -7)]
    public void Reply_anchor(string line, AnchorEdge edge, int x, int y)
    {
        PipeCommand.TryParseAnchorReply(line, out var anchor).Should().BeTrue();
        anchor.Should().Be(new StartAnchor(edge, x, y));
    }

    [Theory]
    [InlineData("none")]
    [InlineData("  NONE\r")]
    public void Reply_none_is_valid_without_anchor(string line)
    {
        PipeCommand.TryParseAnchorReply(line, out var anchor).Should().BeTrue();
        anchor.Should().BeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("anchor")]
    [InlineData("anchor bottom 10")]
    [InlineData("anchor left 10 20")]
    [InlineData("anchor bottom 10.5 20")]
    [InlineData("anchor bottom 10 abc")]
    [InlineData("anchor bottom 10 20 30")]
    [InlineData("anchor bottom 99999999999 20")]
    [InlineData("none 1")]
    [InlineData("toggle-at bottom 10 20")]
    [InlineData("show")]
    public void Reply_invalid(string? line)
    {
        PipeCommand.TryParseAnchorReply(line, out var anchor).Should().BeFalse();
        anchor.Should().BeNull();
    }

    // Monitor 1920x1080 en el origen; ventana 600x700; gap 12, margen 12.
    private static (int, int) C(int x, int y, AnchorEdge e, int l = 0, int t = 0, int r = 1920, int b = 1080, int w = 600, int h = 700)
        => AnchoredPlacement.Compute(x, y, e, w, h, l, t, r, b, 12, 12);

    [Fact]
    public void Bottom_centers_and_sits_above_anchor() => C(960, 1040, AnchorEdge.Bottom).Should().Be((660, 328));

    [Fact]
    public void Top_centers_and_sits_below_anchor() => C(960, 40, AnchorEdge.Top).Should().Be((660, 52));

    [Fact]
    public void Clamps_left_with_margin() => C(100, 1040, AnchorEdge.Bottom).Should().Be((12, 328));

    [Fact]
    public void Clamps_right_with_margin() => C(1900, 1040, AnchorEdge.Bottom).Should().Be((1920 - 12 - 600, 328));

    [Fact]
    public void Negative_origin_monitor()
        => C(-960, 1040, AnchorEdge.Bottom, l: -1920, r: 0).Should().Be((-960 - 300, 328));

    [Fact]
    public void Negative_origin_monitor_clamps_left()
        => C(-1900, 1040, AnchorEdge.Bottom, l: -1920, r: 0).Should().Be((-1920 + 12, 328));

    [Fact]
    public void Clamps_vertically_when_too_tall()
    {
        C(960, 300, AnchorEdge.Bottom).Should().Be((660, 0));
        C(960, 900, AnchorEdge.Top).Should().Be((660, 1080 - 700));
    }

    [Fact]
    public void Window_larger_than_monitor_pins_left_top()
        => C(960, 1040, AnchorEdge.Bottom, w: 3000, h: 2000).Should().Be((12, 0));
}
