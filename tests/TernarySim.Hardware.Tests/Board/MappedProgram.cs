using TernarySim.Core;
using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Isa;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>
/// Random programs with virtual addresses. A small kernel in the ROM brings in pages when they are missed; code, data and stack lie across the ends of pages
/// whose frames are scattered over RAM, video RAM and the upper RAM, and two pages often share a frame.
/// The same programs without MAP: every page lies where it says, only GUARD is on, and the pipeline works. Then words across two pages are what matters.
/// </summary>
internal sealed class MappedProgram
{
    private const int Map = Machine.Computer.MapSwitch;
    private const int Guard = Machine.Computer.GuardSwitch;
    private const int Vectors = 72_900;
    private const int Table = 30_000;
    private const int Saved = 31_000;
    private const int Ticks = 31_100;
    private const int CodePage = 1000;
    private const int CodePages = 6;
    private const int LastPage = 265_720;

    private static readonly int[] VirtualPages = [-500, -499, -498, LastPage, -LastPage, 0, 1];
    private static readonly int[] RealPages = [-500, -499, -498, 500, 501, 0, 1];
    /// <summary>Where the pages lie in memory.</summary>
    public static readonly int[] Frames = [60, 61, 63, 62, 90, 1093, -1093, 2187, 2200, 6561, 6563, 6562, 3300, 0, 200, 201];
    private static readonly Reg[] Work = [Reg.A, Reg.B, Reg.C, Reg.D, Reg.E];
    private static readonly Op[] Offsets = [Op.Ld, Op.St, Op.Ldt, Op.Stt, Op.Swp, Op.Swp];
    private static readonly Op[] Steps = [Op.Ldp, Op.Stp, Op.Ldm, Op.Stm, Op.Ldtp, Op.Sttp, Op.Ldtm, Op.Sttm];
    private static readonly Op[] Absolutes = [Op.Lda, Op.Sta, Op.Ldta, Op.Stta];
    private static readonly Op[] Mixers = [Op.Add, Op.Sub, Op.Xor, Op.Adc, Op.Cns, Op.Dot, Op.Mul];

    private readonly TestMemory _memory = new TestMemory();
    private readonly TestMemory _virtual = new TestMemory();
    private readonly ProgramWriter _kernel;
    private readonly ProgramWriter _writer;
    private readonly Random _random;
    private readonly bool _timed;
    private readonly bool _clock;
    private readonly bool _trusted;
    private int _labels;

    private readonly bool _mapped;

    private MappedProgram(int seed, bool timed, bool clock, bool mapped)
    {
        _mapped = mapped;
        _random = new Random(seed);
        _kernel = new ProgramWriter(_memory);
        _writer = new ProgramWriter(_virtual, (729 * CodePage) + _random.Next(250, 365));
        _timed = timed;
        _clock = clock;
        _trusted = _random.Next(3) > 0;
    }

    /// <param name="seed">Chooses the program.</param>
    /// <param name="pieces">Its length.</param>
    /// <param name="timed">With a timer. Without one the result does not depend on clock cycles.</param>
    /// <param name="switches">CFG while the program runs, besides MAP and GUARD.</param>
    /// <param name="clock">It may read the cycle counter.</param>
    /// <param name="mapped">False: without virtual addresses, but with GUARD.</param>
    public static TestMemory Create(int seed, int pieces, bool timed, int switches, bool clock = true, bool mapped = true)
    {
        MappedProgram program = new MappedProgram(seed, timed, clock, mapped);
        int start = program._writer.Here;
        program.Program(pieces);
        program.Place();
        program.Kernel(start, switches);
        return program._memory;
    }

    private int[] DataPages => _mapped ? VirtualPages : RealPages;

    /// <summary>MAP and any GUARD, or GUARD alone.</summary>
    private int AnyGuard()
    {
        int guard = _random.Next(-1, 2);
        return _mapped ? Map + (Guard * guard) : Guard;
    }

    private void Program(int pieces)
    {
        _writer.L(Op.Mov, Reg.SP, Reg.A, (729 * DataPages[_random.Next(DataPages.Length)]) + _random.Next(330, 365));
        for (int i = 0; i < pieces; i++)
        {
            Piece();
        }
        _writer.I(Op.Int, Reg.A, Reg.A, 1);
        for (int i = 0; i < 3; i++)
        {
            _writer.Label("routine" + i);
            Mix(_random.Next(1, 60));
            _writer.R(Op.Ret);
        }
        _writer.Finish();
        Assert.True(_writer.Here < 729 * (CodePage + CodePages) - 400, "The program is too long.");
    }

