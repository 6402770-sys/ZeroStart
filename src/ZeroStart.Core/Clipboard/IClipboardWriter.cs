namespace ZeroStart.Core.Clipboard;

/// <summary>Escribe texto en el portapapeles del sistema. La implementación vive en App/Platform.</summary>
public interface IClipboardWriter
{
    Task SetTextAsync(string text);
}
