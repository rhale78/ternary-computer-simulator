using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Machine.Tests;

/// <summary>The timing table of docs/spec/05-circuits.md, measured as cycles from one instruction to the next.</summary>
public sealed partial class TimingTests
{
    private const int Vectors = 7290;
    private const int SparePort = 82; // the frequency of a silent voice

    private const int Pipe = Computer.PipeSwitch;
    private const int Forward = Computer.PipeSwitch + Computer.ForwardSwitch;
    private const int Predict = Forward + Computer.PredictSwitch;

    /// <summary>Cycles per round of a loop, after it has settled.</summary>
    private static long PerRound(int cfg, int waits, Action<Asm> body, Action<Computer>? prepare = null)
    {
        Computer computer = Asm.NewComputer(cfg, waits);
        FastEngine engine = new(computer);
        prepare?.Invoke(computer);
        Asm asm = new(computer.Memory, 1000);
        body(asm);
        asm.Jump(Op.Jmp, Cond.AL, 1000);
        List<long> rounds = [];
        long last = 0;
        for (int i = 0; i < 2000 && rounds.Count < 12; i++)
        {
            engine.Step();
            if (computer.Cpu.Pc == 1000)
            {
                rounds.Add(computer.Cpu.Cycles - last);
                last = computer.Cpu.Cycles;
            }
        }
        Assert.Equal(12, rounds.Count);
        Assert.Equal(rounds[^2], rounds[^1]);
        return rounds[^1];
    }

