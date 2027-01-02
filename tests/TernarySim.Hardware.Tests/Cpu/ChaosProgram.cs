using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Hardware.Tests.Cpu;

/// <summary>
/// A ROM full of random instructions that make no sense together. Jumps land anywhere, traps lead to more rubbish, unused fields
/// hold anything and the stack pointer may point to nowhere. Whatever happens, the gates must agree with the reference.
/// Because the ROM cannot be written, running code never changes by accident.
/// </summary>
public sealed class ChaosProgram
{
    private const int Half = 9841;

    private static readonly Op[] Alu =
    [
        Op.Mov, Op.Add, Op.Sub, Op.Adc, Op.Sbb, Op.Cmp, Op.Neg, Op.Abs, Op.Sgn, Op.And, Op.Or, Op.Xor, Op.Msk, Op.Shl, Op.Shr, Op.Rol, Op.Nti, Op.Pti, Op.Cns, Op.Dot, Op.Daa, Op.Das, Op.Set, Op.Mfs,
    ];

    private static readonly Op[] Slow = [Op.Mul, Op.Mulh, Op.Div, Op.Mod, Op.Mulw, Op.Divm];

    private static readonly Op[] Memory =
    [
        Op.Ld, Op.St, Op.Ldt, Op.Stt, Op.Ld, Op.St, Op.Lda, Op.Sta, Op.Ldta, Op.Stta, Op.Lda, Op.Sta,
        Op.Ldp, Op.Stp, Op.Ldm, Op.Stm, Op.Ldtp, Op.Sttp, Op.Ldtm, Op.Sttm,
    ];

    private static readonly Op[] Jumps = [Op.Jmp, Op.Jmp, Op.Jmp, Op.Call, Op.Call, Op.Ret, Op.Ret, Op.Br3, Op.Djnz, Op.Djnz];
    private static readonly Op[] System = [Op.Sei, Op.Sei, Op.Sei, Op.Sei, Op.Mts, Op.Mts, Op.Reti, Op.Reti, Op.Int, Op.In, Op.Out, Op.In, Op.Out, Op.Hlt, Op.Nop];

    /// <summary>
    /// Data in RAM, two places that fall on the same cache rows, both ends of RAM, both ends of video memory, the ROM and an
    /// address that no memory answers.
    /// </summary>
    private static readonly int[] Places = [40_000, 40_000, 40_000, 40_000 + 729, 40_000 - (3 * 729), 797_161, -797_161, 1594323 - 88573, 1594323 + 88573, ProgramWriter.Rom + 500, 2_391_484, 3_000_000];

    private readonly Random _random;

    public ChaosProgram(int seed)
    {
        _random = new Random(seed);
        ProgramWriter writer = new ProgramWriter(Image, ProgramWriter.Rom - Half);
        while (writer.Here <= ProgramWriter.Rom + Half - 3)
        {
            if (_random.Next(12) == 0 && writer.Here < ProgramWriter.Rom + Half - 20)
            {
                Idiom(writer);
            }
            else
            {
                writer.Put(Next());
            }
        }
        foreach (int place in Places.Where(TestMemory.IsWritable).Distinct())
        {
            for (int i = -60; i <= 60; i++)
            {
                Image[place + i] = TestMemory.IsWritable(place + i) ? _random.Next(-Half, Half + 1) : 0;
            }
        }
    }

    public TestMemory Image { get; } = new TestMemory();

    /// <summary>A processor state from which anything can go on: PC somewhere in the ROM, even in the middle of an instruction.</summary>
    public CpuState AnyState(int configuration, bool largeGuard = false)
    {
        CpuState state = new CpuState
        {
            Pc = CodeAddress(),
            Flags = _random.Next(-4, 5) + (9 * (_random.Next(3) == 0 ? _random.Next(-1, 1) : 1)) + (27 * _random.Next(-1, 2)),
            Epc = CodeAddress(),
            Efl = _random.Next(-40, 41),
            Ivec = ProgramWriter.Rom + (729 * _random.Next(-12, 13)),
            Cfg = configuration + (243 * Pick([0, 1, 1])),
            Cause = _random.Next(-40, 41),
            Scratch0 = AnyWord(),
            Scratch1 = AnyWord(),
        };
        state.BuildGuard(largeGuard);
        // Some pages stand here several times, so they may come into two groups with different rights.
        int turn = T3.GetTrit(state.Cause, 0) + 1;
        foreach (int place in Places)
        {
            int right = _random.Next(-1, 2);
            if (right >= 0)
            {
                int page = T3.Shr(place, 6);
                state.Guard[(state.GuardSets * turn) + state.GuardSetOf(page)] = (729 * page) + right;
                turn = (turn + 1) % 3;
            }
        }
        state.GuardNext = turn - 1;
        state.Frame = _random.Next(-265_720, 265_721);
        for (int i = 0; i < 3 * state.GuardSets; i++)
        {
            // Mostly the frames of the places, each page at its own or at that of another one.
            int place = Places[_random.Next(Places.Length)];
            bool own = state.Guard[i] != CpuState.NoPage && _random.Next(2) == 0;
            state.Frames[i] = T3.Shr(own ? state.Guard[i] : place, 6);
        }
        if (_random.Next(3) == 0)
        {
            // With virtual addresses. The pages of the code are only for reading, so running code still never changes.
            state.Cfg += 729;
            int first = T3.Shr(state.Pc, 6);
            for (int page = first - 1; page <= first + 1; page++)
            {
                int entry = (state.GuardSets * _random.Next(3)) + state.GuardSetOf(page);
                (state.Guard[entry], state.Frames[entry]) = (729 * page, T3.Shr(CodeAddress(), 6));
            }
        }
        state.Halted = state.I > 0 && _random.Next(10) == 0;
        for (int i = 0; i < 9; i++)
        {
            state.Registers[i] = _random.Next(3) == 0 ? AnyWord() : Pointer();
        }
        state.Registers[0] = _random.Next(10) == 0 ? AnyWord() : Pointer();
        return state;
    }

