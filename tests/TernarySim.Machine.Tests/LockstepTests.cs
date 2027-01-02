using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Machine.Tests;

/// <summary>
/// Random code on the fast engine and on <see cref="SpecMachine"/>, compared after every single step. The code
/// overwrites itself, sits on region borders, runs in ROM and VRAM, traps, talks to ports and is interrupted by the
/// timer, by keys and by pulses at random moments. TERNARY_FUZZ multiplies the number of instructions.
/// </summary>
public sealed class LockstepTests
{
    private const int StepsPerState = 400;

    /// <summary>Middles of the areas that are filled with code.</summary>
    private static readonly int[] Areas =
    [
        0, 1000, -729000, 797161, -797161, 1594323, 1594323 - 88573, 1594323 + 88573, -1594323, -1594323 - 9841, -1594323 + 9841,
    ];

    /// <summary>The same and the upper RAM.</summary>
    private static readonly int[] AllAreas = [.. Areas, 2391485, 4782969, 7174453];

    private static readonly int[] Ports = [9, 9, 10, 11, 18, 19, 20, 27, 28, 54, 63, 64, 64, 12, 8, 0, -14, 2000, 45, 81];

    private static int Scale => int.TryParse(Environment.GetEnvironmentVariable("TERNARY_FUZZ"), out int scale) ? scale : 1;

    [Theory]
    [InlineData(1, true, false)]
    [InlineData(2, false, false)]
    [InlineData(3, true, true)]
    [InlineData(4, false, true)]
    [InlineData(21, true, false, true)]
    [InlineData(22, false, false, true)]
    [InlineData(23, true, true, true)]
    [InlineData(25, false, true, true)]
    [InlineData(27, true, false, true, true)]
    [InlineData(29, true, false, true, true, true)]
    [InlineData(30, false, true, true, true, true)]
    public void RandomCode_BehavesAsSpecifiedAfterEveryStep(int seed, bool exact, bool watched, bool upper = false, bool large = false, bool largeGuard = false)
    {
        for (int part = 0; part < Scale; part++)
        {
            new Pair(seed + (1000 * part), exact, watched, upper, large, largeGuard).Run(500_000);
        }
    }

    /// <summary>The loop keeps state in local variables between instructions, which single steps never exercise.</summary>
    [Theory]
    [InlineData(11, true, false)]
    [InlineData(12, false, false)]
    [InlineData(13, true, true)]
    [InlineData(31, true, false, true)]
    [InlineData(32, false, false, true)]
    [InlineData(33, true, true, true)]
    [InlineData(35, true, false, true, true)]
    [InlineData(37, true, false, true, true, true)]
    public void LongRuns_EndLikeSingleSteps(int seed, bool exact, bool watched, bool upper = false, bool large = false, bool largeGuard = false)
    {
        for (int part = 0; part < Scale; part++)
        {
            CompareSlices(seed + (1000 * part), exact, watched, upper, large, largeGuard);
        }
    }

    private static void CompareSlices(int seed, bool exact, bool watched, bool upper, bool large, bool largeGuard)
    {
        Random random = new(seed);
        Pair stepped = new(seed, exact, watched: false, upper, large, largeGuard);
        Pair whole = new(seed, exact, watched, upper, large, largeGuard);
        for (int round = 0; round < 700; round++)
        {
            int state = random.Next();
            stepped.NewState(new Random(state));
            whole.NewState(new Random(state));
            for (int slice = 0; slice < 4; slice++)
            {
                long end = stepped.Computer.Cpu.Cycles + random.Next(1, 1500);
                while (stepped.Computer.Cpu.Cycles < end && stepped.Engine.Step() is StopReason.Budget or StopReason.Halted)
                {
                    if (stepped.Computer.Cpu.Halted && stepped.Engine.CyclesUntilNextEvent == long.MaxValue)
                    {
                        break;
                    }
                    if (stepped.Computer.Cpu.Halted && stepped.Computer.Cpu.I <= 0)
                    {
                        break;
                    }
                }
                long cycles = end - whole.Computer.Cpu.Cycles;
                whole.Engine.Run(cycles);
                string context = $"seed {seed} round {round} slice {slice}";
                string expected = Pair.Describe(stepped.Computer) + $" cycles={stepped.Computer.Cpu.Cycles}";
                string actual = Pair.Describe(whole.Computer) + $" cycles={whole.Computer.Cpu.Cycles}";
                Assert.True(expected == actual, $"{context}\nsteps {expected}\nrun   {actual}");
                int key = random.Next(1, 120);
                stepped.Computer.Keyboard.Press(key);
                whole.Computer.Keyboard.Press(key);
            }
        }
        Assert.True(stepped.Computer.Memory.Ram.AsSpan().SequenceEqual(whole.Computer.Memory.Ram));
        Assert.True(stepped.Computer.Memory.Vram.AsSpan().SequenceEqual(whole.Computer.Memory.Vram));
        Assert.True(stepped.Computer.Memory.Upper.SequenceEqual(whole.Computer.Memory.Upper));
    }