    private static void Nops(Asm asm, int count)
    {
        for (int i = 0; i < count; i++)
        {
            asm.R(Op.Nop);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(5)]
    public void AFetch_IsOneBusTransaction(int waits)
    {
        long four = PerRound(Forward, waits, (Asm a) => Nops(a, 14));
        long five = PerRound(Forward, waits, (Asm a) => Nops(a, 15));
        Assert.Equal(1 + waits, five - four);
    }

    [Fact]
    public void ALoad_AddsOneTransactionToTheBus()
    {
        long without = PerRound(Forward, 2, (Asm a) => Nops(a, 11));
        long with = PerRound(Forward, 2, (Asm a) =>
        {
            Nops(a, 5);
            a.I(Op.Ld, Asm.A, Asm.SP, 0);
            Nops(a, 5);
        });
        Assert.Equal(3, with - without);
    }

    [Fact]
    public void PipelineOff_RunsOneInstructionAtATime()
    {
        // Fetch 3, then Decode, Execute, Memory and Writeback. A load holds Memory for a whole transaction.
        long nops = PerRound(0, 2, (Asm a) => Nops(a, 1));
        long load = PerRound(0, 2, (Asm a) => a.I(Op.Ld, Asm.A, Asm.SP, 0));
        Assert.Equal(14, nops);
        Assert.Equal(16, load);
    }

    [Theory]
    [InlineData(Forward, 2)]
    [InlineData(Predict, 1)]
    public void ATakenJump_LeavesEmptySlots(int cfg, int slots)
    {
        // With the instruction cache on, every fetch takes one cycle once the loop has gone round.
        long round = PerRound(cfg + Computer.InstructionCacheSwitch, 2, (Asm a) => Nops(a, 9));
        Assert.Equal(10 + slots, round);
    }

    [Fact]
    public void AReturn_LeavesThreeEmptySlots_WhenTheStackIsCached()
    {
        const int all = Computer.AllFeatures;
        long without = PerRound(all, 0, (Asm a) => Nops(a, 9));
        // SP stands on the address of the instruction after RET; the load before it fills the data cache.
        long with = PerRound(all, 0, (Asm a) =>
        {
            Nops(a, 4);
            a.R(Op.Ret);
            Nops(a, 4);
            a.I(Op.Sub, Asm.SP, Asm.SP, 2);
        }, (Computer c) => c.Memory.WriteWord(c.Cpu.Registers[0], 1005));
        Assert.Equal(without + 1 + 3, with);
    }

    [Fact]
    public void UsingALoadedValueAtOnce_WaitsOneCycle()
    {
        long apart = PerRound(Computer.AllFeatures, 2, (Asm a) => a.I(Op.Ld, Asm.A, Asm.SP, 0).R(Op.Nop).R(Op.Add, Asm.B, Asm.A));
        long together = PerRound(Computer.AllFeatures, 2, (Asm a) => a.I(Op.Ld, Asm.A, Asm.SP, 0).R(Op.Add, Asm.B, Asm.A).R(Op.Nop));
        Assert.Equal(1, together - apart);
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(1, 1)]
    [InlineData(2, 0)]
    public void WithoutForwarding_AnInstructionWaitsForWriteback(int between, int stalls)
    {
        int cfg = Pipe + Computer.InstructionCacheSwitch;
        long Measure(int source)
        {
            return PerRound(cfg, 2, (Asm a) =>
            {
                Nops(a, 3);
                a.I(Op.Mov, Asm.A, 0, 1);
                Nops(a, between);
                a.R(Op.Mov, Asm.B, source);
                Nops(a, 3);
            });
        }
        Assert.Equal(stalls, Measure(Asm.A) - Measure(Asm.C));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(5)]
    public void SwpStaysInMemoryForTwoTransactions(int waits)
    {
        long nops = PerRound(Computer.AllFeatures, waits, (Asm a) => Nops(a, 9));
        long swap = PerRound(Computer.AllFeatures, waits, (Asm a) =>
        {
            Nops(a, 2);
            a.R(Op.Swp, Asm.A, Asm.SP);
            Nops(a, 6);
        });
        Assert.Equal((2 * (1 + waits)) - 1, swap - nops);
    }

    [Fact]
    public void AStoreMissesTheBusOnlyWithoutConflict()
    {
        // Stores always go to memory, but with the code in the cache they use otherwise idle bus cycles.
        long nops = PerRound(Computer.AllFeatures, 2, (Asm a) => Nops(a, 9));
        long store = PerRound(Computer.AllFeatures, 2, (Asm a) =>
        {
            Nops(a, 2);
            a.I(Op.St, Asm.A, Asm.SP, 0);
            Nops(a, 6);
        });
        Assert.InRange(store - nops, 0, 2);
    }

    [Fact]
    public void Prediction_LearnsALoopAndMissesItsEnd()
    {
        Computer computer = Asm.NewComputer(Predict);
        FastEngine engine = new(computer);
        Asm asm = new(computer.Memory, 1000);
        asm.I(Op.Mov, Asm.B, 0, 50);
        int loop = asm.Here;
        asm.R(Op.Nop).Jump(Op.Djnz, Cond.AL, loop, Asm.B).R(Op.Hlt);
        engine.Run(5000);
        Assert.Equal(50, engine.Statistics.ConditionalBranches);
        Assert.Equal(1, engine.Statistics.Mispredicted);
        Assert.Equal(49, engine.Statistics.TakenBranches);
    }

    [Fact]
    public void CacheMisses_FollowTheGeometryOfTheSmallCache()
    {
        Computer computer = Asm.NewComputer(Computer.AllFeatures);
        computer.LargeCache = false;
        FastEngine engine = new(computer);
        Asm asm = new(computer.Memory, 1000);
        // Two addresses 729 apart share their entries; two that are 3 apart do not.
        asm.L(Op.Lda, Asm.A, 0, 5000).L(Op.Lda, Asm.A, 0, 5000).L(Op.Lda, Asm.A, 0, 5001).L(Op.Lda, Asm.A, 0, 5002);
        asm.L(Op.Lda, Asm.A, 0, 5729).L(Op.Lda, Asm.A, 0, 5000).R(Op.Hlt);
        engine.Run(1000);
        // Miss, hit, hit (5001 and 5002 came along), miss on 5003, miss, miss again.
        Assert.Equal(2, engine.Statistics.DataCacheHits);
        Assert.Equal(4, engine.Statistics.DataCacheMisses);
        Assert.Equal(7, engine.Statistics.InstructionCacheMisses);
    }

    [Fact]
    public void CacheMisses_FollowTheGeometryOfTheLargeCache()
    {
        Computer computer = Asm.NewComputer(Computer.AllFeatures);
        computer.LargeCache = true;
        FastEngine engine = new(computer);
        Asm asm = new(computer.Memory, 1000);
        // 729 apart is no trouble any more, 2187 apart is. The upper RAM shares the entries like everything else.
        asm.L(Op.Lda, Asm.A, 0, 5000).L(Op.Lda, Asm.A, 0, 5729).L(Op.Lda, Asm.A, 0, 5000);
        asm.L(Op.Lda, Asm.A, 0, 7187).L(Op.Lda, Asm.A, 0, 5000);
        asm.L(Op.Lda, Asm.A, 0, 5000 + 4_782_969).L(Op.Lda, Asm.A, 0, 5000 + 4_782_969).L(Op.Lda, Asm.A, 0, 5000).R(Op.Hlt);
        engine.Run(1000);
        // Miss, miss, hit, miss, miss, miss, hit, miss.
        Assert.Equal((2, 6), (engine.Statistics.DataCacheHits, engine.Statistics.DataCacheMisses));
        Assert.Contains(5000, engine.CachedAddresses(true));
        Assert.DoesNotContain(5000 + 4_782_969, engine.CachedAddresses(true));
    }

    /// <summary>The last addresses that a cache could keep, and the ones behind them.</summary>
    [Theory]
    [InlineData(false, 2_391_481, true)]
    [InlineData(false, 2_391_482, false)]
    [InlineData(false, 2_391_485, false)]
    [InlineData(true, 2_391_484, true)]
    [InlineData(true, 7_174_450, true)]
    [InlineData(true, 7_174_451, false)]
    [InlineData(true, 7_174_454, false)]
    [InlineData(true, -2_391_484, true)]
    [InlineData(true, -2_391_485, false)]
    [InlineData(true, -4_782_969, false)]
    public void ACache_ServesOnlyWhatItsTagsReach(bool large, int address, bool kept)
    {
        Computer computer = Asm.NewComputer(Computer.AllFeatures);
        computer.LargeCache = large;
        FastEngine engine = new(computer);
        new Asm(computer.Memory, 1000).L(Op.Ldta, Asm.A, 0, address).L(Op.Ldta, Asm.A, 0, address).R(Op.Hlt);
        engine.Run(1000);
        Assert.Equal(kept ? 1 : 0, engine.Statistics.DataCacheHits);
    }

    [Fact]
    public void AnotherCache_BeginsEmpty()
    {
        Computer computer = Asm.NewComputer(Computer.AllFeatures);
        computer.LargeCache = false;
        FastEngine engine = new(computer);
        new Asm(computer.Memory, 1000).L(Op.Lda, Asm.A, 0, 5000).R(Op.Hlt);
        engine.Run(1000);
        Assert.NotEmpty(engine.CachedAddresses(true));
        computer.LargeCache = true;
        Assert.Empty(engine.CachedAddresses(true));
        Assert.Empty(engine.SaveCaches().Instructions);
        new Asm(computer.Memory, 1000).L(Op.Lda, Asm.A, 0, 5000).L(Op.Lda, Asm.A, 0, 5000 + 729).R(Op.Hlt);
        computer.Cpu.Halted = false;
        computer.Cpu.Pc = 1000;
        engine.Run(1000);
        Assert.Equal(6, engine.CachedAddresses(true).Count());

        // A copy that has not run yet takes them over.
        Computer other = Asm.NewComputer(Computer.AllFeatures);
        other.LargeCache = true;
        FastEngine copy = new(other);
        copy.LoadCaches(engine.SaveCaches());
        Assert.Equal(engine.CachedAddresses(true).Order(), copy.CachedAddresses(true).Order());
    }

    [Fact]
    public void TheLargeCacheIsTheStandard_AndNeedsTheUpperRam()
    {
        Assert.True(new Computer(new ComputerOptions()).LargeCache);
        Assert.False(new Computer(new ComputerOptions { UpperRam = false }).LargeCache);
        Assert.Throws<InvalidOperationException>(() => new Computer(new ComputerOptions { UpperRam = false, LargeCache = true }));
        Assert.False(new Computer(new ComputerOptions { LargeCache = false }).LargeCache);
    }

    [Fact]
    public void WritingTheFlushTrit_EmptiesTheCaches()
    {
        Computer computer = Asm.NewComputer(Computer.AllFeatures);
        FastEngine engine = new(computer);
        Asm asm = new(computer.Memory, 1000);
        asm.L(Op.Lda, Asm.A, 0, 5000).L(Op.Mov, Asm.B, 0, 6561 + 121).R(Op.Mts, Asm.B, (int)SpecialReg.Cfg).L(Op.Lda, Asm.A, 0, 5000).R(Op.Hlt);
        engine.Run(1000);
        Assert.Equal(121, computer.Cpu.Cfg);
        Assert.Equal(2, engine.Statistics.DataCacheMisses);
    }

    /// <summary>The shortcuts must not change a single cycle.</summary>
    [Fact]
    public void Shortcuts_GiveTheSameCyclesAsTheFullCalculation()
    {
        Random random = new(99);
        long steps = 0;
        for (int round = 0; round < 120; round++)
        {
            int cfg = 0;
            for (int i = 0; i < 5; i++)
            {
                cfg += random.Next(4) > 0 ? T3.Pow3(i) : 0;
            }
            if (round % 3 == 0)
            {
                cfg = random.Next(2) == 0 ? Forward : Predict;
            }
            // Slow memory too: it leads to many more pipeline situations, and beyond 100 wait states the table is not used.
            int waits = round % 8 == 7 ? random.Next(5, 130) : random.Next(0, 5);
            Computer quick = Asm.NewComputer(cfg, waits);
            Computer full = Asm.NewComputer(cfg, waits);
            FastEngine quickEngine = new(quick);
            FastEngine fullEngine = new(full);
            fullEngine.Timing.AlwaysFully = true;
            int seed = random.Next();
            foreach (Computer computer in new[] { quick, full })
            {
                WriteProgram(new Random(seed), computer);
            }
            for (int i = 0; i < 300; i++)
            {
                // One instruction or many: the inner loop also has to hand its state on correctly.
                int pc = quick.Cpu.Pc;
                quickEngine.Run(random.Next(3) == 0 ? 1 : random.Next(1, 400));
                while (full.Cpu.Cycles < quick.Cpu.Cycles)
                {
                    fullEngine.Step();
                }
                Assert.True(
                    (quick.Cpu.Cycles, quick.Cpu.Instructions) == (full.Cpu.Cycles, full.Cpu.Instructions),
                    $"round {round} cfg {cfg} waits {waits} slice {i} pc {pc}: {quick.Cpu.Cycles}, {quick.Cpu.Instructions} instead of {full.Cpu.Cycles}, {full.Cpu.Instructions}");
            }
            steps += quick.Cpu.Instructions;
            Assert.Equal(full.Cpu.Pc, quick.Cpu.Pc);
            Assert.Equal(fullEngine.Statistics.LoadUseStalls, quickEngine.Statistics.LoadUseStalls);
            Assert.Equal(fullEngine.Statistics.ConditionalBranches, quickEngine.Statistics.ConditionalBranches);
            Assert.Equal(fullEngine.Statistics.Mispredicted, quickEngine.Statistics.Mispredicted);
        }
        Assert.True(steps > 300_000, $"Only {steps} instructions ran.");
    }

    /// <summary>A sleeping CPU takes the trap straight into Decode: nothing is fetched for it.</summary>
    [Theory]
    [InlineData(0, 2)]
    [InlineData(1 + 3, 2)]
    [InlineData(1 + 3 + 9 + 27 + 81, 2)]
    public void WakingUp_CostsNoFetch(int cfg, int untilFetch)
    {
        const int waits = 3;
        Computer computer = Asm.NewComputer(cfg, waits);
        FastEngine engine = new(computer);
        computer.Cpu.Ivec = Vectors;
        new Asm(computer.Memory, Vectors - 99).R(Op.Nop);
        new Asm(computer.Memory, 1000).R(Op.Sei, 0, 1).R(Op.Hlt);
        computer.WritePort(InterruptController.Base + 1, 3);
        Assert.Equal(StopReason.Halted, engine.Run(1000));
        long asleep = computer.Cpu.Cycles;
        computer.Keyboard.Press(65, 'a');
        engine.Step();
        Assert.Equal(asleep + untilFetch, computer.Cpu.Cycles);
        engine.Step();
        Assert.Equal(asleep + untilFetch + 1 + waits + (cfg == 0 ? 4 : 0), computer.Cpu.Cycles);
    }

    /// <summary>
    /// Measured on the simulated gates with PIPE off: a fault, an accepted interrupt and HLT end in Execute, so the next
    /// fetch begins two cycles earlier than behind an instruction that goes through Memory and Writeback.
    /// </summary>
    [Fact]
    public void PipelineOff_FaultsInterruptsAndHaltEndInExecute()
    {
        const int waits = 1;
        Computer computer = Asm.NewComputer(0, waits);
        FastEngine engine = new(computer);
        new Asm(computer.Memory, 1000).R(Op.Sei, 0, 1).R(Op.Nop).I(Op.Ill, 0, 0, 0);
        computer.WritePort(InterruptController.Base + 1, 3);
        const int whole = 1 + waits + 4;
        const int dropped = 1 + waits + 2;
        engine.Step();
        Assert.Equal(whole, computer.Cpu.Cycles);
        engine.Step();
        Assert.Equal(2 * whole, computer.Cpu.Cycles);
        engine.Step();
        Assert.Equal((2 * whole) + dropped, computer.Cpu.Cycles);
        Assert.Equal(-1, computer.Cpu.Cause);

        computer.Cpu.Pc = 1001;
        computer.Cpu.I = 1;
        computer.Keyboard.Press(65);
        engine.Step();
        Assert.Equal(-11, computer.Cpu.Cause);
        Assert.Equal((2 * whole) + (2 * dropped), computer.Cpu.Cycles);

        new Asm(computer.Memory, 2000).R(Op.Hlt);
        computer.Cpu.Pc = 2000;
        engine.Step();
        Assert.True(computer.Cpu.Halted);
        Assert.Equal((2 * whole) + (3 * dropped), computer.Cpu.Cycles);
    }

    /// <summary>The cycle counter must agree with the control rules of the gate-level pipeline.</summary>
    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, 4_782_969)]
    [InlineData(true, 0)]
    [InlineData(true, 4_782_969)]
    public void Cycles_MatchTheGateLevelControlRules(bool large, int block)
    {
        Random random = new(99);
        List<string> wrong = [];
        for (int round = 0; round < 160; round++)
        {
            int cfg = 0;
            for (int i = 0; i < 5; i++)
            {
                cfg += random.Next(4) > 0 ? T3.Pow3(i) : 0;
            }
            int waits = random.Next(0, 4);
            Computer computer = Asm.NewComputer(cfg, waits);
            computer.LargeCache = large;
            FastEngine engine = new(computer);
            engine.Timing.AlwaysFully = round % 2 == 0;
            WriteProgram(new Random(random.Next()), computer, block);
            List<Executed> trace = [];
            List<long> counted = [];
            for (int i = 0; i < 1500; i++)
            {
                trace.Add(Next(computer, engine));
                counted.Add(computer.Cpu.Cycles);
            }
            long[] left = new PipelineOracle(cfg, waits, computer.Memory, large).Run(trace);
            bool pipe = T3.GetTrit(cfg, 0) > 0;
            bool cached = T3.GetTrit(cfg, 3) > 0;
            for (int i = 0; i + 1 < trace.Count; i++)
            {
                // With the pipeline off the counter includes the rest of the instruction, so compare with the start of the next fetch.
                bool nextHits = cached && left[i + 1] == counted[i];
                long expected = pipe ? left[i] + 1 : nextHits ? left[i + 1] : left[i + 1] - waits;
                if (trace[i].Instruction is { Op: Op.Mts, Rs: (int)SpecialReg.Cfg })
                {
                    // Here the counter already includes the wait for the next fetch. The next step shows whether it is right.
                    continue;
                }
                if (counted[i] != expected)
                {
                    wrong.Add($"round {round} cfg {T3.ToTernary(cfg, 5)} waits {waits} fully {round % 2 == 0} step {i}: {counted[i]} instead of {expected}; "
                        + string.Join(" | ", trace.Skip(Math.Max(i - 4, 0)).Take(Math.Min(i, 4) + 1).Select((Executed e) => $"{e.Pc} {e.Instruction.Op} {e.Instruction.Rd},{e.Instruction.Rs} {e.Taken}")));
                    break;
                }
            }
        }
        Assert.True(wrong.Count == 0, $"{wrong.Count} rounds differ\n{string.Join('\n', wrong.Take(12))}");
    }

    private static Executed Next(Computer computer, FastEngine engine)
    {
        CpuState cpu = computer.Cpu;
        MemorySystem memory = computer.Memory;
        int pc = cpu.Pc;
        Instruction i = Instruction.Decode((short)memory.ReadTryte(pc), (short)memory.ReadTryte(pc + 1), (short)memory.ReadTryte(pc + 2));
        int rs = cpu.Registers[i.Rs + 4];
        int step = InstructionSet.Get(i.Op).IsTryteAccess ? 1 : 2;
        bool holds = Semantics.Holds((Cond)i.Rs, cpu.S, cpu.C);
        int address = i.Op switch
        {
            Op.Ld or Op.St or Op.Ldt or Op.Stt or Op.Swp => rs + i.Imm,
            Op.Lda or Op.Sta or Op.Ldta or Op.Stta => i.Imm,
            Op.Ldp or Op.Stp or Op.Ldtp or Op.Sttp => rs,
            Op.Ldm or Op.Stm or Op.Ldtm or Op.Sttm => rs - step,
            Op.Call => cpu.Registers[0] - 2,
            Op.Ret => cpu.Registers[0],
            _ => 0,
        };
        bool accesses = PipelineOracle.Loads(i.Op) || PipelineOracle.Stores(i.Op) || i.Op is Op.In or Op.Out;
        if (i.Op is Op.Call or Op.Ret)
        {
            accesses = holds;
        }
        bool flushes = i.Op == Op.Mts && (SpecialReg)i.Rs == SpecialReg.Cfg && T3.GetTrit(cpu.Registers[i.Rd + 4], 8) > 0;
        // A jump is taken when its condition holds, even if it leads to the next instruction.
        bool? jumps = i.Op switch
        {
            Op.Jmp or Op.Call => holds,
            Op.Djnz => cpu.Registers[i.Rd + 4] != 1,
            Op.Br3 => cpu.S != 0,
            _ => null,
        };
        engine.Step();
        return new Executed(pc, i, cpu.Pc, address, accesses, jumps ?? (cpu.Pc != pc + i.Length), flushes);
    }

    /// <summary>An endless program with all kinds of instructions that stays inside its own code.</summary>
    private static void WriteProgram(Random random, Computer computer, int block = 0)
    {
        Asm asm = new(computer.Memory, 1000 + block);
        int function = 3000 + block;
        computer.Cpu.Pc += block;
        computer.Cpu.Registers[0] += block;
        new Asm(computer.Memory, function).I(Op.Ld, Asm.A, Asm.SP, 0).I(Op.Add, Asm.B, Asm.B, 1).R(Op.Ret);
        computer.Cpu.Ivec = Vectors;
        new Asm(computer.Memory, Vectors + (9 * 5)).R(Op.Reti);
        // After a division by zero: go on behind it.
        new Asm(computer.Memory, Vectors - (9 * 2)).R(Op.Mfs, Asm.A, (int)SpecialReg.Epc).I(Op.Add, Asm.A, Asm.A, 2)
            .R(Op.Mts, Asm.A, (int)SpecialReg.Epc).R(Op.Reti);
        for (int i = 0; i < 150; i++)
        {
            int rd = random.Next(0, 5);
            int rs = random.Next(0, 5);
            switch (random.Next(22))
            {
                case 21:
                    // The NOP is what the handler of a division by zero skips.
                    asm.R(random.Next(3) == 0 ? Op.Divm : Op.Mulw, rd, rs).R(Op.Nop);
                    break;
                case 20:
                    asm.I(Op.Swp, rd, Asm.SP, random.Next(-2000, 0));
                    break;
                case 0:
                case 1:
                case 2:
                    asm.R(Op.Add, rd, rs);
                    break;
                case 3:
                    asm.I(Op.Mov, rd, 0, random.Next(-50, 50));
                    break;
                case 4:
                case 5:
                    asm.I(Op.Ld, rd, Asm.SP, random.Next(-20, 20));
                    break;
                case 6:
                    asm.I(Op.St, rd, Asm.SP, random.Next(-2000, 0));
                    break;
                case 7:
                    asm.L(Op.Lda, rd, 0, block + 20000 + random.Next(2000));
                    break;
                case 8:
                    asm.R(Op.Mul, rd, rs);
                    break;
                case 9:
                    asm.L(Op.Call, 0, random.Next(-4, 5), function - asm.Here - 3);
                    break;
                case 10:
                case 11:
                    // Over the next one-tryte instruction.
                    asm.I(Op.Cmp, 0, rd, 0).I(Op.Jmp, 0, random.Next(-4, 5), 1).R(Op.Nop);
                    break;
                case 12:
                    asm.R(Op.Stm, rd, Asm.SP).R(Op.Ldp, rs, Asm.SP);
                    break;
                case 13:
                    asm.L(Op.Br3, 0, 0, T3.Join(1, 1)).R(Op.Nop);
                    break;
                case 14:
                    asm.I(Op.Int, 0, 0, 5);
                    break;
                case 15:
                    asm.I(Op.Div, rd, 0, 0);
                    break;
                case 16:
                    asm.R(Op.Mfs, rd, (int)SpecialReg.Cfg);
                    if (random.Next(2) == 0)
                    {
                        asm.L(Op.Add, rd, rd, T3.Pow3(8));
                    }
                    asm.R(Op.Mts, rd, (int)SpecialReg.Cfg);
                    break;
                case 17:
                    asm.I(Op.Out, rd, 0, SparePort);
                    break;
                case 18:
                    // Jumps that change nothing but the time.
                    asm.I(Op.Cmp, 0, rd, 0).I(Op.Jmp, 0, random.Next(-4, 5), 0).L(Op.Br3, 0, 0, 0).I(Op.Djnz, rs, 0, 0);
                    break;
                default:
                    asm.I(Op.In, rd, 0, SparePort);
                    break;
            }
        }
        asm.L(Op.Jmp, 0, 0, 1000 + block - asm.Here - 3);
    }
}
