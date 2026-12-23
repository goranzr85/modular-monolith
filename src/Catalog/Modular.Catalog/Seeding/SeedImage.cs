using System.Buffers.Binary;
using System.IO.Compression;

namespace Modular.Catalog.Seeding;

internal static class SeedImage
{
    private const int Size = 240;

    internal static byte[] Png(int number)
    {
        (byte R, byte G, byte B) background = Color(number * 47, 0.45);
        (byte R, byte G, byte B) foreground = Color(number * 47 + 180, 0.75);

        using MemoryStream pixels = new();

        for (int y = 0; y < Size; y++)
        {
            pixels.WriteByte(0);

            for (int x = 0; x < Size; x++)
            {
                (byte r, byte g, byte b) = IsInside(number % 3, x - Size / 2, y - Size / 2) ? foreground : background;
                pixels.WriteByte(r);
                pixels.WriteByte(g);
                pixels.WriteByte(b);
            }
        }

        using MemoryStream compressed = new();

        using (ZLibStream zlib = new(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(pixels.ToArray());
        }

        byte[] header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, Size);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), Size);
        header[8] = 8;
        header[9] = 2;

        using MemoryStream png = new();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        WriteChunk(png, "IHDR"u8, header);
        WriteChunk(png, "IDAT"u8, compressed.ToArray());
        WriteChunk(png, "IEND"u8, []);

        return png.ToArray();
    }

    private static bool IsInside(int shape, int x, int y) => shape switch
    {
        0 => x * x + y * y < 70 * 70,
        1 => Math.Abs(x) < 60 && Math.Abs(y) < 60,
        _ => Math.Abs(x) + Math.Abs(y) < 85
    };

    private static (byte, byte, byte) Color(int hue, double lightness)
    {
        double Channel(int offset)
        {
            double k = (offset + hue / 30.0) % 12;
            double amplitude = 0.5 * Math.Min(lightness, 1 - lightness);

            return lightness - amplitude * Math.Max(-1, Math.Min(Math.Min(k - 3, 9 - k), 1));
        }

        return ((byte)(Channel(0) * 255), (byte)(Channel(8) * 255), (byte)(Channel(4) * 255));
    }

    private static void WriteChunk(Stream stream, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        stream.Write(number);
        stream.Write(type);
        stream.Write(data);
        BinaryPrimitives.WriteUInt32BigEndian(number, Crc(Crc(uint.MaxValue, type), data) ^ uint.MaxValue);
        stream.Write(number);
    }

    private static uint Crc(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (byte value in data)
        {
            crc ^= value;

            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
            }
        }

        return crc;
    }
}
