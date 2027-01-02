using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Hardware.Tests.Cpu;

/// <summary>
/// Writes a random program that is sure to end: jumps only go forward, except for counted loops, and calls go to
/// routines that return. Memory operands mostly point into a small data area, so that loads meet earlier stores.
/// </summary>
public sealed class RandomProgram
{
    private const int Vectors = -300_000;
    private const int DataCentre = 40_000;

    /// <summary>The middle of the upper RAM, for the parameter block of <see cref="Create"/>.</summary>
    public const int Upper = 4_782_969;

    private const int StackTop = 60_000;

    private static readonly Op[] AluOps =
    [
        Op.Mov, Op.Add, Op.Sub, Op.Adc, Op.Sbb, Op.Cmp, Op.And, Op.Or, Op.Xor, Op.Msk, Op.Cns, Op.Dot, Op.Shl, Op.Shr, Op.Rol,
    ];

    private static readonly Op[] UnaryOps = [Op.Neg, Op.Abs, Op.Sgn, Op.Nti, Op.Pti, Op.Daa, Op.Das];
    private static readonly Op[] SlowOps = [Op.Mul, Op.Mulh, Op.Div, Op.Mod];
    private static readonly Op[] PairOps = [Op.Mulw, Op.Divm];
    private static readonly Op[] OffsetOps = [Op.Ld, Op.St, Op.Ldt, Op.Stt, Op.Swp];
    private static readonly Op[] AbsoluteOps = [Op.Lda, Op.Sta, Op.Ldta, Op.Stta];
    private static readonly Op[] StepOps = [Op.Ldp, Op.Stp, Op.Ldm, Op.Stm, Op.Ldtp, Op.Sttp, Op.Ldtm, Op.Sttm];

    /// <summary>Registers the program computes with. X and Y point to data, FP counts loops, SP is the stack.</summary>
    private static readonly Reg[] Work = [Reg.A, Reg.B, Reg.C, Reg.D, Reg.E];

    private readonly Random _random;
    private readonly ProgramWriter _writer;
    private int _labels;
    private bool _inLoop;
    private bool _flushes;
    private readonly int _data;
    private readonly List<string> _routines = new List<string>();

    private RandomProgram(int seed, TestMemory memory, int origin, int block)
    {
        _data = DataCentre + block;
        _random = new Random(seed);
        _writer = new ProgramWriter(memory, ProgramWriter.Rom);
        for (int address = _data - 300; address <= _data + 300; address++)
        {
            memory[address] = _random.Next(-T3.TryteMax, T3.TryteMax + 1);
        }
        _writer.Mov(Reg.SP, StackTop + block).Mov(Reg.A, Vectors).Special(Op.Mts, Reg.A, SpecialReg.Ivec);
        foreach (Reg register in Work)
        {
            _writer.L(Op.Mov, register, Reg.A, AnyWord());
        }
        _writer.Mov(Reg.X, _data).Mov(Reg.Y, _data + 50).R(Op.Sei, Reg.A, (Reg)1);
        if (origin != ProgramWriter.Rom)
        {
            _writer.MovAddress(Reg.E, "main").R(Op.Jmp, Reg.E).At(origin).Label("main");
        }
    }

    /// <summary>A memory image with the program at the reset address, or in RAM after a jump there.</summary>
    /// <param name="flushes">With many writes to the port of the host bridge, which always empties the caches.</param>
    /// <param name="block">Added to the addresses of data, stack and code, except code in ROM and the handlers.</param>
    public static TestMemory Create(int seed, int length, bool inRam, bool flushes = false, int block = 0)
    {
        TestMemory memory = new TestMemory();
        RandomProgram program = new RandomProgram(seed, memory, inRam ? 1000 + block : ProgramWriter.Rom, block) { _flushes = flushes };
        program.Write(length);
        return memory;
    }