    private void Piece()
    {
        switch (_random.Next(13))
        {
            case 0:
                Mix(_random.Next(1, 25));
                break;
            case 1:
                string top = "top" + _labels++;
                Point(Reg.X);
                _writer.Mov(Reg.FP, _random.Next(2, 6)).Label(top);
                _writer.R(Pick(Steps), Pick(Work), Reg.X).R(Pick(Offsets), Pick(Work), Reg.X);
                Mix(_random.Next(1, 5));
                _writer.To(top, Op.Djnz, Cond.AL, Form.I, Reg.FP);
                break;
            case 2 or 3:
                _writer.To("routine" + _random.Next(3), Op.Call, (Cond)_random.Next(-4, 5), Form.L);
                break;
            case 4 when _trusted:
                _writer.Mov(Reg.E, _random.Next(-121, 122) + AnyGuard() + (_random.Next(2) * 6561)).Special(Op.Mts, Reg.E, SpecialReg.Cfg);
                break;
            case 5 when _trusted:
                _writer.Mov(Reg.E, _random.Next(-4, 5) + (_timed ? 9 : -9)).Special(Op.Mts, Reg.E, SpecialReg.Flags);
                break;
            case 6 when _trusted && _timed:
                _writer.R(Op.Sei, Reg.A, (Reg)1).Halt();
                break;
            case 7 when _trusted:
                _writer.Mov(Reg.A, _random.Next(-13, 14)).I(Op.Out, Reg.A, Reg.A, Pick([42, 43, 44, 46])).I(Op.In, Pick(Work), Reg.A, Pick([42, 43, 44]));
                break;
            case 8:
                string over = "over" + _labels++;
                _writer.R(Op.Cmp, Pick(Work), Pick(Work)).To(over, Op.Jmp, (Cond)_random.Next(-4, 5));
                Memory();
                _writer.Label(over);
                break;
            case 9 when !_timed && _clock:
                _writer.Special(Op.Mfs, Pick(Work), SpecialReg.Cyc);
                break;
            default:
                Point(Reg.X);
                Point(Reg.Y);
                for (int i = _random.Next(3, 9); i > 0; i--)
                {
                    Memory();
                }
                break;
        }
    }