    /// <summary>Short sequences that depend on each other from one instruction to the next, which pure chance seldom writes.</summary>
    private void Idiom(ProgramWriter writer)
    {
        int register = Register();
        int pointer = Register();
        Instruction load = new Instruction(_random.Next(2) == 0 ? Op.Ld : Op.Ldp, Form.R, register, pointer, 0);
        Instruction jump = new Instruction(Pick([Op.Jmp, Op.Jmp, Op.Call]), Form.I, Register(), _random.Next(-4, 5), Distance());
        switch (_random.Next(5))
        {
            case 0:
                writer.Put(load).Put(new Instruction(Pick([Op.Cmp, Op.Add, Op.Sub, Op.And]), Form.R, register, Register(), 0)).Put(jump);
                break;
            case 1:
                writer.Put(load).Put(new Instruction(Pick(Slow), Form.R, Register(), register, 0)).Put(jump);
                break;
            case 2:
                writer.Put(new Instruction(Pick([Op.St, Op.Stt]), Form.R, register, pointer, 0)).Put(load).Put(new Instruction(Op.Stm, Form.R, register, Register(), 0));
                break;
            case 3:
                writer.Put(new Instruction(Op.Cmp, Form.I, Register(), Register(), _random.Next(-4, 5))).Put(jump).Put(jump with { Rs = _random.Next(-4, 5) });
                break;
            default:
                // A loop of a few turns around whatever comes, closed by DJNZ.
                writer.Put(new Instruction(Op.Mov, Form.I, register, 0, _random.Next(1, 6)));
                int top = writer.Here;
                writer.Put(Next()).Put(Next());
                writer.Put(new Instruction(Op.Djnz, Form.I, register, 0, top - (writer.Here + 2)));
                break;
        }
    }

    private Instruction Next()
    {
        int kind = _random.Next(100);
        if (kind < 2)
        {
            Form any = (Form)_random.Next(-1, 2);
            return new Instruction((Op)_random.Next(-40, 41), any, Register(), Register(), any == Form.I ? T3.Lo(AnyWord()) : AnyWord());
        }
        Op op = Pick(kind switch
        {
            < 34 => Alu,
            < 37 => Slow,
            < 66 => Memory,
            < 86 => Jumps,
            _ => System,
        });
        Form[] forms = Enum.GetValues<Form>().Where(InstructionSet.Get(op).Allows).ToArray();
        Form form = Pick(forms);
        int rs = Register();
        if (op is Op.Jmp or Op.Call or Op.Ret && _random.Next(3) == 0)
        {
            rs = 0;
        }
        else if (op == Op.Sei && _random.Next(4) != 0)
        {
            rs = 1;
        }
        else if (op == Op.Mts && rs == (int)SpecialReg.Ivec && _random.Next(20) != 0)
        {
            // A wild vector base makes every trap end in empty memory, and then nothing else happens any more.
            rs = (int)SpecialReg.Cfg;
        }
        if (op == Op.Mts && _random.Next(3) == 0)
        {
            rs = (int)SpecialReg.Flags;
        }
        int imm = op switch
        {
            Op.Br3 => T3.Join(Distance(), Distance()),
            Op.Jmp or Op.Call or Op.Djnz => Distance(),
            Op.Int => _random.Next(3) == 0 ? AnyWord() : _random.Next(1, 41),
            Op.Ld or Op.St or Op.Ldt or Op.Stt => _random.Next(-9, 10),
            Op.In or Op.Out => _random.Next(-200, 200),
            Op.Lda or Op.Sta or Op.Ldta or Op.Stta => Pointer(),
            Op.Mov when _random.Next(2) == 0 => form == Form.L ? Pointer() : _random.Next(-3, 4),
            _ => AnyWord(),
        };
        if (form == Form.I)
        {
            imm = T3.Lo(imm);
        }
        return new Instruction(op, form, Register(), rs, imm);
    }

    /// <summary>Mostly forward, so that the program does not get caught in small circles all the time.</summary>
    private int Distance()
    {
        return _random.Next(3) == 0 ? _random.Next(-25, 0) : _random.Next(0, 30);
    }

    private int CodeAddress()
    {
        return ProgramWriter.Rom + _random.Next(-Half, Half + 1);
    }

    private int Pointer()
    {
        return _random.Next(12) == 0 ? CodeAddress() : Pick(Places) + _random.Next(-12, 13);
    }

    private int AnyWord()
    {
        return _random.Next(2) == 0 ? _random.Next(-4, 5) : _random.Next(-T3.WordMax, T3.WordMax + 1);
    }

    private int Register()
    {
        return _random.Next(-4, 5);
    }

    private T Pick<T>(T[] choices)
    {
        return choices[_random.Next(choices.Length)];
    }
}
