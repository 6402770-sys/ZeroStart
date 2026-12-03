using System.Runtime.InteropServices;
using System.Windows;
using ZeroStart.Core.Clipboard;

namespace ZeroStart.App;

/// <summary>Escribe texto al portapapeles en el hilo UI; reintenta (5 × 30 ms) si otro proceso lo tiene abierto.</summary>
public sealed class WpfClipboardWriter : IClipboardWriter
{
    private const int ClipbrdECantOpen = unchecked((int)0x800401D0);
    private const int Attempts = 5;

    public Task SetTextAsync(string text)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null) return Task.CompletedTask;
        return dispatcher.InvokeAsync(() => SetWithRetryAsync(text)).Task.Unwrap();
    }

    private static async Task SetWithRetryAsync(string text)
    {
        for (int i = 1; ; i++)
        {
            try
            {
                Clipboard.SetDataObject(text, copy: true);
                return;
            }
            catch (COMException ex) when (ex.HResult == ClipbrdECantOpen && i < Attempts)
            {
                await Task.Delay(30);
            }
        }
    }
}
