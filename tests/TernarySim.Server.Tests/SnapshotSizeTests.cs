using System.IO.Compression;
using TernarySim.Server.Machine;

namespace TernarySim.Server.Tests;

/// <summary>A small damaged or prepared snapshot must not unpack to gigabytes.</summary>
public class SnapshotSizeTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void ASnapshotThatUnpacksToTooMuchIsRefused(int part)
    {
        byte[] good = new MachineSnapshot([1, 2, 3], new short[729 * 10], new SnapshotNotes("", "", false, [], 0)).Pack();
        Assert.Equal(7290, MachineSnapshot.Unpack(good).Disk.Length);

        List<byte[]> parts = new List<byte[]>();
        for (int at = 4; at < good.Length; at += 4 + parts[^1].Length)
        {
            parts.Add(good.AsSpan(at + 4, BitConverter.ToInt32(good, at)).ToArray());
        }
        parts[part] = Packed(40_000_000);
        byte[] bomb = [.. good.AsSpan(0, 4), .. parts.SelectMany((byte[] p) => (byte[])[.. BitConverter.GetBytes(p.Length), .. p])];
        Assert.InRange(bomb.Length, 10, 10_000);
        long before = GC.GetAllocatedBytesForCurrentThread();
        Assert.Contains("larger than", Assert.Throws<InvalidDataException>(() => MachineSnapshot.Unpack(bomb)).Message);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, part == 1 ? 100_000_000 : 20_000_000);
    }

    /// <summary>The answer to these is 409 with the reason, as for any other damage.</summary>
    [Theory]
    [InlineData("no json")]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"romSymbols\":\"\",\"kernelSymbols\":\"\",\"programs\":[null]}")]
    public void NotesThatMakeNoSenseAreDamage(string notes)
    {
        byte[] good = new MachineSnapshot([1, 2, 3], new short[729 * 10], new SnapshotNotes("", "", false, [], 0)).Pack();
        int at = 4;
        at += 4 + BitConverter.ToInt32(good, at);
        at += 4 + BitConverter.ToInt32(good, at);
        using MemoryStream packed = new MemoryStream();
        using (BrotliStream packer = new BrotliStream(packed, CompressionLevel.Fastest, true))
        {
            packer.Write(System.Text.Encoding.UTF8.GetBytes(notes));
        }
        byte[] bad = [.. good.AsSpan(0, at), .. BitConverter.GetBytes((int)packed.Length), .. packed.ToArray()];
        Assert.Contains("damaged", Assert.Throws<InvalidDataException>(() => MachineSnapshot.Unpack(bad)).Message);
    }

    private static byte[] Packed(int spaces)
    {
        using MemoryStream output = new MemoryStream();
        using (BrotliStream packer = new BrotliStream(output, CompressionLevel.Fastest, true))
        {
            byte[] block = new byte[1_000_000];
            Array.Fill(block, (byte)' ');
            for (int done = 0; done < spaces; done += block.Length)
            {
                packer.Write(block);
            }
        }
        return output.ToArray();
    }
}
