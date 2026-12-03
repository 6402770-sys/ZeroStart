namespace ZeroStart.Core.Clipboard;

/// <summary>
/// Pega contenido en la ventana que estaba en primer plano antes de abrir ZeroStart (Platform lo implementa).
/// Las escrituras llevan el formato interno "ZeroStart.Internal" para que el listener no las duplique en el historial.
/// Si la ventana previa ya no existe, solo copia (no manda Ctrl+V).
/// </summary>
public interface IPasteService
{
    /// <param name="restoreOriginal">Restaura el portapapeles previo ~400 ms después de pegar (lo usan los snippets).</param>
    Task PasteTextAsync(string text, bool restoreOriginal = false);

    /// <summary>
    /// Pega en la ventana que está en primer plano AHORA (no cambia el foco ni usa la ventana previa): lo usa la
    /// autoexpansión de snippets. <paramref name="beforePaste"/> se invoca (en un hilo del pool) justo antes del
    /// Ctrl+V, p. ej. para mandar los backspaces de la keyword.
    /// </summary>
    Task PasteTextToForegroundAsync(string text, bool restoreOriginal = false, Action? beforePaste = null);

    Task PasteImageAsync(string pngPath, bool restoreOriginal = false);

    Task PasteFilesAsync(IReadOnlyList<string> paths, bool restoreOriginal = false);

    /// <summary>Solo deja la entrada en el portapapeles (sin pegar).</summary>
    Task CopyAsync(ClipboardEntry entry);
}
