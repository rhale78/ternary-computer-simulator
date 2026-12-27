using System.Text;
using TernarySim.Machine;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.Formats;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>
/// Runs a C program with the real library on a bare machine. Sixty lines of assembly stand in for the kernel:
/// they know exit, write and alloc, and send all output to the DEBUG port. So the library can be tested without
/// the kernel, the disk and the shell, and in milliseconds. The program runs in kernel mode, where the library may not ask for the block mover.
/// </summary>
internal static class LibraryHost
{
    private const int StubBase = -8019;
    private const int VectorBase = StubBase + 729;
    private const int LoadAddress = 729;
    private const int StackTop = 290_000;

    private const string Stub = """
                .space 711
                JMP.L fault             ; vector -2, divide by zero
                .space 6
                JMP.L fault             ; vector -1, illegal instruction
                .space 6
                .space 297
                JMP.L call              ; vector 33
        call:   CMP   A, 15
                JEQ   write
                CMP   A, 8
                JEQ   alloc
                CMP   A, 1
                JEQ   exit
                CMP   A, 41
                JEQ   millis
                CMP   A, 40
                JEQ   gettime
                CMP   A, 74             ; blockmove and blockfind: not on a bare machine
                JGE   fault
                MOV   A, -13            ; everything else: invalid
                RETI
        write:  PUSH  B
                MOV   B, C
                MOV   A, D
                TST   A
                JLE   .done
        .next:  PUSH  C
                LDT   C, [B]+
                OUT   99, C
                POP   C
                SUB   A, A, 1
                JGT   .next
        .done:  MOV   A, D
                POP   B
                RETI
        alloc:  PUSH  C
                LD    A, [heap]
                ADD   C, A, 0
                ADD   C, B
                CMP   C, 790000
                JGT   .full
                ST    [heap], C
                POP   C
                RETI
        .full:  MOV   A, 0
                POP   C
                RETI
        gettime: ST   [B], C            ; not used by the tests beyond not failing
                MOV   A, 0
                RETI
        millis: MFS   A, CYC
                RETI
        exit:   ST    [code], B
        off:    MOV   A, 1
                OUT   102, A
                HLT
        fault:  MOV   B, -9999
                ST    [code], B
                JMP   off
                .data
        heap:   .word 300000
        code:   .word 0
        """;

    /// <param name="source">The program.</param>
    /// <param name="maxCycles">Then it is given up.</param>
    /// <param name="checks">With index checks and marked blocks, in the library too: CC /B.</param>
    /// <param name="mathChip">False leaves the socket of U25 empty.</param>
    public static (string Output, int ExitCode) Run(string source, long maxCycles = 100_000_000, bool checks = false, bool mathChip = true)
    {
        return Run(Compile(source, checks), maxCycles, mathChip);
    }

    public static ExecutableFile Compile(string source, bool checks = false)
    {
        AssemblyOutput output = ProgramBuilder.Build([new SourceText("test.c", source)], Path.Combine(OsFolder, "lib"), checks: checks ? _ => true : null);
        Assert.True(output.Success, string.Join('\n', output.Diagnostics));
        return output.Program!;
    }

    private static (string Output, int ExitCode) Run(ExecutableFile program, long maxCycles, bool mathChip)
    {
        AssemblyOutput stub = Assembler.Assemble([new SourceText("stub.asm", Stub)], new AssemblerOptions { AbsoluteBase = StubBase, DropUnused = false });
        Assert.True(stub.Success, string.Join('\n', stub.Diagnostics));

        Computer computer = new(new ComputerOptions { MathChip = mathChip });
        StringBuilder text = new();
        computer.System.DebugText += part => text.Append(part);
        Load(computer, StubBase, stub.Program!.Image);
        Load(computer, LoadAddress, program.Image);
        foreach (int offset in program.Relocations)
        {
            computer.Memory.WriteWord(LoadAddress + offset, computer.Memory.ReadWord(LoadAddress + offset) + LoadAddress);
        }

        // argv = { "TEST", NULL }
        int argv = StackTop + 9;
        computer.Memory.WriteWord(argv, argv + 9);
        computer.Memory.WriteWord(argv + 2, 0);
        for (int i = 0; i < 4; i++)
        {
            computer.Memory.WriteTryte(argv + 9 + i, "TEST"[i]);
        }
        computer.Cpu.Ivec = VectorBase;
        computer.Cpu.Registers[4] = 1;
        computer.Cpu.Registers[5] = argv;
        computer.Cpu.Registers[0] = StackTop;
        computer.Cpu.Pc = LoadAddress + program.EntryOffset;

        FastEngine engine = new(computer);
        StopReason reason = engine.Run(maxCycles);
        Assert.True(reason == StopReason.PowerOff, $"The program stopped with {reason} at {computer.Cpu.Pc}. Output so far:\n{text}");
        int code = StubBase + stub.Symbols!.Find("code")!.Value;
        return (text.ToString(), computer.Memory.ReadWord(code));
    }

    private static void Load(Computer computer, int address, short[] image)
    {
        for (int i = 0; i < image.Length; i++)
        {
            computer.Memory.WriteTryte(address + i, image[i]);
        }
    }

    public static string OsFolder { get; } = FindOs();

    private static string FindOs()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder is not null && !Directory.Exists(Path.Combine(folder.FullName, "os", "lib")))
        {
            folder = folder.Parent;
        }
        return Path.Combine(folder?.FullName ?? throw new DirectoryNotFoundException("os folder"), "os");
    }
}
