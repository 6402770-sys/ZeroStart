using System.Buffers.Binary;
using System.IO.Compression;

namespace ZeroStart.Platform.Clipboard;

/// <summary>
/// Lector mínimo de los PNG que escribe <see cref="Shell.PngWriter"/> (RGBA 8 bits, sin entrelazado, filtro 0).
/// Cualquier otro formato devuelve false.
/// </summary>
internal static class PngReader
{
    /// <returns>Píxeles BGRA de arriba hacia abajo.</returns>
    public static bool TryRead(string path, out int width, out int height, out byte[] bgra)
    {
        width = height = 0;
        bgra = [];
        try
        {
            byte[] f = File.ReadAllBytes(path);
            if (f.Length < 33 || f[0] != 0x89 || f[1] != 0x50) return false;
            int pos = 8;
            using var idat = new MemoryStream();
            while (pos + 12 <= f.Length)
            {
                int len = (int)BinaryPrimitives.ReadUInt32BigEndian(f.AsSpan(pos));
                string type = System.Text.Encoding.ASCII.GetString(f, pos + 4, 4);
                int data = pos + 8;
                if (len < 0 || data + len > f.Length) return false;
                if (type == "IHDR")
                {
                    width = (int)BinaryPrimitives.ReadUInt32BigEndian(f.AsSpan(data));
                    height = (int)BinaryPrimitives.ReadUInt32BigEndian(f.AsSpan(data + 4));
                    if (f[data + 8] != 8 || f[data + 9] != 6 || f[data + 12] != 0) return false;
                }
                else if (type == "IDAT") idat.Write(f, data, len);
                else if (type == "IEND") break;
                pos = data + len + 4;
            }
            if (width <= 0 || height <= 0 || (long)width * height > 40_000_000) return false;

            idat.Position = 0;
            using var z = new ZLibStream(idat, CompressionMode.Decompress);
            int stride = width * 4;
            byte[] row = new byte[stride + 1];
            bgra = new byte[stride * height];
            for (int y = 0; y < height; y++)
            {
                z.ReadExactly(row);
                if (row[0] != 0) return false;
                int o = y * stride;
                for (int x = 0; x < width; x++)
                {
                    bgra[o + x * 4] = row[3 + x * 4];
                    bgra[o + x * 4 + 1] = row[2 + x * 4];
                    bgra[o + x * 4 + 2] = row[1 + x * 4];
                    bgra[o + x * 4 + 3] = row[4 + x * 4];
                }
            }
            return true;
        }
        catch
        {
            return false;
        }
    }
}
