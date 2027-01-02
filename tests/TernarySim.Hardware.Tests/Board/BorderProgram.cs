using TernarySim.Core;
using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Isa;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>
/// Random programs that live on the borders of the memory map: loads, stores, stack and code sit on the first and last trytes of every region,
/// at all three positions relative to the banks, mixed with ports whose reads change the device, cache flushes and transfers to the ends of RAM.
/// </summary>
internal sealed class BorderProgram
{
    /// <summary>Where the handler of the timer counts.</summary>
    public const int TickCounter = Counters;

    private const int Vectors = 72_900;
    private const int Counters = 5000;
    private const int Block = 12_000;
    /// <summary>Memory that no chip ever moves.</summary>
    private const int Aside = 13_000;
    private const int RamMax = MemorySystem.RamMax;

    /// <summary>The first address behind each border, seen from below.</summary>
    private static readonly int[] Borders =
    [
        -RamMax, RamMax + 1,
        MemorySystem.VramCentre - MemorySystem.VramMax, MemorySystem.VramCentre + MemorySystem.VramMax + 1,
        MemorySystem.RomCentre - MemorySystem.RomMax, MemorySystem.RomCentre + MemorySystem.RomMax + 1,
        MemorySystem.UpperMin, MemorySystem.UpperMax + 1,
        -2_391_484, T3.WordMax, 0, 40_000, 40_000 + 729,
    ];

    private static readonly Reg[] Work = [Reg.A, Reg.B, Reg.C, Reg.D, Reg.E];
    private static readonly Op[] Offsets = [Op.Ld, Op.St, Op.Ldt, Op.Stt, Op.Swp];
    private static readonly Op[] Steps = [Op.Ldp, Op.Stp, Op.Ldm, Op.Stm, Op.Ldtp, Op.Sttp, Op.Ldtm, Op.Sttm];
    private static readonly Op[] Absolutes = [Op.Lda, Op.Sta, Op.Ldta, Op.Stta];
    private static readonly Op[] Mixers = [Op.Add, Op.Sub, Op.Xor, Op.Adc, Op.Cns, Op.Dot, Op.Mul];

    private readonly TestMemory _memory = new TestMemory();
    private readonly ProgramWriter _writer;
    private readonly Random _random;
    private readonly bool _timed;
    private readonly bool _ticks;
    private readonly int _codeBorder;
    private readonly List<string> _routines = new List<string>();
    private int _labels;

    private BorderProgram(int seed, bool timed, bool ticks)
    {
        _ticks = ticks;
        _random = new Random(seed);
        _writer = new ProgramWriter(_memory);
        _timed = timed;
        _codeBorder = _random.Next(8);
    }

    /// <param name="seed">Chooses the program.</param>
    /// <param name="length">Number of pieces.</param>
    /// <param name="timed">With interrupts and disk transfers. Without them the result does not depend on clock cycles.</param>
    /// <param name="ticks">With a timer that is only counted, see <see cref="TickCounter"/>.</param>
    public static TestMemory Create(int seed, int length, bool timed, bool ticks = false)
    {
        BorderProgram program = new BorderProgram(seed, timed, ticks);
        program.Write(length);
        return program._memory;
    }

    private void Write(int length)
    {
        int[] stacks = [60_000, 60_001, 60_002, 100, 3000 - RamMax, MemorySystem.VramCentre + 1000, MemorySystem.UpperCentre];
        _writer.L(Op.Mov, Reg.SP, Reg.A, Pick(stacks)).L(Op.Mov, Reg.A, Reg.A, Vectors).Special(Op.Mts, Reg.A, SpecialReg.Ivec);
        foreach (Reg register in Work)
        {
            _writer.L(Op.Mov, register, Reg.A, _random.Next(-T3.WordMax, T3.WordMax + 1));
        }
        foreach (int border in Borders)
        {
            for (int i = -30; i < 30; i++)
            {
                int address = T3.Wrap18((long)border + i);
                if (TestMemory.IsWritable(address) || Math.Abs(address - MemorySystem.RomCentre) <= MemorySystem.RomMax)
                {
                    _memory[address] = _random.Next(-T3.TryteMax, T3.TryteMax + 1);
                }
            }
        }
        if (_timed || _ticks)
        {
            Out(19, _ticks ? _random.Next(400, 900) : _random.Next(60, 700));
            Out(20, 1);
            Out(10, _ticks ? 1 : 1 + 3 + 27);
            _writer.R(Op.Sei, Reg.A, (Reg)1);
        }
        for (int i = 0; i < 3; i++)
        {
            _routines.Add("routine" + i);
        }
        for (int i = 0; i < length; i++)
        {
            Piece();
        }
        _writer.R(Op.Sei, Reg.A, (Reg)(-1)).Halt();
        Routines();
        Handlers();
        _writer.Finish();
    }

