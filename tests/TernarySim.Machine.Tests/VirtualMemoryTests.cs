using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Machine.Tests;

/// <summary>CFG.MAP: the page guard gives each page a frame. That every instruction obeys it is checked by <see cref="LockstepTests"/>; these say in words what the rules are, and how long it takes.</summary>
public sealed class VirtualMemoryTests
{
    private const int On = Computer.GuardSwitch + Computer.MapSwitch;
    private const int Kernel = -729000;

    // The program sits at virtual page 1000 and its data at 900. The frames are somewhere else.
    private const int Code = 1000;
    private const int Data = 900;
    private const int CodeFrame = 50;
    private const int DataFrame = 60;

    private static (Computer Computer, FastEngine Engine) Program(Action<Asm> write, int offset = 0, int cfg = Computer.AllFeatures, int mode = 1)
    {
        Computer computer = Asm.NewComputer(cfg + On);
        write(new Asm(computer.Memory, (729 * CodeFrame) + offset));
        computer.Cpu.Mode = mode;
        computer.Cpu.Pc = (729 * Code) + offset;
        computer.Cpu.Registers[Asm.X + 4] = 729 * Data;
        computer.Cpu.Registers[Asm.A + 4] = 77;
        Enter(computer, Code, CodeFrame, 0);
        Enter(computer, Data, DataFrame, 1);
        return (computer, new FastEngine(computer));
    }

    private static void Enter(Computer computer, int page, int frame, int right)
    {
        CpuState cpu = computer.Cpu;
        int place = (9 * (cpu.GuardNext + 1)) + T3.Mask(page, 4) + 4;
        cpu.Guard[place] = (729 * page) + right;
        cpu.Frames[place] = frame;
        cpu.GuardNext = T3.Mask(cpu.GuardNext + 1, 1);
    }

    [Fact]
    public void AStoreGoesToTheFrameOfItsPage()
    {
        (Computer computer, FastEngine engine) = Program((Asm a) => a.I(Op.St, Asm.A, Asm.X, 5).I(Op.Ld, Asm.B, Asm.X, 5));
        engine.Step();
        engine.Step();
        Assert.Equal(0, computer.Cpu.Cause);
        Assert.Equal(77, computer.Memory.ReadWord((729 * DataFrame) + 5));
        Assert.Equal(77, computer.Cpu.Registers[Asm.B + 4]);
        Assert.Equal(0, computer.Memory.ReadWord((729 * Data) + 5));
        Assert.Equal((729 * Code) + 4, computer.Cpu.Pc);
    }

    [Theory]
    [InlineData(-1, Computer.AllFeatures + On)]
    [InlineData(1, Computer.AllFeatures + Computer.GuardSwitch)]
    [InlineData(1, Computer.AllFeatures + Computer.GuardSwitch - Computer.MapSwitch)]
    public void TheKernelAndEverybodyWithoutMapUsePhysicalAddresses(int mode, int cfg)
    {
        (Computer computer, FastEngine engine) = Program((Asm a) => { });
        new Asm(computer.Memory, 1000).R(Op.Stp, Asm.A, Asm.X);
        (computer.Cpu.Pc, computer.Cpu.Mode, computer.Cpu.Cfg) = (1000, mode, cfg);
        engine.Step();
        Assert.Equal(77, computer.Memory.ReadWord(729 * Data));
    }

    /// <summary>The frames stand in the guard, so MAP uses it whether GUARD is on or not. Nothing gets past it to an address that nobody translated.</summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(0, -Computer.GuardSwitch)]
    [InlineData(1, -Computer.GuardSwitch)]
    [InlineData(1, -2187)]
    public void MapAloneDoesNotFailOpen(int mode, int others)
    {
        (Computer computer, FastEngine engine) = Program((Asm a) => a.I(Op.St, Asm.A, Asm.X, 5).I(Op.St, Asm.A, Asm.Y, 5), 0, Computer.AllFeatures, mode);
        computer.Cpu.Cfg = Computer.AllFeatures + Computer.MapSwitch + others;
        computer.Cpu.Registers[Asm.Y + 4] = 729 * (Data + 3);
        engine.Step();
        Assert.Equal(77, computer.Memory.ReadWord((729 * DataFrame) + 5));
        engine.Step();
        Assert.Equal((729 * (Data + 3)) - 4, computer.Cpu.Cause);
        Assert.Equal(0, computer.Memory.ReadWord((729 * (Data + 3)) + 5));

        (computer, engine) = Program((Asm a) => { }, 0, Computer.AllFeatures, mode);
        computer.Cpu.Cfg = Computer.AllFeatures + Computer.MapSwitch + others;
        Array.Fill(computer.Cpu.Guard, CpuState.NoPage);
        engine.Step();
        Assert.Equal((729 * Code) - 6, computer.Cpu.Cause);
    }

