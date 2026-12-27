using TernarySim.Core;
using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Isa;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

public sealed class BoardLockstepTests
{
    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public void Random_programs_behave_the_same_with_the_usual_settings(int seed, bool inRam)
    {
        Lockstep run = new Lockstep($"seed {seed}", Lockstep.Image(RandomProgram.Create(seed, 60, inRam)), Computer.AllFeatures, 2);
        run.Run(20_000);
        run.HandBack();
        Assert.True(run.Instructions > 50, $"Only {run.Instructions} instructions ran.");
    }

    [Fact]
    public void Random_programs_behave_the_same_with_every_switch_setting()
    {
        List<(int, int)> settings = new List<(int, int)>();
        for (int features = 0; features < 32; features++)
        {
            settings.Add((features, features % 9));
        }
        int instructions = 0;
        Parallel.ForEach(settings, new ParallelOptions { MaxDegreeOfParallelism = 4 }, ((int Features, int Waits) setting) =>
        {
            int cfg = T3.FromPlanes((uint)setting.Features, 0);
            int seed = 100 + setting.Features;
            Lockstep run = new Lockstep($"seed {seed}, CFG {cfg}, {setting.Waits} wait states", Lockstep.Image(RandomProgram.Create(seed, 40, seed % 2 == 0)), cfg, setting.Waits);
            run.Run(20_000);
            run.HandBack();
            Interlocked.Add(ref instructions, run.Instructions);
        });
        Assert.True(instructions > 32 * 50, $"Only {instructions} instructions ran.");
    }