    private void Write(int length)
    {
        for (int i = 0; i < 3; i++)
        {
            _routines.Add("routine" + i);
        }
        for (int i = 0; i < length; i++)
        {
            Piece();
        }
        _writer.To("end", Op.Jmp, Cond.AL, Form.L);
        foreach (string routine in _routines.ToArray())
        {
            _routines.Remove(routine);
            _writer.Label(routine);
            for (int i = 0; i < 4; i++)
            {
                Piece();
            }
            _writer.R(Op.Ret, Reg.A, (Reg)(int)AnyCondition()).R(Op.Ret);
        }
        Handlers();

        // With interrupts off, this HLT is for ever. That is how the test knows the end.
        _writer.Label("end").R(Op.Sei, Reg.A, (Reg)(-1)).Halt();
        _writer.Finish();
    }

    private void Piece()
    {
        int kind = _random.Next(100);
        if (kind < 34)
        {
            Alu();
        }
        else if (kind < 60)
        {
            Memory();
        }
        else if (kind < 64)
        {
            Op op = Pick(SlowOps);
            if (_random.Next(3) == 0)
            {
                _writer.R(Pick(PairOps), Pick(Work), Pick(Work));
            }
            else if (_random.Next(2) == 0)
            {
                _writer.R(op, Pick(Work), Pick(Work));
            }
            else if (_random.Next(3) == 0)
            {
                _writer.I(op, Pick(Work), Pick(Work), _random.Next(-40, 41));
            }
            else
            {
                _writer.L(op, Pick(Work), Pick(Work), _random.Next(8) == 0 ? 0 : AnyWord());
            }
        }
        else if (kind < 78)
        {
            Jump();
        }
        else if (kind < 87 && !_inLoop)
        {
            Loop();
        }
        else if (kind < 91 && _routines.Count > 0)
        {
            string routine = Pick(_routines);
            if (_random.Next(3) == 0)
            {
                Reg via = Pick(Work);
                _writer.MovAddress(via, routine).R(Op.Call, via, (Reg)(int)AnyCondition());
            }
            else
            {
                _writer.To(routine, Op.Call, AnyCondition(), (Form)_random.Next(0, 2));
            }
        }
        else if (kind < 97)
        {
            Special();
        }
        else
        {
            Trap();
        }
    }

    private void Alu()
    {
        if (_flushes && _random.Next(6) == 0)
        {
            _writer.I(Op.Out, Pick(Work), Reg.A, 63);
        }
        if (_random.Next(5) == 0)
        {
            _writer.R(Pick(UnaryOps), Pick(Work), Pick(Work));
            return;
        }
        if (_random.Next(8) == 0)
        {
            _writer.R(Op.Set, Pick(Work), (Reg)(int)AnyCondition());
            return;
        }
        Op op = Pick(AluOps);
        Form form = (Form)_random.Next(-1, InstructionSet.Get(op).Allows(Form.L) ? 2 : 1);
        Reg rs = _random.Next(6) == 0 ? Pick([Reg.X, Reg.Y, Reg.SP, Reg.FP]) : Pick(Work);
        int imm = form == Form.R ? 0 : form == Form.I ? _random.Next(-T3.TryteMax, T3.TryteMax + 1) : AnyWord();
        _writer.Put(new Instruction(op, form, (int)Pick(Work), (int)rs, imm));
    }

