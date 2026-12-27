using TernarySim.Machine;
using TernarySim.Storage;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;

namespace TernarySim.SystemImage.Bare;

/// <summary>
/// Puts a program where the computer finds it when it is switched on, in place of TernDOS: into the system sectors of a disk, or into the ROM in
/// place of the BIOS. A few instructions in front of it do what an operating system does before it starts a program.
/// </summary>
public static class BootMedia
{
    private const string Label = "PROGRAM";
    private const int Sector = 729;
    private const int MostSectors = 243;

    /// <summary>From the first instruction after a reset to the end of the ROM.</summary>
    private const int RomRoom = SystemBuilder.RomBase + MemorySystem.RomSize - Computer.ResetAddress;

    /// <summary>
    /// A formatted disk that starts the program. The BIOS loads the boot sector, and the boot sector loads the program as it otherwise loads the kernel.
    /// Its files can be read and written with the usual tools.
    /// </summary>
    /// <exception cref="BareProgramException">It does not fit.</exception>
    public static MemoryDisk MakeDisk(BareProgram program, AssemblyOutput boot)
    {
        short[] image = Flatten(program);
        // The loader stands right below the program, where the stack will be. It has done its work when the stack grows over it.
        // Its length does not depend on the addresses in it, but its jump is relative.
        int size = Loader(0).Length;
        int first = program.Base - size;
        if (!BareReader.IsRam(first))
        {
            throw new BareProgramException($"The loader needs {size} trytes of RAM below the program. Choose a load address from {size + (first < 0 ? -MemorySystem.RamMax : MemorySystem.UpperMin)} on.");
        }
        int sectors = (size + image.Length + Sector - 1) / Sector;
        if (sectors > MostSectors)
        {
            throw new BareProgramException($"The program needs {sectors} sectors, and a disk has room for {MostSectors} sectors in front of its files.");
        }
        if (first < SystemBuilder.BootBase + Sector && first + (sectors * Sector) > SystemBuilder.BootBase)
        {
            throw new BareProgramException($"The program would overwrite the boot sector while that is loading it, at {SystemBuilder.BootBase}. Choose another load address.");
        }
        MemoryDisk disk = new MemoryDisk();
        TfsVolume volume = TfsVolume.Format(disk, Label);
        volume.InstallBoot(boot.Program?.Image ?? throw new BareProgramException(boot.Diagnostics));
        volume.InstallKernel([.. Loader(first), .. image], first, first);
        return disk;

        short[] Loader(int at)
        {
            return Assemble($"""
                {Registers}
                        MOV.L SP, {program.Base}
                        JMP.L {program.Start}
                """, at);
        }
    }

    /// <summary>A ROM that copies the program to its place in RAM and starts it. There is no BIOS then, and no disk is needed.</summary>
    /// <exception cref="BareProgramException">It does not fit.</exception>
    public static short[] MakeRom(BareProgram program)
    {
        short[] image = Flatten(program);
        int length = Loader(0).Length;
        if (length + image.Length > RomRoom)
        {
            throw new BareProgramException($"The program has {image.Length} trytes, and the ROM has room for {RomRoom - length} from its first instruction on.");
        }
        short[] rom = new short[MemorySystem.RomSize];
        int start = Computer.ResetAddress - SystemBuilder.RomBase;
        Loader(Computer.ResetAddress + length).CopyTo(rom, start);
        image.CopyTo(rom, start + length);
        return rom;

        short[] Loader(int from)
        {
            return Assemble($"""
                        MOV.L X, {from}
                        MOV.L Y, {program.Base}
                        MOV.L C, {image.Length}
                .next:  LDT   A, [X]+
                        STT   [Y]+, A
                        DJNZ  C, .next
                {Registers}
                        MOV.L SP, {program.Base}
                        JMP.L {program.Start}
                """, Computer.ResetAddress);
        }
    }

    /// <summary>New code is in memory, so the caches forget what they hold. Then all registers are 0, as in the bare machine.</summary>
    private const string Registers =
        """
                MFS   A, CFG
                ADD   A, 6561
                MTS   CFG, A
                MOV   A, 0
                MOV   B, 0
                MOV   C, 0
                MOV   D, 0
                MOV   E, 0
                MOV   X, 0
                MOV   Y, 0
                MOV   FP, 0
        """;

    /// <summary>All of its RAM in one piece, with zeros for what is only reserved: after a restart the RAM still holds old data.</summary>
    private static short[] Flatten(BareProgram program)
    {
        short[] image = new short[program.Size];
        foreach (BarePiece piece in program.Pieces)
        {
            if (piece.Address < program.Base || piece.Address + piece.Trytes.Length > program.Base + program.Size)
            {
                throw new BareProgramException($"The numbers for {piece.Address} belong to the video memory. Only RAM is loaded at the start; let the program write them.");
            }
            piece.Trytes.CopyTo(image, piece.Address - program.Base);
        }
        return image;
    }

    private static short[] Assemble(string text, int address)
    {
        AssemblyOutput output = Assembler.Assemble([new SourceText("loader", text)], new AssemblerOptions { AbsoluteBase = address });
        return output.Program is { } program && output.Success ? program.Image : throw new InvalidOperationException(output.Diagnostics[0].Message);
    }
}