    [Fact]
    public void MtsPutsTheFrameIntoTheNextEntries()
    {
        Computer computer = Asm.NewComputer();
        new Asm(computer.Memory, 1000).R(Op.Mts, Asm.A, -1).R(Op.Mts, Asm.B, -2).R(Op.Mts, Asm.C, -2).R(Op.Mfs, Asm.A, -1);
        computer.Cpu.Registers[Asm.A + 4] = 265_721 + 300;
        computer.Cpu.Registers[Asm.B + 4] = 729 * 7;
        computer.Cpu.Registers[Asm.C + 4] = (729 * 8) + 1;
        FastEngine engine = new(computer);
        for (int i = 0; i < 4; i++)
        {
            engine.Step();
        }
        // Twelve trits of the register, and CYC still reads as the cycle counter.
        const int frame = 300 - 265_720;
        Assert.Equal(frame, computer.Cpu.Frame);
        Assert.Equal([frame, frame], computer.Cpu.Frames.Where((int f) => f != 0));
        Assert.InRange(computer.Cpu.Registers[Asm.A + 4], 1, 100);
    }

    [Theory]
    [InlineData(Op.Ld, 0, -4, Data + 1)]
    [InlineData(Op.St, 0, -4, Data + 1)]
    [InlineData(Op.Swp, 0, -4, Data + 1)]
    [InlineData(Op.St, 1, -5, Data + 1)]
    [InlineData(Op.Swp, 1, -5, Data + 1)]
    [InlineData(Op.Ld, 1, 0, 0)]
    [InlineData(Op.St, 2, 0, 0)]
    [InlineData(Op.Swp, 2, 0, 0)]
    public void AWordOnTheBorderNeedsBothPages(Op op, int second, int vector, int page)
    {
        (Computer computer, FastEngine engine) = Program((Asm a) => a.I(op, Asm.A, Asm.X, 364));
        const int low = (729 * DataFrame) + 364;
        const int high = (729 * 70) - 364;
        computer.Memory.WriteTryte(low, 11);
        computer.Memory.WriteTryte(high, 22);
        computer.Cpu.Registers[Asm.A + 4] = 33 + (19683 * 44);
        if (second > 0)
        {
            Enter(computer, Data + 1, 70, second - 1);
        }
        engine.Step();
        Assert.Equal(vector + (729 * page), computer.Cpu.Cause);
        bool stores = vector == 0 && op != Op.Ld;
        Assert.Equal(stores ? (33, 44) : (11, 22), (computer.Memory.ReadTryte(low), computer.Memory.ReadTryte(high)));
        Assert.Equal(vector == 0 && op != Op.St ? 11 + (19683 * 22) : 33 + (19683 * 44), computer.Cpu.Registers[Asm.A + 4]);
    }

    /// <summary>One, two and three trytes at the last places of a page. Only an instruction that is long enough needs the next one.</summary>
    [Theory]
    [InlineData(364, Form.R, false)]
    [InlineData(364, Form.I, true)]
    [InlineData(364, Form.L, true)]
    [InlineData(363, Form.I, false)]
    [InlineData(363, Form.L, true)]
    [InlineData(362, Form.L, false)]
    public void AnInstructionMayReachOverTheEndOfAPage(int offset, Form form, bool crosses)
    {
        Instruction instruction = form == Form.R ? new Instruction(Op.Mov, form, Asm.B, Asm.A, 0) : new Instruction(Op.Mov, form, Asm.B, 0, form == Form.I ? 1234 : 7_654_321);
        (Computer computer, FastEngine engine) = Program((Asm a) => { });
        Span<short> trytes = stackalloc short[3];
        int length = instruction.Encode(trytes);
        for (int i = 0; i < length; i++)
        {
            computer.Memory.WriteTryte(offset + i <= 364 ? (729 * CodeFrame) + offset + i : (729 * 70) + offset + i - 729, trytes[i]);
        }
        computer.Cpu.Pc = (729 * Code) + offset;
        engine.Step();
        Assert.Equal(crosses ? -6 + (729 * (Code + 1)) : 0, computer.Cpu.Cause);
        if (crosses)
        {
            Assert.Equal(((729 * Code) + offset, 0L), (computer.Cpu.Epc, computer.Cpu.Instructions));
            Assert.Equal(1, engine.Statistics.Traps);
            Enter(computer, Code + 1, 70, 0);
            (computer.Cpu.Pc, computer.Cpu.Mode) = (computer.Cpu.Epc, 1);
            engine.Step();
        }
        Assert.Equal(form == Form.R ? 77 : instruction.Imm, computer.Cpu.Registers[Asm.B + 4]);
        Assert.Equal((729 * Code) + offset + length, computer.Cpu.Pc);
    }

