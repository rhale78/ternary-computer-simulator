using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using TernarySim.Core;

namespace TernarySim.Machine;

/// <summary>
/// The whole machine as one compact byte array: CPU, devices, switches, RAM, ROM, VRAM and upper RAM. Not included: the
/// contents of the disk, open files of the host bridge, characters and frames waiting at the far end of the cables and the levels on the header J10,
/// which live outside the machine, and the caches and branch history, which start empty again.
///
/// Layout: "TSNP", version, length of the unpacked data, pieces of the upper RAM, its 16-byte checksum, then the data, packed (<see cref="Compressed"/>). The data
/// ends with the pieces of the upper RAM that hold anything but 0: two bytes with the number of the piece, then its trytes. Usually there are none.
/// </summary>
public static class Snapshot
{
    /// <summary>Versions 11 and 12 were written by two halves of the same work and never left it: nothing reads them. 13 has both, 14 has the math chip, 15 the envelopes and sides of the voices, 16 the bus watcher, 17 the binary coprocessor, 18 the large page guard.</summary>
    public const int Version = 18;

    /// <summary>What version 13 added: U24, the wish of the block mover for an interrupt, FRAME and the frames of the page guard. The work of disk and network stands behind it.</summary>
    internal const int MappingBytes = (3 * 4) + 1 + 4 + (4 * CpuState.GuardEntries);

    /// <summary>Version 1 knew no serial port, version 2 no network, version 3 no page guard and no modes, version 4 no pins and no counters, version 5 no block mover, version 6 one that could only move, version 7 a page guard whose entries stood in other places, version 8 no upper RAM, version 9 no clock that can be set, version 10 no second interrupt controller, no address translation, and no copies of disk and network over the bus, version 13 no math chip, version 14 no envelopes, version 15 no bus watcher, version 16 no binary coprocessor, version 17 no large page guard.</summary>
    private const int OldestVersion = 1;

    /// <summary>What version 18 adds: which page guard the processor has, and the entries that only the large one has.</summary>
    internal const int GuardBytes = 1 + (2 * 4 * (CpuState.MostGuardEntries - CpuState.GuardEntries));

    /// <summary>What version 13 adds behind that for a machine whose disk and network copy nothing.</summary>
    internal const int TransferBytes = 7 + 7;

    private const uint Magic = 0x504E5354;
    private const int HeaderSize = 32;
    private const int PieceBytes = 2 + (2 * MemorySystem.PieceSize);

    // 2026-12-26: a machine with every tryte of the upper RAM in use has 13.2 million bytes, so the limit could stay.
    private const int MaxDataSize = 16 * 1024 * 1024;

