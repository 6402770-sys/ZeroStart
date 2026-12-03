namespace ZeroStart.Core.Search;

/// <summary>Vista previa opcional de un resultado (panel derecho): texto, imagen (PNG) o lista de archivos + metadatos.</summary>
public sealed record ResultPreview(
    string? Text,
    string? ImagePath,
    IReadOnlyList<string>? Files,
    IReadOnlyList<string> Meta);
