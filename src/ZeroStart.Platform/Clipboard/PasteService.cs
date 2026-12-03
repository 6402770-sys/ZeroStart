using System.Diagnostics;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using ZeroStart.Core.Clipboard;
using ZeroStart.Platform.Input;
using ZeroStart.Platform.Windowing;

namespace ZeroStart.Platform.Clipboard;

/// <summary>
/// Pega en la ventana previa: escribe el contenido al portapapeles (con el marcador interno, así el listener no lo
/// duplica), devuelve el foco a la ventana capturada por <see cref="PreviousWindowTracker"/> y manda Ctrl+V.
/// Si esa ventana ya no existe, solo copia. El Ctrl+V solo se manda si el foco llegó a la ventana (o a un proceso
/// hermano de la misma): nunca a una ventana equivocada.
/// </summary>
public sealed class PasteService : IPasteService
{
    private const int RestoreDelayMs = 400;
    private const int FocusTimeoutMs = 600;
    private const int FocusSettleMs = 40;

    private readonly PreviousWindowTracker _previous;

    public PasteService(PreviousWindowTracker previous) => _previous = previous;

    public Task PasteTextAsync(string text, bool restoreOriginal = false) =>
        PasteAsync(() => ClipboardNative.WriteText(text), restoreOriginal);

    public Task PasteFilesAsync(IReadOnlyList<string> paths, bool restoreOriginal = false) =>
        PasteAsync(() => ClipboardNative.WriteFiles(paths), restoreOriginal);

    public Task PasteImageAsync(string pngPath, bool restoreOriginal = false) =>
        PasteAsync(() => WriteImageFile(pngPath), restoreOriginal);

    public Task CopyAsync(ClipboardEntry entry) => entry.Kind switch
    {
        ClipboardKind.Text => WriteAsync(() => ClipboardNative.WriteText(entry.Text ?? ""), restoreOriginal: false),
        ClipboardKind.Files => WriteAsync(() => ClipboardNative.WriteFiles(entry.Files), restoreOriginal: false),
        ClipboardKind.Image when entry.ImagePath is { } p => WriteAsync(() => WriteImageFile(p), restoreOriginal: false),
        _ => Task.CompletedTask,
    };

    private static bool WriteImageFile(string pngPath)
    {
        if (!PngReader.TryRead(pngPath, out int w, out int h, out byte[] bgra)) return false;
        byte[]? png = null;
        try { png = File.ReadAllBytes(pngPath); } catch { /* solo DIB */ }
        return ClipboardNative.WriteImage(w, h, bgra, png);
    }

    /// <summary>Escribe (en el pool) y devuelve el snapshot previo si se pidió restaurar.</summary>
    private static Task<ClipboardNative.Snapshot?> WriteAsync(Func<bool> write, bool restoreOriginal) =>
        Task.Run(() =>
        {
            if (!ClipboardNative.OpenWithRetry(0)) return null;
            try
            {
                var snap = restoreOriginal ? ClipboardNative.ReadSnapshot() : null;
                ClipboardNative.Empty();
                ClipboardNative.MarkInternal();
                write();
                return snap;
            }
            finally { ClipboardNative.Close(); }
        });

    /// <summary>
    /// Pega en la ventana en primer plano sin tocar el foco. Si <paramref name="restoreOriginal"/>, el portapapeles
    /// previo se restaura ~400 ms después. Ctrl+V va marcado como evento propio (el hook no lo procesa).
    /// </summary>
    public async Task PasteTextToForegroundAsync(string text, bool restoreOriginal = false, Action? beforePaste = null)
    {
        var snap = await WriteAsync(() => ClipboardNative.WriteText(text), restoreOriginal);
        try { beforePaste?.Invoke(); }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine("beforePaste: " + ex.GetType().Name); }
        SendCtrlV();
        await RestoreAsync(snap);
    }

    private async Task PasteAsync(Func<bool> write, bool restoreOriginal)
    {
        var snap = await WriteAsync(write, restoreOriginal);
        if (!_previous.IsAlive) return;

        nint target = _previous.Hwnd;
        ForegroundWindow.ForceForeground(target);
        if (!await WaitForFocusAsync(target)) return;
        await Task.Delay(FocusSettleMs);
        SendCtrlV();
        await RestoreAsync(snap);
    }

    private static async Task RestoreAsync(ClipboardNative.Snapshot? snap)
    {
        if (snap is null) return;
        await Task.Delay(RestoreDelayMs);
        await Task.Run(() =>
        {
            if (!ClipboardNative.OpenWithRetry(0)) return;
            try
            {
                ClipboardNative.Empty();
                ClipboardNative.MarkInternal();
                ClipboardNative.WriteSnapshot(snap);
            }
            finally { ClipboardNative.Close(); }
        });
    }

    /// <summary>Espera acotada (no es polling en reposo) a que el foco llegue a la ventana destino.</summary>
    private static async Task<bool> WaitForFocusAsync(nint target)
    {
        var sw = Stopwatch.StartNew();
        while (true)
        {
            var fg = PInvoke.GetForegroundWindow();
            if (IsTarget(fg, target)) return true;
            if (sw.ElapsedMilliseconds > FocusTimeoutMs) return false;
            await Task.Delay(15);
        }
    }

    private static bool IsTarget(HWND fg, nint target)
    {
        unsafe { if ((nint)fg.Value == target) return true; }
        return SameProcess(fg, new HWND(target));
    }

    private static unsafe bool SameProcess(HWND a, HWND b)
    {
        if (a.IsNull || b.IsNull) return false;
        uint pa = 0, pb = 0;
        PInvoke.GetWindowThreadProcessId(a, &pa);
        PInvoke.GetWindowThreadProcessId(b, &pb);
        return pa != 0 && pa == pb;
    }

    private static unsafe void SendCtrlV()
    {
        INPUT* inputs = stackalloc INPUT[4];
        (VIRTUAL_KEY Key, bool Up)[] seq =
        [
            (VIRTUAL_KEY.VK_CONTROL, false), (VIRTUAL_KEY.VK_V, false),
            (VIRTUAL_KEY.VK_V, true), (VIRTUAL_KEY.VK_CONTROL, true),
        ];
        for (int i = 0; i < 4; i++)
        {
            inputs[i] = default;
            inputs[i].type = INPUT_TYPE.INPUT_KEYBOARD;
            inputs[i].ki.wVk = seq[i].Key;
            inputs[i].ki.dwExtraInfo = KeyboardHook.InjectedMarker; // evento propio: el hook (Win/snippets) lo ignora
            inputs[i].ki.dwFlags = seq[i].Up ? KEYBD_EVENT_FLAGS.KEYEVENTF_KEYUP : 0;
        }
        PInvoke.SendInput(4, inputs, sizeof(INPUT));
    }
}
