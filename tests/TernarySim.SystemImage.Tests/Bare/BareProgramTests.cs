using TernarySim.Core;
using TernarySim.Hardware;
using TernarySim.Hardware.Cpu;
using TernarySim.Isa;
using TernarySim.Machine;
using TernarySim.SystemImage.Bare;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.Formats;

namespace TernarySim.SystemImage.Tests.Bare;

public sealed class BareProgramTests
{
    [Fact]
    public void AssemblyStartsAtTheUsualAddress()
    {
        BareProgram program = BareReader.FromAssembly("add.asm", "first: MOV A, 5\n HLT\nhere: .word 7\n");
        Assert.Equal(1000, program.Base);
        Assert.Equal(1000, program.Start);
        Assert.Equal(1000, program.Stack);
        Assert.Equal(3, program.Symbols.Find("here"));
        Assert.Equal(2, program.Symbols.LineAt(2)?.Line);
        Assert.Equal(5, program.Size);
        Assert.Equal("add.asm", program.Source!.Path);
    }

    [Theory]
    [InlineData(" NOP\n_start: HLT\n", null, null, 1000, 1001)]
    [InlineData(" NOP\n_start: HLT\n", 2000, null, 2000, 2001)]
    [InlineData(" NOP\n_start: HLT\ngo: HLT\n", 2000, "go", 2000, 2002)]
    [InlineData(" NOP\n_start: HLT\n", null, "1000", 1000, 1000)]
    [InlineData("; a comment\n .org 3000\n HLT\n", null, null, 3000, 3000)]
    [InlineData(" .org -500\n HLT\n", null, null, -500, -500)]
    [InlineData(" NOP\n_start: HLT\n", 2391485, null, 2391485, 2391486)]
    public void TheUserSaysWhereItGoesAndWhereItStarts(string text, int? address, string? start, int expectedBase, int expectedStart)
    {
        BareProgram program = BareReader.FromAssembly("a.asm", text, address, start);
        Assert.Equal((expectedBase, expectedStart), (program.Base, program.Start));
    }

    [Fact]
    public void MistakesNameTheirLine()
    {
        BareProgramException error = Assert.Throws<BareProgramException>(() => BareReader.FromAssembly("a.asm", " NOP\n MOVE A, 1\n"));
        Assert.Contains(error.Messages, (Diagnostic d) => d.Line == 2 && d.IsError);
        Assert.Throws<BareProgramException>(() => BareReader.FromAssembly("a.asm", " NOP\n", null, "nowhere"));
        Assert.Throws<BareProgramException>(() => BareReader.FromAssembly("a.asm", "; nothing\n"));
    }

    [Fact]
    public void NumbersCanBeWrittenInThreeWays()
    {
        BareProgram program = BareReader.FromNumbers("n.txt", "42 -7 0t1T0 +-0 ; six\n0z01M 000000++-\n");
        BarePiece piece = Assert.Single(program.Pieces);
        Assert.Equal(1000, piece.Address);
        // M is the base-27 digit for -13, so 0z01M is 27 - 13.
        Assert.Equal([42, -7, 6, 6, 14, 11], piece.Trytes);
        Assert.Equal(2, program.Symbols.LineAt(4)?.Line);
    }

    [Fact]
    public void AddressesMakePieces()
    {
        BareProgram program = BareReader.FromNumbers("n.txt", "1200: 1 2\n3\n900: 4\n1594323: 65\n", null, "1200");
        Assert.Equal([1200, 900, 1594323], program.Pieces.Select((BarePiece p) => p.Address));
        Assert.Equal([1, 2, 3], program.Pieces[0].Trytes);
        Assert.Equal(900, program.Base);
        Assert.Equal(303, program.Size);
        Assert.Equal(1200, program.Start);
        // Without a word about the start it is the first number that was written.
        Assert.Equal(1200, BareReader.FromNumbers("n.txt", "1200: 1\n900: 4\n").Start);
    }

    [Theory]
    [InlineData("1\n12x\n", 2)]
    [InlineData("9842\n", 1)]
    [InlineData("1 2\n\n800000: 1\n", 3)]
    [InlineData("2391484: 1\n", 1)]
    [InlineData("1\n7174454: 1\n", 2)]
    [InlineData("1000: 1 2\n1001: 3\n", 2)]
    [InlineData("; nothing\n", 0)]
    [InlineData("0t++++++++++\n", 1)]
    public void WrongNumbersNameTheirLine(string text, int line)
    {
        BareProgramException error = Assert.Throws<BareProgramException>(() => BareReader.FromNumbers("n.txt", text));
        Assert.Equal(line, error.Messages[0].Line);
    }

