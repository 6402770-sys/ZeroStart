namespace ZeroStart.Core.Windows;

/// <summary>Comando de gestión de ventanas: id estable (clave de los atajos en settings), textos y acción.</summary>
public sealed record WindowCommand(string Id, string Title, string Glyph, string[] Aliases, Action<IWindowService, nint> Run);

/// <summary>Catálogo único de comandos de ventana, compartido por el provider y por los atajos globales.</summary>
public static class WindowCommandCatalog
{
    private static WindowCommand L(string id, string title, string glyph, WindowLayout layout, params string[] aliases) =>
        new(id, title, glyph, aliases, (s, h) => s.Apply(h, layout));

    public static IReadOnlyList<WindowCommand> All { get; } =
    [
        L("window.left-half", "Mitad izquierda", "", WindowLayout.LeftHalf, "left half", "snap left", "izquierda"),
        L("window.right-half", "Mitad derecha", "", WindowLayout.RightHalf, "right half", "snap right", "derecha"),
        L("window.top-half", "Mitad superior", "", WindowLayout.TopHalf, "top half", "arriba"),
        L("window.bottom-half", "Mitad inferior", "", WindowLayout.BottomHalf, "bottom half", "abajo"),
        L("window.left-third", "Tercio izquierdo", "", WindowLayout.LeftThird, "left third", "first third"),
        L("window.center-third", "Tercio central", "", WindowLayout.CenterThird, "center third", "middle third", "tercio del medio"),
        L("window.right-third", "Tercio derecho", "", WindowLayout.RightThird, "right third", "last third"),
        L("window.left-two-thirds", "Dos tercios a la izquierda", "", WindowLayout.LeftTwoThirds, "left two thirds", "two thirds left"),
        L("window.right-two-thirds", "Dos tercios a la derecha", "", WindowLayout.RightTwoThirds, "right two thirds", "two thirds right"),
        new("window.maximize", "Maximizar ventana", "", ["maximize", "maximize window", "fullscreen", "pantalla completa", "maximizar"], (s, h) => s.Maximize(h)),
        L("window.center", "Centrar ventana", "", WindowLayout.Center, "center", "center window", "centrar"),
        new("window.restore", "Restaurar ventana", "", ["restore", "restore window", "restaurar", "unsnap"], (s, h) => s.Restore(h)),
        new("window.minimize", "Minimizar ventana", "", ["minimize", "minimize window", "minimizar"], (s, h) => s.Minimize(h)),
        new("window.next-monitor", "Mover al siguiente monitor", "", ["next display", "next monitor", "move to next display", "otra pantalla", "siguiente pantalla"], (s, h) => s.MoveToNextMonitor(h)),
        new("window.topmost", "Siempre encima (activar/desactivar)", "", ["always on top", "pin window", "topmost", "siempre visible", "fijar ventana"], (s, h) => s.ToggleTopmost(h)),
    ];

    public static WindowCommand? Find(string id)
    {
        foreach (var c in All) if (c.Id == id) return c;
        return null;
    }
}