    private void Memory()
    {
        Reg pointer = _random.Next(2) == 0 ? Reg.X : Reg.Y;
        switch (_random.Next(10))
        {
            case 0 or 1 or 2:
                _writer.Put(new Instruction(Pick(OffsetOps), (Form)_random.Next(0, 2), (int)Pick(Work), (int)pointer, _random.Next(-20, 21)));
                break;
            case 9:
                // ROM can be read, but a store to it changes nothing.
                int rom = ProgramWriter.Rom + _random.Next(0, 200);
                _writer.L(Op.Lda, Pick(Work), Reg.A, rom).L(Pick([Op.Sta, Op.Stta]), Pick(Work), Reg.A, rom + _random.Next(0, 2)).L(Op.Lda, Pick(Work), Reg.A, rom);
                break;
            case 8:
                // The same register as pointer and as data.
                _writer.R(Pick(StepOps), pointer, pointer).R(Op.Add, Pick(Work), pointer).Mov(pointer, _data + _random.Next(-40, 60));
                break;
            case 3:
                _writer.R(Pick(OffsetOps), Pick(Work), pointer);
                break;
            case 4:
                // Now and then an address that falls on the same rows of the cache, of either size.
                _writer.L(Pick(AbsoluteOps), Pick(Work), Reg.A, _data + _random.Next(-30, 60) + (2187 * Math.Max(0, _random.Next(-3, 3))));
                break;
            case 5 or 6:
                _writer.R(Pick(StepOps), Pick(Work), pointer);
                break;
            default:
                // A pointer loaded from memory is followed at once; anything may come out, and any address is allowed.
                Reg register = Pick(Work);
                _writer.R(Op.Stm, register, Reg.SP).R(Op.Ldp, Pick(Work), Reg.SP);
                _writer.R(Op.Ld, register, Reg.Y).I(Op.Ld, Pick(Work), register, _random.Next(-3, 4));
                break;
        }
        if (_random.Next(12) == 0)
        {
            _writer.Mov(pointer, _data + _random.Next(-40, 60));
        }
    }

    private void Jump()
    {
        string over = NewLabel();
        switch (_random.Next(4))
        {
            case 0:
            {
                string other = NewLabel();
                _writer.Br3(over, other);
                Alu();
                _writer.Label(over);
                Alu();
                _writer.Label(other);
                break;
            }
            case 1:
            {
                Reg via = Pick(Work);
                _writer.MovAddress(via, over).R(Op.Jmp, via, (Reg)(int)AnyCondition());
                Alu();
                _writer.Label(over);
                break;
            }
            default:
                if (_random.Next(2) == 0)
                {
                    _writer.R(Op.Cmp, Pick(Work), Pick(Work));
                }
                _writer.To(over, Op.Jmp, AnyCondition(), (Form)_random.Next(0, 2));
                for (int i = _random.Next(3); i >= 0; i--)
                {
                    Alu();
                }
                Memory();
                _writer.Label(over);
                break;
        }
    }

    private void Loop()
    {
        _inLoop = true;
        string top = NewLabel();
        _writer.Mov(Reg.FP, _random.Next(1, 6)).Label(top);
        for (int i = _random.Next(2, 8); i > 0; i--)
        {
            // Routines use the same counter register, so a loop must not call them.
            switch (_random.Next(5))
            {
                case 0 or 1:
                    Alu();
                    break;
                case 2 or 3:
                    Memory();
                    break;
                default:
                    Memory();
                    _writer.R(Pick(SlowOps), Pick(Work), Pick(Work));
                    break;
            }
        }
        _writer.To(top, Op.Djnz, Cond.AL, (Form)_random.Next(0, 2), Reg.FP);
        _inLoop = false;
    }

