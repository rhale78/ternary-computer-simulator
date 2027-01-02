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
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    public void MappedProgramsBehaveTheSame(int half, bool mapped)
    {
        Several(24, 100 + (1000 * half), (int seed) =>
        {
            (Lockstep run, Random random) = Start(seed, mapped);
            for (int turn = 0; turn < 60 && !run.IsDone; turn++)
            {
                run.Run(random.Next(1, 900));
                run.HandBack();
                run.RunFast(random.Next(0, 40));
                run.CompareAll();
            }
            Assert.True(run.Instructions > 100 && run.Faults > (mapped ? 3 : 0), $"Only {run.Instructions} instructions and {run.Faults} page faults.");
        });
    }

    /// <summary>The debugger leaves the circuit in the middle of a look-up, of an instruction in two pages or of a word in two pages.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AMappedProgramCanBeLeftAtAnyMoment(bool mapped)
    {
        Several(16, 300, (int seed) =>
        {
            (Lockstep run, Random random) = Start(seed, mapped);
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
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public void MappedProgramsTakeAsLongAsTheFastEngineSays(bool large, bool mapped)
    {
        Several(32, 5000, (int seed) =>
        {
            Computer one = Create(seed, large, mapped);
            FastEngine fast = new FastEngine(one);
            Assert.Equal(StopReason.Halted, fast.Run(10_000_000));
            Computer two = Create(seed, large, mapped);
            GateEngine gates = new GateEngine(two, new CpuOptions(LargeCache: large, LargeGuard: two.LargeGuard));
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

    /// <summary>The same while the block mover and the disk borrow the bus again and again, for memory that the program never uses.</summary>
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public void MappedProgramsWaitForTheOtherChipsAsLongAsTheFastEngineSays(bool large, bool mapped)
    {
        long lent = 0;
        Several(32, 5000, (int seed) =>
        {
            Computer one = Create(seed, large, mapped);
            StartTransfers(one);
            FastEngine fast = new FastEngine(one);
            while (!one.Cpu.Halted && one.Cpu.Cycles < 1_000_000)
            {
                // In one go and instruction by instruction, which take different ways through the engine.
                StopReason reason = seed % 2 == 0 ? fast.Run(500) : fast.Step();
                Assert.True(reason is StopReason.Budget or StopReason.Halted, $"It stopped with {reason}.");
            }
            Computer two = Create(seed, large, mapped);
            StartTransfers(two);
            GateEngine gates = new GateEngine(two, new CpuOptions(LargeCache: large, LargeGuard: two.LargeGuard));
            while (gates.Simulator.Get("HALTED") < 0)
            {
                Assert.Equal(StopReason.Budget, gates.StepCycle());
            }
            long[] model = fast.Statistics.CyclesByCause();
            long[] circuit = AllCauses.Select((CycleCause cause) => gates.Causes[cause]).ToArray();
            Interlocked.Add(ref lent, circuit[(int)CycleCause.Lent]);
            string differences = string.Join(", ", AllCauses.Where((CycleCause c) => c != CycleCause.Asleep && model[(int)c] != circuit[(int)c]).Select((CycleCause c) => $"{c} {model[(int)c]}, in the gates {circuit[(int)c]}"));
            Assert.True(differences.Length == 0, $"cycles {one.Cpu.Cycles} and {two.Cpu.Cycles}: {differences}");
        });
        Assert.True(lent > 10_000, $"The program waited for only {lent} cycles.");
    }

    internal static void StartTransfers(Computer computer)
    {
        // 220,000 and up to 290,000 and up, and thirty sectors to 100,000 and up.
        foreach ((int port, int value) in new[] { (-8, 220_000), (-7, 290_000), (-6, 60_000), (-5, 1), (-9, 1), (55, 2), (56, 100_000), (57, 30), (54, 1) })
        {
            computer.WritePort(port, value);
        }
        Assert.True(computer.Dma.IsBusy && computer.Disk.Status == DiskController.Busy);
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
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheHandOverKeepsAllOfCfgAndTheFrames(bool largeGuard)
    {
        Computer computer = new Computer(new ComputerOptions { Time = new FixedTime(), LargeGuard = largeGuard });
        CpuState cpu = computer.Cpu;
        foreach (int cfg in new[] { Computer.AllOfCfg, Computer.MapSwitch, -Computer.AllOfCfg, Computer.MapSwitch - Computer.GuardSwitch + 27 })
        {
            GateEngine gates = new GateEngine(computer, new CpuOptions(LargeGuard: largeGuard));
            (cpu.Cfg, cpu.Frame, cpu.Mode) = (cfg, 1234 - cfg, -1);
            for (int i = 0; i < 3 * cpu.GuardSets; i++)
            {
                // Every place has pages of its own set, from the lowest to the highest tag.
                int page = (cpu.GuardSets * ((i * 361) % (265_720 / cpu.GuardSets))) + (i % cpu.GuardSets) - (cpu.GuardSets / 2);
                cpu.Guard[i] = i % 5 == 4 ? CpuState.NoPage : (729 * (i % 2 == 0 ? page : page - (2 * cpu.GuardSets * (page / cpu.GuardSets)))) + (i % 2);
                cpu.Frames[i] = (i * 3333) - cfg;
            }
            int[] frames = [.. cpu.Frames];
            int[] guard = [.. cpu.Guard];
            gates.Load();
            computer.Switches = 13;
            gates.SeeOutside();
            (cpu.Cfg, cpu.Frame) = (0, 0);
            Array.Clear(cpu.Frames);
            Array.Clear(cpu.Guard);
            // What a machine with the usual guard does not have stays empty.
            Array.Fill(cpu.Guard, CpuState.NoPage, 3 * cpu.GuardSets, cpu.Guard.Length - (3 * cpu.GuardSets));
            Assert.True(gates.Store());
            Assert.Equal((cfg, 1234 - cfg), (cpu.Cfg, cpu.Frame));
            Assert.Equal(frames, cpu.Frames);
            Assert.Equal(guard, cpu.Guard);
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

    private static (Lockstep Run, Random Random) Start(int seed, bool mapped = true)
    {
        Random random = new Random(seed);
        int switches = T3.FromPlanes((uint)random.Next(32), 0);
        TestMemory image = MappedProgram.Create(seed, 45, seed % 3 != 0, switches, mapped: mapped);
        return (new Lockstep($"mapped program {seed}, CFG {switches}", Lockstep.Image(image), switches, random.Next(5), new CpuOptions(seed % 5 == 0, seed / 10 % 3 == 1, LargeGuard: seed % 2 == 0)), random);
    }

    /// <summary>Half of the seeds, and of each half both kinds of everything else that depends on the seed.</summary>
    private static bool HasLargeGuard(int seed)
    {
        return seed / 2 % 2 == 0;
    }

    internal static Computer Create(int seed, bool large, bool mapped = true)
    {
        int switches = T3.FromPlanes((uint)(seed % 32), 0);
        Computer computer = new Computer(new ComputerOptions { Time = new FixedTime(), WaitStates = seed % 5, Switches = switches, LargeCache = large, LargeGuard = HasLargeGuard(seed), Disk = new TestDisk(40, 5) });
        Lockstep.Image(MappedProgram.Create(seed, 40, false, switches, mapped: mapped))(computer.Memory);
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