    private sealed class Pair
    {
        private readonly int[] _areas;
        private readonly SpecMachine _spec;
        private readonly Random _random;
        private readonly string _name;

        public Pair(int seed, bool exact, bool watched, bool upper, bool large, bool largeGuard)
        {
            _spec = new() { HasLargeGuard = largeGuard };
            _areas = upper ? AllAreas : Areas;
            _name = $"seed {seed}";
            _random = new Random(seed);
            Computer = Asm.NewComputer(cfg: 121);
            Computer.LargeCache = large;
            Computer.LargeGuard = largeGuard;
            Engine = new FastEngine(Computer) { ExactTiming = exact, Recording = watched };
            FillCode(new Random(seed), Computer.Memory.Rom, 19683);
            Computer.Memory.Rom.CopyTo(_spec.Rom, 0);
            Computer.Memory.ArraysChanged();
        }

        public Computer Computer { get; }

        public FastEngine Engine { get; }

        public void Run(int steps)
        {
            CpuState cpu = Computer.Cpu;
            int[] causes = new int[7];
            Queue<string> trail = new();
            bool wasOut = false;
            long traps = 0;
            for (int n = 0; n < steps; n++)
            {
                if (n % StepsPerState == 0)
                {
                    NewState(_random);
                }
                int chance = _random.Next(400);
                if (chance == 0 && Computer.Keyboard.Count < 200)
                {
                    int code = _random.Next(1, 120);
                    Computer.Keyboard.Press(code, 'x');
                    _spec.PressKey('x' + (19683 * code));
                }
                else if (chance == 1)
                {
                    int line = _random.Next(9);
                    Computer.Interrupts.Pulse(line);
                    _spec.Pulse(line);
                }
                else if (chance is > 1 and < 14)
                {
                    // Every trap ends in kernel mode, and random code finds the way back too rarely.
                    // A real program gets there through RETI or MTS, which let older instructions finish. So not while an OUT is still at work.
                    bool map = _random.Next(2) == 0 && Engine.AccessCycle < cpu.Cycles;
                    _spec.Mode = cpu.Mode = _random.Next(4) == 0 ? 1 : 0;
                    int guard = map ? _random.Next(-1, 2) : 1;
                    _spec.Cfg = cpu.Cfg = T3.Mask(cpu.Cfg, Computer.AllFeatures) + (Computer.GuardSwitch * guard) + (map ? Computer.MapSwitch : 0);
                }
                else if (chance is >= 14 and < 24)
                {
                    // Random code writes entries as well, but hardly ever four of one set.
                    Enter(_random);
                }
                string before = _spec.Describe();
                long began = cpu.Cycles;
                Engine.Step();
                trail.Enqueue($"{began} to {cpu.Cycles}, port {Engine.AccessCycle}: before {_spec.Pc} i={_spec.I}");
                if (trail.Count > 6)
                {
                    trail.Dequeue();
                }
                _spec.AccessCycle = Engine.AccessCycle;
                _spec.RequestIsLate = wasOut && Engine.Statistics.Interrupts == _spec.Interrupts;
                long executed = _spec.Instructions;
                _spec.Step();
                wasOut = _spec.Instructions > executed && _spec.Last.Op == Op.Out;
                if (_spec.UnknownInput >= 0)
                {
                    _spec.R[_spec.UnknownInput] = cpu.Registers[_spec.UnknownInput];
                }
                _spec.PassTime(cpu.Cycles);
                _spec.WaitFor(cpu.Cycles);
                // 2026-12-26: now and then a register holds a port of the block mover, which the reference does not know. It writes to memory.
                if (Computer.Dma.State.Status > 0)
                {
                    Computer.Dma.State = new DmaState();
                }
                // Nor does it know that pins can ask for an interrupt.
                if (Computer.Pins.State.Enable != 0)
                {
                    Computer.Pins.State = Computer.Pins.State with { Enable = 0 };
                }
                if (!Same(cpu))
                {
                    Assert.Fail($"{_name} step {n} {_spec.Last}\nbefore   {before}\nexpected {_spec.Describe()}\nactual   {Describe(Computer)}\n{string.Join('\n', trail)}");
                }
                if (_spec.Traps > traps && T3.Mask(_spec.Cause, 40) is < 0 and >= -6 and int cause)
                {
                    causes[-cause]++;
                }
                traps = _spec.Traps;
                if (n % 50_000 == 49_999)
                {
                    CompareMemory(n);
                }
            }
            Assert.Equal(_spec.Interrupts, Engine.Statistics.Interrupts);
            Assert.Equal(_spec.Traps, Engine.Statistics.Traps);
            Assert.All(causes[1..], (int count) => Assert.True(count >= steps / 25_000, $"traps -1 to -6: {string.Join(", ", causes[1..])}"));
            Assert.True(_spec.Interrupts > steps / 2000, $"only {_spec.Interrupts} interrupts");
        }

