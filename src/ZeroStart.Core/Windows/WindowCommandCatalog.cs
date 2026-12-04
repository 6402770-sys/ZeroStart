using ZeroStart.Core.Localization;

namespace ZeroStart.Core.Windows;

/// <summary>Comando de gestión de ventanas: id estable (clave de los atajos en settings), textos y acción.</summary>
public sealed record WindowCommand(string Id, string Title, string Glyph, string[] Aliases, Action<IWindowService, nint> Run);

/// <summary>Catálogo único de comandos de ventana, compartido por el provider y por los atajos globales.</summary>
public static class WindowCommandCatalog
{
    /// <summary>
    /// El título sigue al idioma; el título del otro idioma se suma a las palabras clave, así cada comando se encuentra por su
    /// nombre en español y en inglés sea cual sea el idioma de la interfaz.
    /// </summary>
    private static WindowCommand Cmd(string id, string titleEs, string titleEn, string glyph, string[] aliases, Action<IWindowService, nint> run) =>
        new(id, L.T(titleEs, titleEn), glyph, [.. aliases, L.T(titleEn, titleEs)], run);

    private static WindowCommand Lay(string id, string titleEs, string titleEn, string glyph, WindowLayout layout, params string[] aliases) =>
        Cmd(id, titleEs, titleEn, glyph, aliases, (s, h) => s.Apply(h, layout));

    // Los textos dependen del idioma: se construyen por idioma (LangCache), no al inicializar el tipo.
    private static readonly LangCache<IReadOnlyList<WindowCommand>> Cache = new(Build);

    public static IReadOnlyList<WindowCommand> All => Cache.Value;

    private static IReadOnlyList<WindowCommand> Build() =>
    [
        Lay("window.left-half", "Mitad izquierda", "Left half", "", WindowLayout.LeftHalf, "left half", "snap left", "izquierda"),
        Lay("window.right-half", "Mitad derecha", "Right half", "", WindowLayout.RightHalf, "right half", "snap right", "derecha"),
        Lay("window.top-half", "Mitad superior", "Top half", "", WindowLayout.TopHalf, "top half", "arriba"),
        Lay("window.bottom-half", "Mitad inferior", "Bottom half", "", WindowLayout.BottomHalf, "bottom half", "abajo"),
        Lay("window.left-third", "Tercio izquierdo", "Left third", "", WindowLayout.LeftThird, "left third", "first third"),
        Lay("window.center-third", "Tercio central", "Center third", "", WindowLayout.CenterThird, "center third", "middle third", "tercio del medio"),
        Lay("window.right-third", "Tercio derecho", "Right third", "", WindowLayout.RightThird, "right third", "last third"),
        Lay("window.left-two-thirds", "Dos tercios a la izquierda", "Left two thirds", "", WindowLayout.LeftTwoThirds, "left two thirds", "two thirds left"),
        Lay("window.right-two-thirds", "Dos tercios a la derecha", "Right two thirds", "", WindowLayout.RightTwoThirds, "right two thirds", "two thirds right"),
        Cmd("window.maximize", "Maximizar ventana", "Maximize window", "", ["maximize", "maximize window", "fullscreen", "pantalla completa", "maximizar"], (s, h) => s.Maximize(h)),
        Lay("window.center", "Centrar ventana", "Center window", "", WindowLayout.Center, "center", "center window", "centrar"),
        Cmd("window.restore", "Restaurar ventana", "Restore window", "", ["restore", "restore window", "restaurar", "unsnap"], (s, h) => s.Restore(h)),
        Cmd("window.minimize", "Minimizar ventana", "Minimize window", "", ["minimize", "minimize window", "minimizar"], (s, h) => s.Minimize(h)),
        Cmd("window.next-monitor", "Mover al siguiente monitor", "Move to next monitor", "", ["next display", "next monitor", "move to next display", "otra pantalla", "siguiente pantalla"], (s, h) => s.MoveToNextMonitor(h)),
        Cmd("window.topmost", "Siempre encima (activar/desactivar)", "Always on top (toggle)", "", ["always on top", "pin window", "topmost", "siempre visible", "fijar ventana"], (s, h) => s.ToggleTopmost(h)),
    ];

    public static WindowCommand? Find(string id)
    {
        foreach (var c in All) if (c.Id == id) return c;
        return null;
    }
}
