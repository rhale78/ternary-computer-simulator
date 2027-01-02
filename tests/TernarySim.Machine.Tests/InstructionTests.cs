using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Machine.Tests;

public sealed class InstructionTests
{
    private static readonly int[] Interesting =
    [
        0, 1, -1, 2, 13, -13, 9841, 9842, -9841, -9842, T3.WordMax, -T3.WordMax, T3.WordMax - 1, 1 - T3.WordMax,
        MemorySystem.RamMax, -MemorySystem.RamMax, MemorySystem.RamMax - 1, MemorySystem.RamMax + 1, -MemorySystem.RamMax - 1,
        MemorySystem.VramCentre, MemorySystem.VramCentre - MemorySystem.VramMax, MemorySystem.VramCentre - MemorySystem.VramMax - 1,
        MemorySystem.VramCentre + MemorySystem.VramMax, MemorySystem.RomCentre - 9841, MemorySystem.RomCentre + 9841, 1600000000 / 9,
    ];

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EveryOperationAndForm_MatchesTheReference(bool exactTiming)
    {
        Random random = new(12345);
        Computer fast = Asm.NewComputer(cfg: 121);
        Computer slow = Asm.NewComputer(cfg: 121);
        FastEngine engine = new(fast) { ExactTiming = exactTiming };
        FillMemory(random, fast, slow);
        int cases = 0;
        foreach (OpInfo info in InstructionSet.All)
        {
            foreach (Form form in Enum.GetValues<Form>())
            {
                if (!info.Allows(form) || info.Op is Op.In or Op.Out)
                {
                    continue;
                }
                for (int round = 0; round < 400; round++)
                {
                    int rs = random.Next(-4, 5);
                    if (round < 200 && info.Shape is Shape.Load or Shape.Store)
                    {
                        rs = Asm.X;
                    }
                    int imm = form == Form.R ? 0 : form == Form.I ? random.Next(-T3.TryteMax, T3.TryteMax + 1) : Value(random);
                    Instruction instruction = new(info.Op, form, random.Next(-4, 5), rs, imm);
                    SetState(random, fast.Cpu);
                    int place = random.Next(5) == 0 ? MemorySystem.VramCentre + 500 : 1000;
                    fast.Cpu.Pc = place;
                    if (info.Op == Op.Br3)
                    {
                        instruction = instruction with { Imm = T3.Join(random.Next(-9841, 9842), random.Next(-9841, 9842)) };
                    }
                    new Asm(fast.Memory, place).Put(instruction);
                    new Asm(slow.Memory, place).Put(instruction);
                    fast.Cpu.CopyTo(slow.Cpu);

                    engine.Step();
                    if (info.Op == Op.Mfs)
                    {
                        slow.Cpu.Cycles = engine.AccessCycle;
                    }
                    ReferenceCpu.Step(slow);

                    AssertSame(slow, fast, instruction);
                    cases++;
                }
            }
        }
        Assert.True(cases > 20000);
        Assert.True(slow.Memory.Ram.AsSpan().SequenceEqual(fast.Memory.Ram));
        Assert.True(slow.Memory.Vram.AsSpan().SequenceEqual(fast.Memory.Vram));
        Assert.True(slow.Memory.Rom.AsSpan().SequenceEqual(fast.Memory.Rom));
    }

    /// <summary>Random trytes jump, overwrite themselves and trap all the time.</summary>
    [Theory]
    [InlineData(1, true, false)]
    [InlineData(2, false, false)]
    [InlineData(3, true, true)]
    [InlineData(4, false, true)]
    [InlineData(109, true, true)] // these six ran into MTS and RETI as ordinary programs
    [InlineData(123, true, true)]
    [InlineData(124, true, false)]
    [InlineData(125, true, true)]
    [InlineData(130, true, false)]
    [InlineData(136, true, false)]
    public void RandomPrograms_EndInTheSameState(int seed, bool exactTiming, bool watched)
    {
        Random random = new(seed);
        for (int round = 0; round < 60; round++)
        {
            Computer fast = Asm.NewComputer(cfg: 121);
            Computer slow = Asm.NewComputer(cfg: 121);
            FastEngine engine = new(fast) { ExactTiming = exactTiming };
            if (watched)
            {
                engine.Recording = true;
            }
            short[] program = RandomProgram(random, 400);
            fast.Memory.WriteBlock(1000, program);
            slow.Memory.WriteBlock(1000, program);
            // Vectors lead back into the program.
            foreach (Computer computer in new[] { fast, slow })
            {
                for (int vector = -40; vector <= 40; vector++)
                {
                    new Asm(computer.Memory, -729000 + (9 * vector)).L(Op.Mov, Asm.X, 0, 1200).L(Op.Jmp, 0, 0, 1000 + (((vector + 40) * 7) % 300) + 729000 - (9 * vector) - 6);
                }
            }
            SetState(random, fast.Cpu);
            fast.Cpu.Registers[3] = 1100;
            fast.Cpu.Registers[0] = 1300;
            fast.Cpu.Pc = 1000;
            fast.Cpu.Ivec = -729000;
            fast.Cpu.CopyTo(slow.Cpu);

            engine.Run(3000);
            while (slow.Cpu.Instructions < fast.Cpu.Instructions)
            {
                ReferenceCpu.Step(slow);
            }

            AssertSame(slow, fast, null);
            Assert.True(slow.Memory.Ram.AsSpan().SequenceEqual(fast.Memory.Ram), $"round {round}");
        }
    }