        public void NewState(Random random)
        {
            // New code in two areas, through the paths that programs and devices use.
            for (int i = 0; i < 2; i++)
            {
                short[] code = new short[160];
                FillCode(random, code, code.Length);
                int start = _areas[random.Next(_areas.Length)] - 80;
                Computer.Memory.WriteBlock(start, code);
                for (int k = 0; k < code.Length; k++)
                {
                    _spec.WriteTryte(start + k, code[k]);
                }
            }
            CpuState cpu = Computer.Cpu;
            for (int i = 0; i < 9; i++)
            {
                _spec.R[i] = cpu.Registers[i] = Value(random);
            }
            _spec.S = cpu.S = random.Next(-1, 2);
            _spec.C = cpu.C = random.Next(-1, 2);
            _spec.I = cpu.I = random.Next(-1, 2);
            _spec.Mode = cpu.Mode = random.Next(-1, 2);
            _spec.Epc = cpu.Epc = Value(random);
            _spec.Efl = cpu.Efl = random.Next(-40, 41);
            _spec.Ivec = cpu.Ivec = random.Next(3) == 0 ? -1594323 : 729 * random.Next(-1, 2);
            _spec.Cfg = cpu.Cfg = random.Next(4) switch { 0 => 121, 1 => 13, 2 => 0, _ => random.Next(-121, 122) };
            _spec.Cfg = cpu.Cfg += Computer.GuardSwitch * random.Next(-1, 2);
            _spec.Cfg = cpu.Cfg += Computer.MapSwitch * random.Next(-1, 2);
            _spec.WriteSpecial(-2, -1);
            Array.Fill(cpu.Guard, CpuState.NoPage);
            foreach (int area in _areas)
            {
                if (random.Next(3) > 0)
                {
                    Enter(random, area);
                }
            }
            _spec.Scr0 = cpu.Scratch0 = Value(random);
            _spec.Scr1 = cpu.Scratch1 = Value(random);
            _spec.Halted = cpu.Halted = false;
            Connect(random, cpu.Ivec);
            _spec.Pc = cpu.Pc = _areas[random.Next(_areas.Length)] + random.Next(-70, 40);
        }

        /// <summary>An entry for a page near the code, or for one of the same set, straight into both machines.</summary>
        private void Enter(Random random, int? area = null)
        {
            CpuState cpu = Computer.Cpu;
            int page = (int)Math.Round(((area ?? Areas[random.Next(Areas.Length)]) + (random.Next(-1, 2) * 100)) / 729.0);
            page += area is null ? cpu.GuardSets * random.Next(-1, 2) : 0;
            int entry = (int)T3.Wrap18((729L * page) + random.Next(2));
            page = T3.Shr(entry, 6);
            // Most pages stand where they always stood, the others show the code of another area.
            cpu.Frame = random.Next(3) > 0 ? page : (int)Math.Round(Areas[random.Next(Areas.Length)] / 729.0) + random.Next(-1, 2);
            _spec.WriteSpecial(-1, cpu.Frame);
            _spec.WriteSpecial(-2, entry);
            int place = (cpu.GuardSets * (cpu.GuardNext + 1)) + cpu.GuardSetOf(page);
            cpu.Guard[place] = entry;
            cpu.Frames[place] = cpu.Frame;
            cpu.GuardNext = T3.Mask(cpu.GuardNext + 1, 1);
        }

        /// <summary>Vectors that lead back into the code, all lines enabled more often than not, and a running timer.</summary>
        private void Connect(Random random, int vectors)
        {
            Span<short> jump = stackalloc short[3];
            foreach (int vector in new[] { -1, -2, -3, -4, -5, -6, -10, -11, -12, -13, -14, -15, -16, -17, -18, 1, 2, 3 })
            {
                int from = vectors + (9 * vector);
                int to = _areas[random.Next(_areas.Length)] + random.Next(-70, 40);
                int size = new Instruction(Op.Jmp, Form.L, 0, 0, T3.Wrap18((long)to - from - 3)).Encode(jump);
                Computer.Memory.WriteBlock(from, jump[..size]);
                for (int i = 0; i < size; i++)
                {
                    _spec.WriteTryte(from + i, jump[i]);
                }
            }
            int enabled = random.Next(3) == 0 ? random.Next(-9841, 9842) : 9841;
            int period = random.Next(1, 600);
            foreach ((int port, int value) in new[] { (10, enabled), (19, period), (20, random.Next(-1, 2)) })
            {
                Computer.WritePort(port, value);
                _spec.Out(port, value);
            }
        }

