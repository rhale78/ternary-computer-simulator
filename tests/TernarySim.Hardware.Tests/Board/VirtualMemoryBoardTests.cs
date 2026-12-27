using TernarySim.Core;
using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Isa;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>Programs with virtual addresses in the circuit. What is right is said by the fast engine, which VirtualMemoryTests and LockstepTests compare with the rules.</summary>
public sealed class VirtualMemoryBoardTests
{
    private static readonly CycleCause[] AllCauses = Enum.GetValues<CycleCause>();

    /// <summary>Every register, every trap and all memory, instruction by instruction, with a timer, and with the two engines taking turns.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void MappedProgramsBehaveTheSame(int half)
    {
        Several(24, 100 + (1000 * half), (int seed) =>
        {
            (Lockstep run, Random random) = Start(seed);
            for (int turn = 0; turn < 60 && !run.IsDone; turn++)
            {
                run.Run(random.Next(1, 900));
                run.HandBack();
                run.RunFast(random.Next(0, 40));
                run.CompareAll();
            }
            Assert.True(run.Instructions > 100 && run.Faults > 3, $"Only {run.Instructions} instructions and {run.Faults} page faults.");
        });
    }

    /// <summary>The debugger leaves the circuit in the middle of a look-up, of an instruction in two pages or of a word in two pages.</summary>
    [Fact]
    public void AMappedProgramCanBeLeftAtAnyMoment()
    {
        Several(16, 300, (int seed) =>
        {
            (Lockstep run, Random random) = Start(seed);
            for (int turn = 0; turn < 250 && !run.IsDone; turn++)
            {
                int length = random.Next(1, 30);
                for (int i = 0; i < length && !run.IsDone; i++)
                {
                    run.Cycle(i == length - 1 ? random.Next(2, 5) : 4);
                }
                run.Rewind();
                if (random.Next(3) == 0)
                {
                    run.RunFast(random.Next(1, 8));
                    run.CompareAll();
                }
            }
            Assert.True(run.Instructions > 100, $"Only {run.Instructions} instructions.");
        });
    }

    /// <summary>Not one cycle more or less, and for the same reasons, with every setting of the switches.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MappedProgramsTakeAsLongAsTheFastEngineSays(bool large)
    {
        Several(32, 5000, (int seed) =>
        {
            Computer one = Create(seed, large);
            FastEngine fast = new FastEngine(one);
            Assert.Equal(StopReason.Halted, fast.Run(10_000_000));
            Computer two = Create(seed, large);
            GateEngine gates = new GateEngine(two, new CpuOptions(LargeCache: large));
            while (gates.Simulator.Get("HALTED") < 0)
            {
                Assert.Equal(StopReason.Budget, gates.StepCycle());
            }
            Assert.Equal(one.Cpu.Cycles, two.Cpu.Cycles);
            long[] model = fast.Statistics.CyclesByCause();
            long[] circuit = AllCauses.Select((CycleCause cause) => gates.Causes[cause]).ToArray();
            Assert.True(gates.Store());
            string differences = string.Join(", ", AllCauses.Where((CycleCause c) => model[(int)c] != circuit[(int)c]).Select((CycleCause c) => $"{c} {model[(int)c]}, in the gates {circuit[(int)c]}"));
            Assert.True(differences.Length == 0 && one.Cpu.Instructions == two.Cpu.Instructions, $"instructions {one.Cpu.Instructions} and {two.Cpu.Instructions}: {differences}");
            Assert.Equal(one.Cpu.Registers, two.Cpu.Registers);
        });
    }

