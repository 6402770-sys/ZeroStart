namespace ZeroStart.Core.Search;

public enum IconKind { None, FilePath, Aumid, Glyph }

/// <summary>Referencia a un ícono: ruta de archivo, AUMID o nombre de glifo.</summary>
public sealed record IconRef(IconKind Kind, string? Value)
{
    public static IconRef None { get; } = new(IconKind.None, null);
    public static IconRef FromPath(string path) => new(IconKind.FilePath, path);
    public static IconRef FromAumid(string aumid) => new(IconKind.Aumid, aumid);
    public static IconRef FromGlyph(string glyphName) => new(IconKind.Glyph, glyphName);
}