    /// <summary>Instructions of all three lengths, so that every piece begins somewhere else in its page.</summary>
    private void Mix(int count)
    {
        for (int i = 0; i < count; i++)
        {
            Form form = (Form)_random.Next(-1, 2);
            _writer.Put(new Instruction(Pick(Mixers[..5]), form, (int)Pick(Work), (int)Pick(Work), form == Form.R ? 0 : _random.Next(-9000, 9000)));
        }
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

    private void Point(Reg pointer)
    {
        _writer.L(Op.Mov, pointer, Reg.A, Near());
    }

    /// <summary>An address close to the end of a page. Seldom one that has no page behind it, which ends the program.</summary>
    private int Near()
    {
        int page = _random.Next(200) == 0 ? 700 : DataPages[_random.Next(DataPages.Length)];
        // From -498 up and from 1 up there is nothing.
        int border = page is -498 or 1 ? -364 : page is -500 or 0 or LastPage or 500 || _random.Next(2) == 0 ? 364 : -364;
        return T3.Wrap18((729L * page) + border + (border > 0 ? _random.Next(-7, 1) : _random.Next(0, 7)));
    }

    /// <summary>Gives every page a frame, puts the code there and writes the table of the kernel.</summary>
    private void Place()
    {
        int[] frames = _mapped ? [.. Frames.OrderBy((int _) => _random.Next())] : [.. Enumerable.Range(CodePage, CodePages), .. RealPages];
        List<int> table = new List<int>();
        for (int i = 0; i < CodePages; i++)
        {
            for (int offset = -364; offset <= 364; offset++)
            {
                _memory[(729 * frames[i]) + offset] = _virtual[(729 * (CodePage + i)) + offset];
            }
            table.AddRange([CodePage + i, frames[i], 0]);
        }
        for (int i = 0; i < DataPages.Length; i++)
        {
            int frame = frames[CodePages + (_mapped && _random.Next(4) == 0 ? 0 : i)];
            for (int offset = -364; offset <= 364; offset += Math.Abs(offset) > 350 ? 1 : 10)
            {
                _memory[(729 * frame) + offset] = _random.Next(-T3.TryteMax, T3.TryteMax + 1);
            }
            table.AddRange([DataPages[i], frame, _random.Next(2)]);
        }
        for (int i = 0; i < table.Count; i++)
        {
            _memory[Table + (2 * i)] = T3.Lo(table[i]);
            _memory[Table + (2 * i) + 1] = T3.Hi(table[i]);
        }
        _tableEnd = Table + (2 * table.Count);
    }

    private int _tableEnd;

    private void Kernel(int start, int switches)
    {
        _kernel.L(Op.Mov, Reg.A, Reg.A, Vectors).Special(Op.Mts, Reg.A, SpecialReg.Ivec);
        _kernel.L(Op.Mov, Reg.A, Reg.A, switches + AnyGuard()).Special(Op.Mts, Reg.A, SpecialReg.Cfg);
        _kernel.L(Op.Mov, Reg.A, Reg.A, start).Special(Op.Mts, Reg.A, SpecialReg.Epc);
        _kernel.Mov(Reg.A, (_timed ? 9 : -9) + (_trusted ? 0 : 27)).Special(Op.Mts, Reg.A, SpecialReg.Efl);
        if (_timed)
        {
            _kernel.Mov(Reg.A, _random.Next(150, 900)).I(Op.Out, Reg.A, Reg.A, 19).Mov(Reg.A, 1).I(Op.Out, Reg.A, Reg.A, 20).I(Op.Out, Reg.A, Reg.A, 10);
        }
        foreach (Reg register in Work)
        {
            _kernel.L(Op.Mov, register, Reg.A, _random.Next(-T3.WordMax, T3.WordMax + 1));
        }
        _kernel.R(Op.Reti);

        _kernel.At(Vectors + 100);
        Fault("missing", false);
        Fault("read_only", true);
        _kernel.Label("tick").L(Op.Sta, Reg.A, Reg.A, Saved).Mov(Reg.A, 1).I(Op.Out, Reg.A, Reg.A, 9);
        _kernel.L(Op.Lda, Reg.A, Reg.A, Ticks).I(Op.Add, Reg.A, Reg.A, 1).L(Op.Sta, Reg.A, Reg.A, Ticks).L(Op.Lda, Reg.A, Reg.A, Saved).R(Op.Reti);
        foreach ((int vector, string label) in new[] { (-4, "missing"), (-6, "missing"), (-5, "read_only"), (-10, "tick") })
        {
            _kernel.At(Vectors + (9 * vector)).To(label, Op.Jmp, Cond.AL, Form.L);
        }
        // Everything else ends the program.
        foreach (int vector in new[] { -1, -2, -3, 1 })
        {
            _kernel.At(Vectors + (9 * vector)).Halt();
        }
        _kernel.Finish();
    }

    /// <summary>Looks for the page in the table, enters it and lets the instruction run again.</summary>
    private void Fault(string name, bool writes)
    {
        _kernel.Label(name).Special(Op.Mts, Reg.A, SpecialReg.Scr0).Special(Op.Mts, Reg.X, SpecialReg.Scr1).L(Op.Sta, Reg.B, Reg.A, Saved);
        _kernel.Special(Op.Mfs, Reg.A, SpecialReg.Cause).I(Op.Shr, Reg.A, Reg.A, 6).L(Op.Mov, Reg.X, Reg.A, Table);
        _kernel.Label(name + "_look").R(Op.Ldp, Reg.B, Reg.X).R(Op.Cmp, Reg.B, Reg.A).To(name + "_found", Op.Jmp, Cond.EQ).I(Op.Add, Reg.X, Reg.X, 4);
        _kernel.L(Op.Cmp, Reg.X, Reg.X, _tableEnd).To(name + "_look", Op.Jmp, Cond.NE).Halt();
        _kernel.Label(name + "_found").R(Op.Ldp, Reg.B, Reg.X).Special(Op.Mts, Reg.B, SpecialReg.Cyc).I(Op.Shl, Reg.A, Reg.A, 6);
        if (writes)
        {
            _kernel.Mov(Reg.B, 1);
        }
        else
        {
            _kernel.R(Op.Ld, Reg.B, Reg.X);
        }
        _kernel.R(Op.Add, Reg.A, Reg.B).Special(Op.Mts, Reg.A, SpecialReg.Cause);
        _kernel.L(Op.Lda, Reg.B, Reg.A, Saved).Special(Op.Mfs, Reg.X, SpecialReg.Scr1).Special(Op.Mfs, Reg.A, SpecialReg.Scr0).R(Op.Reti);
    }

    private T Pick<T>(IReadOnlyList<T> choices)
    {
        return choices[_random.Next(choices.Count)];
    }
}
