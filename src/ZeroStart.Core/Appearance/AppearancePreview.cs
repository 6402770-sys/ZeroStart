using ZeroStart.Core.Settings;

namespace ZeroStart.Core.Appearance;

/// <summary>
/// Lógica pura de la configuración visual (F3b): opacidad de la superficie de la vista previa por fondo, gradiente del
/// "escritorio" simulado, tinte de acento y color de cada página de la configuración. Sin WPF.
/// </summary>
public static class AppearancePreview
{
    /// <summary>Opacidad de la mini launcher de la vista previa según el fondo elegido (así se nota el "escritorio" detrás).</summary>
    public static double SurfaceOpacity(BackdropKind kind, int transparentOpacity = Backdrop.DefaultTransparentOpacity) => kind switch
    {
        BackdropKind.Transparent => Backdrop.ClampTransparentOpacity(transparentOpacity) / 100.0,
        BackdropKind.Acrylic => 0.78,
        BackdropKind.Mica => 0.90,
        _ => 1.0,
    };

    /// <summary>Gradiente diagonal del escritorio simulado: acento oscurecido 45 % hacia negro → acento aclarado 25 % hacia blanco.</summary>
    public static (Rgb Start, Rgb End) DesktopGradient(Rgb accent) =>
        (ColorMath.TowardBlack(accent, 0.45), ColorMath.TowardWhite(accent, 0.25));

    /// <summary>Opacidad del tinte de acento (baldosa de la página Apariencia): 16 % en oscuro, 12 % en claro (igual que la paleta de categorías).</summary>
    public static double AccentTintAlpha(bool dark) => dark ? 0.16 : 0.12;

    /// <summary>
    /// Categoría de la paleta cuyo color usa la baldosa de cada página de la configuración. <c>null</c> = color de acento del
    /// sistema (página Apariencia).
    /// </summary>
    public static string? PageCategory(SettingsPage page) => page switch
    {
        SettingsPage.General => "Accesorios",
        SettingsPage.Apps => "Desarrollo",
        SettingsPage.Files => "Productividad",
        SettingsPage.Clipboard => "Creatividad",
        SettingsPage.Snippets => "Multimedia",
        SettingsPage.Web => "Internet",
        SettingsPage.Windows => "Juegos",
        SettingsPage.Shortcuts => "Sistema",
        SettingsPage.Appearance => null,
        _ => "Otros", // Acerca de
    };
}
