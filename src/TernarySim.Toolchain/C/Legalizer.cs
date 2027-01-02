using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Toolchain.C;

/// <summary>
/// Phase 7: bends the linear form to what the machine can do. Two-register arithmetic overwrites its first operand,
/// stores need their value in a register, and calls and traps use fixed registers.
/// </summary>
internal sealed class Legalizer
{
    private readonly IrFunction _function;
    private readonly bool _shareConstants;
    private readonly Dictionary<Operand, int> _constants = [];
    private List<Ins> _code = [];
    private Ins _current = new();

    private Legalizer(IrFunction function, bool optimize)
    {
        _function = function;
        _shareConstants = optimize;
    }

    public static void Run(IrFunction function, Block?[] index, bool optimize)
    {
        ulong[]?[] liveOut = Flow.LiveOut(function, index);
        Legalizer legalizer = new(function, optimize);
        foreach (Block block in function.Blocks)
        {
            legalizer.SwapOperands(block, liveOut[block.Id]!);
            legalizer.Block(block);
        }
    }

    public static bool Commutes(IrOp op)
    {
        return op is IrOp.Add or IrOp.Mul or IrOp.MulHigh or IrOp.And or IrOp.Or or IrOp.Xor or IrOp.Mask or IrOp.Consensus or IrOp.Dot;
    }

    public static Cond Mirror(Cond cond)
    {
        return cond switch
        {
            Cond.LT => Cond.GT,
            Cond.GT => Cond.LT,
            Cond.LE => Cond.GE,
            Cond.GE => Cond.LE,
            _ => cond,
        };
    }

    /// <summary>
    /// a + b overwrites a. When a is still wanted afterwards and b is not, computing b + a saves a copy. When neither is
    /// wanted and b is the result of a call, it is already in A, where the sum is likely to be needed too.
    /// </summary>
    private void SwapOperands(Block block, ulong[] liveOut)
    {
        ulong[] live = (ulong[])liveOut.Clone();
        Span<int> uses = stackalloc int[8];
        Dictionary<int, int> results = [];
        for (int i = 0; i < block.Code.Count; i++)
        {
            if (block.Code[i] is { Op: IrOp.Call or IrOp.SystemCall, D: >= 0 } call)
            {
                results[call.D] = i;
            }
        }
        for (int i = block.Code.Count - 1; i >= 0; i--)
        {
            Ins ins = block.Code[i];
            if (ins.D >= 0)
            {
                Bits.Remove(live, ins.D);
            }
            if (ins.A.IsReg && ins.B.IsReg && Commutes(ins.Op) && ins.D != ins.A.Id
                && (ins.D == ins.B.Id || (!Bits.Has(live, ins.B.Id)
                    && (Bits.Has(live, ins.A.Id) || (results.GetValueOrDefault(ins.B.Id, -1) > results.GetValueOrDefault(ins.A.Id, -1))))))
            {
                (ins.A, ins.B) = (ins.B, ins.A);
            }
            int count = Flow.Uses(ins, uses);
            for (int k = 0; k < count; k++)
            {
                Bits.Add(live, uses[k]);
            }
        }
    }

    private void Add(Ins ins)
    {
        ins.Line = _current.Line;
        ins.File = _current.File;
        _code.Add(ins);
    }

    private void Move(int to, Operand from)
    {
        Add(new Ins { Op = IrOp.Mov, D = to, A = from });
    }

    private Operand InRegister(Operand value)
    {
        if (value.IsReg)
        {
            return value;
        }
        if (_shareConstants && _constants.TryGetValue(value, out int known))
        {
            return Operand.Reg(known);
        }
        int register = _function.NewRegister();
        Move(register, value);
        if (_shareConstants)
        {
            _constants[value] = register;
        }
        return Operand.Reg(register);
    }

    /// <summary>Registers, constants and link-time addresses can be the second operand; stack addresses cannot.</summary>
    private Operand Second(Operand value)
    {
        return value.Kind == OperandKind.Slot ? InRegister(value) : value;
    }

    private void Block(Block block)
    {
        _constants.Clear();
        List<Ins> old = [.. block.Code];
        _code = block.Code;
        _code.Clear();
        Mark[]? waiting = null;
        foreach (Ins ins in old)
        {
            _current = ins;
            (Mark[]? before, Mark[]? after, int[]? makes, int result, int first) = (Marks.Join(waiting, ins.Before), ins.After, ins.Makes, ins.D, _code.Count);
            (ins.Before, ins.After, ins.Makes) = (null, null, null);
            Instruction(ins);
            waiting = Marks.Spread(_code, first, before, after, makes, result);
        }
    }

