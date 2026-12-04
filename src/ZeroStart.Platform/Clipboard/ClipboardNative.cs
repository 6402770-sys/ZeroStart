using System.Buffers.Binary;
using System.Text;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Memory;

namespace ZeroStart.Platform.Clipboard;

/// <summary>Lectura/escritura cruda del portapapeles con CsWin32. Todo lo que escribe lleva el marcador interno.</summary>
internal static unsafe class ClipboardNative
{
    public const uint CfDib = 8;
    public const uint CfUnicodeText = 13;
    public const uint CfHDrop = 15;
    public const uint CfDibV5 = 17;

    /// <summary>Más de 40 megapíxeles se saltea.</summary>
    public const long MaxPixels = 40_000_000;

    /// <summary>Texto de más de este largo no se guarda.</summary>
    public const int MaxTextChars = 2_000_000;

    public static readonly uint FmtInternal = PInvoke.RegisterClipboardFormat("ZeroStart.Internal");
    public static readonly uint FmtExcludeMonitor = PInvoke.RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
    public static readonly uint FmtViewerIgnore = PInvoke.RegisterClipboardFormat("Clipboard Viewer Ignore");
    public static readonly uint FmtCanInclude = PInvoke.RegisterClipboardFormat("CanIncludeInClipboardHistory");
    public static readonly uint FmtPng = PInvoke.RegisterClipboardFormat("PNG");
    public static readonly uint FmtDropEffect = PInvoke.RegisterClipboardFormat("Preferred DropEffect");

    /// <summary>Contenido tal cual estaba (para restaurarlo luego de pegar).</summary>
    public sealed record Snapshot(string? Text, byte[]? Dib, uint DibFormat, IReadOnlyList<string>? Files);

    public static bool IsAvailable(uint format) => PInvoke.IsClipboardFormatAvailable(format);

    public static bool TryOpen(nint owner) => PInvoke.OpenClipboard(new HWND(owner));

    public static void Close() => PInvoke.CloseClipboard();

    public static bool OpenWithRetry(nint owner, int attempts = 10, int delayMs = 15)
    {
        for (int i = 0; i < attempts; i++)
        {
            if (TryOpen(owner)) return true;
            Thread.Sleep(delayMs);
        }
        return false;
    }

    // --- Lectura (con el portapapeles abierto) ----------------------------------------------------------------------

    /// <summary>true si el formato "CanIncludeInClipboardHistory" existe con valor 0 (la app pide no registrar).</summary>
    public static bool IsHistoryOptOut()
    {
        if (!IsAvailable(FmtCanInclude)) return false;
        var h = PInvoke.GetClipboardData(FmtCanInclude);
        if (h.IsNull) return false;
        var g = new HGLOBAL(h.Value);
        if (PInvoke.GlobalSize(g) < 4) return false;
        void* p = PInvoke.GlobalLock(g);
        if (p is null) return false;
        try { return *(uint*)p == 0; }
        finally { PInvoke.GlobalUnlock(g); }
    }

    public static string? ReadText()
    {
        if (!IsAvailable(CfUnicodeText)) return null;
        var h = PInvoke.GetClipboardData(CfUnicodeText);
        if (h.IsNull) return null;
        var g = new HGLOBAL(h.Value);
        nuint size = PInvoke.GlobalSize(g);
        void* p = PInvoke.GlobalLock(g);
        if (p is null) return null;
        try
        {
            int max = (int)Math.Min(size / 2, (nuint)(MaxTextChars + 1));
            int len = 0;
            char* c = (char*)p;
            while (len < max && c[len] != '\0') len++;
            return len > MaxTextChars ? null : new string(c, 0, len);
        }
        finally { PInvoke.GlobalUnlock(g); }
    }

    public static IReadOnlyList<string>? ReadFiles()
    {
        if (!IsAvailable(CfHDrop)) return null;
        var h = PInvoke.GetClipboardData(CfHDrop);
        if (h.IsNull) return null;
        var g = new HGLOBAL(h.Value);
        nuint size = PInvoke.GlobalSize(g);
        void* p = PInvoke.GlobalLock(g);
        if (p is null || size < 20) { if (p is not null) PInvoke.GlobalUnlock(g); return null; }
        try
        {
            byte* b = (byte*)p;
            uint offset = *(uint*)b;
            bool wide = *(int*)(b + 16) != 0;
            if (offset < 20 || offset >= size) return null;
            var list = new List<string>();
            if (wide)
            {
                char* c = (char*)(b + offset);
                int max = (int)((size - offset) / 2);
                int i = 0;
                while (i < max && c[i] != '\0')
                {
                    int s = i;
                    while (i < max && c[i] != '\0') i++;
                    list.Add(new string(c, s, i - s));
                    i++;
                }
            }
            else
            {
                byte* c = b + offset;
                int max = (int)(size - offset);
                int i = 0;
                while (i < max && c[i] != 0)
                {
                    int s = i;
                    while (i < max && c[i] != 0) i++;
                    list.Add(Encoding.Default.GetString(c + s, i - s));
                    i++;
                }
            }
            return list.Count == 0 ? null : list;
        }
        finally { PInvoke.GlobalUnlock(g); }
    }