    /// <summary>The fast engine and the board take turns on the same computer, for a random time each.</summary>
    [Fact]
    public void The_engines_can_take_turns_in_the_middle_of_a_program()
    {
        Parallel.For(0, 24, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            Random random = new Random(seed);
            Lockstep run = new Lockstep($"seed {seed}", Lockstep.Image(RandomProgram.Create(200 + seed, 60, seed % 2 == 0)), T3.FromPlanes((uint)random.Next(32), 0), random.Next(9));
            for (int turn = 0; turn < 60 && !run.IsDone; turn++)
            {
                run.Run(random.Next(1, 120));
                run.HandBack();
                run.RunFast(random.Next(0, 12));
                run.CompareAll();
            }
        });
    }

    /// <summary>Timer, keyboard, disk, mouse and host bridge interrupt a program that uses them, the screen and the slow ports.</summary>
    [Fact]
    public void All_devices_behave_the_same_with_every_switch_setting()
    {
        int interrupts = 0;
        Parallel.For(0, 32, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int features) =>
        {
            int cfg = T3.FromPlanes((uint)features, 0);
            int waits = (features + 3) % 9;
            Random random = new Random(features);
            Lockstep run = new Lockstep($"device program {features}, CFG {cfg}, {waits} wait states", Lockstep.Image(DeviceProgram.Create(features, 25)), cfg, waits);
            run.Run(60_000, (int _) => Feed(run, random));
            run.HandBack();
            Assert.True(run.Interrupts > 5, $"Only {run.Interrupts} interrupts with CFG {cfg} and {waits} wait states.");
            Interlocked.Add(ref interrupts, run.Interrupts);
        });
        Assert.True(interrupts > 1000, $"Only {interrupts} interrupts.");
    }

    [Fact]
    public void The_engines_can_take_turns_while_devices_are_at_work()
    {
        int interrupts = 0;
        Parallel.For(0, 24, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            Random random = new Random(seed);
            Lockstep run = new Lockstep($"device program {50 + seed}", Lockstep.Image(DeviceProgram.Create(50 + seed, 25)), T3.FromPlanes((uint)random.Next(32), 0), random.Next(9));
            for (int turn = 0; turn < 150 && !run.IsDone; turn++)
            {
                run.Run(random.Next(1, 300), (int _) => Feed(run, random));
                run.HandBack();
                run.RunFast(random.Next(0, 40));
                run.CompareAll();
            }
            Interlocked.Add(ref interrupts, run.Interrupts);
        });
        Assert.True(interrupts > 200, $"Only {interrupts} interrupts.");
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(121, 1)]
    [InlineData(40, 3)]
    public void Every_border_of_the_memory_map_is_where_it_belongs(int cfg, int waits)
    {
        Lockstep run = new Lockstep("borders", Lockstep.Image(DeviceProgram.CreateBorderWalk()), cfg, waits);
        Assert.True(run.Run(100_000));
        run.HandBack();
    }

    /// <summary>Without this the tests above might pass because they do not look.</summary>
    [Theory]
    [InlineData("u1/core/registers/c")]
    [InlineData("u1/core/special/epc")]
    public void A_wrong_trit_in_the_circuit_is_noticed(string register)
    {
        Lockstep run = new Lockstep("sabotage", Lockstep.Image(DeviceProgram.Create(1, 25)), Computer.AllFeatures, 2);
        run.Run(2000);
        run.Engine.Simulator.WriteRegister(register, run.Engine.Simulator.ReadRegister(register) + 1);
        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() =>
        {
            run.Run(20_000);
            run.HandBack();
        });
    }

    /// <summary>Fine graphics is only registers and memory of the video chip, so both engines must answer the same: also the mouse in fine pixels.</summary>
    [Fact]
    public void A_program_in_fine_graphics_sees_the_same_in_both_engines()
    {
        TestMemory memory = new TestMemory();
        ProgramWriter w = new ProgramWriter(memory);
        const int picture = MemorySystem.VramCentre - MemorySystem.VramMax;
        w.Mov(Reg.SP, 60_000).Mov(Reg.A, 2).I(Op.Out, Reg.A, Reg.A, 45).Mov(Reg.A, -MemorySystem.VramMax).I(Op.Out, Reg.A, Reg.A, 46);
        w.I(Op.In, Reg.B, Reg.A, 45).I(Op.In, Reg.C, Reg.A, 35).I(Op.In, Reg.D, Reg.A, 34);
        w.Mov(Reg.X, picture).Mov(Reg.Y, 13 * 14_348_907).Mov(Reg.FP, 216).Label("next");
        w.R(Op.Stp, Reg.Y, Reg.X).To("next", Op.Djnz, Cond.AL, Form.I, Reg.FP);
        w.L(Op.Ld, Reg.E, Reg.X, -2).Label("end").To("end");
        w.Finish();
        Lockstep run = new Lockstep("fine graphics", Lockstep.Image(memory), 0, 2, new CpuOptions(true));
        foreach (Computer computer in new[] { run.Computer, run.Reference })
        {
            computer.Mouse.Update(0, 0, 100, 50, 0);
        }
        run.Run(4000);
        run.HandBack();
        run.CompareAll();
        CpuState cpu = run.Computer.Cpu;
        Assert.Equal((2, 268, 151), (cpu.Registers[(int)Reg.B + 4], cpu.Registers[(int)Reg.C + 4], cpu.Registers[(int)Reg.D + 4]));
        Assert.Equal(cpu.Registers[(int)Reg.Y + 4], run.Computer.Memory.ReadWord(picture + 430));
        Assert.Equal((2, -MemorySystem.VramMax), (run.Computer.Video.Mode, run.Computer.Video.Start));
    }

    /// <summary>Video controller and memory chips made of gates: the same programs, devices, settings and hand-overs.</summary>
    [Theory]
    [InlineData(CircuitLevel.Gates, 24, 100)]
    [InlineData(CircuitLevel.Transistors, 6, 25)]
    public void With_every_gate_all_programs_behave_the_same(CircuitLevel level, int programs, int turns)
    {
        int interrupts = 0;
        Parallel.For(0, programs, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            Random random = new Random(seed);
            TestMemory image = seed % 3 > 0 ? DeviceProgram.Create(70 + seed, 25) : RandomProgram.Create(300 + seed, 60, seed % 2 == 0);
            CpuOptions options = new CpuOptions(seed % 4 == 1, seed % 5 == 2, true);
            Lockstep run = new Lockstep($"every gate, {level}, seed {seed}", Lockstep.Image(image), T3.FromPlanes((uint)random.Next(32), 0), random.Next(9), options, level);
            for (int turn = 0; turn < turns && !run.IsDone; turn++)
            {
                run.Run(random.Next(1, 300), (int _) => Feed(run, random));
                if (random.Next(2) == 0)
                {
                    run.HandBack();
                }
                else
                {
                    run.Cycle(random.Next(2, 5));
                    run.Rewind();
                }
                run.RunFast(random.Next(0, 40));
                run.CompareAll();
            }
            Interlocked.Add(ref interrupts, run.Interrupts);
        });
        Assert.True(interrupts > 3 * programs, $"Only {interrupts} interrupts.");
    }

    [Fact]
    public void With_every_gate_the_borders_of_the_memory_map_are_the_same()
    {
        Lockstep run = new Lockstep("borders", Lockstep.Image(DeviceProgram.CreateBorderWalk()), 40, 3, new CpuOptions(EveryGate: true));
        Assert.True(run.Run(100_000));
        run.HandBack();
    }

    /// <summary>The same comparisons with many more programs, all settings and wait states at random.</summary>
    [Fact]
    [Trait("Kind", "Long")]
    public void Hundreds_of_programs_with_hand_overs_behave_the_same()
    {
        Parallel.For(1000, 1600, new ParallelOptions { MaxDegreeOfParallelism = 6 }, (int seed) =>
        {
            Random random = new Random(seed);
            int cfg = T3.FromPlanes((uint)random.Next(32), 0);
            int waits = random.Next(9);
            TestMemory image = seed % 2 == 0 ? DeviceProgram.Create(seed, 30) : RandomProgram.Create(seed, 60, seed % 4 == 1);
            Lockstep run = new Lockstep($"seed {seed}, CFG {cfg}, {waits} wait states", Lockstep.Image(image), cfg, waits, new CpuOptions(seed % 3 == 0, seed % 5 < 2, seed % 4 == 3));
            for (int turn = 0; turn < 60 && !run.IsDone; turn++)
            {
                run.Run(random.Next(1, 800), (int _) => Feed(run, random));
                run.HandBack();
                run.RunFast(random.Next(0, 40));
                run.CompareAll();
            }
        });
    }

    private static void Feed(Lockstep run, Random random)
    {
        if (random.Next(400) != 0 || !run.IsLevel)
        {
            return;
        }
        int choice = random.Next(3);
        int code = random.Next(65, 91);
        foreach (Computer computer in new[] { run.Computer, run.Reference })
        {
            switch (choice)
            {
                case 0:
                    computer.Keyboard.Press(code, code + 32);
                    break;
                case 1:
                    computer.Keyboard.Release(code, 0, shift: true);
                    break;
                default:
                    computer.Mouse.Update(code % 80, code % 25, code, code, code % 2, 1);
                    break;
            }
        }
    }
}
