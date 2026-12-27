using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using TernarySim.Core;
using TernarySim.Machine;

namespace TernarySim.Server.Machine;

/// <summary>Writes a graphics screen as a PNG file: mode 1 with 8 bits each of red, green and blue, mode 2 with its palette.</summary>
internal static class ScreenPng
{
    private const int BytesPerPixel = 3;
    private static readonly byte[] Signature = [137, 80, 78, 71, 13, 10, 26, 10];
    private static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select(CrcOf).ToArray();

    /// <param name="pixels">243 by 162 trytes. Each is a colour of its own: 729·red + 27·green + blue with parts from -13 to 13.</param>
    public static byte[] Write(ReadOnlySpan<short> pixels)
    {
        using MemoryStream png = Begin(VideoDevice.PixelWidth, VideoDevice.PixelHeight, 2); // red, green, blue
        using MemoryStream packed = new MemoryStream();
        using (ZLibStream rows = new ZLibStream(packed, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            Span<byte> row = stackalloc byte[1 + (BytesPerPixel * VideoDevice.PixelWidth)];
            for (int y = 0; y < VideoDevice.PixelHeight; y++)
            {
                row[0] = 0; // no filter
                for (int x = 0; x < VideoDevice.PixelWidth; x++)
                {
                    PutColour(pixels[(y * VideoDevice.PixelWidth) + x], row[(1 + (BytesPerPixel * x))..]);
                }
                rows.Write(row);
            }
        }
        AddChunk(png, "IDAT", packed.ToArray());
        AddChunk(png, "IEND", []);
        return png.ToArray();
    }

    /// <param name="picture">486 rows of 216 trytes with three pixels each, the leftmost one in the lowest trits.</param>
    /// <param name="palette">The colours -13 to 13, coded like the pixels of mode 1.</param>
    public static byte[] WriteFine(ReadOnlySpan<short> picture, ReadOnlySpan<short> palette)
    {
        using MemoryStream png = Begin(VideoDevice.FineWidth, VideoDevice.FineHeight, 3); // numbers of colours
        byte[] colours = new byte[BytesPerPixel * palette.Length];
        for (int i = 0; i < palette.Length; i++)
        {
            PutColour(palette[i], colours.AsSpan(BytesPerPixel * i));
        }
        AddChunk(png, "PLTE", colours);

        using MemoryStream packed = new MemoryStream();
        using (ZLibStream rows = new ZLibStream(packed, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            Span<byte> row = stackalloc byte[1 + VideoDevice.FineWidth];
            row[0] = 0; // no filter
            for (int at = 0; at < picture.Length; at += VideoDevice.FineRowTrytes)
            {
                for (int i = 0; i < VideoDevice.FineRowTrytes; i++)
                {
                    // Adding 13 to all three pixels at once leaves ordinary digits of base 27, and the file counts from 0.
                    int digits = picture[at + i] + T3.TryteMax;
                    int x = 1 + (VideoDevice.FinePixelsPerTryte * i);
                    row[x] = (byte)(digits % 27);
                    row[x + 1] = (byte)(digits / 27 % 27);
                    row[x + 2] = (byte)(digits / 729);
                }
                rows.Write(row);
            }
        }
        AddChunk(png, "IDAT", packed.ToArray());
        AddChunk(png, "IEND", []);
        return png.ToArray();
    }

    private static MemoryStream Begin(int width, int height, byte colourType)
    {
        MemoryStream png = new MemoryStream();
        png.Write(Signature);
        byte[] header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8; // bits per part of a colour, or per number of a colour
        header[9] = colourType;
        AddChunk(png, "IHDR", header);
        return png;
    }

    /// <summary>729·red + 27·green + blue as three bytes.</summary>
    private static void PutColour(int colour, Span<byte> to)
    {
        int blue = T3.ShiftCount(colour);
        int rest = (colour - blue) / 27;
        int green = T3.ShiftCount(rest);
        to[0] = Brightness((rest - green) / 27);
        to[1] = Brightness(green);
        to[2] = Brightness(blue);
    }

    /// <summary>-13 is off and 13 is full, as in toRgb of the page.</summary>
    private static byte Brightness(int part)
    {
        return (byte)Math.Round((part + 13) * 255 / 26.0, MidpointRounding.AwayFromZero);
    }

    private static void AddChunk(MemoryStream png, string type, byte[] data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        png.Write(number);
        byte[] name = Encoding.ASCII.GetBytes(type);
        png.Write(name);
        png.Write(data);
        uint crc = uint.MaxValue;
        foreach (byte value in name.Concat(data))
        {
            crc = CrcTable[(crc ^ value) & 255] ^ (crc >> 8);
        }
        BinaryPrimitives.WriteUInt32BigEndian(number, ~crc);
        png.Write(number);
    }

    private static uint CrcOf(int value)
    {
        uint crc = (uint)value;
        for (int bit = 0; bit < 8; bit++)
        {
            crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
        }
        return crc;
    }
}
