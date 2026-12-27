using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Hardware.Tests.Cpu;

/// <summary>Writes instructions into a test memory, with labels.</summary>
public sealed class ProgramWriter
{
    public const int Rom = -1594323;

    private readonly TestMemory _memory;
    private readonly Dictionary<string, int> _labels = new Dictionary<string, int>();
    private readonly List<(int Field, int Next, string Label, int Trytes, bool Absolute)> _fixups = new();

    public ProgramWriter(TestMemory memory, int origin = Rom)
    {
        _memory = memory;
        Here = origin;
    }

    public int Here { get; private set; }

    public ProgramWriter At(int address)
    {
        Here = address;
        return this;
    }

    public ProgramWriter Label(string name)
    {
        _labels.Add(name, Here);
        return this;
    }

    public ProgramWriter Put(Instruction instruction)
    {
        short[] trytes = new short[3];
        int length = instruction.Encode(trytes);
        for (int i = 0; i < length; i++)
        {
            _memory[Here + i] = trytes[i];
        }
        Here += length;
        return this;
    }

    public ProgramWriter R(Op op, Reg rd = Reg.A, Reg rs = Reg.A)
    {
        return Put(new Instruction(op, Form.R, (int)rd, (int)rs, 0));
    }

    public ProgramWriter I(Op op, Reg rd, Reg rs, int imm)
    {
        return Put(new Instruction(op, Form.I, (int)rd, (int)rs, imm));
    }

    public ProgramWriter L(Op op, Reg rd, Reg rs, int imm)
    {
        return Put(new Instruction(op, Form.L, (int)rd, (int)rs, imm));
    }

    public ProgramWriter Mov(Reg rd, int value)
    {
        return Math.Abs(value) <= T3.TryteMax ? I(Op.Mov, rd, Reg.A, value) : L(Op.Mov, rd, Reg.A, value);
    }

    public ProgramWriter MovAddress(Reg rd, string label)
    {
        L(Op.Mov, rd, Reg.A, 0);
        _fixups.Add((Here - 2, 0, label, 2, true));
        return this;
    }

    public ProgramWriter Special(Op op, Reg register, SpecialReg special)
    {
        return R(op, register, (Reg)(int)special);
    }

    /// <summary>JMP, CALL or DJNZ to a label. For DJNZ the register goes into rd.</summary>
    public ProgramWriter To(string label, Op op = Op.Jmp, Cond cond = Cond.AL, Form form = Form.I, Reg rd = Reg.A)
    {
        Put(new Instruction(op, form, (int)rd, (int)cond, 0));
        int trytes = form == Form.I ? 1 : 2;
        _fixups.Add((Here - trytes, Here, label, trytes, false));
        return this;
    }

    public ProgramWriter Br3(string less, string greater)
    {
        Put(new Instruction(Op.Br3, Form.L, 0, 0, 0));
        _fixups.Add((Here - 2, Here, less, 1, false));
        _fixups.Add((Here - 1, Here, greater, 1, false));
        return this;
    }

    public ProgramWriter Halt()
    {
        return R(Op.Hlt);
    }

    public int AddressOf(string label)
    {
        return _labels[label];
    }

    public void Finish()
    {
        foreach ((int field, int next, string label, int trytes, bool absolute) in _fixups)
        {
            int value = absolute ? _labels[label] : _labels[label] - next;
            _memory[field] = T3.Lo(value);
            if (trytes == 2)
            {
                _memory[field + 1] = T3.Hi(value);
            }
            else if (Math.Abs(value) > T3.TryteMax)
            {
                throw new InvalidOperationException($"{label} is too far away.");
            }
        }
    }
}
