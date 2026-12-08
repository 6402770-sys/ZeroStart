using FluentAssertions;
using ZeroStart.Core.Appearance;
using ZeroStart.Core.Settings;

namespace ZeroStart.Core.Tests.Appearance;

public sealed class AppearancePreviewTests
{
    [Theory]
    [InlineData(BackdropKind.Solid, 1.0)]
    [InlineData(BackdropKind.Mica, 0.9)]
    [InlineData(BackdropKind.Acrylic, 0.78)]
    public void SurfaceOpacity_PorFondo(BackdropKind kind, double expected) =>
        AppearancePreview.SurfaceOpacity(kind).Should().Be(expected);

    [Theory]
    [InlineData(45, 0.45)]
    [InlineData(0, 0.0)]
    [InlineData(150, 0.80)]
    public void SurfaceOpacity_Transparente_UsaLaOpacidadAcotada(int percent, double expected) =>
        AppearancePreview.SurfaceOpacity(BackdropKind.Transparent, percent).Should().BeApproximately(expected, 1e-9);

    [Fact]
    public void SurfaceOpacity_MenosOpacoCuantoMasTranslucido()
    {
        AppearancePreview.SurfaceOpacity(BackdropKind.Acrylic).Should().BeLessThan(AppearancePreview.SurfaceOpacity(BackdropKind.Mica));
        AppearancePreview.SurfaceOpacity(BackdropKind.Mica).Should().BeLessThan(AppearancePreview.SurfaceOpacity(BackdropKind.Solid));
    }

    [Fact]
    public void DesktopGradient_OscureceYAclaraElAcento()
    {
        var accent = new Rgb(0, 120, 212);
        var (start, end) = AppearancePreview.DesktopGradient(accent);
        start.Should().Be(ColorMath.TowardBlack(accent, 0.45));
        end.Should().Be(ColorMath.TowardWhite(accent, 0.25));
        ColorMath.Luminance(start).Should().BeLessThan(ColorMath.Luminance(accent));
        ColorMath.Luminance(end).Should().BeGreaterThan(ColorMath.Luminance(accent));
    }

    [Fact]
    public void AccentTintAlpha_16OscuroY12Claro()
    {
        AppearancePreview.AccentTintAlpha(dark: true).Should().Be(0.16);
        AppearancePreview.AccentTintAlpha(dark: false).Should().Be(0.12);
    }

    [Fact]
    public void PageCategory_MapaDeLasDiezPaginas()
    {
        AppearancePreview.PageCategory(SettingsPage.General).Should().Be("Accesorios");
        AppearancePreview.PageCategory(SettingsPage.Apps).Should().Be("Desarrollo");
        AppearancePreview.PageCategory(SettingsPage.Files).Should().Be("Productividad");
        AppearancePreview.PageCategory(SettingsPage.Clipboard).Should().Be("Creatividad");
        AppearancePreview.PageCategory(SettingsPage.Snippets).Should().Be("Multimedia");
        AppearancePreview.PageCategory(SettingsPage.Web).Should().Be("Internet");
        AppearancePreview.PageCategory(SettingsPage.Windows).Should().Be("Juegos");
        AppearancePreview.PageCategory(SettingsPage.Shortcuts).Should().Be("Sistema");
        AppearancePreview.PageCategory(SettingsPage.Appearance).Should().BeNull(); // acento del sistema
        AppearancePreview.PageCategory(SettingsPage.About).Should().Be("Otros");
    }

    [Fact]
    public void PageCategory_LasCategoriasExistenEnLaPaleta()
    {
        foreach (var page in Enum.GetValues<SettingsPage>())
            if (AppearancePreview.PageCategory(page) is { } c)
                CategoryPalette.Named.Should().ContainKey(c);
    }
}