        public static string Describe(Computer computer)
        {
            CpuState cpu = computer.Cpu;
            return $"{string.Join(' ', cpu.Registers)} pc={cpu.Pc} s={cpu.S} c={cpu.C} i={cpu.I} mode={cpu.Mode} epc={cpu.Epc} efl={cpu.Efl} ivec={cpu.Ivec} cfg={cpu.Cfg} cause={cpu.Cause} "
                + $"scr={cpu.Scratch0},{cpu.Scratch1} halted={cpu.Halted} n={cpu.Instructions} irq={computer.Interrupts.Pending},{computer.Interrupts.Enabled} "
                + $"timer={computer.Timer.Count},{computer.Timer.Reload},{computer.Timer.Running} keys={computer.Keyboard.Count} pages={cpu.GuardNext},{string.Join(',', cpu.Guard)} frames={cpu.Frame},{string.Join(',', cpu.Frames)}";
        }

        private bool Same(CpuState cpu)
        {
            return cpu.Registers.AsSpan().SequenceEqual(_spec.R) && cpu.Pc == _spec.Pc && cpu.S == _spec.S && cpu.C == _spec.C && cpu.I == _spec.I && cpu.Mode == _spec.Mode && cpu.GuardNext == _spec.NextGroup && cpu.Guard.SequenceEqual(_spec.Pages) && cpu.Frame == _spec.Frame && _spec.HasFrames(cpu.Frames)
                && cpu.Epc == _spec.Epc && cpu.Efl == _spec.Efl && cpu.Ivec == _spec.Ivec && cpu.Cfg == _spec.Cfg && cpu.Cause == _spec.Cause
                && cpu.Scratch0 == _spec.Scr0 && cpu.Scratch1 == _spec.Scr1 && cpu.Halted == _spec.Halted && cpu.Instructions == _spec.Instructions;
        }

        private void CompareMemory(int step)
        {
            Assert.True(_spec.Ram.AsSpan().SequenceEqual(Computer.Memory.Ram), $"{_name}: RAM differs by step {step}");
            Assert.True(_spec.Vram.AsSpan().SequenceEqual(Computer.Memory.Vram), $"{_name}: VRAM differs by step {step}");
            Assert.True(Computer.Memory.Upper.SequenceEqual(_spec.Upper), $"{_name}: the upper RAM differs by step {step}");
            Assert.True(_spec.Rom.AsSpan().SequenceEqual(Computer.Memory.Rom), $"{_name}: ROM differs by step {step}");
        }

        /// <summary>Mostly legal instructions with small offsets, so that the code stays around for a while.</summary>
        private void FillCode(Random random, short[] target, int length)
        {
            Span<short> buffer = stackalloc short[3];
            int at = 0;
            while (at < length)
            {
                OpInfo info = InstructionSet.All[random.Next(InstructionSet.All.Count)];
                Form form = (Form)random.Next(-1, 2);
                if (!info.Allows(form))
                {
                    if (random.Next(60) == 0)
                    {
                        target[at++] = (short)random.Next(-9841, 9842);
                    }
                    continue;
                }
                int imm = form == Form.R ? 0 : random.Next(6) switch
                {
                    0 => random.Next(-9841, 9842),
                    1 when form == Form.L => Value(random),
                    _ => random.Next(-40, 41),
                };
                if (info.Op is Op.In or Op.Out && form == Form.I)
                {
                    imm = Ports[random.Next(Ports.Length)];
                }
                else if (info.Op is Op.Lda or Op.Sta or Op.Ldta or Op.Stta)
                {
                    imm = Value(random);
                }
                else if (info.Op == Op.Br3)
                {
                    imm = T3.Join(random.Next(-30, 31), random.Next(-30, 31));
                }
                int size = new Instruction(info.Op, form, random.Next(-4, 5), random.Next(-4, 5), imm).Encode(buffer);
                for (int i = 0; i < size && at < length; i++)
                {
                    target[at++] = buffer[i];
                }
            }
        }

        private int Value(Random random)
        {
            return random.Next(7) switch
            {
                0 => random.Next(-T3.WordMax, T3.WordMax + 1),
                1 => random.Next(2) == 0 ? T3.WordMax - random.Next(4) : random.Next(4) - T3.WordMax,
                2 => random.Next(-30, 31),
                3 => Ports[random.Next(Ports.Length)],
                _ => _areas[random.Next(_areas.Length)] + random.Next(-82, 83),
            };
        }
    }
}
