using System.Buffers.Binary;
using System.IO.Compression;

namespace ZeroStart.Platform.Shell;

/// <summary>Codificador PNG mínimo (RGBA de 8 bits, sin filtro) para no depender de WIC ni System.Drawing.</summary>
internal static class PngWriter
{
    private static readonly uint[] CrcTable = BuildTable();

    private static uint[] BuildTable()
    {
        var t = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            t[n] = c;
        }
        return t;
    }

    private static uint Crc(ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        uint c = 0xFFFFFFFFu;
        foreach (var b in type) c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        foreach (var b in data) c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        return c ^ 0xFFFFFFFFu;
    }

    private static void Chunk(Stream s, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> buf = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(buf, (uint)data.Length);
        s.Write(buf);
        s.Write(type);
        s.Write(data);
        BinaryPrimitives.WriteUInt32BigEndian(buf, Crc(type, data));
        s.Write(buf);
    }

    /// <param name="bgra">Píxeles BGRA (alpha directo, no premultiplicado), filas de arriba hacia abajo, <c>width*4</c> bytes por fila.</param>
    public static void Write(Stream output, int width, int height, ReadOnlySpan<byte> bgra)
    {
        output.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);

        Span<byte> ihdr = stackalloc byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(ihdr, (uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(ihdr[4..], (uint)height);
        ihdr[8] = 8;  // profundidad
        ihdr[9] = 6;  // RGBA
        ihdr[10] = 0; ihdr[11] = 0; ihdr[12] = 0;
        Chunk(output, "IHDR"u8, ihdr);

        using var raw = new MemoryStream(height * (width * 4 + 1) / 2 + 64);
        using (var z = new ZLibStream(raw, CompressionLevel.Optimal, leaveOpen: true))
        {
            byte[] row = new byte[width * 4 + 1]; // filtro 0 + RGBA
            for (int y = 0; y < height; y++)
            {
                var src = bgra.Slice(y * width * 4, width * 4);
                for (int x = 0; x < width; x++)
                {
                    row[1 + x * 4] = src[x * 4 + 2];
                    row[2 + x * 4] = src[x * 4 + 1];
                    row[3 + x * 4] = src[x * 4];
                    row[4 + x * 4] = src[x * 4 + 3];
                }
                z.Write(row);
            }
        }
        Chunk(output, "IDAT"u8, raw.GetBuffer().AsSpan(0, (int)raw.Length));
        Chunk(output, "IEND"u8, []);
    }
}
