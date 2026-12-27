using System.Runtime.InteropServices;
using TernarySim.Core;

namespace TernarySim.Storage;

/// <summary>The image file format: sectors one after another, each tryte as a little-endian 16-bit integer.</summary>
internal static class SectorImage
{
    public const int SectorTrytes = 729;
    public const int SectorBytes = SectorTrytes * 2;

    public static int SectorsIn(long fileLength, string path)
    {
        if (fileLength == 0 || fileLength % SectorBytes != 0 || fileLength / SectorBytes > T3.WordMax)
        {
            throw new InvalidDataException($"{path} is not a disk image: its length must be a multiple of {SectorBytes} bytes.");
        }
        return (int)(fileLength / SectorBytes);
    }

    public static void CheckRequest(int sector, int sectorCount, int length)
    {
        if ((uint)sector >= (uint)sectorCount)
        {
            throw new ArgumentOutOfRangeException(nameof(sector), sector, $"The disk has {sectorCount} sectors.");
        }
        if (length != SectorTrytes)
        {
            throw new ArgumentException($"A sector is {SectorTrytes} trytes, not {length}.");
        }
    }

    public static void ToBytes(ReadOnlySpan<short> trytes, Span<byte> bytes)
    {
        if (BitConverter.IsLittleEndian)
        {
            MemoryMarshal.AsBytes(trytes).CopyTo(bytes);
            return;
        }
        for (int i = 0; i < trytes.Length; i++)
        {
            BitConverter.TryWriteBytes(bytes[(2 * i)..], System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(trytes[i]));
        }
    }

    /// <summary>A damaged file may hold numbers no tryte can; they are wrapped, because the CPU indexes tables with them.</summary>
    public static void FromBytes(ReadOnlySpan<byte> bytes, Span<short> trytes)
    {
        for (int i = 0; i < trytes.Length; i++)
        {
            int value = System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(bytes[(2 * i)..]);
            trytes[i] = value is >= -T3.TryteMax and <= T3.TryteMax ? (short)value : (short)T3.Wrap9(value);
        }
    }

    /// <summary>Writes beside the target first, so a failure never leaves half an image under the real name.</summary>
    public static void Write(string path, ISectorStore source)
    {
        string full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        string temporary = $"{full}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (FileStream stream = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16))
            {
                short[] trytes = new short[SectorTrytes];
                byte[] bytes = new byte[SectorBytes];
                for (int sector = 0; sector < source.SectorCount; sector++)
                {
                    source.ReadSector(sector, trytes);
                    ToBytes(trytes, bytes);
                    stream.Write(bytes);
                }
                stream.Flush(true);
            }
            File.Move(temporary, full, true);
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }
    }
}
