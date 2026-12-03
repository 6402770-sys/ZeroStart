using System.Security.Cryptography;
using System.Text;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Shell;
using ZeroStart.Core;
using ZeroStart.Core.Icons;
using ZeroStart.Core.Search;

namespace ZeroStart.Platform.Shell;

/// <summary>
/// Íconos de apps y archivos como PNG en disco. Cada ícono sale de IShellItemImageFactory (en un único hilo STA con
/// cola, máx. 1 concurrente) y se guarda en <c>icons\{sha1}_{size}.png</c>. La consulta de caché no toca COM.
/// Caché: un PNG vale 30 días (después se regenera); no se invalida por cambios del exe de la app (simple a propósito).
/// Archivos: la clave es la extensión (los íconos de .pdf/.txt… son iguales) salvo exe/lnk/ico/etc. y carpetas,
/// que usan la ruta, para no llenar el disco con un PNG por archivo.
/// </summary>
public sealed class IconService : IIconSource, IDisposable
{
    private static readonly TimeSpan MaxAge = TimeSpan.FromDays(30);
    private static readonly HashSet<string> PerFileExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".exe", ".lnk", ".ico", ".url", ".msi", ".scr", ".cur", ".ani", ".appref-ms", ".dll", "" };

    private readonly string _dir;
    private readonly StaWorker _worker = new("ZeroStart.Icons");

    public IconService(string? cacheDir = null)
    {
        _dir = cacheDir ?? AppPaths.IconsDir;
        Directory.CreateDirectory(_dir);
    }

    public async ValueTask<string?> GetPngPathAsync(IconRef icon, int sizePx, CancellationToken ct)
    {
        if (sizePx <= 0 || string.IsNullOrEmpty(icon.Value)) return null;
        string? shellPath;
        string key;
        switch (icon.Kind)
        {
            case IconKind.Aumid:
                shellPath = @"shell:AppsFolder\" + icon.Value;
                key = "app:" + icon.Value;
                break;
            case IconKind.FilePath:
                shellPath = icon.Value;
                key = FileKey(icon.Value);
                break;
            default:
                return null;
        }

        string file = Path.Combine(_dir, Hash(key) + "_" + sizePx + ".png");
        if (IsFresh(file)) return file;

        ct.ThrowIfCancellationRequested();
        bool ok = await _worker.RunAsync(() => Render(shellPath, sizePx, file), ct).ConfigureAwait(false);
        return ok ? file : null;
    }

    private static bool IsFresh(string file)
    {
        try
        {
            var info = new FileInfo(file);
            return info.Exists && info.Length > 0 && DateTime.UtcNow - info.LastWriteTimeUtc < MaxAge;
        }
        catch { return false; }
    }

    private static string FileKey(string path)
    {
        try
        {
            if (Directory.Exists(path)) return "dir";
            string ext = Path.GetExtension(path);
            return PerFileExtensions.Contains(ext) ? "file:" + path.ToLowerInvariant() : "ext:" + ext.ToLowerInvariant();
        }
        catch { return "file:" + path.ToLowerInvariant(); }
    }

    private static string Hash(string key) => Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(key))).ToLowerInvariant();

    /// <summary>Corre en el hilo STA.</summary>
    private static unsafe bool Render(string shellPath, int size, string outFile)
    {
        IShellItem* item = null;
        IShellItemImageFactory* factory = null;
        HBITMAP hbm = default;
        try
        {
            if (PInvoke.SHCreateItemFromParsingName(shellPath, null, out item).Failed || item is null) return false;
            if (item->QueryInterface(out factory).Failed || factory is null) return false;
            factory->GetImage(new SIZE { cx = size, cy = size }, SIIGBF.SIIGBF_ICONONLY | SIIGBF.SIIGBF_BIGGERSIZEOK, &hbm);
            if (hbm.IsNull) return false;
            return SavePng(hbm, outFile);
        }
        catch (System.Runtime.InteropServices.COMException) { return false; }
        finally
        {
            if (!hbm.IsNull) PInvoke.DeleteObject(hbm);
            if (factory is not null) factory->Release();
            if (item is not null) item->Release();
        }
    }

    private static unsafe bool SavePng(HBITMAP hbm, string outFile)
    {
        BITMAP bm;
        if (PInvoke.GetObject(hbm, sizeof(BITMAP), &bm) == 0 || bm.bmWidth <= 0 || bm.bmHeight <= 0) return false;
        int w = bm.bmWidth, h = bm.bmHeight;

        var bmi = new BITMAPINFO();
        bmi.bmiHeader.biSize = (uint)sizeof(BITMAPINFOHEADER);
        bmi.bmiHeader.biWidth = w;
        bmi.bmiHeader.biHeight = -h; // de arriba hacia abajo
        bmi.bmiHeader.biPlanes = 1;
        bmi.bmiHeader.biBitCount = 32;
        bmi.bmiHeader.biCompression = 0; // BI_RGB

        byte[] pixels = new byte[w * h * 4];
        HDC dc = PInvoke.GetDC(HWND.Null);
        try
        {
            fixed (byte* p = pixels)
                if (PInvoke.GetDIBits(dc, hbm, 0, (uint)h, p, &bmi, DIB_USAGE.DIB_RGB_COLORS) == 0) return false;
        }
        finally { PInvoke.ReleaseDC(HWND.Null, dc); }

        // Si el bitmap no trae canal alpha (todo cero), se lo hace opaco.
        bool anyAlpha = false;
        for (int i = 3; i < pixels.Length; i += 4) if (pixels[i] != 0) { anyAlpha = true; break; }
        if (!anyAlpha) for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;

        string tmp = outFile + "." + Environment.CurrentManagedThreadId + ".tmp";
        try
        {
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                PngWriter.Write(fs, w, h, pixels);
            File.Move(tmp, outFile, overwrite: true);
            return true;
        }
        catch (IOException) { try { File.Delete(tmp); } catch { } return false; }
    }

    public void Dispose() => _worker.Dispose();
}
