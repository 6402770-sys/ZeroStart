using FluentAssertions;
using ZeroStart.Core.Appearance;
using ZeroStart.Core.Settings;

namespace ZeroStart.Core.Tests.Appearance;

public sealed class PaletteTests
{
    [Fact]
    public void Contrast_KnownValues()
    {
        ColorMath.Contrast(new Rgb(0, 0, 0), new Rgb(255, 255, 255)).Should().BeApproximately(21.0, 0.01);
        ColorMath.Contrast(new Rgb(10, 20, 30), new Rgb(10, 20, 30)).Should().BeApproximately(1.0, 0.0001);
        // #767676 sobre blanco es el clásico 4.54:1.
        ColorMath.Contrast(Rgb.FromHex("#767676"), new Rgb(255, 255, 255)).Should().BeApproximately(4.54, 0.02);
    }

    [Fact]
    public void Over_TowardWhite_TowardBlack()
    {
        ColorMath.Over(new Rgb(255, 0, 0), new Rgb(0, 0, 0), 0.5).Should().Be(new Rgb(128, 0, 0));
        ColorMath.TowardWhite(new Rgb(0, 0, 0), 1).Should().Be(new Rgb(255, 255, 255));
        ColorMath.TowardBlack(new Rgb(200, 100, 50), 0).Should().Be(new Rgb(200, 100, 50));
    }

    [Fact]
    public void Hex_RoundTrip() => Rgb.FromHex("#8A6CFF").ToHex().Should().Be("#8A6CFF");

    public static IEnumerable<object[]> AllCategories() =>
        CategoryPalette.Named.Keys.SelectMany(k => new[] { new object[] { k, true }, new object[] { k, false } });

    [Theory]
    [MemberData(nameof(AllCategories))]
    public void Foreground_HasContrastOver_Tint_AtLeast_4_5(string category, bool dark)
    {
        var c = CategoryPalette.For(category, dark);
        ColorMath.Contrast(c.Foreground, c.Tint).Should().BeGreaterThanOrEqualTo(4.5, $"{category} dark={dark}");
    }

    [Fact]
    public void Unknown_Category_UsesGrey_AndAlphaPerTheme()
    {
        CategoryPalette.ColorOf("Mi categoría").Should().Be(Rgb.FromHex("#8B8B8B"));
        CategoryPalette.For("Mi categoría", true).TintAlpha.Should().Be(0.16);
        CategoryPalette.For("Mi categoría", false).TintAlpha.Should().Be(0.12);
        CategoryPalette.ColorOf("desarrollo").Should().Be(Rgb.FromHex("#8A6CFF"));
        CategoryPalette.Named.Should().HaveCount(9);
    }

    [Fact]
    public void Tint_IsColorOverSurface()
    {
        var c = CategoryPalette.For("Juegos", true);
        c.Tint.Should().Be(ColorMath.Over(Rgb.FromHex("#3FB950"), Rgb.FromHex("#202020"), 0.16));
    }
}

public sealed class BackdropTests
{
    [Theory]
    [InlineData("Acrylic", BackdropKind.Acrylic)]
    [InlineData("Mica", BackdropKind.Mica)]
    [InlineData("mica", BackdropKind.Mica)]
    [InlineData("Solid", BackdropKind.Solid)]
    [InlineData("", BackdropKind.Acrylic)]
    [InlineData(null, BackdropKind.Acrylic)]
    [InlineData("Cristal", BackdropKind.Acrylic)]
    public void Parse(string? v, BackdropKind expected) => Backdrop.Parse(v).Should().Be(expected);

    [Fact]
    public void Effective_And_RestartRequired()
    {
        Backdrop.Effective(BackdropKind.Acrylic, startedWithHardware: false).Should().Be(BackdropKind.Solid);
        Backdrop.Effective(BackdropKind.Mica, startedWithHardware: true).Should().Be(BackdropKind.Mica);
        Backdrop.Effective(BackdropKind.Solid, startedWithHardware: true).Should().Be(BackdropKind.Solid);

        Backdrop.RestartRequired(BackdropKind.Solid, startedWithHardware: true).Should().BeTrue();
        Backdrop.RestartRequired(BackdropKind.Mica, startedWithHardware: false).Should().BeTrue();
        Backdrop.RestartRequired(BackdropKind.Mica, startedWithHardware: true).Should().BeFalse();
        Backdrop.RestartRequired(BackdropKind.Acrylic, startedWithHardware: true).Should().BeFalse();
        Backdrop.RestartRequired(BackdropKind.Solid, startedWithHardware: false).Should().BeFalse();
    }

    [Fact]
    public void TintAlpha() 
    {
        Backdrop.TintAlpha(BackdropKind.Acrylic).Should().Be(0.55);
        Backdrop.TintAlpha(BackdropKind.Mica).Should().Be(0.30);
    }
}

public sealed class AppearanceSettingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "zs-app-" + Guid.NewGuid().ToString("N"));
    public AppearanceSettingsTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public void Defaults() 
    {
        var g = new GeneralSettings();
        g.Backdrop.Should().Be("Acrylic");
        g.Animations.Should().BeTrue();
    }

    [Fact]
    public void OldSettingsFile_WithoutNewProperties_GetsDefaults()
    {
        string path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, """{ "general": { "winKeyEnabled": false, "theme": "Dark", "onboardingDone": true } }""");
        var s = new SettingsStore(path).Load();
        s.General.Theme.Should().Be("Dark");
        s.General.WinKeyEnabled.Should().BeFalse();
        s.General.Backdrop.Should().Be("Acrylic");
        s.General.Animations.Should().BeTrue();
    }

    [Fact]
    public void RoundTrip_PersistsNewValues()
    {
        string path = Path.Combine(_dir, "settings.json");
        var store = new SettingsStore(path);
        store.Load();
        store.Update(s => s with { General = s.General with { Backdrop = "Solid", Animations = false } });
        var again = new SettingsStore(path).Load();
        again.General.Backdrop.Should().Be("Solid");
        again.General.Animations.Should().BeFalse();
    }
}