    [Fact]
    public void ArrayChanges_AreSeenAfterArraysChanged()
    {
        Computer computer = Asm.NewComputer();
        FastEngine engine = new(computer);
        new Asm(computer.Memory, 1000).I(Op.Mov, Asm.A, 0, 5).Jump(Op.Jmp, Cond.AL, 1000);
        engine.Run(100);
        computer.Memory.Ram[1001 + MemorySystem.RamMax] = 77;
        computer.Memory.ArraysChanged();
        computer.Cpu.Pc = 1000;
        engine.Step();
        Assert.Equal(77, computer.Cpu.Registers[4]);
    }

    [Fact]
    public void AProgramThatRewritesItsNextInstruction_RunsTheNewOne()
    {
        Computer computer = Asm.NewComputer();
        FastEngine engine = new(computer);
        Asm asm = new(computer.Memory, 1000);
        asm.I(Op.Mov, Asm.B, 0, 3);
        int loop = asm.Here;
        // The constant of the MOV below grows by one each round.
        asm.L(Op.Ldta, Asm.C, 0, loop + 9).I(Op.Add, Asm.C, Asm.C, 1).L(Op.Stta, Asm.C, 0, loop + 9);
        Assert.Equal(loop + 8, asm.Here);
        asm.I(Op.Mov, Asm.A, 0, 10).Jump(Op.Djnz, Cond.AL, loop, Asm.B).R(Op.Hlt);
        Assert.Equal(StopReason.Halted, engine.Run(1000));
        Assert.Equal(13, computer.Cpu.Registers[4]);
    }

    [Fact]
    public void AJumpOutOfEveryRegion_TrapsAsIllegalThere()
    {
        Computer computer = Asm.NewComputer();
        FastEngine engine = new(computer);
        new Asm(computer.Memory, 1000).L(Op.Jmp, 0, 0, 100_000_000);
        engine.Step();
        Assert.Equal(100_001_003, computer.Cpu.Pc);
        engine.Step();
        Assert.Equal(100_001_003, computer.Cpu.Epc);
        Assert.Equal(-1, computer.Cpu.Cause);
        Assert.Equal(-729009, computer.Cpu.Pc);
    }

    private static short[] RandomProgram(Random random, int trytes)
    {
        List<short> program = [];
        Span<short> buffer = stackalloc short[3];
        while (program.Count < trytes)
        {
            OpInfo info = InstructionSet.All[random.Next(InstructionSet.All.Count)];
            Form form = (Form)random.Next(-1, 2);
            // HLT would end the run, ports would need devices in the reference.
            if (!info.Allows(form) || info.Op is Op.In or Op.Out or Op.Hlt or Op.Mfs)
            {
                continue;
            }
            int imm = form == Form.R ? 0 : random.Next(-60, 61);
            if (info.Op is Op.Lda or Op.Sta or Op.Ldta or Op.Stta)
            {
                imm = random.Next(980, 1420);
            }
            if (info.Op == Op.Br3)
            {
                imm = T3.Join(random.Next(-30, 31), random.Next(-30, 31));
            }
            int rd = random.Next(-4, 5);
            int rs = random.Next(-4, 5);
            if (info.Op == Op.Mts && rs == (int)SpecialReg.Cfg)
            {
                // Page guard and virtual addresses are left to LockstepTests; this reference knows neither.
                continue;
            }
            int length = new Instruction(info.Op, form, rd, rs, imm).Encode(buffer);
            program.AddRange(buffer[..length].ToArray());
        }
        return [.. program];
    }

    private static int Value(Random random)
    {
        return random.Next(4) switch
        {
            0 => Interesting[random.Next(Interesting.Length)],
            1 => random.Next(-20, 21),
            2 => random.Next(-MemorySystem.RamMax, MemorySystem.RamMax + 1),
            _ => random.Next(-T3.WordMax, T3.WordMax + 1),
        };
    }

    private static void SetState(Random random, CpuState cpu)
    {
        for (int i = 0; i < 9; i++)
        {
            cpu.Registers[i] = Value(random);
        }
        cpu.S = random.Next(-1, 2);
        cpu.C = random.Next(-1, 2);
        cpu.I = random.Next(-1, 2);
        cpu.Epc = Value(random);
        cpu.Efl = Value(random);
        cpu.Ivec = random.Next(-200, 200) * 729;
        cpu.Scratch0 = Value(random);
        cpu.Scratch1 = Value(random);
        cpu.Halted = false;
        cpu.Cfg = 121;
        cpu.Mode = -1;
    }

    private static void FillMemory(Random random, params Computer[] computers)
    {
        MemorySystem first = computers[0].Memory;
        foreach (short[] array in new[] { first.Ram, first.Rom, first.Vram })
        {
            for (int i = 0; i < array.Length; i++)
            {
                array[i] = (short)random.Next(-T3.TryteMax, T3.TryteMax + 1);
            }
        }
        foreach (Computer other in computers.Skip(1))
        {
            first.Ram.CopyTo(other.Memory.Ram, 0);
            first.Rom.CopyTo(other.Memory.Rom, 0);
            first.Vram.CopyTo(other.Memory.Vram, 0);
        }
    }

    private static void AssertSame(Computer expected, Computer actual, Instruction? instruction)
    {
        string wanted = Describe(expected.Cpu);
        string got = Describe(actual.Cpu);
        Assert.True(wanted == got, $"{instruction}\nexpected {wanted}\nactual   {got}");
    }

    private static string Describe(CpuState cpu)
    {
        return $"{string.Join(' ', cpu.Registers)} pc={cpu.Pc} s={cpu.S} c={cpu.C} i={cpu.I} epc={cpu.Epc} efl={cpu.Efl} ivec={cpu.Ivec} "
            + $"cfg={cpu.Cfg} cause={cpu.Cause} scr={cpu.Scratch0},{cpu.Scratch1} halted={cpu.Halted} n={cpu.Instructions} guard={cpu.GuardNext},{string.Join(',', cpu.Guard)} frames={cpu.Frame},{string.Join(',', cpu.Frames)}";
    }
}
