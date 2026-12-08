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
    [InlineData("Transparent", BackdropKind.Transparent)]
    [InlineData("transparent", BackdropKind.Transparent)]
    [InlineData(" TRANSPARENT ", BackdropKind.Transparent)]
    [InlineData("Mica", BackdropKind.Mica)]
    [InlineData("mica", BackdropKind.Mica)]
    [InlineData("Solid", BackdropKind.Solid)]
    [InlineData("", BackdropKind.Solid)]
    [InlineData(null, BackdropKind.Solid)]
    [InlineData("Cristal", BackdropKind.Solid)]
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
    public void Transparent_ToSetting_RoundTrips_AndNeedsHardware()
    {
        Backdrop.ToSetting(BackdropKind.Transparent).Should().Be("Transparent");
        foreach (var k in Enum.GetValues<BackdropKind>()) Backdrop.Parse(Backdrop.ToSetting(k)).Should().Be(k);
        Backdrop.NeedsHardware(BackdropKind.Transparent).Should().BeTrue();
        Backdrop.Effective(BackdropKind.Transparent, startedWithHardware: false).Should().Be(BackdropKind.Solid);
        Backdrop.Effective(BackdropKind.Transparent, startedWithHardware: true).Should().Be(BackdropKind.Transparent);
    }

    [Fact]
    public void RestartRequired_Transparent_AgainstSolidAndOtherHardwareModes()
    {
        Backdrop.RestartRequired(BackdropKind.Transparent, startedWithHardware: false).Should().BeTrue();  // Sólido → Transparente
        Backdrop.RestartRequired(BackdropKind.Solid, startedWithHardware: true).Should().BeTrue();         // Transparente → Sólido
        Backdrop.RestartRequired(BackdropKind.Transparent, startedWithHardware: true).Should().BeFalse();  // Acrílico/Mica → Transparente
        Backdrop.RestartRequired(BackdropKind.Acrylic, startedWithHardware: true).Should().BeFalse();      // Transparente → Acrílico
    }

    [Theory]
    [InlineData(0, 0.0)]
    [InlineData(45, 0.45)]
    [InlineData(80, 0.80)]
    [InlineData(95, 0.80)]
    [InlineData(-10, 0.0)]
    public void TintAlpha_Transparent_UsesOpacity_Clamped(int percent, double expected) =>
        Backdrop.TintAlpha(BackdropKind.Transparent, percent).Should().BeApproximately(expected, 1e-9);

    [Fact]
    public void TintAlpha_Transparent_DefaultIs60_AndSolidStaysOpaque()
    {
        Backdrop.TintAlpha(BackdropKind.Transparent).Should().BeApproximately(0.60, 1e-9);
        Backdrop.TintAlpha(BackdropKind.Solid, 10).Should().Be(1.0);
        Backdrop.TintAlpha(BackdropKind.Acrylic, 10).Should().Be(0.55);
    }

    [Fact]
    public void TintAlpha_Transparent_WithWindowsTransparencyOff_IsOpaque()
    {
        Backdrop.TintAlpha(BackdropKind.Transparent, 0, windowsTransparency: false).Should().Be(1.0);
        Backdrop.TintAlpha(BackdropKind.Transparent, 45, windowsTransparency: false).Should().Be(1.0);
        Backdrop.TintAlpha(BackdropKind.Transparent, 45, windowsTransparency: true).Should().BeApproximately(0.45, 1e-9);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(1, true)]
    [InlineData(0, false)]
    public void WindowsTransparencyEnabled_OnlyZeroTurnsItOff(int? value, bool expected) =>
        Backdrop.WindowsTransparencyEnabled(value).Should().Be(expected);

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(0, 0)]
    [InlineData(45, 45)]
    [InlineData(80, 80)]
    [InlineData(200, 80)]
    public void ClampTransparentOpacity(int input, int expected) => Backdrop.ClampTransparentOpacity(input).Should().Be(expected);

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
        g.Backdrop.Should().Be("Transparent");
        g.TransparentOpacity.Should().Be(60);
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
        s.General.Backdrop.Should().Be("Transparent");
        s.General.TransparentOpacity.Should().Be(60);
        s.General.Animations.Should().BeTrue();
    }

    [Fact]
    public void TransparentOpacity_RoundTrips_AndUnknownBackdropStaysSolid()
    {
        string path = Path.Combine(_dir, "settings.json");
        var store = new SettingsStore(path);
        store.Load();
        store.Update(s => s with { General = s.General with { Backdrop = "Transparent", TransparentOpacity = 70 } });
        var again = new SettingsStore(path).Load();
        again.General.Backdrop.Should().Be("Transparent");
        again.General.TransparentOpacity.Should().Be(70);
        Backdrop.Parse("Cristal").Should().Be(BackdropKind.Solid);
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
