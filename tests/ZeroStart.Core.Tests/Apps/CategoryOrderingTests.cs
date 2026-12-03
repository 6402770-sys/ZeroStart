using FluentAssertions;
using ZeroStart.Core.Apps;

namespace ZeroStart.Core.Tests.Apps;

public sealed class CategoryOrderingTests
{
    private static readonly string[] Defaults = Categories.Default.Select(c => c.Name).ToArray();

    [Fact]
    public void Effective_NoSaved_IsDefaultsThenExtrasAlphabetical()
    {
        var r = CategoryOrdering.Effective([], ["Zeta", "Alfa", "Juegos"]);
        r.Take(Defaults.Length).Should().Equal(Defaults);
        r.Skip(Defaults.Length).Should().Equal("Alfa", "Zeta");
    }

    [Fact]
    public void Effective_SavedFirst_CaseInsensitive_NoDuplicates_DropsUnknownAbsent()
    {
        var r = CategoryOrdering.Effective(["sistema", "Fantasma", "Juegos", "Juegos"], ["Otros"]);
        r[0].Should().Be("sistema");
        r[1].Should().Be("Juegos");
        r.Should().NotContain("Fantasma");
        r.Select(x => x.ToLowerInvariant()).Should().OnlyHaveUniqueItems();
        r.Should().HaveCount(Defaults.Length);
    }

    [Fact]
    public void Effective_KeepsSavedCustomCategoryWhenPresent()
    {
        CategoryOrdering.Effective(["Mi cat"], ["Mi cat"])[0].Should().Be("Mi cat");
    }

    [Fact]
    public void Move_ShiftsAndClampsAtEdges()
    {
        var order = new[] { "a", "b", "c" };
        CategoryOrdering.Move(order, "b", -1).Should().Equal("b", "a", "c");
        CategoryOrdering.Move(order, "b", 1).Should().Equal("a", "c", "b");
        CategoryOrdering.Move(order, "a", -1).Should().Equal("a", "b", "c");
        CategoryOrdering.Move(order, "c", 1).Should().Equal("a", "b", "c");
        CategoryOrdering.Move(order, "x", 1).Should().Equal("a", "b", "c");
    }

    [Fact]
    public void SetHidden_TogglesWithoutDuplicates()
    {
        var h = CategoryOrdering.SetHidden([], "Juegos", true);
        h = CategoryOrdering.SetHidden(h, "JUEGOS", true);
        h.Should().ContainSingle();
        CategoryOrdering.IsHidden(h, "juegos").Should().BeTrue();
        CategoryOrdering.SetHidden(h, "Juegos", false).Should().BeEmpty();
    }

    [Fact]
    public void SetOverride_SetsReplacesAndRemovesWhenBackToDefault()
    {
        var o = CategoryOrdering.SetOverride(new Dictionary<string, string>(), "app:1", "Juegos", "Otros");
        o["app:1"].Should().Be("Juegos");
        CategoryOrdering.SetOverride(o, "app:1", "Sistema", "Otros")["app:1"].Should().Be("Sistema");
        CategoryOrdering.SetOverride(o, "app:1", "otros", "Otros").Should().BeEmpty();
        o.Should().ContainKey("app:1"); // el original no se toca
        CategoryOrdering.ResetOverride(o, "app:1").Should().BeEmpty();
    }
}
