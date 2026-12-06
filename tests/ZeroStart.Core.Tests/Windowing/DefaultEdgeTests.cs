using FluentAssertions;
using ZeroStart.Core.Windowing;

namespace ZeroStart.Core.Tests.Windowing;

public sealed class DefaultEdgeTests
{
    // Monitor 0..1080 en vertical.
    [Theory]
    [InlineData(null)]
    [InlineData(AnchorEdge.Bottom)]
    [InlineData(AnchorEdge.Top)]
    public void ReservedOnlyTop_IsTop_RegardlessOfLastEdge(AnchorEdge? last) =>
        DefaultEdge.Choose(0, 1080, 48, 1080, last).Should().Be(AnchorEdge.Top);

    [Theory]
    [InlineData(null)]
    [InlineData(AnchorEdge.Bottom)]
    [InlineData(AnchorEdge.Top)]
    public void ReservedOnlyBottom_IsBottom_RegardlessOfLastEdge(AnchorEdge? last) =>
        DefaultEdge.Choose(0, 1080, 0, 1032, last).Should().Be(AnchorEdge.Bottom);

    [Theory]
    [InlineData(AnchorEdge.Top, AnchorEdge.Top)]
    [InlineData(AnchorEdge.Bottom, AnchorEdge.Bottom)]
    [InlineData(null, AnchorEdge.Bottom)]
    public void ReservedBoth_UsesLastEdge_ElseBottom(AnchorEdge? last, AnchorEdge expected) =>
        DefaultEdge.Choose(0, 1080, 40, 1040, last).Should().Be(expected);

    [Theory]
    [InlineData(AnchorEdge.Top, AnchorEdge.Top)]
    [InlineData(AnchorEdge.Bottom, AnchorEdge.Bottom)]
    [InlineData(null, AnchorEdge.Bottom)]
    public void ReservedNone_UsesLastEdge_ElseBottom(AnchorEdge? last, AnchorEdge expected) =>
        DefaultEdge.Choose(0, 1080, 0, 1080, last).Should().Be(expected);

    [Fact]
    public void WorksWithNonZeroMonitorOrigin() =>
        DefaultEdge.Choose(-1080, 0, -1032, 0, null).Should().Be(AnchorEdge.Top);
}