    [Fact]
    public void AFinishedProgramIsMovedToItsAddress()
    {
        AssemblyOutput output = Assembler.Assemble([new SourceText("x.asm", " NOP\n_start: MOV X, data\n HLT\ndata: .word 5\n .bss\nroom: .space 40\n")], new AssemblerOptions());
        BareProgram program = BareReader.FromExecutable("X.EXE", output.Program!, output.Symbols, 5000);
        Assert.Equal((5000, 5001), (program.Base, program.Start));
        Assert.Equal(output.Program!.Image.Length + 40, program.Size);
        Assert.Equal(output.Program.RelocateTo(5000), program.Pieces[0].Trytes);
        Assert.Equal(output.Symbols!.Find("data"), program.Symbols.Find("data"));
    }

    [Fact]
    public void AProgramThatNeedsASharedLibraryIsRefused()
    {
        LibraryReference math = new("MATH", "1.0.0", 5, 0, new Dictionary<string, LibraryName> { ["square"] = new(LibraryPart.Shared, 9) });
        AssemblyOutput output = Assembler.Assemble([new SourceText("x.asm", "_start: CALL square\n HLT\n")], new AssemblerOptions { Libraries = [math] });
        BareProgramException error = Assert.Throws<BareProgramException>(() => BareReader.FromExecutable("X.EXE", output.Program!, output.Symbols, 5000));
        Assert.Contains("MATH 1.0.0", error.Messages[0].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheMachineIsEmptyApartFromTheProgram()
    {
        Computer computer = new Computer(new ComputerOptions());
        Array.Fill(computer.Memory.Ram, (short)77);
        Array.Fill(computer.Memory.Vram, (short)77);
        computer.WritePort(10, 1);
        computer.Cpu.Registers[4] = 9;
        computer.Cpu.Ivec = 729;
        computer.Cpu.I = 1;
        BareMachine.Load(computer, BareReader.FromAssembly("a.asm", " .org 1200\n HLT\n"));
        Assert.Equal(1200, computer.Cpu.Pc);
        Assert.Equal(1200, computer.Cpu.Registers[(int)Reg.SP + 4]);
        Assert.Equal((0, 0, -1), (computer.Cpu.Registers[4], computer.Cpu.Ivec, computer.Cpu.Mode));
        Assert.True(computer.Cpu.I <= 0);
        Assert.Equal(0, computer.ReadPort(10));
        Assert.Equal(0, computer.Cpu.Cfg / Computer.GuardSwitch);
        Assert.Equal(1, computer.Memory.Ram.Count((short t) => t != 0));
        Assert.All(computer.Memory.Vram, (short t) => Assert.Equal(0, t));
    }

    [Fact]
    public void TheSamplesDoWhatTheySay()
    {
        Assert.Equal(42, Word(Run("ADD.ASM", out BareProgram add), add, "sum"));
        Assert.Equal(43, Word(Run("SUM.ASM", out BareProgram sum), sum, "sum"));

        Computer hello = Run("HELLO.ASM", out _);
        int row = MemorySystem.VramCentre + (2 * ((80 * 12) + 27));
        string text = string.Concat(Enumerable.Range(0, 27).Select((int i) => (char)hello.Memory.ReadTryte(row + (2 * i))));
        Assert.Equal("Hello from a bare machine! ", text);
        Assert.Equal(13 + (27 * -13), hello.Memory.ReadTryte(row + 1));
    }

    /// <summary>A window drawn with three orders to the block mover, copied with a fourth one, and found again with a fifth.</summary>
    [Fact]
    public void TheBlockMoverDrawsAWindowAndItsCopy()
    {
        Computer computer = Run("DMA.ASM", out _);
        Assert.Equal(1, computer.ReadPort(45));
        int Pixel(int x, int y)
        {
            return computer.Memory.ReadTryte(MemorySystem.VramCentre + (243 * y) + x);
        }

        int back = Pixel(0, 0);
        int body = Pixel(30, 59);
        int title = Pixel(30, 20);
        Assert.Equal(3, new[] { back, body, title }.Distinct().Count());
        for (int y = 0; y < 162; y++)
        {
            for (int x = 0; x < 243; x++)
            {
                bool first = x is >= 30 and < 110 && y is >= 20 and < 70;
                bool second = x is >= 130 and < 210 && y is >= 90 and < 140;
                int row = first ? y - 20 : y - 90;
                Assert.Equal(first || second ? (row < 8 ? title : body) : back, Pixel(x, y));
            }
        }
        Assert.Equal(MemorySystem.VramCentre + (243 * 20) + 30, computer.Cpu.Registers[4]);
    }

    [Fact]
    public void ThePinBlinks()
    {
        BareProgram program = Sample("BLINK.ASM");
        Computer computer = new Computer(new ComputerOptions());
        BareMachine.Load(computer, program);
        FastEngine engine = new FastEngine(computer);
        List<int> levels = [];
        for (int i = 0; i < 60; i++)
        {
            engine.Run(50_000);
            int level = computer.ReadPort(0);
            if (levels.Count == 0 || levels[^1] != level)
            {
                levels.Add(level);
            }
        }
        Assert.Equal([0, 1, -1, 1, -1], levels[..5]);
    }

    /// <summary>
    /// Demand paging: eight pages in three frames. The fast engine shows the result and every step of the kernel; the circuit has to come to the same end
    /// after the same number of cycles.
    /// </summary>
    [Fact]
    public void EightPagesLiveInThreeFrames()
    {
        Computer computer = Run("PAGES.ASM", out BareProgram program);
        Assert.Equal(72 * 73 / 2, computer.Cpu.Registers[4]);
        Assert.Equal(1, computer.Cpu.Cause);

        // Every page is needed twice and has always just gone, but only the first round has written to it.
        Assert.Equal(16, Word(computer, program, "loads"));
        Assert.Equal(8, Word(computer, program, "writes"));
        string Row(int frame)
        {
            int start = MemorySystem.VramCentre + (160 * (10 + frame));
            return string.Concat(Enumerable.Range(0, 16).Select((int i) => (char)Math.Max(' ', computer.Memory.ReadTryte(start + (2 * i)))));
        }

        Assert.Equal(["A  D  G  B  E  H", " B  E  H  C  F  ", "  C  F  A  D  G "], Enumerable.Range(0, 3).Select(Row));
        Assert.Equal([707, 705, 706], Enumerable.Range(0, 3).Select((int i) => computer.Memory.ReadWord(program.Base + program.Symbols.Find("holds")!.Value + (2 * i))));

        // Nobody has been at the virtual addresses, neither at those of the table nor at those of the code.
        Assert.All(Enumerable.Range((729 * 700) - 364, 729 * 8), (int address) => Assert.Equal(0, computer.Memory.ReadTryte(address)));
        Assert.All(Enumerable.Range((729 * 500) - 364, 729), (int address) => Assert.Equal(0, computer.Memory.ReadTryte(address)));
        for (int word = 0; word < 72; word++)
        {
            Assert.Equal(word + 1, computer.Memory.ReadWord((729 * 3281) - 364 + (81 * word)));
        }

        Computer circuit = new Computer(new ComputerOptions());
        BareMachine.Load(circuit, program);
        GateEngine gates = new GateEngine(circuit, new CpuOptions());
        while (gates.Simulator.Get("HALTED") < 0)
        {
            Assert.Equal(StopReason.Budget, gates.StepCycle());
        }
        Assert.Equal(computer.Cpu.Cycles, circuit.Cpu.Cycles);
        Assert.True(gates.Store());
        Assert.Equal(computer.Cpu.Registers, circuit.Cpu.Registers);
        Assert.Equal(computer.Cpu.Instructions, circuit.Cpu.Instructions);
        Assert.True(computer.Memory.Ram.AsSpan().SequenceEqual(circuit.Memory.Ram));
        Assert.True(computer.Memory.Upper.SequenceEqual(circuit.Memory.Upper));
    }

    /// <summary>
    /// The first thing that a reader changes in PAGES.ASM. The page that is needed next has always just gone, so more frames do not help before
    /// all eight pages have one.
    /// </summary>
    [Theory]
    [InlineData(1, 16)]
    [InlineData(4, 16)]
    [InlineData(7, 16)]
    [InlineData(8, 8)]
    public void PagesRunsWithAnyNumberOfFrames(int frames, int loads)
    {
        string source = Text("PAGES.ASM");
        Assert.Contains(".equ FRAMES, 3", source);
        BareProgram program = BareReader.FromAssembly("PAGES.ASM", source.Replace(".equ FRAMES, 3", $".equ FRAMES, {frames}"));
        Computer computer = new Computer(new ComputerOptions());
        BareMachine.Load(computer, program);
        Assert.Equal(StopReason.Halted, new FastEngine(computer).Run(1_000_000));
        Assert.Equal(72 * 73 / 2, computer.Cpu.Registers[4]);
        Assert.Equal(loads, Word(computer, program, "loads"));
    }

    private static Computer Run(string sample, out BareProgram program)
    {
        program = Sample(sample);
        Computer computer = new Computer(new ComputerOptions());
        BareMachine.Load(computer, program);
        Assert.Equal(StopReason.Halted, new FastEngine(computer).Run(1_000_000));
        return computer;
    }

    private static int Word(Computer computer, BareProgram program, string name)
    {
        return computer.Memory.ReadWord(program.Base + program.Symbols.Find(name)!.Value);
    }

    private static BareProgram Sample(string name)
    {
        return BareReader.FromAssembly(name, Text(name));
    }

    private static string Text(string name)
    {
        string folder = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(folder, "os", "bare")))
        {
            folder = Path.GetDirectoryName(folder.TrimEnd(Path.DirectorySeparatorChar)) ?? throw new DirectoryNotFoundException("os/bare");
        }
        return File.ReadAllText(Path.Combine(folder, "os", "bare", name));
    }
}