    /// <summary>
    /// The machine does not start at reset here, but in the middle of a program with MAP on. Without GUARD, too, it must not get to an address that nobody translated.
    /// </summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(0, -Computer.GuardSwitch)]
    [InlineData(1, -Computer.GuardSwitch)]
    [InlineData(1, Computer.GuardSwitch)]
    public void MapAloneDoesNotFailOpen(int mode, int guard)
    {
        const int code = 1000;
        const int data = 900;
        TestMemory image = new TestMemory();
        new ProgramWriter(image, 729 * 50).I(Op.St, Reg.A, Reg.X, 5).I(Op.St, Reg.A, Reg.Y, 5);
        Computer computer = new Computer(new ComputerOptions { Time = new FixedTime() });
        Lockstep.Image(image)(computer.Memory);
        CpuState cpu = computer.Cpu;
        (cpu.Mode, cpu.Pc, cpu.Cfg, cpu.Ivec) = (mode, 729 * code, Computer.AllFeatures + Computer.MapSwitch + guard, 72_900);
        (cpu.Registers[4], cpu.Registers[3], cpu.Registers[2]) = (77, 729 * data, 729 * (data + 3));
        Enter(cpu, 0, code, 50, 0);
        Enter(cpu, 1, data, 60, 1);
        GateEngine gates = new GateEngine(computer, new CpuOptions());
        while (cpu.Cause == 0 && computer.Cpu.Cycles < 200)
        {
            Assert.Equal(StopReason.Budget, gates.StepCycle());
            if (gates.Pipeline.Read().Trap is not null)
            {
                gates.StepCycle();
                gates.Rewind();
            }
        }
        Assert.Equal((729 * (data + 3)) - 4, cpu.Cause);
        Assert.Equal(Computer.AllFeatures + Computer.MapSwitch + guard, cpu.Cfg);
        Assert.Equal(77, computer.Memory.ReadWord((729 * 60) + 5));
        Assert.Equal((0, 0), (computer.Memory.ReadWord((729 * data) + 5), computer.Memory.ReadWord((729 * (data + 3)) + 5)));

        // And with an empty guard not even the first instruction is read.
        (cpu.Mode, cpu.Pc, cpu.Cause) = (mode, 729 * code, 0);
        Array.Fill(cpu.Guard, CpuState.NoPage);
        gates.Load();
        while (gates.Pipeline.Read().Trap is null && computer.Cpu.Cycles < 400)
        {
            Assert.Equal(StopReason.Budget, gates.StepCycle());
        }
        gates.StepCycle();
        gates.Rewind();
        Assert.Equal((729 * code) - 6, cpu.Cause);
        Assert.Equal(729 * code, cpu.Epc);
    }

    /// <summary>The switches of the board go into CFG at a reset only. Moving one, or a reset, must not leave half a setting behind.</summary>
    [Fact]
    public void TheHandOverKeepsAllOfCfgAndTheFrames()
    {
        Computer computer = new Computer(new ComputerOptions { Time = new FixedTime() });
        CpuState cpu = computer.Cpu;
        foreach (int cfg in new[] { Computer.AllOfCfg, Computer.MapSwitch, -Computer.AllOfCfg, Computer.MapSwitch - Computer.GuardSwitch + 27 })
        {
            GateEngine gates = new GateEngine(computer, new CpuOptions());
            (cpu.Cfg, cpu.Frame, cpu.Mode) = (cfg, 1234 - cfg, -1);
            for (int i = 0; i < CpuState.GuardEntries; i++)
            {
                cpu.Frames[i] = (i * 9999) - cfg;
            }
            int[] frames = [.. cpu.Frames];
            gates.Load();
            computer.Switches = 13;
            gates.SeeOutside();
            (cpu.Cfg, cpu.Frame) = (0, 0);
            Array.Clear(cpu.Frames);
            Assert.True(gates.Store());
            Assert.Equal((cfg, 1234 - cfg), (cpu.Cfg, cpu.Frame));
            Assert.Equal(frames, cpu.Frames);
        }
    }