    /// <summary>Copia el DIB (CF_DIB o CF_DIBV5). tooBig = más de <see cref="MaxPixels"/>; devuelve null.</summary>
    public static byte[]? ReadDib(out uint format, out bool tooBig)
    {
        format = 0;
        tooBig = false;
        uint fmt = IsAvailable(CfDib) ? CfDib : IsAvailable(CfDibV5) ? CfDibV5 : 0;
        if (fmt == 0) return null;
        var h = PInvoke.GetClipboardData(fmt);
        if (h.IsNull) return null;
        var g = new HGLOBAL(h.Value);
        nuint size = PInvoke.GlobalSize(g);
        void* p = PInvoke.GlobalLock(g);
        if (p is null) return null;
        try
        {
            if (size < 40 || size > int.MaxValue) return null;
            int w = *(int*)((byte*)p + 4);
            int ht = *(int*)((byte*)p + 8);
            if (w <= 0 || ht == int.MinValue || (long)w * Math.Abs(ht) > MaxPixels) { tooBig = w > 0; return null; }
            byte[] copy = new byte[(int)size];
            new ReadOnlySpan<byte>(p, (int)size).CopyTo(copy);
            format = fmt;
            return copy;
        }
        finally { PInvoke.GlobalUnlock(g); }
    }

    /// <summary>DIB de 24 o 32 bits → BGRA de arriba hacia abajo. Sin alpha real en el DIB, alpha = 255.</summary>
    public static bool DibToBgra(byte[] dib, out int width, out int height, out byte[] bgra)
    {
        width = height = 0;
        bgra = [];
        if (dib.Length < 40) return false;
        var s = dib.AsSpan();
        int size = BinaryPrimitives.ReadInt32LittleEndian(s);
        int w = BinaryPrimitives.ReadInt32LittleEndian(s[4..]);
        int h = BinaryPrimitives.ReadInt32LittleEndian(s[8..]);
        int bpp = BinaryPrimitives.ReadUInt16LittleEndian(s[14..]);
        uint comp = BinaryPrimitives.ReadUInt32LittleEndian(s[16..]);
        if (size < 40 || size > dib.Length || w <= 0 || h == 0 || h == int.MinValue) return false;
        bool topDown = h < 0;
        h = Math.Abs(h);
        if ((long)w * h > MaxPixels) return false;
        if (bpp is not (24 or 32) || comp is not (0 or 3) || (bpp == 24 && comp != 0)) return false;

        bool alphaInData = false;
        int offset = size;
        if (comp == 3)
        {
            // Solo máscaras BGRA estándar.
            if (size == 40) offset += 12;
            if (dib.Length < 52) return false;
            uint rMask = BinaryPrimitives.ReadUInt32LittleEndian(s[40..]);
            uint gMask = BinaryPrimitives.ReadUInt32LittleEndian(s[44..]);
            uint bMask = BinaryPrimitives.ReadUInt32LittleEndian(s[48..]);
            if (rMask != 0x00FF0000 || gMask != 0x0000FF00 || bMask != 0x000000FF) return false;
            if (size >= 108) alphaInData = BinaryPrimitives.ReadUInt32LittleEndian(s[52..]) == 0xFF000000;
        }

        int srcStride = bpp == 32 ? w * 4 : (w * 3 + 3) & ~3;
        if ((long)offset + (long)srcStride * h > dib.Length) return false;

        byte[] dst = new byte[w * 4 * h];
        for (int y = 0; y < h; y++)
        {
            int srcRow = offset + (topDown ? y : h - 1 - y) * srcStride;
            int dstRow = y * w * 4;
            if (bpp == 32)
            {
                for (int x = 0; x < w; x++)
                {
                    int si = srcRow + x * 4, di = dstRow + x * 4;
                    dst[di] = dib[si]; dst[di + 1] = dib[si + 1]; dst[di + 2] = dib[si + 2];
                    dst[di + 3] = alphaInData ? dib[si + 3] : (byte)255;
                }
            }
            else
            {
                for (int x = 0; x < w; x++)
                {
                    int si = srcRow + x * 3, di = dstRow + x * 4;
                    dst[di] = dib[si]; dst[di + 1] = dib[si + 1]; dst[di + 2] = dib[si + 2];
                    dst[di + 3] = 255;
                }
            }
        }
        width = w;
        height = h;
        bgra = dst;
        return true;
    }