    private void Instruction(Ins ins)
    {
        switch (ins.Op)
        {
            case IrOp.Nop:
                return;
            case IrOp.Mov:
                if (ins.A.IsReg && ins.A.Id == ins.D)
                {
                    return;
                }
                break;
            case >= IrOp.Add and <= IrOp.Shr:
                Arithmetic(ins);
                return;
            case >= IrOp.Neg and <= IrOp.Pti:
                ins.A = InRegister(ins.A);
                break;
            case IrOp.Set:
            case IrOp.Branch:
                if (!ins.A.IsReg && ins.B.IsReg)
                {
                    (ins.A, ins.B) = (ins.B, ins.A);
                    ins.Cond = Mirror(ins.Cond);
                }
                ins.A = InRegister(ins.A);
                ins.B = Second(ins.B);
                break;
            case IrOp.Branch3:
                if (!ins.A.IsReg && ins.B.IsReg)
                {
                    (ins.A, ins.B) = (ins.B, ins.A);
                    (ins.T1, ins.T3) = (ins.T3, ins.T1);
                }
                ins.A = InRegister(ins.A);
                ins.B = Second(ins.B);
                break;
            case IrOp.Compare3:
                ins.A = InRegister(ins.A);
                ins.B = Second(ins.B);
                break;
            case IrOp.Store:
            case IrOp.StoreStep:
            case IrOp.StoreBack:
            case IrOp.Push:
                ins.C = InRegister(ins.C);
                break;
            case IrOp.PortOut:
                ins.A = Port(ins.A);
                ins.C = InRegister(ins.C);
                break;
            case IrOp.PortIn:
                ins.A = Port(ins.A);
                break;
            case IrOp.Check:
                ins.A = InRegister(ins.A);
                break;
            case IrOp.Swap:
            {
                // The register that gives the new word gets the old one.
                Operand place = ins.A.Kind == OperandKind.Slot ? ins.A : InRegister(ins.A);
                int both = place.IsReg && place.Id == ins.D ? _function.NewRegister() : ins.D;
                Move(both, ins.C);
                Add(new Ins { Op = IrOp.Swap, D = both, A = place, B = ins.B, C = Operand.Reg(both), Size = 2 });
                if (both != ins.D)
                {
                    Move(ins.D, Operand.Reg(both));
                }
                return;
            }
            case IrOp.Call:
            {
                if (ins.A.Kind != OperandKind.Label)
                {
                    ins.A = InRegister(ins.A);
                }
                int result = ins.D;
                ins.D = -1;
                Add(ins);
                _constants.Clear();
                if (result >= 0)
                {
                    Move(result, Operand.Reg(Machine.A));
                }
                return;
            }
            case IrOp.SystemCall:
            {
                Operand[] arguments = ins.Arguments!;
                for (int i = arguments.Length - 1; i >= 0; i--)
                {
                    Move(Machine.A + i, arguments[i]);
                    arguments[i] = Operand.Reg(Machine.A + i);
                }
                int result = ins.D;
                ins.D = -1;
                Add(ins);
                if (result >= 0)
                {
                    Move(result, Operand.Reg(Machine.A));
                }
                return;
            }
            case IrOp.Assembly:
                _constants.Clear();
                break;
            case IrOp.Return:
                if (!ins.A.IsNone)
                {
                    Move(Machine.A, ins.A);
                    ins.A = Operand.Reg(Machine.A);
                }
                break;
        }
        Add(ins);
    }

    private Operand Port(Operand port)
    {
        return port.IsConst && Math.Abs(port.Value) <= T3.TryteMax ? port : InRegister(port);
    }

    private void Arithmetic(Ins ins)
    {
        if (!ins.A.IsReg && ins.B.IsReg && Commutes(ins.Op))
        {
            (ins.A, ins.B) = (ins.B, ins.A);
        }
        ins.B = Second(ins.B);
        if (ins.B.Kind == OperandKind.Label && ins.Op is IrOp.Shl or IrOp.Shr)
        {
            ins.B = InRegister(ins.B);
        }
        if (!ins.B.IsReg)
        {
            // rd = rs op constant has room for three operands.
            ins.A = InRegister(ins.A);
            Add(ins);
            return;
        }
        if (ins.A.IsReg && ins.A.Id == ins.D)
        {
            Add(ins);
            return;
        }
        int target = ins.D == ins.B.Id ? _function.NewRegister() : ins.D;
        Move(target, ins.A);
        Add(new Ins { Op = ins.Op, D = target, A = Operand.Reg(target), B = ins.B });
        if (target != ins.D)
        {
            Move(ins.D, Operand.Reg(target));
        }
    }
}
