namespace ZeroStart.Core.Search;

/// <summary>
/// Contexto de ejecución de una acción. <see cref="Host"/> es la launcher (avisos, menú real de Windows); null en tests
/// y en acciones que no lo necesitan.
/// </summary>
public sealed record ActionContext(IActionHost? Host = null);

/// <summary>Lo que una acción puede pedirle a la launcher.</summary>
public interface IActionHost
{
    /// <summary>Aviso corto (2 s) en la launcher.</summary>
    void Notify(string message);

    /// <summary>
    /// Muestra el menú contextual real de Windows para <paramref name="path"/> donde está el panel de acciones, con la
    /// launcher como dueña. Devuelve true si el usuario eligió un comando (la launcher se oculta); false si cerró el menú.
    /// </summary>
    Task<bool> ShowShellMenuAsync(string path);

    /// <summary>Pasa la launcher al modo exploración de <paramref name="folder"/> (el texto de la búsqueda pasa a ser la ruta + una barra invertida).</summary>
    void ExploreFolder(string folder);
}
