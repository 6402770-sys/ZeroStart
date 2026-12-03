using FluentAssertions;
using ZeroStart.Core.Windows;

namespace ZeroStart.Core.Tests.Windows;

public sealed class WindowLayoutsTests
{
    private static readonly PxRect Primary = new(0, 0, 1920, 1040);
    private static readonly PxRect LeftMonitor = new(-1281, 17, 0, 977); // X negativa, tamaño impar
    private static readonly PxRect Anywhere = new(100, 100, 500, 400);

    private static PxRect V(WindowLayout l, PxRect work) => WindowLayouts.Visible(l, work, Anywhere);

    [Theory]
    [InlineData(0, 0, 1920, 1040)]
    [InlineData(-1281, 17, 0, 977)]
    [InlineData(1921, -300, 1921 + 2561, 1081 - 300)]
    public void Halves_CoverWithoutGap(int l, int t, int r, int b)
    {
        var w = new PxRect(l, t, r, b);
        var left = V(WindowLayout.LeftHalf, w);
        var right = V(WindowLayout.RightHalf, w);
        left.Left.Should().Be(w.Left);
        right.Right.Should().Be(w.Right);
        left.Right.Should().Be(right.Left);
        left.Top.Should().Be(w.Top); left.Bottom.Should().Be(w.Bottom);

        var top = V(WindowLayout.TopHalf, w);
        var bottom = V(WindowLayout.BottomHalf, w);
        top.Top.Should().Be(w.Top);
        bottom.Bottom.Should().Be(w.Bottom);
        top.Bottom.Should().Be(bottom.Top);
        top.Left.Should().Be(w.Left); top.Right.Should().Be(w.Right);
    }

    [Theory]
    [InlineData(0, 0, 1920, 1040)]
    [InlineData(-1281, 17, 0, 977)]
    [InlineData(1921, -300, 1921 + 2561, 1081 - 300)]
    public void Thirds_CoverWithoutGap(int l, int t, int r, int b)
    {
        var w = new PxRect(l, t, r, b);
        var a = V(WindowLayout.LeftThird, w);
        var c = V(WindowLayout.CenterThird, w);
        var d = V(WindowLayout.RightThird, w);
        a.Left.Should().Be(w.Left);
        d.Right.Should().Be(w.Right);
        a.Right.Should().Be(c.Left);
        c.Right.Should().Be(d.Left);
        new[] { a.Width, c.Width, d.Width }.Max().Should().BeLessThanOrEqualTo(new[] { a.Width, c.Width, d.Width }.Min() + 1);

        var l2 = V(WindowLayout.LeftTwoThirds, w);
        var r2 = V(WindowLayout.RightTwoThirds, w);
        l2.Left.Should().Be(w.Left);
        l2.Right.Should().Be(d.Left);
        r2.Left.Should().Be(a.Right);
        r2.Right.Should().Be(w.Right);
    }

    [Fact]
    public void OffsetWorkArea_LeftHalf_ExactValues()
    {
        V(WindowLayout.LeftHalf, LeftMonitor).Should().Be(new PxRect(-1281, 17, -1281 + 640, 977));
        V(WindowLayout.RightHalf, LeftMonitor).Should().Be(new PxRect(-641, 17, 0, 977));
    }

    [Fact]
    public void Insets_ExpandWindowRectSoVisibleEdgeAlignsToWorkArea()
    {
        var insets = new FrameInsets(8, 0, 8, 8);
        var r = WindowLayouts.Compute(WindowLayout.LeftHalf, Primary, Anywhere, insets);
        r.Should().Be(new PxRect(-8, 0, 960 + 8, 1040 + 8));
        // el visible resultante coincide con el objetivo
        new PxRect(r.Left + insets.Left, r.Top + insets.Top, r.Right - insets.Right, r.Bottom - insets.Bottom)
            .Should().Be(V(WindowLayout.LeftHalf, Primary));
    }

    [Fact]
    public void FrameInsets_From_WindowAndVisible()
    {
        FrameInsets.From(new PxRect(92, 100, 508, 408), new PxRect(100, 100, 500, 400))
            .Should().Be(new FrameInsets(8, 0, 8, 8));
    }

    [Fact]
    public void Center_KeepsSizeAndCenters()
    {
        var r = WindowLayouts.Visible(WindowLayout.Center, LeftMonitor, new PxRect(0, 0, 400, 300));
        r.Width.Should().Be(400); r.Height.Should().Be(300);
        r.Left.Should().Be(-1281 + (1281 - 400) / 2);
        r.Top.Should().Be(17 + (960 - 300) / 2);
    }

    [Fact]
    public void Center_ClipsToWorkArea()
    {
        var r = WindowLayouts.Visible(WindowLayout.Center, LeftMonitor, new PxRect(0, 0, 5000, 4000));
        r.Should().Be(LeftMonitor);
    }

    [Fact]
    public void MoveToWorkArea_ScalesRelativePositionAndSize()
    {
        var src = new PxRect(0, 0, 1920, 1080);
        var dst = new PxRect(1920, 0, 1920 + 3840, 2160);
        // mitad izquierda del origen -> mitad izquierda del destino
        var r = WindowLayouts.MoveToWorkArea(new PxRect(0, 0, 960, 1080), src, dst);
        r.Should().Be(new PxRect(1920, 0, 1920 + 1920, 2160));
    }

    [Fact]
    public void MoveToWorkArea_ToNegativeMonitor_StaysInside()
    {
        var src = new PxRect(0, 0, 1920, 1040);
        var dst = new PxRect(-1281, 17, 0, 977);
        var r = WindowLayouts.MoveToWorkArea(new PxRect(1500, 800, 1920, 1040), src, dst);
        r.Left.Should().BeGreaterThanOrEqualTo(dst.Left);
        r.Right.Should().BeLessThanOrEqualTo(dst.Right);
        r.Top.Should().BeGreaterThanOrEqualTo(dst.Top);
        r.Bottom.Should().BeLessThanOrEqualTo(dst.Bottom);
        r.Width.Should().BeGreaterThan(0);
    }

    [Fact]
    public void MoveToWorkArea_LargerThanDestination_IsClipped()
    {
        var src = new PxRect(0, 0, 3840, 2160);
        var dst = new PxRect(3840, 0, 3840 + 800, 600);
        var r = WindowLayouts.MoveToWorkArea(new PxRect(-100, -100, 4000, 2300), src, dst);
        r.Should().Be(dst);
    }

    [Fact]
    public void OrderMonitors_ByXThenY()
    {
        PxRect[] works = [new(0, 0, 100, 100), new(-100, 50, 0, 150), new(-100, 0, 0, 100)];
        WindowLayouts.OrderMonitors(works).Should().Equal(2, 1, 0);
    }

    [Fact]
    public void NextMonitor_WrapsAndSingleStays()
    {
        PxRect[] works = [new(0, 0, 100, 100), new(-100, 0, 0, 100), new(100, 0, 200, 100)];
        WindowLayouts.NextMonitor(works, 1).Should().Be(0);
        WindowLayouts.NextMonitor(works, 0).Should().Be(2);
        WindowLayouts.NextMonitor(works, 2).Should().Be(1); // wrap
        WindowLayouts.NextMonitor([new PxRect(0, 0, 10, 10)], 0).Should().Be(0);
    }
}