    private void Piece()
    {
        switch (_random.Next(12))
        {
            case 0:
                Out(Pick([42, 43, 44, 46, 47, 48, 81, 83, 100, 56, 64]), _random.Next(-13, 14));
                break;
            case 1 or 2:
                // Reads that change the device, back to back and mixed with memory.
                foreach (int port in new[] { 27, 101, 39, 27, 40, 28 }.OrderBy((int _) => _random.Next()).Take(3))
                {
                    _writer.I(Op.In, Pick(Work), Reg.A, port);
                    if (_random.Next(2) == 0)
                    {
                        Memory();
                    }
                }
                break;
            case 3:
                Reg flags = Pick(Work);
                _writer.Mov(flags, _random.Next(-121, 122) + (_random.Next(2) * 6561)).Special(Op.Mts, flags, SpecialReg.Cfg);
                break;
            case 4 or 5:
                _writer.To(Pick(_routines), Op.Call, (Cond)_random.Next(-4, 5), Form.L);
                break;
            case 6:
                Host();
                break;
            case 7 when _timed:
                Disk();
                break;
            case 8 when _timed || _ticks:
                _writer.R(Op.Sei, Reg.A, (Reg)1).Halt();
                break;
            case 9:
                Loop();
                break;
            default:
                Place(Reg.X);
                Place(Reg.Y);
                for (int i = _random.Next(3, 9); i > 0; i--)
                {
                    Memory();
                }
                break;
        }
    }

    private void Loop()
    {
        string top = "top" + _labels++;
        Place(Reg.X);
        _writer.Mov(Reg.FP, _random.Next(2, 7)).Label(top);
        _writer.R(Pick(Steps), Pick(Work), Reg.X).R(Pick(Offsets), Pick(Work), Reg.X).R(Pick(Mixers), Pick(Work), Pick(Work));
        _writer.To(top, Op.Djnz, Cond.AL, Form.I, Reg.FP);
    }

    private void Memory()
    {
        Reg pointer = _random.Next(2) == 0 ? Reg.X : Reg.Y;
        switch (_random.Next(7))
        {
            case 0 or 1:
                _writer.I(Pick(Offsets), Pick(Work), pointer, _random.Next(-3, 4));
                break;
            case 2:
                _writer.R(Pick(Offsets), Pick(Work), pointer);
                break;
            case 3 or 4:
                _writer.R(Pick(Steps), Pick(Work), pointer);
                break;
            case 5:
                _writer.L(Pick(Absolutes), Pick(Work), Reg.A, Near());
                break;
            default:
                _writer.R(Pick(Mixers), Pick(Work), Pick(Work));
                break;
        }
    }

    private void Place(Reg pointer)
    {
        _writer.L(Op.Mov, pointer, Reg.A, Near());
    }

    /// <summary>An address close to a border, but not where the routines are.</summary>
    private int Near()
    {
        int i = _random.Next(Borders.Length);
        return T3.Wrap18((long)Borders[i == _codeBorder ? Borders.Length - 1 : i] + _random.Next(-4, 4));
    }

    /// <summary>Three routines in a row that end or begin exactly at the border.</summary>
    private void Routines()
    {
        bool first = _codeBorder % 2 == 0;
        int start = Borders[_codeBorder];
        for (int pass = first ? 1 : 0; pass < 2; pass++)
        {
            // The first pass only measures, so that the last RET can sit on the last tryte of the region.
            Random random = new Random(_codeBorder);
            _writer.At(first ? start : start - (pass == 0 ? 200 : _length));
            int from = _writer.Here;
            foreach (string routine in _routines)
            {
                if (pass == 1)
                {
                    _writer.Label(routine);
                }
                for (int i = random.Next(1, 5); i > 0; i--)
                {
                    Form form = (Form)random.Next(-1, 2);
                    _writer.Put(new Instruction(Op.Add, form, (int)Work[random.Next(5)], (int)Work[random.Next(5)], form == Form.R ? 0 : random.Next(-9000, 9000)));
                }
                _writer.R(Op.Ret);
            }
            _length = _writer.Here - from;
        }
    }