    private void Special()
    {
        Reg register = Pick(Work);
        switch (_random.Next(13))
        {
            case 11 or 12:
                Protect();
                break;
            case 10:
                Patch();
                break;
            case 9:
                _writer.R(Op.Sei, Reg.A, (Reg)1).Halt();
                break;
            case 0:
                _writer.R(Op.Sei, Reg.A, (Reg)(-1)).R(Pick(UnaryOps), register, register).R(Op.Sei, Reg.A, (Reg)1);
                break;
            case 1:
                _writer.Special(Op.Mfs, register, (SpecialReg)_random.Next(-4, 5));
                break;
            case 2:
                _writer.Special(Op.Mts, register, SpecialReg.Flags).R(Op.Sei, Reg.A, (Reg)1);
                break;
            case 3:
                _writer.Special(Op.Mts, register, _random.Next(2) == 0 ? SpecialReg.Cyc : SpecialReg.Cause);
                break;
            case 4:
                _writer.Mov(register, _random.Next(-364, 365) + (6561 * _random.Next(0, 2))).Special(Op.Mts, register, SpecialReg.Cfg);
                break;
            case 5:
                // 2026-12-26: not port 97. It gives every computer other secret words, and these programs run on two that must agree.
                int port = _random.Next(-50, 100);
                _writer.I(Op.In, register, Reg.A, port == 97 ? 96 : port);
                break;
            case 6:
                // 2026-12-26: not the mask of U9 (port 10). The handlers do not acknowledge, so a request that gets through never ends.
                int written = _random.Next(-50, 100);
                _writer.I(Op.Out, register, Reg.A, written == 10 ? 11 : written);
                break;
            case 7:
                _writer.R(Op.In, register, Reg.X).R(Op.Out, register, Reg.Y);
                break;
            default:
                _writer.R(Op.Nop);
                break;
        }
    }

    /// <summary>
    /// Goes on as an ordinary or a trusted program, with the page guard on and a few pages in it. The handlers fill it, and the first
    /// instruction that is forbidden brings the program back into kernel mode.
    /// </summary>
    private void Protect()
    {
        Reg register = Pick(Work);
        _writer.Mov(register, -1).Special(Op.Mts, register, SpecialReg.Cause);
        // The pages of the data and others of the same sets, some of them twice: enough for one to drive another out.
        for (int i = _random.Next(7); i > 0; i--)
        {
            int page = (_data / 729) + _random.Next(0, 3) + (9 * Math.Max(0, _random.Next(-2, 3)));
            _writer.L(Op.Mov, register, Reg.A, (729 * page) + _random.Next(0, 2)).Special(Op.Mts, register, SpecialReg.Cause);
        }
        _writer.Mov(register, _random.Next(-121, 122) + 243).Special(Op.Mts, register, SpecialReg.Cfg);
        _writer.Mov(register, 9 + (27 * _random.Next(0, 2))).Special(Op.Mts, register, SpecialReg.Flags);
        Memory();
        Memory();
    }

    /// <summary>
    /// Changes the instruction just ahead, empties the caches as the rules demand, and runs into it. Outside of loops it does so
    /// three times, because from the second time on the old instruction is in the cache.
    /// In the ROM the store does nothing, and the old instruction must run.
    /// </summary>
    private void Patch()
    {
        string patched = NewLabel();
        string top = NewLabel();
        Reg[] registers = Work.OrderBy((Reg _) => _random.Next()).ToArray();
        (Reg via, Reg constant, Reg configuration) = (registers[0], registers[1], registers[2]);
        if (!_inLoop)
        {
            _writer.Mov(Reg.FP, 3).Label(top);
        }
        _writer.MovAddress(via, patched).Special(Op.Mfs, configuration, SpecialReg.Cfg).I(Op.Add, configuration, configuration, 6561);
        _writer.I(Op.Add, constant, constant, _random.Next(1, 100)).I(Op.Stt, constant, via, 1).Special(Op.Mts, configuration, SpecialReg.Cfg);
        _writer.Label(patched).I(Pick([Op.Mov, Op.Add, Op.Cmp]), Pick(Work), Pick(Work), 5);
        if (!_inLoop)
        {
            _writer.To(top, Op.Djnz, Cond.AL, Form.I, Reg.FP);
        }
    }

    private void Trap()
    {
        switch (_random.Next(3))
        {
            case 0:
                _writer.I(Op.Int, Reg.A, Reg.A, _random.Next(1, 41));
                break;
            case 1:
                _writer.L(Op.Div, Pick(Work), Pick(Work), 0);
                break;
            default:
                _writer.Put(new Instruction((Op)(_random.Next(4) switch { 0 => 31, 1 => 34, _ => _random.Next(36, 41) }), (Form)_random.Next(-1, 2), _random.Next(-4, 5), _random.Next(-4, 5), 0));
                break;
        }
    }