    [Fact]
    public void JumpsAndCallsStayVirtual()
    {
        (Computer computer, FastEngine engine) = Program((Asm a) => a.I(Op.Call, 0, 0, 30).Jump(Op.Jmp, Cond.AL, (729 * CodeFrame) - 10));
        new Asm(computer.Memory, (729 * CodeFrame) + 32).R(Op.Ret);
        computer.Cpu.Registers[0] = 729 * Data;
        Enter(computer, Data - 1, 61, 1);
        engine.Step();
        Assert.Equal(((729 * Code) + 32, (729 * Data) - 2), (computer.Cpu.Pc, computer.Cpu.Registers[0]));
        Assert.Equal((729 * Code) + 2, computer.Memory.ReadWord((729 * DataFrame) - 2));
        engine.Step();
        engine.Step();
        Assert.Equal((729 * Code) - 10, computer.Cpu.Pc);
    }

    /// <summary>Cycles per instruction with W = 2 and the caches off, from the table in docs/spec/05-circuits.md: look 1, read 3, and 4 for the other stages.</summary>
    [Theory]
    [InlineData(Op.Nop, Form.R, 0, 0, 8)]
    [InlineData(Op.Mov, Form.L, 0, 363, 8 + 4)]
    [InlineData(Op.Ld, Form.I, 5, 0, 8 + 1 + 2)]
    [InlineData(Op.St, Form.I, 5, 0, 8 + 1 + 2)]
    [InlineData(Op.Swp, Form.I, 5, 0, 8 + 1 + 5)]
    [InlineData(Op.Ld, Form.I, 364, 0, 8 + 2 + 5)]
    [InlineData(Op.St, Form.I, 364, 0, 8 + 2 + 5)]
    [InlineData(Op.Swp, Form.I, 364, 0, 8 + 2 + 11)]
    [InlineData(Op.Mul, Form.I, 5, 0, 8 + TimingModel.MulDivCycles)]
    [InlineData(Op.Nop, Form.R, 0, 0, 6, Computer.AllFeatures)]
    [InlineData(Op.Ld, Form.I, 5, 0, 7, Computer.AllFeatures)]
    [InlineData(Op.Ld, Form.I, 364, 0, 6 + 3, Computer.AllFeatures)]
    public void MappedInstructionsTakeTurns(Op op, Form form, int imm, int offset, int cycles, int cfg = 0)
    {
        (Computer computer, FastEngine engine) = Program((Asm a) => { }, 0, cfg);
        Enter(computer, Data + 1, DataFrame + 1, 1);
        Enter(computer, Code + 1, CodeFrame + 1, 0);
        Asm asm = new(computer.Memory, (729 * CodeFrame) + offset);
        asm.Put(new Instruction(op, form, Asm.A, Asm.X, imm));
        // The first time fills the caches.
        for (int i = 0; i < 2; i++)
        {
            long before = computer.Cpu.Cycles;
            computer.Cpu.Pc = (729 * Code) + offset;
            engine.Step();
            if (i > 0 || cfg == 0)
            {
                Assert.Equal(cycles, computer.Cpu.Cycles - before);
            }
        }
        Assert.Equal(computer.Cpu.Cycles, engine.Statistics.CyclesByCause().Sum());
        Assert.Equal(2, engine.Statistics.CyclesFor(CycleCause.Work));
    }

    /// <summary>Two virtual pages on one frame. Because the caches know physical addresses only, both always see the same.</summary>
    [Fact]
    public void TwoPagesOnOneFrameShowTheSame()
    {
        (Computer computer, FastEngine engine) = Program((Asm a) => a.I(Op.Ld, Asm.B, Asm.Y, 5).I(Op.St, Asm.A, Asm.X, 5).I(Op.Ld, Asm.C, Asm.Y, 5));
        Enter(computer, Data + 7, DataFrame, 0);
        computer.Cpu.Registers[Asm.Y + 4] = 729 * (Data + 7);
        for (int i = 0; i < 3; i++)
        {
            engine.Step();
        }
        Assert.Equal((0, 77, 0), (computer.Cpu.Registers[Asm.B + 4], computer.Cpu.Registers[Asm.C + 4], computer.Cpu.Cause));
    }