    private int _length;

    private void Host()
    {
        // A read of a few trytes straight to the end of a region. The result word is next to code or data that may be cached.
        int target = Near();
        int[] words = [3, 1, target, _random.Next(1, 9), 0, 0];
        for (int i = 0; i < words.Length; i++)
        {
            _writer.L(Op.Mov, Reg.A, Reg.A, words[i]).L(Op.Sta, Reg.A, Reg.A, Block + (2 * i));
        }
        Out(64, Block);
        _writer.L(Op.Lda, Reg.B, Reg.A, target).Mov(Reg.A, 1).I(Op.Out, Reg.A, Reg.A, 63).L(Op.Lda, Reg.C, Reg.A, target).L(Op.Lda, Reg.D, Reg.A, Block + 10);
    }

    private void Disk()
    {
        string wait = "wait" + _labels++;
        int count = _random.Next(1, 3);
        // One tryte further would be refused, and that is tried as well.
        int address = _random.Next(5) switch
        {
            3 when _codeBorder != 7 => MemorySystem.UpperMax + 1 - (729 * count) + _random.Next(-1, 2),
            4 when _codeBorder != 6 => MemorySystem.UpperMin + _random.Next(-1, 2),
            0 when _codeBorder != 1 => RamMax + 1 - (729 * count) + _random.Next(-1, 2),
            1 when _codeBorder != 0 => -RamMax + _random.Next(-1, 2),
            _ => 39_500,
        };
        Out(55, _random.Next(0, 39));
        Out(56, address);
        Out(57, count);
        Out(54, _random.Next(1, 3));
        // 2026-12-31: was Memory() near the borders, and one transfer in three was not waited for. The processor goes on while the disk has the bus now,
        // and what it sees of the trytes that are just being moved is not defined. So it works somewhere else until the disk is done.
        for (int i = _random.Next(6); i > 0; i--)
        {
            _writer.L(Pick(Absolutes), Pick(Work), Reg.A, Aside + _random.Next(300)).R(Pick(Mixers), Pick(Work), Pick(Work));
        }
        _writer.Label(wait).I(Op.In, Reg.A, Reg.A, 58).I(Op.Cmp, Reg.A, Reg.A, 1).To(wait, Op.Jmp, Cond.EQ);
    }

    private void Handlers()
    {
        _writer.At(Vectors + 100);
        for (int line = 0; line < 5; line++)
        {
            _writer.Label("line" + line).R(Op.Stm, Reg.A, Reg.SP);
            if (line == 1)
            {
                // One key per interrupt. The line is level-triggered, so the next one comes by itself.
                _writer.I(Op.In, Reg.A, Reg.A, 27).L(Op.Sta, Reg.A, Reg.A, Counters + 30);
            }
            else if (line == 3)
            {
                _writer.I(Op.In, Reg.A, Reg.A, 40).L(Op.Sta, Reg.A, Reg.A, Counters + 40);
            }
            Out(9, T3.Pow3(line));
            _writer.L(Op.Lda, Reg.A, Reg.A, Counters + (2 * line)).I(Op.Add, Reg.A, Reg.A, 1).L(Op.Sta, Reg.A, Reg.A, Counters + (2 * line));
            _writer.R(Op.Ldp, Reg.A, Reg.SP).R(Op.Reti);
        }
        for (int line = 0; line < 5; line++)
        {
            _writer.At(Vectors + (9 * (-10 - line))).To("line" + line, Op.Jmp, Cond.AL, Form.L);
        }
    }

    private void Out(int port, int value)
    {
        _writer.Mov(Reg.A, value).I(Op.Out, Reg.A, Reg.A, port);
    }

    private T Pick<T>(IReadOnlyList<T> choices)
    {
        return choices[_random.Next(choices.Count)];
    }
}