    /// <summary>A handler for every vector: faults skip the bad instruction, everything else just counts and returns.</summary>
    private void Handlers()
    {
        _writer.Label("skip").R(Op.Stm, Reg.A, Reg.SP).R(Op.Stm, Reg.B, Reg.SP).Special(Op.Mfs, Reg.A, SpecialReg.Epc).R(Op.Ldt, Reg.B, Reg.A).I(Op.Shr, Reg.B, Reg.B, 8);
        _writer.R(Op.Add, Reg.A, Reg.B).I(Op.Add, Reg.A, Reg.A, 2).Special(Op.Mts, Reg.A, SpecialReg.Epc).R(Op.Ldp, Reg.B, Reg.SP).R(Op.Ldp, Reg.A, Reg.SP).R(Op.Reti);
        _writer.Label("count").Special(Op.Mts, Reg.A, SpecialReg.Scr0).Special(Op.Mfs, Reg.A, SpecialReg.Scr1).I(Op.Add, Reg.A, Reg.A, 1).Special(Op.Mts, Reg.A, SpecialReg.Scr1);
        _writer.Special(Op.Mfs, Reg.A, SpecialReg.Cause).L(Op.Sta, Reg.A, Reg.A, _data + 100).Special(Op.Mfs, Reg.A, SpecialReg.Scr0).R(Op.Reti);
        // A page that is missing comes in for reading only. The first store to it then ends in vector -5.
        foreach ((string name, int right) in new[] { ("missing", 4), ("read_only", 6) })
        {
            _writer.Label(name).Special(Op.Mts, Reg.A, SpecialReg.Scr0).Special(Op.Mfs, Reg.A, SpecialReg.Cause).I(Op.Add, Reg.A, Reg.A, right);
            _writer.Special(Op.Mts, Reg.A, SpecialReg.Cause).Special(Op.Mfs, Reg.A, SpecialReg.Scr0).R(Op.Reti);
        }
        _writer.Label("promote").Special(Op.Mts, Reg.A, SpecialReg.Scr0).Special(Op.Mfs, Reg.A, SpecialReg.Efl).I(Op.Sub, Reg.A, Reg.A, 54);
        _writer.Special(Op.Mts, Reg.A, SpecialReg.Efl).Special(Op.Mfs, Reg.A, SpecialReg.Scr0).R(Op.Reti);
        int here = _writer.Here;
        for (int vector = -18; vector <= 40; vector++)
        {
            if (vector is (>= -5 and <= -1) or (>= -18 and <= -10) or >= 1)
            {
                int start = VectorBase + (9 * vector);
                _writer.At(start).To(vector switch { -1 or -2 => "skip", -3 => "promote", -4 => "missing", -5 => "read_only", _ => "count" }, Op.Jmp, Cond.AL, Form.L);
            }
        }
        _writer.At(here);
    }

    private static int VectorBase
    {
        get
        {
            int low = 0;
            for (int i = 0; i < 6; i++)
            {
                low += T3.GetTrit(Vectors, i) * T3.Pow3(i);
            }
            return Vectors - low;
        }
    }

    private string NewLabel()
    {
        return "l" + _labels++;
    }

    private Cond AnyCondition()
    {
        return (Cond)_random.Next(-4, 5);
    }

    /// <summary>Mostly full words, but often small numbers, where carries, zeros and equal values happen.</summary>
    private int AnyWord()
    {
        return _random.Next(3) == 0 ? _random.Next(-4, 5) : _random.Next(-T3.WordMax, T3.WordMax + 1);
    }

    private T Pick<T>(IReadOnlyList<T> choices)
    {
        return choices[_random.Next(choices.Count)];
    }
}