    public static Snapshot ReadSnapshot()
    {
        string? text = ReadText();
        var files = ReadFiles();
        byte[]? dib = (text is null && files is null) ? ReadDib(out uint f, out _) : null;
        uint fmt = dib is null ? 0 : (IsAvailable(CfDib) ? CfDib : CfDibV5);
        return new Snapshot(text, dib, fmt, files);
    }

    // --- Escritura (con el portapapeles abierto y vaciado) ----------------------------------------------------------

    public static void Empty() => PInvoke.EmptyClipboard();

    private static bool SetBytes(uint format, ReadOnlySpan<byte> data)
    {
        var g = PInvoke.GlobalAlloc(GLOBAL_ALLOC_FLAGS.GMEM_MOVEABLE, (nuint)Math.Max(1, data.Length));
        if (g.IsNull) return false;
        void* p = PInvoke.GlobalLock(g);
        if (p is null) { PInvoke.GlobalFree(g); return false; }
        data.CopyTo(new Span<byte>(p, data.Length));
        PInvoke.GlobalUnlock(g);
        if (PInvoke.SetClipboardData(format, new HANDLE(g.Value)).IsNull)
        {
            PInvoke.GlobalFree(g); // si falla sigue siendo nuestro
            return false;
        }
        return true;
    }

    public static void MarkInternal() => SetBytes(FmtInternal, [1]);

    public static bool WriteText(string text)
    {
        byte[] b = new byte[(text.Length + 1) * 2];
        Encoding.Unicode.GetBytes(text, 0, text.Length, b, 0);
        return SetBytes(CfUnicodeText, b);
    }

    public static bool WriteFiles(IReadOnlyList<string> paths)
    {
        int chars = 1;
        foreach (var p in paths) chars += p.Length + 1;
        byte[] b = new byte[20 + chars * 2];
        BinaryPrimitives.WriteUInt32LittleEndian(b, 20);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(16), 1); // fWide
        int o = 20;
        foreach (var p in paths) o += Encoding.Unicode.GetBytes(p, 0, p.Length, b, o) + 2;
        return SetBytes(CfHDrop, b);
    }

    /// <summary>"Preferred DropEffect" (1 = copiar, 2 = mover): el Explorador lo lee al pegar un CF_HDROP.</summary>
    public static bool WriteDropEffect(uint effect)
    {
        Span<byte> b = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(b, effect);
        return SetBytes(FmtDropEffect, b);
    }

    public static bool WriteRawDib(byte[] dib, uint format) => SetBytes(format, dib);

    /// <summary>Imagen como CF_DIBV5 (BGRA con alpha, filas de abajo hacia arriba) y "PNG" (los bytes del archivo).</summary>
    public static bool WriteImage(int width, int height, byte[] bgraTopDown, byte[]? png)
    {
        byte[] b = new byte[124 + width * 4 * height];
        var s = b.AsSpan();
        BinaryPrimitives.WriteInt32LittleEndian(s, 124);
        BinaryPrimitives.WriteInt32LittleEndian(s[4..], width);
        BinaryPrimitives.WriteInt32LittleEndian(s[8..], height);
        BinaryPrimitives.WriteUInt16LittleEndian(s[12..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(s[14..], 32);
        BinaryPrimitives.WriteUInt32LittleEndian(s[16..], 3); // BI_BITFIELDS
        BinaryPrimitives.WriteUInt32LittleEndian(s[20..], (uint)(width * 4 * height));
        BinaryPrimitives.WriteUInt32LittleEndian(s[40..], 0x00FF0000);
        BinaryPrimitives.WriteUInt32LittleEndian(s[44..], 0x0000FF00);
        BinaryPrimitives.WriteUInt32LittleEndian(s[48..], 0x000000FF);
        BinaryPrimitives.WriteUInt32LittleEndian(s[52..], 0xFF000000);
        BinaryPrimitives.WriteUInt32LittleEndian(s[56..], 0x73524742); // LCS_sRGB
        BinaryPrimitives.WriteUInt32LittleEndian(s[108..], 4);         // LCS_GM_IMAGES
        int stride = width * 4;
        for (int y = 0; y < height; y++)
            bgraTopDown.AsSpan(y * stride, stride).CopyTo(s[(124 + (height - 1 - y) * stride)..]);
        bool ok = SetBytes(CfDibV5, b);
        if (png is not null) SetBytes(FmtPng, png);
        return ok;
    }

    public static bool WriteSnapshot(Snapshot snap)
    {
        bool ok = true;
        if (snap.Text is not null) ok &= WriteText(snap.Text);
        if (snap.Files is not null) ok &= WriteFiles(snap.Files);
        if (snap.Dib is not null) ok &= WriteRawDib(snap.Dib, snap.DibFormat);
        return ok;
    }
}