    /// <summary>Tables that no sensible kernel would make: a page twice with two frames and two rights, frames without memory, code that goes on anywhere.</summary>
    [Fact]
    public void AnyTableAndAnyCodeMeanTheSameInBothEngines()
    {
        int[] codeFrames = [70, 1000, 6000];
        int[] dataFrames = [80, 1093, -1093, 2187, 2300, 6700, 6701, -2187, 1500];
        int faults = 0;
        int instructions = 0;
        Several(8, 700, (int seed) =>
        {
            Random random = new Random(seed);
            TestMemory image = new TestMemory();
            foreach (int frame in codeFrames)
            {
                ProgramWriter writer = new ProgramWriter(image, (729 * frame) - 364 + random.Next(3));
                while (writer.Here < (729 * frame) + 362)
                {
                    // Mostly loads, stores and SWP with pointers to the ends of the pages.
                    Op[] codes = [Op.Ld, Op.St, Op.Swp, Op.Ldt, Op.Stt, Op.Ldp, Op.Stm, Op.Add, Op.Ret];
                    Op code = codes[random.Next(random.Next(20) == 0 ? 9 : 8)];
                    Form form = code is Op.Ldp or Op.Stm or Op.Ret ? Form.R : (Form)random.Next(-1, 2);
                    writer.Put(new Instruction(code, form, random.Next(0, 2), new[] { -4, -3, -2, -1, 2, 3, 4 }[random.Next(7)], form == Form.R ? 0 : random.Next(-5, 6)));
                }
                image[(729 * frame) + 364] = random.Next(-9841, 9842);
            }
            new ProgramWriter(image, 72_900 - 54).Halt().At(72_900 - 45).Halt().At(72_900 - 36).Halt();
            foreach (int vector in new[] { -3, -2, -1, 1, 2, 3, 4 })
            {
                new ProgramWriter(image, 72_900 + (9 * vector)).Halt();
            }
            Lockstep run = new Lockstep($"any table {seed}", Lockstep.Image(image), 40, seed % 4);
            for (int turn = 0; turn < 100; turn++)
            {
                CpuState state = new CpuState { Mode = 1, I = -1, Ivec = 72_900, Cfg = random.Next(-121, 122) + (243 * random.Next(-1, 2)) + Computer.MapSwitch, GuardNext = random.Next(-1, 2) };
                Array.Fill(state.Guard, CpuState.NoPage);
                for (int page = 0; page < 9; page++)
                {
                    for (int way = 0; way < 3; way++)
                    {
                        int place = (9 * way) + page;
                        bool code = page < 4;
                        if (random.Next(way == 0 ? 25 : 4) != 0 && (!code || way == 0))
                        {
                            // The pages 896 to 904 lie in the sets one after the other.
                            state.Guard[place] = (729 * (896 + page)) + (code || random.Next(6) == 0 ? 0 : 1);
                            state.Frames[place] = code ? codeFrames[random.Next(3)] : dataFrames[random.Next(dataFrames.Length)];
                        }
                    }
                }
                for (int i = 0; i < 9; i++)
                {
                    state.Registers[i] = (729 * random.Next(899, 905)) + 364 + random.Next(-4, 5);
                }
                state.Pc = (729 * random.Next(896, 900)) + (random.Next(2) == 0 ? 364 - random.Next(8) : random.Next(-364, 365));
                foreach (Computer computer in new[] { run.Computer, run.Reference })
                {
                    (state.Cycles, state.Instructions) = (computer.Cpu.Cycles, computer.Cpu.Instructions);
                    state.CopyTo(computer.Cpu);
                }
                for (int i = 0; i < 200; i++)
                {
                    run.Cycle();
                    if (run.IsDone)
                    {
                        break;
                    }
                }
                run.HandBack();
            }
            Interlocked.Add(ref faults, run.Faults);
            Interlocked.Add(ref instructions, run.Instructions);
        });
        Assert.True(faults > 200 && instructions > 2000, $"{faults} faults, {instructions} instructions.");
    }

    private static void Enter(CpuState cpu, int way, int page, int frame, int right)
    {
        int place = (9 * way) + T3.Mask(page, 4) + 4;
        (cpu.Guard[place], cpu.Frames[place]) = ((729 * page) + right, frame);
    }

    private static (Lockstep Run, Random Random) Start(int seed)
    {
        Random random = new Random(seed);
        int switches = T3.FromPlanes((uint)random.Next(32), 0);
        TestMemory image = MappedProgram.Create(seed, 45, seed % 3 != 0, switches);
        return (new Lockstep($"mapped program {seed}, CFG {switches}", Lockstep.Image(image), switches, random.Next(5), new CpuOptions(seed % 5 == 0, seed / 10 % 3 == 1)), random);
    }

    private static Computer Create(int seed, bool large)
    {
        int switches = T3.FromPlanes((uint)(seed % 32), 0);
        Computer computer = new Computer(new ComputerOptions { Time = new FixedTime(), WaitStates = seed % 5, Switches = switches, LargeCache = large });
        Lockstep.Image(MappedProgram.Create(seed, 40, false, switches))(computer.Memory);
        return computer;
    }

    private static void Several(int count, int first, Action<int> run)
    {
        System.Collections.Concurrent.ConcurrentQueue<string> problems = new();
        Parallel.For(first, first + count, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            try
            {
                run(seed);
            }
            catch (Exception e)
            {
                problems.Enqueue($"seed {seed}: {e.Message}");
            }
        });
        Assert.True(problems.IsEmpty, $"{problems.Count} of {count}\n{string.Join('\n', problems.Take(6))}");
    }
}
