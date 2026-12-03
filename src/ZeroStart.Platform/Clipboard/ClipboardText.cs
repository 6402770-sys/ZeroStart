namespace ZeroStart.Platform.Clipboard;

/// <summary>Lectura puntual del texto actual del portapapeles (para el placeholder {clipboard} de los snippets).</summary>
public static class ClipboardText
{
    /// <summary>Texto actual o null si no hay texto, es demasiado grande o el portapapeles está ocupado.</summary>
    public static string? Read()
    {
        if (!ClipboardNative.OpenWithRetry(0, 5, 10)) return null;
        try { return ClipboardNative.ReadText(); }
        finally { ClipboardNative.Close(); }
    }
}
