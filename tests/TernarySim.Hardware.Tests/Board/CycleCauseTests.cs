using TernarySim.Core;
using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>The circuits and the fast engine must agree on what every cycle was spent on.</summary>
public sealed class CycleCauseTests
{
    private static readonly CycleCause[] AllCauses = Enum.GetValues<CycleCause>();

    [Fact]
    public void Random_programs_have_the_same_causes_with_every_switch_setting()
    {
        Compare(96, 1);
    }

    [Fact]
    [Trait("Kind", "Long")]
    public void Hundreds_of_random_programs_have_the_same_causes()
    {
        Compare(320, 5000);
    }

    /// <summary>An OUT that empties the caches does not take back what Fetch has already read behind it.</summary>
    [Fact]
    public void Programs_that_empty_the_caches_all_the_time_have_the_same_causes()
    {
        Compare(192, 20_000, flushes: true);
    }

    /// <summary>Code, data and stack in the upper RAM, which goes past the small caches, and the large caches in both blocks.</summary>
    [Theory]
    [InlineData(false, RandomProgram.Upper, false)]
    [InlineData(true, RandomProgram.Upper, false)]
    [InlineData(true, RandomProgram.Upper, true)]
    [InlineData(true, 0, false)]
    [InlineData(false, RandomProgram.Upper, true)]
    // The code begins with the first tryte of the upper RAM.
    [InlineData(false, 2_390_485, false)]
    [InlineData(true, 2_390_485, false)]
    public void Programs_in_the_upper_ram_have_the_same_causes_with_both_caches(bool large, int block, bool flushes)
    {
        Compare(96, 40_000, flushes, large, block);
    }

    /// <summary>With devices, too, no cycle may be lost in the gates. <see cref="InterruptAtWorkTests"/> compares the causes with the fast engine.</summary>
    [Fact]
    public void Programs_with_interrupts_leave_no_cycle_unexplained()
    {
        int[] settings = [31, 0, 1, 7, 31, 15, 27, 3];
        Parallel.For(0, settings.Length, new ParallelOptions { MaxDegreeOfParallelism = 3 }, (int seed) =>
        {
            int cfg = T3.FromPlanes((uint)settings[seed], 0);
            Lockstep run = new Lockstep($"causes {seed}", Lockstep.Image(DeviceProgram.Create(300 + seed, 25)), cfg, seed);
            long before = run.Computer.Cpu.Cycles;
            run.Run(6000);
            Assert.True(run.Interrupts > 0);
            Assert.Equal(run.Computer.Cpu.Cycles - before, run.Engine.Causes.Total);
            long ahead = run.Engine.Causes[CycleCause.Work] - run.Computer.Cpu.Instructions;
            Assert.True(ahead is >= 0 and <= 4, $"cfg {cfg}: {ahead} instructions more were begun than have ended.");
        });
    }

    private static void Compare(int programs, int firstSeed, bool flushes = false, bool large = false, int block = 0)
    {
        Lock gate = new Lock();
        List<string> wrong = new List<string>();
        long cycles = 0;
        Parallel.For(0, programs, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int index) =>
        {
            int cfg = T3.FromPlanes((uint)(index % 32), 0);
            int waits = (index + (index / 32)) % 6;
            int seed = firstSeed + index;
            Computer one = Create(seed, cfg, waits, flushes, large, block);
            FastEngine fast = new FastEngine(one);
            Assert.Equal(StopReason.Halted, fast.Run(10_000_000));
            Computer two = Create(seed, cfg, waits, flushes, large, block);
            GateEngine gates = new GateEngine(two, new CpuOptions(LargeCache: large));
            while (gates.Simulator.Get("HALTED") < 0)
            {
                Assert.Equal(StopReason.Budget, gates.StepCycle());
            }
            long[] model = fast.Statistics.CyclesByCause();
            long[] circuit = AllCauses.Select((CycleCause cause) => gates.Causes[cause]).ToArray();
            Assert.Equal(one.Cpu.Cycles, model.Sum());
            Assert.Equal(two.Cpu.Cycles, circuit.Sum());
            Assert.True(gates.Store());
            Interlocked.Add(ref cycles, one.Cpu.Cycles);

            // The programs read the cycle counter too, so the registers say whether both show it in the same moment.
            if (!model.SequenceEqual(circuit) || one.Cpu.Instructions != two.Cpu.Instructions || !one.Cpu.Registers.SequenceEqual(two.Cpu.Registers))
            {
                lock (gate)
                {
                    wrong.Add($"seed {seed} cfg {T3.ToTernary(cfg, 5)} waits {waits}, instructions {one.Cpu.Instructions - two.Cpu.Instructions}: "
                        + string.Join(", ", AllCauses.Where((CycleCause c) => model[(int)c] != circuit[(int)c]).Select((CycleCause c) => $"{c} {model[(int)c]}, in the gates {circuit[(int)c]}")));
                }
            }
        });
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {programs} differ\n{string.Join('\n', wrong.Take(12))}");
        Assert.True(cycles > programs * 200L, $"Only {cycles} cycles.");
    }

    private static Computer Create(int seed, int cfg, int waits, bool flushes, bool large, int block)
    {
        Computer computer = new Computer(new ComputerOptions { Time = new FixedTime(), WaitStates = waits, Switches = cfg, LargeCache = large });
        Lockstep.Image(RandomProgram.Create(seed, 40, block != 0 || seed % 2 == 0, flushes, block))(computer.Memory);
        return computer;
    }
}
