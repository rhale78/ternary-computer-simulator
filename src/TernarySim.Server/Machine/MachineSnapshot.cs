using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text.Json;
using TernarySim.Core;
using TernarySim.Server.Protocol;
using TernarySim.Storage;

namespace TernarySim.Server.Machine;

/// <summary>What the debugger must know to go on after a snapshot was loaded.</summary>
/// <param name="System">The stamp of the system on drive C. Null in older snapshots, and when nobody knows it.</param>
/// <param name="LargeCache">False in snapshots from before 2026-12-26, when there were only the small caches.</param>
/// <param name="EveryGate">False in snapshots from before 2026-12-26, when there was only the quick board.</param>
/// <param name="MathChip">False when the socket of U25 was empty. Older snapshots do not say it; then the chip is there, and what is in memory does not know it.</param>
/// <param name="LargeGuard">False in snapshots from before 2027-01-02, when there was only the usual page guard.</param>
public sealed record SnapshotNotes(string RomSymbols, string KernelSymbols, bool FastAdder, SnapshotProgram[] Programs, int CurrentPid, string? System = null, bool LargeCache = false, bool EveryGate = false, bool MathChip = true, bool LargeGuard = false);

public sealed record SnapshotProgram(int Pid, string Path, int Base, int Size);

/// <summary>
/// Machine, drive C and notes in one array: "TSV1", then three parts with their length in front. The machine part is
/// packed by TernarySim.Machine.Snapshot already, the others are packed here.
/// </summary>
public sealed record MachineSnapshot(byte[] Machine, short[] Disk, SnapshotNotes Notes)
{
    private const uint Magic = 0x31565354;

    /// <summary>Bytes of the largest disk there can be, two for each tryte.</summary>
    private const int MaxDisk = TfsVolume.MaxSectors * SectorSize * 2;

    /// <summary>Bytes of the notes, which are mostly the symbols of the system: 60,000 bytes today.</summary>
    private const int MaxNotes = 4 << 20;

    private const int SectorSize = 729;

    public byte[] Pack()
    {
        using MemoryStream output = new MemoryStream();
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(number, Magic);
        output.Write(number);
        WritePart(output, Machine);
        WritePart(output, Compressed.Pack(MemoryMarshal.AsBytes<short>(Disk)));
        WritePart(output, Compressed.Pack(JsonSerializer.SerializeToUtf8Bytes(Notes, WireJson.Default.SnapshotNotes)));
        return output.ToArray();
    }

    /// <exception cref="InvalidDataException">Damaged or from another program.</exception>
    public static MachineSnapshot Unpack(byte[] data)
    {
        if (data.Length < 4 || BinaryPrimitives.ReadUInt32LittleEndian(data) != Magic)
        {
            throw new InvalidDataException("This is not a snapshot of this program.");
        }
        int at = 4;
        byte[] machine = ReadPart(data, ref at).ToArray();
        byte[] disk = Decompress(ReadPart(data, ref at), MaxDisk);
        byte[] notes = Decompress(ReadPart(data, ref at), MaxNotes);
        return new MachineSnapshot(machine, MemoryMarshal.Cast<byte, short>(disk).ToArray(), ReadNotes(notes));
    }

    private static SnapshotNotes ReadNotes(byte[] json)
    {
        try
        {
            // What is missing in the text is null here, whatever the type says.
            if (JsonSerializer.Deserialize(json, WireJson.Default.SnapshotNotes) is { RomSymbols: not null, KernelSymbols: not null, Programs: not null } notes
                && notes.Programs.All((SnapshotProgram p) => p?.Path is not null))
            {
                return notes;
            }
        }
        catch (JsonException e)
        {
            throw new InvalidDataException("The snapshot is damaged.", e);
        }
        throw new InvalidDataException("The snapshot is damaged.");
    }

    private static void WritePart(Stream output, ReadOnlySpan<byte> part)
    {
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(length, part.Length);
        output.Write(length);
        output.Write(part);
    }

    private static ReadOnlySpan<byte> ReadPart(byte[] data, ref int at)
    {
        int length = at + 4 <= data.Length ? BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at)) : -1;
        if (length < 0 || length > data.Length - at - 4)
        {
            throw new InvalidDataException("The snapshot is damaged.");
        }
        ReadOnlySpan<byte> part = data.AsSpan(at + 4, length);
        at += 4 + length;
        return part;
    }

    private static byte[] Decompress(ReadOnlySpan<byte> packed, int most)
    {
        try
        {
            return Compressed.Unpack(packed, most);
        }
        catch (InvalidDataException e)
        {
            throw new InvalidDataException("The snapshot is damaged: " + e.Message, e);
        }
    }
}
