using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using TernarySim.Machine;
using TernarySim.Server.Machine;

namespace TernarySim.Server.Tests;

/// <summary>The small picture that a saved moment keeps of a graphics screen.</summary>
public sealed class ScreenPngTests
{
    private static List<(string Type, byte[] Data)> Chunks(byte[] png)
    {
        Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, png[..8]);
        List<(string Type, byte[] Data)> chunks = new List<(string Type, byte[] Data)>();
        int at = 8;
        while (at < png.Length)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at));
            chunks.Add((Encoding.ASCII.GetString(png, at + 4, 4), png[(at + 8)..(at + 8 + length)]));
            Assert.Equal(SlowCrc(png.AsSpan(at + 4, 4 + length)), BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(at + 8 + length)));
            at += 12 + length;
        }
        return chunks;
    }

    /// <summary>The check value of the PNG standard, bit by bit.</summary>
    private static uint SlowCrc(ReadOnlySpan<byte> data)
    {
        uint crc = uint.MaxValue;
        foreach (byte value in data)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
            }
        }
        return ~crc;
    }

    [Fact]
    public void EveryPixelKeepsItsColour()
    {
        short[] pixels = new short[VideoDevice.PixelWidth * VideoDevice.PixelHeight];
        pixels[0] = (-13 * 729) + (-13 * 27) - 13;
        pixels[1] = (13 * 729) + (13 * 27) + 13;
        pixels[2] = (13 * 729) + (13 * 27) - 13;
        pixels[^1] = (-13 * 729) + (13 * 27) + 0;
        List<(string Type, byte[] Data)> chunks = Chunks(ScreenPng.Write(pixels));
        Assert.Equal(["IHDR", "IDAT", "IEND"], chunks.Select(((string Type, byte[] Data) c) => c.Type));
        Assert.Equal(243, BinaryPrimitives.ReadInt32BigEndian(chunks[0].Data));
        Assert.Equal(162, BinaryPrimitives.ReadInt32BigEndian(chunks[0].Data.AsSpan(4)));
        // 8 bits each of red, green and blue
        Assert.Equal(new byte[] { 8, 2, 0, 0, 0 }, chunks[0].Data[8..]);

        using MemoryStream rows = new MemoryStream();
        using (ZLibStream unpacked = new ZLibStream(new MemoryStream(chunks[1].Data), CompressionMode.Decompress))
        {
            unpacked.CopyTo(rows);
        }
        byte[] raw = rows.ToArray();
        // One byte in front of each row says that nothing was done to it.
        const int Row = 1 + (3 * 243);
        Assert.Equal(Row * 162, raw.Length);
        Assert.All(Enumerable.Range(0, 162), (int row) => Assert.Equal(0, raw[row * Row]));
        Assert.Equal(new byte[] { 0, 0, 0, 255, 255, 255, 255, 255, 0, 128, 128, 128 }, raw[1..13]);
        Assert.Equal(new byte[] { 0, 255, 128 }, raw[^3..]);
    }

    [Fact]
    public void AFinePictureKeepsItsPalette()
    {
        using HostBench bench = new HostBench();
        bench.Computer.WritePort(VideoDevice.Base, 2);
        bench.Computer.WritePort(VideoDevice.Base - 1, 5);
        bench.Computer.WritePort(VideoDevice.Base - 2, (13 * 729) + (-13 * 27) + 0);
        // The lowest three trits are the leftmost pixel.
        bench.Computer.Memory.WriteTryte(MemorySystem.VramCentre, 5 + (27 * -13) + (729 * 13));
        string picture = bench.Host.ReadScreen().Split('\n')[1];
        List<(string Type, byte[] Data)> chunks = Chunks(Convert.FromBase64String(picture["data:image/png;base64,".Length..]));
        Assert.Equal(["IHDR", "PLTE", "IDAT", "IEND"], chunks.Select(((string Type, byte[] Data) c) => c.Type));
        Assert.Equal(648, BinaryPrimitives.ReadInt32BigEndian(chunks[0].Data));
        Assert.Equal(486, BinaryPrimitives.ReadInt32BigEndian(chunks[0].Data.AsSpan(4)));
        // 8 bits that name one of the colours
        Assert.Equal(new byte[] { 8, 3, 0, 0, 0 }, chunks[0].Data[8..]);
        Assert.Equal(3 * 27, chunks[1].Data.Length);
        Assert.Equal(new byte[] { 255, 0, 128 }, chunks[1].Data[(3 * 18)..(3 * 19)]);

        using MemoryStream rows = new MemoryStream();
        using (ZLibStream unpacked = new ZLibStream(new MemoryStream(chunks[2].Data), CompressionMode.Decompress))
        {
            unpacked.CopyTo(rows);
        }
        byte[] raw = rows.ToArray();
        Assert.Equal(649 * 486, raw.Length);
        Assert.Equal(new byte[] { 0, 18, 0, 26, 13 }, raw[..5]);
    }

    [Fact]
    public void AMomentOfAGraphicsProgramHasAPicture()
    {
        using HostBench bench = new HostBench();
        bench.Computer.WritePort(VideoDevice.Base, 1);
        // Where the picture starts is part of it.
        bench.Computer.WritePort(VideoDevice.Base + 1, 243);
        bench.Computer.Memory.WriteTryte(MemorySystem.VramCentre + 243, 9841);
        string preview = bench.Host.ReadScreen();
        string[] lines = preview.Split('\n');
        Assert.Equal("(graphics)", lines[0]);
        Assert.StartsWith("data:image/png;base64,", lines[1]);
        List<(string Type, byte[] Data)> chunks = Chunks(Convert.FromBase64String(lines[1]["data:image/png;base64,".Length..]));
        using ZLibStream unpacked = new ZLibStream(new MemoryStream(chunks[1].Data), CompressionMode.Decompress);
        byte[] start = new byte[7];
        unpacked.ReadExactly(start);
        Assert.Equal(new byte[] { 0, 255, 255, 255, 128, 128, 128 }, start);
    }
}