    public static byte[] Save(Computer computer)
    {
        using MemoryStream data = new();
        int pieces = 0;
        using (BinaryWriter writer = new(data, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            SaveParts(writer, computer);
            writer.Write(MemoryMarshal.AsBytes(computer.Memory.Ram.AsSpan()));
            writer.Write(MemoryMarshal.AsBytes(computer.Memory.Rom.AsSpan()));
            writer.Write(MemoryMarshal.AsBytes(computer.Memory.Vram.AsSpan()));
            foreach (int piece in computer.Memory.UsedPieces())
            {
                writer.Write((short)piece);
                writer.Write(MemoryMarshal.AsBytes(computer.Memory.ReadPiece(piece)));
                pieces++;
            }
        }
        ReadOnlySpan<byte> plain = data.GetBuffer().AsSpan(0, (int)data.Length);
        byte[] body = Compressed.Pack(plain);
        byte[] packed = new byte[HeaderSize + body.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(packed, Magic);
        BinaryPrimitives.WriteInt32LittleEndian(packed.AsSpan(4), Version);
        BinaryPrimitives.WriteInt32LittleEndian(packed.AsSpan(8), plain.Length);
        BinaryPrimitives.WriteInt32LittleEndian(packed.AsSpan(12), pieces);
        Checksum(plain).CopyTo(packed.AsSpan(16));
        body.CopyTo(packed.AsSpan(HeaderSize));
        return packed;
    }

    /// <summary>Puts the computer into the saved state. Its disk and shared folder stay the ones it has.</summary>
    /// <exception cref="InvalidDataException">Not a snapshot, damaged, or from another version. Nothing was changed.</exception>
    public static void Restore(Computer computer, ReadOnlySpan<byte> snapshot)
    {
        if (snapshot.Length < HeaderSize || BinaryPrimitives.ReadUInt32LittleEndian(snapshot) != Magic)
        {
            throw new InvalidDataException("This is not a TernarySim snapshot.");
        }
        int version = BinaryPrimitives.ReadInt32LittleEndian(snapshot[4..]);
        if (version is < OldestVersion or > Version)
        {
            throw new InvalidDataException($"The snapshot has format version {version}; this program reads up to version {Version}.");
        }
        if (version is 11 or 12)
        {
            throw new InvalidDataException($"The snapshot has format version {version}, which was only used while this program was being built.");
        }
        int length = BinaryPrimitives.ReadInt32LittleEndian(snapshot[8..]);
        if (length is < 0 or > MaxDataSize)
        {
            throw new InvalidDataException("The snapshot is damaged.");
        }
        byte[] data;
        try
        {
            data = Compressed.Unpack(snapshot[HeaderSize..], length);
        }
        catch (InvalidDataException)
        {
            throw new InvalidDataException("The snapshot is damaged.");
        }
        if (data.Length != length || !Checksum(data).AsSpan().SequenceEqual(snapshot.Slice(16, 16)))
        {
            throw new InvalidDataException("The snapshot is damaged.");
        }
        int[] pieces = version < 9 ? [] : FindPieces(data, BinaryPrimitives.ReadInt32LittleEndian(snapshot[12..]));
        if (pieces.Length > 0 && !computer.Memory.HasUpper)
        {
            throw new InvalidDataException("The snapshot comes from a machine with more memory.");
        }

        using BinaryReader reader = new(new MemoryStream(data));
        LoadParts(reader, computer, version);
        reader.BaseStream.ReadExactly(MemoryMarshal.AsBytes(computer.Memory.Ram.AsSpan()));
        reader.BaseStream.ReadExactly(MemoryMarshal.AsBytes(computer.Memory.Rom.AsSpan()));
        reader.BaseStream.ReadExactly(MemoryMarshal.AsBytes(computer.Memory.Vram.AsSpan()));
        computer.Memory.ClearUpper();
        foreach (int piece in pieces)
        {
            reader.ReadInt16();
            reader.BaseStream.ReadExactly(MemoryMarshal.AsBytes(computer.Memory.WritePiece(piece)));
        }
        computer.StateReplaced();
    }

    /// <summary>
    /// Puts one computer into the state of another, without packing anything: as fast as copying the memory. Like a snapshot it leaves out
    /// what lies outside the machine, so the target keeps its own disk, shared folder and listeners.
    /// </summary>
    public static void Copy(Computer from, Computer to)
    {
        using MemoryStream parts = new();
        using BinaryWriter writer = new(parts, System.Text.Encoding.UTF8, leaveOpen: true);
        SaveParts(writer, from);
        writer.Flush();
        parts.Position = 0;
        to.Serial.Cable.Plug = from.Serial.Cable.Plug;
        to.Network.Cable.Station = from.Network.Cable.Station;
        to.Header.CopyFrom(from.Header);
        to.HasMathChip = from.HasMathChip;
        to.LargeGuard = from.LargeGuard;
        using BinaryReader reader = new(parts);
        LoadParts(reader, to, Version);
        to.Clock.CopySettings(from.Clock);
        to.System.ClockKilohertz = from.System.ClockKilohertz;
        from.Memory.Ram.AsSpan().CopyTo(to.Memory.Ram);
        from.Memory.Rom.AsSpan().CopyTo(to.Memory.Rom);
        from.Memory.Vram.AsSpan().CopyTo(to.Memory.Vram);
        to.Memory.ClearUpper();
        foreach (int piece in from.Memory.UsedPieces())
        {
            from.Memory.ReadPiece(piece).CopyTo(to.Memory.WritePiece(piece));
        }
        to.StateReplaced();
    }

    /// <summary>The numbers of the pieces at the end of the data.</summary>
    private static int[] FindPieces(ReadOnlySpan<byte> data, int count)
    {
        if (count is < 0 or > MemorySystem.UpperPieces || (long)count * PieceBytes > data.Length)
        {
            throw new InvalidDataException("The snapshot is damaged.");
        }
        int[] pieces = new int[count];
        for (int i = 0; i < count; i++)
        {
            pieces[i] = BinaryPrimitives.ReadInt16LittleEndian(data[^((count - i) * PieceBytes)..]);
            if (pieces[i] <= (i == 0 ? -1 : pieces[i - 1]) || pieces[i] >= MemorySystem.UpperPieces)
            {
                throw new InvalidDataException("The snapshot is damaged.");
            }
        }
        return pieces;
    }

    /// <summary>Everything except the memory.</summary>
    private static void SaveParts(BinaryWriter writer, Computer computer)
    {
        SaveCpu(writer, computer.Cpu);
        writer.Write(computer.WaitStates);
        writer.Write(computer.Switches);
        computer.Interrupts.Save(writer);
        computer.Timer.Save(writer);
        computer.Keyboard.Save(writer);
        computer.Mouse.Save(writer);
        computer.Video.Save(writer);
        computer.Disk.Save(writer);
        computer.Host.Save(writer);
        computer.Clock.SaveMilliseconds(writer);
        computer.Sound.Save(writer);
        computer.System.Save(writer);
        computer.Serial.Save(writer);
        computer.Network.Save(writer);
        computer.Pins.Save(writer);
        computer.Counters.Save(writer);
        computer.Dma.Save(writer);
        computer.Clock.Save(writer);
        SaveMapping(writer, computer);
        SaveTransfers(writer, computer);
        computer.MathChip.Save(writer);
        computer.Sound.SaveMore(writer);
        computer.Watcher.Save(writer);
        computer.Binary.Save(writer);
        SaveLargeGuard(writer, computer);
    }

    /// <summary>Since version 13.</summary>
    private static void SaveMapping(BinaryWriter writer, Computer computer)
    {
        computer.MoreInterrupts.Save(writer);
        writer.Write(computer.Dma.State.Tells);
        writer.Write(computer.Cpu.Frame);
        foreach (int frame in computer.Cpu.Frames.AsSpan(0, CpuState.GuardEntries))
        {
            writer.Write(frame);
        }
    }

    private static void LoadMapping(BinaryReader reader, Computer computer, bool isThere)
    {
        if (isThere)
        {
            computer.MoreInterrupts.Load(reader);
            computer.Dma.LoadTells(reader.ReadBoolean());
        }
        else
        {
            computer.MoreInterrupts.Reset();
        }
        computer.Cpu.Frame = isThere ? CpuState.ToFrame(reader.ReadInt32()) : 0;
        for (int i = 0; i < CpuState.GuardEntries; i++)
        {
            computer.Cpu.Frames[i] = isThere ? CpuState.ToFrame(reader.ReadInt32()) : 0;
        }
    }

    /// <summary>Since version 13.</summary>
    private static void SaveTransfers(BinaryWriter writer, Computer computer)
    {
        computer.Disk.SaveWork(writer);
        computer.Network.SaveCopy(writer);
    }

    private static void LoadTransfers(BinaryReader reader, Computer computer, int version)
    {
        if (version < 13)
        {
            computer.Disk.LoadNothing();
            return;
        }
        computer.Disk.LoadWork(reader);
        computer.Network.LoadCopy(reader);
    }

    private static void LoadParts(BinaryReader reader, Computer computer, int version)
    {
        LoadCpu(reader, computer.Cpu, version);
        computer.WaitStates = reader.ReadInt32();
        computer.Switches = reader.ReadInt32();
        computer.Interrupts.Load(reader);
        computer.Timer.Load(reader);
        computer.Keyboard.Load(reader);
        computer.Mouse.Load(reader);
        computer.Video.Load(reader);
        computer.Disk.Load(reader);
        computer.Host.Load(reader);
        computer.Clock.LoadMilliseconds(reader);
        computer.Sound.Load(reader);
        computer.System.Load(reader);
        if (version == 1)
        {
            computer.Serial.LoadNothing();
        }
        else
        {
            computer.Serial.Load(reader);
        }
        if (version < 3)
        {
            computer.Network.LoadNothing();
        }
        else
        {
            computer.Network.Load(reader);
        }
        if (version < 5)
        {
            computer.Pins.LoadNothing();
            computer.Counters.LoadNothing();
        }
        else
        {
            computer.Pins.Load(reader);
            computer.Counters.Load(reader);
        }
        if (version < 6)
        {
            computer.Dma.LoadNothing();
        }
        else
        {
            computer.Dma.Load(reader, looks: version > 6);
        }
        if (version < 10)
        {
            computer.Clock.LoadNothing();
        }
        else
        {
            computer.Clock.Load(reader);
        }
        LoadMapping(reader, computer, isThere: version > 12);
        LoadTransfers(reader, computer, version);
        if (version < 14)
        {
            computer.MathChip.Reset();
        }
        else
        {
            computer.MathChip.Load(reader);
        }
        if (version > 14)
        {
            computer.Sound.LoadMore(reader);
        }
        if (version > 15)
        {
            computer.Watcher.Load(reader);
        }
        else
        {
            computer.Watcher.Reset();
        }
        if (version > 16)
        {
            computer.Binary.Load(reader);
        }
        else
        {
            computer.Binary.Reset();
        }
        LoadLargeGuard(reader, computer, isThere: version > 17);
    }

    /// <summary>Since version 18. The first 27 entries stand where they always stood.</summary>
    private static void SaveLargeGuard(BinaryWriter writer, Computer computer)
    {
        writer.Write(computer.LargeGuard);
        for (int i = CpuState.GuardEntries; i < CpuState.MostGuardEntries; i++)
        {
            writer.Write(computer.Cpu.Guard[i]);
            writer.Write(computer.Cpu.Frames[i]);
        }
    }

    private static void LoadLargeGuard(BinaryReader reader, Computer computer, bool isThere)
    {
        CpuState cpu = computer.Cpu;
        bool isLarge = isThere && reader.ReadBoolean();
        for (int i = CpuState.GuardEntries; i < CpuState.MostGuardEntries; i++)
        {
            cpu.Guard[i] = isThere ? reader.ReadInt32() : CpuState.NoPage;
            cpu.Frames[i] = isThere ? CpuState.ToFrame(reader.ReadInt32()) : 0;
        }
        if (isLarge != computer.LargeGuard)
        {
            // The machine keeps the guard it was built with. In the other one the entries stood in other places, and the kernel fills this one again.
            Array.Fill(cpu.Guard, CpuState.NoPage);
            Array.Clear(cpu.Frames);
        }
    }

    private static byte[] Checksum(ReadOnlySpan<byte> data)
    {
        return SHA256.HashData(data)[..16];
    }

    private static void SaveCpu(BinaryWriter writer, CpuState cpu)
    {
        foreach (int register in cpu.Registers)
        {
            writer.Write(register);
        }
        writer.Write(cpu.Pc);
        writer.Write(cpu.Flags);
        writer.Write(cpu.Epc);
        writer.Write(cpu.Efl);
        writer.Write(cpu.Ivec);
        writer.Write(cpu.Cfg);
        writer.Write(cpu.Cause);
        writer.Write(cpu.Scratch0);
        writer.Write(cpu.Scratch1);
        writer.Write(cpu.Halted);
        writer.Write(cpu.Cycles);
        writer.Write(cpu.Instructions);
        foreach (int entry in cpu.Guard.AsSpan(0, CpuState.GuardEntries))
        {
            writer.Write(entry);
        }
        writer.Write(cpu.GuardNext);
    }

    private static void LoadCpu(BinaryReader reader, CpuState cpu, int version)
    {
        for (int i = 0; i < cpu.Registers.Length; i++)
        {
            cpu.Registers[i] = reader.ReadInt32();
        }
        cpu.Pc = reader.ReadInt32();
        cpu.Flags = reader.ReadInt32();
        cpu.Epc = reader.ReadInt32();
        cpu.Efl = reader.ReadInt32();
        cpu.Ivec = reader.ReadInt32();
        cpu.Cfg = T3.Mask(reader.ReadInt32(), Computer.AllOfCfg);
        cpu.Cause = reader.ReadInt32();
        cpu.Scratch0 = reader.ReadInt32();
        cpu.Scratch1 = reader.ReadInt32();
        cpu.Halted = reader.ReadBoolean();
        cpu.Cycles = reader.ReadInt64();
        cpu.Instructions = reader.ReadInt64();
        for (int i = 0; i < CpuState.GuardEntries; i++)
        {
            // Before version 8 the place followed from three trits of the page number. Those entries are dropped: the kernel
            // fills the guard again as soon as a page is missing.
            int entry = version >= 4 ? reader.ReadInt32() : CpuState.NoPage;
            cpu.Guard[i] = version >= 8 ? entry : CpuState.NoPage;
        }
        cpu.GuardNext = version >= 8 ? Math.Clamp(reader.ReadInt32(), -1, 1) : -1;
        if (version < 4)
        {
            // FLAGS had three trits, and everything ran with all rights.
            cpu.Mode = -1;
        }
    }
}
