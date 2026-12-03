namespace ZeroStart.Core.Clipboard;

public enum ClipboardKind { Text = 0, Image = 1, Files = 2 }

/// <summary>Entrada del historial. Text = texto (Kind Text); Files = rutas (Kind Files); ImagePath = PNG en disco.</summary>
public sealed record ClipboardEntry(
    long Id,
    ClipboardKind Kind,
    string? Text,
    IReadOnlyList<string> Files,
    string? ImagePath,
    int Width,
    int Height,
    string Hash,
    string? SourceApp,
    DateTimeOffset CreatedUtc,
    DateTimeOffset LastUsedUtc,
    bool Pinned);

/// <summary>Contenido capturado, antes de entrar al historial.</summary>
public sealed record NewClipboardEntry(
    ClipboardKind Kind,
    string? Text,
    IReadOnlyList<string> Files,
    string? ImagePath,
    int Width,
    int Height,
    string Hash,
    string? SourceApp)
{
    public static NewClipboardEntry ForText(string text, string hash, string? app) =>
        new(ClipboardKind.Text, text, [], null, 0, 0, hash, app);

    public static NewClipboardEntry ForFiles(IReadOnlyList<string> files, string hash, string? app) =>
        new(ClipboardKind.Files, null, files, null, 0, 0, hash, app);

    public static NewClipboardEntry ForImage(string imagePath, int width, int height, string hash, string? app) =>
        new(ClipboardKind.Image, null, [], imagePath, width, height, hash, app);
}