    /// <summary>Demand paging in its smallest form: the kernel enters whatever is missing at frame = page - 900, and the program notices nothing but the time.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheKernelEntersMissingPagesAndTheInstructionRunsAgain(bool exact)
    {
        (Computer computer, FastEngine engine) = Program((Asm a) => { });
        engine.ExactTiming = exact;
        Array.Fill(computer.Cpu.Guard, CpuState.NoPage);
        // A word on a border, stored by an instruction on a border: four pages are missing.
        new Asm(computer.Memory, (729 * (Code - 900)) + 364).I(Op.St, Asm.A, Asm.X, 364).I(Op.Int, 0, 0, 0);
        computer.Cpu.Pc = (729 * Code) + 364;
        foreach (int vector in new[] { -4, -6 })
        {
            new Asm(computer.Memory, Kernel + (9 * vector)).Jump(Op.Jmp, Cond.AL, Kernel + 100);
        }
        new Asm(computer.Memory, Kernel + 100)
            .R(Op.Mfs, Asm.E, -2)
            .I(Op.Shr, Asm.D, Asm.E, 6).I(Op.Sub, Asm.D, Asm.D, 900).R(Op.Mts, Asm.D, -1)
            .I(Op.Shr, Asm.D, Asm.E, 6).I(Op.Shl, Asm.D, Asm.D, 6).I(Op.Add, Asm.D, Asm.D, 1).R(Op.Mts, Asm.D, -2)
            .I(Op.Add, Asm.B, Asm.B, 1).R(Op.Reti);
        new Asm(computer.Memory, Kernel).R(Op.Hlt);
        engine.Run(3000);
        Assert.True(computer.Cpu.Halted, $"pc {computer.Cpu.Pc} epc {computer.Cpu.Epc} cause {computer.Cpu.Cause} {string.Join(' ', computer.Cpu.Registers)}");
        // The fourth page takes the entry of the first, which shares its set, so that one is missed once more. Then both have a group of their own.
        Assert.Equal(5, computer.Cpu.Registers[Asm.B + 4]);
        Assert.Equal(77, computer.Memory.ReadWord((729 * (Data - 900)) + 364));
        Assert.Equal((729 * Code) + 368, computer.Cpu.Epc);
    }

    /// <summary>CFG goes everywhere the machine goes. Only a reset ends translation: then the switches of the board count.</summary>
    [Fact]
    public void MapIsKeptBySnapshotsAndStepsBackAndEndedByReset()
    {
        const int cfg = Computer.AllFeatures + On;
        (Computer computer, FastEngine engine) = Program((Asm a) => { });
        Computer other = Asm.NewComputer();
        Snapshot.Restore(other, Snapshot.Save(computer));
        Assert.Equal(cfg, other.Cpu.Cfg);
        CpuState copy = new CpuState();
        computer.Cpu.CopyTo(copy);
        Assert.Equal(cfg, copy.Cfg);

        new Asm(computer.Memory, 1000).R(Op.Mts, Asm.A, 4).R(Op.Mfs, Asm.B, 4);
        (computer.Cpu.Mode, computer.Cpu.Pc, computer.Cpu.Registers[Asm.A + 4]) = (-1, 1000, 5);
        engine.Recording = true;
        engine.Step();
        Assert.Equal(5, computer.Cpu.Cfg);
        Assert.True(engine.StepBack());
        Assert.Equal(cfg, computer.Cpu.Cfg);

        computer.Switches = Computer.AllFeatures;
        computer.Reset();
        Assert.Equal(Computer.AllFeatures, computer.Cpu.Cfg);
        Assert.False(Map.IsOn(computer.Cpu));
    }

    [Fact]
    public void ASnapshotAndAStepBackKeepTheFrames()
    {
        (Computer computer, FastEngine engine) = Program((Asm a) => a.I(Op.St, Asm.A, Asm.X, 364));
        Enter(computer, Data + 1, 70, 1);
        computer.Cpu.Frame = 99;
        Computer other = Asm.NewComputer();
        Snapshot.Restore(other, Snapshot.Save(computer));
        Assert.Equal(computer.Cpu.Frames, other.Cpu.Frames);
        Assert.Equal(99, other.Cpu.Frame);

        engine.Recording = true;
        engine.Step();
        Assert.Equal(77, computer.Memory.ReadTryte((729 * DataFrame) + 364));
        computer.Memory.WriteTryte(1000, 0);
        // An instruction of the kernel that gives the entry of the data page another frame.
        computer.Cpu.Mode = -1;
        new Asm(computer.Memory, 1000).R(Op.Mts, Asm.B, -1).R(Op.Mts, Asm.C, -2);
        computer.Cpu.Pc = 1000;
        computer.Cpu.Registers[Asm.B + 4] = 5;
        computer.Cpu.Registers[Asm.C + 4] = (729 * (Data + 9)) + 1;
        int[] frames = [.. computer.Cpu.Frames];
        engine.Step();
        engine.Step();
        Assert.Equal(5, computer.Cpu.Frame);
        Assert.NotEqual(frames, computer.Cpu.Frames);
        Assert.True(engine.StepBack());
        Assert.True(engine.StepBack());
        Assert.Equal(99, computer.Cpu.Frame);
        Assert.Equal(frames, computer.Cpu.Frames);
        Assert.True(engine.StepBack());
        Assert.Equal((0, 0), (computer.Memory.ReadTryte((729 * DataFrame) + 364), computer.Memory.ReadTryte((729 * 70) - 364)));
    }
}
