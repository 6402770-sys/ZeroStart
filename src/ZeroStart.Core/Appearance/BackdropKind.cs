namespace ZeroStart.Core.Appearance;

/// <summary>Fondo de la launcher: Acrílico y Mica (render por hardware) o Sólido (render por software, bajo consumo).</summary>
public enum BackdropKind { Acrylic, Mica, Solid }

public static class Backdrop
{
    public const string Acrylic = "Acrylic";
    public const string Mica = "Mica";
    public const string Solid = "Solid";

    /// <summary>Texto de settings.json → enum. Cualquier valor desconocido o vacío da Sólido (el default: cumple el presupuesto de RAM).</summary>
    public static BackdropKind Parse(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "mica" => BackdropKind.Mica,
        "acrylic" => BackdropKind.Acrylic,
        _ => BackdropKind.Solid,
    };

    public static string ToSetting(BackdropKind kind) => kind switch
    {
        BackdropKind.Mica => Mica,
        BackdropKind.Acrylic => Acrylic,
        _ => Solid,
    };

    /// <summary>Acrílico y Mica necesitan render por hardware; Sólido usa el render por software.</summary>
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

    /// <summary>Opacidad del tinte de legibilidad sobre el fondo (0 en Sólido: allí el fondo ya es opaco).</summary>
    public static double TintAlpha(BackdropKind kind) => kind switch
    {
        BackdropKind.Acrylic => 0.55,
        BackdropKind.Mica => 0.30,
        _ => 1.0,
    };
}
