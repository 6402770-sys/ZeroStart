using FluentAssertions;
using ZeroStart.Core.Apps;
using ZeroStart.Core.Search;

namespace ZeroStart.Core.Tests.Apps;

public sealed class PinPickerTests
{
    private static AppEntry App(string name, string category) =>
        new("app:" + name, name, category, IconRef.FromAumid(name), PreparedText.Create(name));

    private static List<PinPickerGroup> Group(AppEntry[] apps, string[]? order = null, string[]? hidden = null, string? q = null) =>
        PinPicker.Group(apps, a => a.Category, order ?? [], hidden ?? [], q);

    [Fact]
    public void Group_NoQuery_FollowsCategoryOrder_AndSortsByName()
    {
        var apps = new[] { App("Zed", "Desarrollo"), App("Bloc", "Productividad"), App("Atom", "Desarrollo") };
        var g = Group(apps, order: ["Productividad", "Desarrollo"]);
        g.Select(x => x.Category).Should().Equal("Productividad", "Desarrollo");
        g[1].Apps.Select(a => a.Name).Should().Equal("Atom", "Zed");
    }

    [Fact]
    public void Group_SkipsHiddenCategories_AndEmptyOnes()
    {
        var apps = new[] { App("Atom", "Desarrollo"), App("Bloc", "Productividad") };
        var g = Group(apps, hidden: ["desarrollo"]);
        g.Select(x => x.Category).Should().Equal("Productividad");
    }

    [Fact]
    public void Group_WithQuery_KeepsOnlyMatches_SortedByScoreWithinCategory()
    {
        var apps = new[] { App("Xvisor", "Desarrollo"), App("Visual Studio", "Desarrollo"), App("Bloc", "Productividad") };
        var g = Group(apps, q: "vis");
        g.Should().HaveCount(1);
        g[0].Category.Should().Be("Desarrollo");
        g[0].Apps.First().Name.Should().Be("Visual Studio");
        g[0].Apps.Select(a => a.Name).Should().NotContain("Bloc");
    }

    [Fact]
    public void Group_QueryWithoutMatches_IsEmpty()
    {
        Group([App("Atom", "Desarrollo")], q: "zzzz").Should().BeEmpty();
    }

    [Fact]
    public void Toggle_AddsAtEnd_AndRemoves()
    {
        var (added, blocked) = PinPicker.Toggle(["a"], "b");
        added.Should().Equal("a", "b");
        blocked.Should().BeFalse();
        PinPicker.Toggle(added, "a").Pinned.Should().Equal("b");
    }

    [Fact]
    public void Toggle_AtMax_DoesNotAdd_ButStillRemoves()
    {
        var full = Enumerable.Range(0, PinPicker.MaxPinned).Select(i => "id" + i).ToList();
        var (same, blocked) = PinPicker.Toggle(full, "extra");
        blocked.Should().BeTrue();
        same.Should().Equal(full);
        var (less, blockedRemove) = PinPicker.Toggle(full, "id3");
        blockedRemove.Should().BeFalse();
        less.Should().HaveCount(PinPicker.MaxPinned - 1).And.NotContain("id3");
    }
}
