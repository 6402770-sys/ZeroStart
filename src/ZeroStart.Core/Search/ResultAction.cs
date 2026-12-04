namespace ZeroStart.Core.Search;

/// <summary>Qué hace la launcher después de ejecutar una acción.</summary>
public enum AfterAction
{
    /// <summary>Se oculta (lo normal al abrir algo).</summary>
    Hide,

    /// <summary>Se queda abierta tal cual (avisos, menú real de Windows).</summary>
    Stay,

    /// <summary>Se queda abierta y vuelve a buscar/armar el Inicio (renombrar, eliminar).</summary>
    Refresh,
}

/// <summary>
/// Edición en el lugar (Cambiar nombre): el panel muestra una caja con <see cref="Text"/> y la selección dada.
/// <see cref="Commit"/> recibe el texto y devuelve el mensaje de error en español o null si salió bien.
/// </summary>
public sealed record InlineEdit(string Text, int SelectStart, int SelectLength, Func<string, Task<string?>> Commit);

/// <summary>
/// Una acción de un resultado. <see cref="Group"/> separa grupos del panel con una línea fina (como el menú contextual de
/// Windows). <see cref="Secondary"/> marca la acción de Ctrl+Enter (si ninguna, es la segunda de la lista).
/// </summary>
public sealed record ResultAction(
    string Title,
    Shortcut? Shortcut,
    Func<ActionContext, Task> Execute,
    bool Destructive = false,
    int Group = 0,
    AfterAction After = AfterAction.Hide,
    InlineEdit? Edit = null,
    bool Secondary = false);
