using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;
using ZeroStart.Core.Clipboard;
using ZeroStart.Core.Settings;
using ZeroStart.Platform.Shell;

namespace ZeroStart.Platform.Clipboard;

/// <summary>
/// Escucha el portapapeles (AddClipboardFormatListener sobre una ventana message-only creada en el hilo que llama a
/// <see cref="Start"/>, normalmente el de UI). En WM_CLIPBOARDUPDATE solo lee y copia los bytes (portapapeles abierto
/// el mínimo tiempo); hash, PNG y SQLite van en el pool. Sin timers ni polling: el SO avisa los cambios.
/// </summary>
public sealed class ClipboardListener : IDisposable
{
    private const string ClassName = "ZeroStart.ClipboardListener";
    private const int OpenAttempts = 5;
    private const int OpenDelayMs = 10;

    private static ClipboardListener? s_active;

    private readonly ClipboardStore _store;
    private readonly Func<ClipboardSettings> _settings;
    private HWND _hwnd;
    private bool _listening;

    public ClipboardListener(ClipboardStore store, Func<ClipboardSettings> settings)
    {
        _store = store;
        _settings = settings;
    }

    public unsafe bool Start()
    {
        if (!_hwnd.IsNull) return true;
        s_active = this;
        var module = PInvoke.GetModuleHandle(default(PCWSTR));
        fixed (char* name = ClassName)
        {
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                lpfnWndProc = &WndProc,
                hInstance = new HINSTANCE(module.Value),
                lpszClassName = name,
            };
            PInvoke.RegisterClassEx(in wc); // si ya estaba registrada devuelve 0 y alcanza igual
            _hwnd = PInvoke.CreateWindowEx(0, name, default(PCWSTR), 0, 0, 0, 0, 0,
                new HWND((void*)-3 /* HWND_MESSAGE */), default, wc.hInstance, null);
        }
        if (_hwnd.IsNull) { s_active = null; return false; }
        _listening = PInvoke.AddClipboardFormatListener(_hwnd);
        return _listening;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static unsafe LRESULT WndProc(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam)
    {
        if (msg == PInvoke.WM_CLIPBOARDUPDATE)
        {
            s_active?.OnUpdate();
            return new LRESULT(0);
        }
        return PInvoke.DefWindowProc(hwnd, msg, wParam, lParam);
    }

    private nint HandleValue() { unsafe { return (nint)_hwnd.Value; } }

    private void OnUpdate()
    {
        try { _ = HandleAsync(); }
        catch (Exception ex) { Debug.WriteLine("Clipboard: " + ex); }
    }

    private async Task HandleAsync()
    {
        try
        {
            if (!_settings().Enabled) return;
            if (ClipboardNative.IsAvailable(ClipboardNative.FmtInternal)
                || ClipboardNative.IsAvailable(ClipboardNative.FmtExcludeMonitor)
                || ClipboardNative.IsAvailable(ClipboardNative.FmtViewerIgnore)) return;

            string? app = OwnerExe();
            if (app is not null && IsExcluded(app, _settings().ExcludedApps)) return;

            bool opened = false;
            for (int i = 0; i < OpenAttempts && !(opened = ClipboardNative.TryOpen(HandleValue())); i++)
                await Task.Delay(OpenDelayMs);
            if (!opened) return;

            string? text = null;
            IReadOnlyList<string>? files = null;
            byte[]? dib = null;
            try
            {
                if (ClipboardNative.IsHistoryOptOut()) return;
                files = ClipboardNative.ReadFiles();
                if (files is null) text = ClipboardNative.ReadText();
                if (files is null && text is null) dib = ClipboardNative.ReadDib(out _, out _);
            }
            finally { ClipboardNative.Close(); }

            if (files is null && text is null && dib is null) return;
            _ = Task.Run(() => Store(text, files, dib, app));
        }
        catch (Exception ex)
        {
            Debug.WriteLine("Clipboard: " + ex);
        }
    }

    private static bool IsExcluded(string exe, IReadOnlyList<string> excluded)
    {
        foreach (var e in excluded)
        {
            if (string.IsNullOrWhiteSpace(e)) continue;
            string x = e.Trim();
            if (string.Equals(x, exe, StringComparison.OrdinalIgnoreCase)
                || string.Equals(x + ".exe", exe, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    /// <summary>Nombre del exe (ej. "chrome.exe") del proceso dueño del portapapeles, o null.</summary>
    private static unsafe string? OwnerExe()
    {
        try
        {
            var owner = PInvoke.GetClipboardOwner();
            if (owner.IsNull) return null;
            uint pid = 0;
            if (PInvoke.GetWindowThreadProcessId(owner, &pid) == 0 || pid == 0) return null;
            using var p = Process.GetProcessById((int)pid);
            return p.ProcessName + ".exe";
        }
        catch
        {
            return null;
        }
    }

    private void Store(string? text, IReadOnlyList<string>? files, byte[]? dib, string? app)
    {
        try
        {
            if (files is not null)
            {
                _store.Add(NewClipboardEntry.ForFiles(files, Hash("F:", string.Join('\n', files)), app));
            }
            else if (text is not null)
            {
                if (string.IsNullOrWhiteSpace(text)) return;
                _store.Add(NewClipboardEntry.ForText(text, Hash("T:", text), app));
            }
            else if (dib is not null)
            {
                string hash = Convert.ToHexString(SHA256.HashData(dib)).ToLowerInvariant();
                if (_store.TouchByHash(hash)) return;
                if (!ClipboardNative.DibToBgra(dib, out int w, out int h, out byte[] bgra)) return;
                Directory.CreateDirectory(_store.ImagesDir);
                string path = _store.ImagePathFor(hash);
                string tmp = path + ".tmp";
                using (var fs = File.Create(tmp)) PngWriter.Write(fs, w, h, bgra);
                File.Move(tmp, path, overwrite: true);
                _store.Add(NewClipboardEntry.ForImage(path, w, h, hash, app));
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine("Clipboard store: " + ex);
        }
    }

    private static string Hash(string prefix, string content) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(prefix + content))).ToLowerInvariant();

    public void Dispose()
    {
        if (_hwnd.IsNull) return;
        if (_listening) PInvoke.RemoveClipboardFormatListener(_hwnd);
        PInvoke.DestroyWindow(_hwnd);
        _hwnd = default;
        s_active = null;
    }
}
