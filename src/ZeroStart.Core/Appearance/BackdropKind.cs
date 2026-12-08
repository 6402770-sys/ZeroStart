namespace ZeroStart.Core.Appearance;

/// <summary>Fondo de la launcher: Transparente, Acrílico y Mica (render por hardware) o Sólido (render por software, bajo consumo).</summary>
public enum BackdropKind { Acrylic, Mica, Solid, Transparent }

public static class Backdrop
{
    public const string Acrylic = "Acrylic";
    public const string Mica = "Mica";
    public const string Solid = "Solid";
    public const string Transparent = "Transparent";

    /// <summary>Opacidad (%) del tinte del fondo Transparente por defecto.</summary>
    public const int DefaultTransparentOpacity = 60;

    /// <summary>Tope (%) de la opacidad configurable del fondo Transparente.</summary>
    public const int MaxTransparentOpacity = 80;

    /// <summary>Texto de settings.json → enum. Cualquier valor desconocido o vacío da Sólido (así un settings raro no rompe nada; el default de fábrica es Transparente).</summary>
    public static BackdropKind Parse(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "mica" => BackdropKind.Mica,
        "acrylic" => BackdropKind.Acrylic,
        "transparent" => BackdropKind.Transparent,
        _ => BackdropKind.Solid,
    };

    public static string ToSetting(BackdropKind kind) => kind switch
    {
        BackdropKind.Mica => Mica,
        BackdropKind.Acrylic => Acrylic,
        BackdropKind.Transparent => Transparent,
        _ => Solid,
    };

    /// <summary>Transparente, Acrílico y Mica necesitan render por hardware; Sólido usa el render por software.</summary>
    public static bool NeedsHardware(BackdropKind kind) => kind != BackdropKind.Solid;

    /// <summary>
    /// Fondo que se ve de verdad: el modo de render se fija al arrancar el proceso. Si arrancó por software, el fondo
    /// queda Sólido hasta reiniciar aunque el setting diga otra cosa.
    /// </summary>
    public static BackdropKind Effective(BackdropKind setting, bool startedWithHardware) =>
        startedWithHardware ? setting : BackdropKind.Solid;

    /// <summary>Cambiar entre Sólido y los otros modos requiere reiniciar (el modo de render es por proceso).</summary>
    public static bool RestartRequired(BackdropKind setting, bool startedWithHardware) =>
        NeedsHardware(setting) != startedWithHardware;

    /// <summary>Valor EnableTransparency de la clave Personalize de Windows (nulo = ausente) → ¿la transparencia de Windows está prendida? Solo 0 la apaga.</summary>
    public static bool WindowsTransparencyEnabled(int? enableTransparency) => enableTransparency != 0;

    /// <summary>Lleva la opacidad configurable del fondo Transparente (%) al rango 0 a 80.</summary>
    public static int ClampTransparentOpacity(int percent) => Math.Clamp(percent, 0, MaxTransparentOpacity);

    /// <summary>
    /// Opacidad del tinte de legibilidad sobre el fondo (1 en Sólido: allí el fondo ya es opaco). En Transparente es
    /// <paramref name="transparentOpacity"/> / 100 (acotada a 0 a 80 %), o 1 si la transparencia de Windows está apagada
    /// (<paramref name="windowsTransparency"/> = false): sin ella no hay nada que ver detrás, así que el tinte pasa a opaco.
    /// </summary>
    public static double TintAlpha(BackdropKind kind, int transparentOpacity = DefaultTransparentOpacity, bool windowsTransparency = true) => kind switch
    {
        BackdropKind.Transparent => windowsTransparency ? ClampTransparentOpacity(transparentOpacity) / 100.0 : 1.0,
        BackdropKind.Acrylic => 0.55,
        BackdropKind.Mica => 0.30,
        _ => 1.0,
    };
}
