using System.IO.Compression;

namespace TernarySim.Machine.Tests;

/// <summary>Makes the data of an older snapshot out of a new one, by taking away what has been added since.</summary>
internal static class OldSnapshots
{
    private const int Memory = 2 * (MemorySystem.RamSize + MemorySystem.RomSize + MemorySystem.VramSize);

    /// <summary>The unpacked data as version 16 wrote it, without the binary coprocessor.</summary>
    public static byte[] Version16(byte[] snapshot)
    {
        return Without(snapshot, 0);
    }

    /// <summary>The unpacked data as version 15 wrote it, without the bus watcher.</summary>
    public static byte[] Version15(byte[] snapshot)
    {
        return Without(snapshot, WatchDevice.SavedBytes);
    }

    /// <summary>The unpacked data as version 14 wrote it, without envelopes and sides of the voices.</summary>
    public static byte[] Version14(byte[] snapshot)
    {
        return Without(snapshot, SoundDevice.SavedBytes + WatchDevice.SavedBytes);
    }

    /// <summary>The unpacked data as version 13 wrote it, without the math chip.</summary>
    public static byte[] Version13(byte[] snapshot)
    {
        return Without(snapshot, MathDevice.SavedBytes + SoundDevice.SavedBytes + WatchDevice.SavedBytes);
    }

    /// <summary>The unpacked data as version 10 wrote it. The parts of later versions stand between those of the devices and the memory, the newest last.</summary>
    public static byte[] Version10(byte[] snapshot)
    {
        return Without(snapshot, SoundDevice.SavedBytes + MathDevice.SavedBytes + Snapshot.MappingBytes + Snapshot.TransferBytes + WatchDevice.SavedBytes);
    }

    /// <param name="snapshot">A new one.</param>
    /// <param name="bytes">What the versions before 17 have added. The newest part, the binary coprocessor, goes in any case.</param>
    private static byte[] Without(byte[] snapshot, int bytes)
    {
        bytes += BinaryDevice.SavedBytes + Snapshot.GuardBytes;
        byte[] data = new byte[BitConverter.ToInt32(snapshot, 8)];
        Assert.True(BrotliDecoder.TryDecompress(snapshot.AsSpan(32), data, out _));
        int memory = data.Length - Memory;
        return [.. data.AsSpan(0, memory - bytes), .. data.AsSpan(memory)];
    }
}
