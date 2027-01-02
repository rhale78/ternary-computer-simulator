using System.Text;
using TernarySim.Isa;

namespace TernarySim.Toolchain.C;

internal enum LineKind : byte
{
    Instruction,
    Label,
    Verbatim,
    Comment,
}

/// <summary>One line of the assembly output while it can still be improved.</summary>
internal sealed class CodeLine
{
    public LineKind Kind;
    public Op Op;
    public Cond Cond;
    public Reg Rd;
    public Reg Rs;

    /// <summary>The last operand is the constant Imm (plus the address of Symbol, if there is one).</summary>
    public bool HasImm;
    public int Imm;
    public string? Symbol;

    /// <summary>Label numbers for jumps; the number of a label line.</summary>
    public int Target = -1;
    public int Target2 = -1;

    /// <summary>A memory access that must stay exactly as it is.</summary>
    public bool Volatile;

    public string? Text;
    public int Line;
    public string File = "";

    /// <summary>For the debugger, see <see cref="Mark"/>: what happens to variables before and right behind this instruction.</summary>
    public Mark[]? Before;
    public Mark[]? After;

    /// <summary>Numbers of the assignments whose value the result is, and those whose value the stepping pointer is.</summary>
    public int[]? Makes;
    public int[]? Moves;

    public bool IsJump => Kind == LineKind.Instruction && Op == Op.Jmp;
}

/// <summary>Phase 9: instructions with real registers to T18 instructions, the stack frame, and the text.</summary>
internal sealed class CodeEmitter
{
    // A three-way branch has room for one tryte per target. Functions that may be longer than this use two jumps instead.
    private const int ShortFunction = 9000;

    private readonly IrFunction _function;
    private readonly bool _optimize;
    private readonly bool _savesX;
    private readonly bool _savesY;
    private readonly List<CodeLine> _lines = [];
    /// <summary>Less than a page of 729 trytes, because the next call writes a little below SP.</summary>
    private const int StackStep = 720;

    private bool _hasFrame;
    private int _frameSize;
    private int _exitLabel;
    private bool _exitUsed;
    private bool _farBranches;
    private Ins _current = new();

    /// <summary>The ends of the program that index checks jump to. They stand behind the function.</summary>
    private readonly List<(Reg Index, IndexCheck Check, string File)> _wayOut = [];

    /// <summary>Marks that wait for the next line.</summary>
    private Mark[]? _waiting;

    private CodeEmitter(IrFunction function, (bool X, bool Y) saved, bool optimize)
    {
        _function = function;
        _optimize = optimize;
        (_savesX, _savesY) = saved;
    }

    public static List<CodeLine> Run(IrFunction function, (bool X, bool Y) saved, bool optimize)
    {
        CodeEmitter emitter = new(function, saved, optimize);
        emitter.Emit();
        return emitter._lines;
    }

    // ---- frame ----

    private void LayOutFrame()
    {
        bool calls = false;
        int size = 0;
        foreach (Block block in _function.Blocks)
        {
            foreach (Ins ins in block.Code)
            {
                size += LongestForm(ins);
                calls |= ins.Op is IrOp.Call or IrOp.Push;
                foreach (Operand operand in (ReadOnlySpan<Operand>)[ins.A, ins.B, ins.C])
                {
                    if (operand.Kind == OperandKind.Slot)
                    {
                        _function.Slots[operand.Id].Used = true;
                    }
                }
            }
        }
        _farBranches = size > ShortFunction;
        _hasFrame = !_optimize || calls || _function.HasAssembly || _function.TakesVariableArguments
            || _function.Slots.Exists(slot => slot.Used && slot.Argument < 0);
        int saved = (_savesX ? 2 : 0) + (_savesY ? 2 : 0);
        int offset = -saved;
        // Small things first: they stay within easy reach of FP.
        foreach (Slot slot in _function.Slots.Where(slot => slot is { Used: true, Argument: < 0 }).OrderBy(slot => slot.Size))
        {
            offset -= slot.Size;
            slot.Offset = offset;
        }
        _frameSize = -offset - saved;
        foreach (Slot slot in _function.Slots)
        {
            if (slot.Argument >= 0)
            {
                // Without a frame the arguments are found from SP, above the saved registers and the return address.
                slot.Offset = (_hasFrame ? 4 : 2 + saved) + (2 * slot.Argument);
            }
        }
    }

    /// <summary>The most trytes an instruction can turn into.</summary>
    private static int LongestForm(Ins ins)
    {
        return ins.Op switch
        {
            IrOp.Mov or IrOp.Neg or IrOp.Abs or IrOp.Sign or IrOp.Nti or IrOp.Pti when ins.A.IsReg => 1,
            IrOp.LoadStep or IrOp.LoadBack or IrOp.StoreStep or IrOp.StoreBack or IrOp.Push or IrOp.DivideBoth => 1,
            IrOp.Set => 4,
            IrOp.Compare3 => 6,
            IrOp.Call => 6,
            IrOp.TailCall => 12,
            IrOp.Branch or IrOp.Branch3 => 9,
            IrOp.CountDown => 6,
            // The comparisons, and the way out behind the function.
            IrOp.Check => 24,
            // Assembly text may hold data too; .space and friends in the middle of a function are not worth guessing at.
            IrOp.Assembly => 9 * (1 + ins.Text!.AsSpan().Count('\n')),
            _ => 3,
        };
    }

    private CodeLine Add(Op op, Reg rd = 0, Reg rs = 0)
    {
        CodeLine line = new() { Op = op, Rd = rd, Rs = rs, Volatile = _current.Volatile, Line = _current.Line, File = _current.File };
        _lines.Add(line);
        return line;
    }

    private CodeLine AddImm(Op op, Reg rd, Reg rs, int imm, string? symbol = null)
    {
        CodeLine line = Add(op, rd, rs);
        line.HasImm = true;
        line.Imm = imm;
        line.Symbol = symbol;
        return line;
    }

    private void Prologue()
    {
        if (_hasFrame)
        {
            Add(Op.Stm, Reg.FP, Reg.SP);
            Add(Op.Mov, Reg.FP, Reg.SP);
        }
        if (_savesX)
        {
            Add(Op.Stm, Reg.X, Reg.SP);
        }
        if (_savesY)
        {
            Add(Op.Stm, Reg.Y, Reg.SP);
        }
        if (_frameSize > 0)
        {
            AddImm(Op.Sub, Reg.SP, Reg.SP, _frameSize);
        }
        // Large variables could jump over the page below the stack, where nobody lives. Touch every page on the way.
        for (int down = StackStep; down < _frameSize; down += StackStep)
        {
            AddImm(Op.St, Reg.FP, Reg.FP, -down).Volatile = true;
        }
    }

    private void Epilogue()
    {
        LeaveFrame();
        Add(Op.Ret);
    }

    private void LeaveFrame()
    {
        if (_frameSize > 0 || _function.HasAssembly)
        {
            if (_savesY)
            {
                AddImm(Op.Ld, Reg.Y, Reg.FP, _savesX ? -4 : -2);
            }
            if (_savesX)
            {
                AddImm(Op.Ld, Reg.X, Reg.FP, -2);
            }
            Add(Op.Mov, Reg.SP, Reg.FP);
        }
        else
        {
            if (_savesY)
            {
                Add(Op.Ldp, Reg.Y, Reg.SP);
            }
            if (_savesX)
            {
                Add(Op.Ldp, Reg.X, Reg.SP);
            }
        }
        if (_hasFrame)
        {
            Add(Op.Ldp, Reg.FP, Reg.SP);
        }
    }

    private bool ShortEpilogue => !_hasFrame && !_savesX && !_savesY;

    // ---- instructions ----

    private void Emit()
    {
        LayOutFrame();
        _exitLabel = _function.Blocks.Max(block => block.Id) + 1;
        _current = new Ins { Line = _function.Line, File = _function.File };
        Prologue();
        for (int i = 0; i < _function.Blocks.Count; i++)
        {
            Block block = _function.Blocks[i];
            int next = i + 1 < _function.Blocks.Count ? _function.Blocks[i + 1].Id : _exitLabel;
            // Marks before a label belong to the way that falls into it, not to the jumps.
            _lines.Add(new CodeLine { Kind = LineKind.Label, Target = block.Id, Before = _waiting });
            _waiting = null;
            foreach (Ins ins in block.Code)
            {
                _current = ins;
                int first = _lines.Count;
                Instruction(ins, next);
                HandOverMarks(ins, first);
            }
        }
        bool fallsOut = _function.Blocks[^1].End.Op == IrOp.Return && !ShortEpilogue;
        if (_exitUsed || fallsOut)
        {
            _lines.Add(new CodeLine { Kind = LineKind.Label, Target = _exitLabel, Before = _waiting });
            _current = new Ins { Line = _function.EndLine, File = _function.File };
            Epilogue();
        }
        WaysOut();
    }

    /// <summary>First the index, because its register may be A or B. The helper of the file goes on, see <see cref="AssemblyWriter"/>.</summary>
    private void WaysOut()
    {
        for (int i = 0; i < _wayOut.Count; i++)
        {
            (Reg index, IndexCheck check, string file) = _wayOut[i];
            _current = new Ins { Line = check.Line, File = file };
            _lines.Add(new CodeLine { Kind = LineKind.Label, Target = _exitLabel + 1 + i });
            Add(Op.Stm, index, Reg.SP);
            AddImm(Op.Mov, Reg.A, 0, check.Count);
            AddImm(Op.Mov, Reg.B, 0, check.Line);
            AddImm(Op.Call, 0, 0, 0, check.Helper);
        }
    }

    private void HandOverMarks(Ins ins, int first)
    {
        _waiting = Marks.Join(_waiting, ins.Before);
        if (first == _lines.Count)
        {
            _waiting = Marks.Join(_waiting, ins.After);
            return;
        }
        _lines[first].Before = _waiting;
        _waiting = null;
        for (int i = first; i < _lines.Count && ins.After is not null; i++)
        {
            // Every jump of a branch is a way out of it.
            if (i == _lines.Count - 1 || _lines[i].Target >= 0)
            {
                _lines[i].After = ins.After;
            }
        }
        // The last line that writes the result leaves it complete; the results of calls are taken over by a copy.
        if (ins.Makes is not null)
        {
            int last = ins.D < 0 ? -1 : _lines.FindLastIndex(line => line.Kind == LineKind.Instruction && Peephole.Written(line).Contains(RegOf(ins.D)));
            if (last >= first)
            {
                _lines[last].Makes = ins.Makes;
            }
            else
            {
                _lines[first].Before = Marks.Join(_lines[first].Before, Marks.Forget(ins.Makes));
            }
        }
        _lines[first].Moves = Flow.Steps(ins) ? ins.Moves : null;
    }

    internal static Reg RegOf(int register)
    {
        return register switch
        {
            Machine.X => Reg.X,
            Machine.Y => Reg.Y,
            _ => (Reg)register,
        };
    }

    private static Reg RegOf(Operand operand)
    {
        return operand.IsReg ? RegOf(operand.Id) : throw new InvalidOperationException($"A register was expected, not {operand}.");
    }

    private static Op OpOf(IrOp op)
    {
        return op switch
        {
            IrOp.Add => Op.Add,
            IrOp.Sub => Op.Sub,
            IrOp.Mul => Op.Mul,
            IrOp.MulHigh => Op.Mulh,
            IrOp.Div => Op.Div,
            IrOp.Mod => Op.Mod,
            IrOp.And => Op.And,
            IrOp.Or => Op.Or,
            IrOp.Xor => Op.Xor,
            IrOp.Mask => Op.Msk,
            IrOp.Consensus => Op.Cns,
            IrOp.Dot => Op.Dot,
            IrOp.Shl => Op.Shl,
            IrOp.Shr => Op.Shr,
            IrOp.Neg => Op.Neg,
            IrOp.Abs => Op.Abs,
            IrOp.Sign => Op.Sgn,
            IrOp.Nti => Op.Nti,
            IrOp.Pti => Op.Pti,
            _ => throw new ArgumentOutOfRangeException(nameof(op), op, "Not an ALU operation."),
        };
    }

    private void Instruction(Ins ins, int next)
    {
        switch (ins.Op)
        {
            case IrOp.Mov:
                Move(RegOf(ins.D), ins.A);
                break;
            case >= IrOp.Add and <= IrOp.Shr:
                Arithmetic(ins);
                break;
            case >= IrOp.Neg and <= IrOp.Pti:
                Add(OpOf(ins.Op), RegOf(ins.D), RegOf(ins.A));
                break;
            case IrOp.Set:
                Compare(ins.A, ins.B);
                Add(Op.Set, RegOf(ins.D)).Cond = ins.Cond;
                break;
            case IrOp.Compare3:
                if (ins.B.Is(0))
                {
                    Add(Op.Sgn, RegOf(ins.D), RegOf(ins.A));
                    break;
                }
                // The S flag is the lowest trit of FLAGS, and it is right even when A - B does not fit a word.
                Compare(ins.A, ins.B);
                Add(Op.Mfs, RegOf(ins.D), (Reg)SpecialReg.Flags);
                AddImm(Op.Msk, RegOf(ins.D), RegOf(ins.D), 1);
                break;
            case IrOp.Load:
                Memory(ins.Size == 1 ? Op.Ldt : Op.Ld, ins.Size == 1 ? Op.Ldta : Op.Lda, RegOf(ins.D), ins.A, ins.B);
                break;
            case IrOp.Store:
                Memory(ins.Size == 1 ? Op.Stt : Op.St, ins.Size == 1 ? Op.Stta : Op.Sta, RegOf(ins.C), ins.A, ins.B);
                break;
            case IrOp.Swap:
                // The legalizer never leaves an absolute address here: SWP has no form for one.
                Memory(Op.Swp, Op.Swp, RegOf(ins.D), ins.A, ins.B);
                break;
            case IrOp.DivideBoth:
                if (ins.B.Id != ins.D)
                {
                    throw new InvalidOperationException("DIVM leaves the quotient where the divisor was.");
                }
                Add(Op.Divm, RegOf(ins.D), RegOf(ins.A));
                break;
            case IrOp.LoadStep:
                Add(ins.Size == 1 ? Op.Ldtp : Op.Ldp, RegOf(ins.D), RegOf(ins.A));
                break;
            case IrOp.LoadBack:
                Add(ins.Size == 1 ? Op.Ldtm : Op.Ldm, RegOf(ins.D), RegOf(ins.A));
                break;
            case IrOp.StoreStep:
                Add(ins.Size == 1 ? Op.Sttp : Op.Stp, RegOf(ins.C), RegOf(ins.A));
                break;
            case IrOp.StoreBack:
                Add(ins.Size == 1 ? Op.Sttm : Op.Stm, RegOf(ins.C), RegOf(ins.A));
                break;
            case IrOp.Push:
                Add(Op.Stm, RegOf(ins.C), Reg.SP);
                break;
            case IrOp.Call:
                if (ins.A.Kind == OperandKind.Label)
                {
                    AddImm(Op.Call, 0, 0, ins.A.Value, ins.A.Name);
                }
                else
                {
                    Add(Op.Call, RegOf(ins.A));
                }
                if (ins.Size > 0)
                {
                    AddImm(Op.Add, Reg.SP, Reg.SP, 2 * ins.Size);
                }
                break;
            case IrOp.SystemCall:
                AddImm(Op.Int, 0, 0, 33);
                break;
            case IrOp.PortIn:
                if (ins.A.IsReg)
                {
                    Add(Op.In, RegOf(ins.D), RegOf(ins.A));
                }
                else
                {
                    AddImm(Op.In, RegOf(ins.D), 0, ins.A.Value);
                }
                break;
            case IrOp.PortOut:
                if (ins.A.IsReg)
                {
                    Add(Op.Out, RegOf(ins.C), RegOf(ins.A));
                }
                else
                {
                    AddImm(Op.Out, RegOf(ins.C), 0, ins.A.Value);
                }
                break;
            case IrOp.Check:
            {
                // Neither jump is taken as long as all is well, and that is what the processor expects of jumps downwards.
                (Reg index, IndexCheck check) = (RegOf(ins.A), ins.Check!);
                int found = _wayOut.FindIndex(item => item.Index == index && item.Check == check);
                if (found < 0)
                {
                    found = _wayOut.Count;
                    _wayOut.Add((index, check, ins.File));
                }
                Compare(ins.A, Operand.Zero);
                Jump(Cond.LT, _exitLabel + 1 + found, next);
                Compare(ins.A, ins.B);
                Jump(Cond.GE, _exitLabel + 1 + found, next);
                break;
            }
            case IrOp.Assembly:
                _lines.Add(new CodeLine { Kind = LineKind.Verbatim, Text = ins.Text, Line = ins.Line, File = ins.File });
                break;
            case IrOp.Jump:
                Jump(Cond.AL, ins.T1, next);
                break;
            case IrOp.Branch:
                Branch(ins, next);
                break;
            case IrOp.Branch3:
                Branch3(ins, next);
                break;
            case IrOp.CountDown:
                Add(Op.Djnz, RegOf(ins.D)).Target = ins.T1;
                Jump(Cond.AL, ins.T2, next);
                break;
            case IrOp.JumpTable:
                Add(Op.Jmp, RegOf(ins.A));
                break;
            case IrOp.TailCall:
                LeaveFrame();
                AddImm(Op.Jmp, 0, 0, ins.A.Value, ins.A.Name);
                break;
            case IrOp.Return:
                if (ShortEpilogue)
                {
                    Add(Op.Ret);
                }
                else if (next != _exitLabel)
                {
                    _exitUsed = true;
                    Add(Op.Jmp).Target = _exitLabel;
                }
                break;
            default:
                throw new InvalidOperationException($"No code for {ins}.");
        }
    }

    private void Move(Reg to, Operand from)
    {
        switch (from.Kind)
        {
            case OperandKind.Reg:
                Add(Op.Mov, to, RegOf(from.Id));
                break;
            case OperandKind.Slot:
                AddImm(Op.Add, to, FrameBase, _function.Slots[from.Id].Offset + from.Value);
                break;
            default:
                AddImm(Op.Mov, to, 0, from.Value, from.Name);
                break;
        }
    }

    private Reg FrameBase => _hasFrame ? Reg.FP : Reg.SP;

    private void Arithmetic(Ins ins)
    {
        Op op = OpOf(ins.Op);
        Reg d = RegOf(ins.D);
        if (ins.B.IsReg)
        {
            if (ins.D != ins.A.Id)
            {
                throw new InvalidOperationException($"Two-operand form expected in {ins}.");
            }
            Add(op, d, RegOf(ins.B));
            return;
        }
        int value = ins.B.Value;
        if (ins.B.IsConst && value < 0 && op is Op.Add or Op.Sub)
        {
            // Subtracting 5 reads better than adding -5.
            op = op == Op.Add ? Op.Sub : Op.Add;
            value = -value;
        }
        AddImm(op, d, RegOf(ins.A), value, ins.B.Name);
    }

    private void Memory(Op op, Op absolute, Reg register, Operand a, Operand b)
    {
        switch (a.Kind)
        {
            case OperandKind.Reg when b.Is(0):
                Add(op, register, RegOf(a));
                break;
            case OperandKind.Reg:
                AddImm(op, register, RegOf(a), b.Value, b.Name);
                break;
            case OperandKind.Slot:
                AddImm(op, register, FrameBase, _function.Slots[a.Id].Offset + a.Value);
                break;
            default:
                AddImm(absolute, register, 0, a.Value, a.Name);
                break;
        }
    }

    private void Compare(Operand a, Operand b)
    {
        Reg left = RegOf(a);
        if (b.Is(0))
        {
            Add(Op.And, left, left);
        }
        else if (b.IsReg)
        {
            Add(Op.Cmp, left, RegOf(b.Id));
        }
        else
        {
            AddImm(Op.Cmp, 0, left, b.Value, b.Name);
        }
    }

    private void Jump(Cond cond, int target, int next)
    {
        if (cond == Cond.AL && target == next && target != _exitLabel)
        {
            return;
        }
        CodeLine line = Add(Op.Jmp);
        line.Cond = cond;
        line.Target = target;
    }

    public static Cond Opposite(Cond cond)
    {
        // The high trit of a condition says "equals" or "differs", so changing the sign of that trit inverts it.
        return cond switch
        {
            Cond.LT => Cond.GE,
            Cond.GE => Cond.LT,
            Cond.EQ => Cond.NE,
            Cond.NE => Cond.EQ,
            Cond.GT => Cond.LE,
            Cond.LE => Cond.GT,
            Cond.CS => Cond.CC,
            Cond.CC => Cond.CS,
            _ => throw new ArgumentOutOfRangeException(nameof(cond), cond, "Always has no opposite."),
        };
    }

    private void Branch(Ins ins, int next)
    {
        Compare(ins.A, ins.B);
        if (ins.T1 == next)
        {
            Jump(Opposite(ins.Cond), ins.T2, next);
            return;
        }
        Jump(ins.Cond, ins.T1, next);
        Jump(Cond.AL, ins.T2, next);
    }

    private void Branch3(Ins ins, int next)
    {
        Compare(ins.A, ins.B);
        (int negative, int zero, int positive) = (ins.T1, ins.T2, ins.T3);
        if (negative == zero || zero == positive || negative == positive)
        {
            (Cond cond, int yes, int no) = negative == zero ? (Cond.GT, positive, zero)
                : zero == positive ? (Cond.LT, negative, zero)
                : (Cond.EQ, zero, positive);
            if (yes == next)
            {
                Jump(Opposite(cond), no, next);
                return;
            }
            Jump(cond, yes, next);
            Jump(Cond.AL, no, next);
            return;
        }
        if (negative == next)
        {
            Jump(Cond.EQ, zero, next);
            Jump(Cond.GT, positive, next);
            return;
        }
        if (positive == next)
        {
            Jump(Cond.EQ, zero, next);
            Jump(Cond.LT, negative, next);
            return;
        }
        if (_farBranches)
        {
            Jump(Cond.LT, negative, next);
            Jump(Cond.GT, positive, next);
        }
        else
        {
            CodeLine line = Add(Op.Br3);
            line.Target = negative;
            line.Target2 = positive;
        }
        Jump(Cond.AL, zero, next);
    }
}

/// <summary>Writes instructions the way a person would.</summary>
internal static class CodePrinter
{
    private static readonly HashSet<string> SpecialNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "A", "B", "C", "D", "E", "X", "Y", "FP", "SP", "FLAGS", "EPC", "EFL", "IVEC", "CFG", "CYC", "CAUSE", "SCR0", "SCR1", "lo", "hi",
    };

    /// <summary>A C name used as an operand; names that look like registers need an @.</summary>
    public static string Name(string symbol)
    {
        return SpecialNames.Contains(symbol) ? "@" + symbol : symbol;
    }

    public static string Address(string? symbol, int offset)
    {
        if (symbol is null)
        {
            return offset.ToString();
        }
        return offset == 0 ? Name(symbol) : offset > 0 ? $"{Name(symbol)}+{offset}" : $"{Name(symbol)}{offset}";
    }

    public static void Print(CodeLine line, StringBuilder text)
    {
        switch (line.Kind)
        {
            case LineKind.Label:
                text.Append(".L").Append(line.Target).Append(":\n");
                return;
            case LineKind.Comment:
                text.Append("        ; ").Append(line.Text).Append('\n');
                return;
            case LineKind.Verbatim:
                foreach (string part in line.Text!.Split('\n'))
                {
                    string trimmed = part.TrimEnd('\r', ' ', '\t');
                    if (trimmed.Length == 0)
                    {
                        continue;
                    }
                    bool isLabel = trimmed.TrimStart().Split(' ', ';')[0].EndsWith(':');
                    text.Append(isLabel ? "" : "        ").Append(trimmed.TrimStart()).Append('\n');
                }
                return;
        }
        text.Append("        ");
        Instruction(line, text);
        text.Append('\n');
    }

    private static void Mnemonic(StringBuilder text, string name)
    {
        text.Append(name);
        text.Append(' ', Math.Max(1, 6 - name.Length));
    }

    private static string Suffix(Cond cond)
    {
        return cond == Cond.AL ? "" : cond.ToString();
    }

    private static string Memory(CodeLine line)
    {
        return line.Op switch
        {
            Op.Lda or Op.Sta or Op.Ldta or Op.Stta => $"[{Address(line.Symbol, line.Imm)}]",
            Op.Ldp or Op.Stp or Op.Ldtp or Op.Sttp => $"[{line.Rs}]+",
            Op.Ldm or Op.Stm or Op.Ldtm or Op.Sttm => $"-[{line.Rs}]",
            _ when !line.HasImm => $"[{line.Rs}]",
            _ when line.Symbol is null && line.Imm < 0 => $"[{line.Rs}{line.Imm}]",
            _ => $"[{line.Rs}+{Address(line.Symbol, line.Imm)}]",
        };
    }

    private static void Instruction(CodeLine line, StringBuilder text)
    {
        OpInfo info = InstructionSet.Get(line.Op);
        switch (info.Shape)
        {
            case Shape.None:
                text.Append(info.Name);
                break;
            case Shape.Alu when line.Op == Op.And && !line.HasImm && line.Rd == line.Rs:
                Mnemonic(text, "TST");
                text.Append(line.Rd);
                break;
            case Shape.Alu:
                Mnemonic(text, info.Name);
                text.Append(line.Rd).Append(", ").Append(line.Rs);
                if (line.HasImm)
                {
                    text.Append(", ").Append(Address(line.Symbol, line.Imm));
                }
                break;
            case Shape.Move:
                Mnemonic(text, info.Name);
                text.Append(line.Rd).Append(", ").Append(line.HasImm ? Address(line.Symbol, line.Imm) : line.Rs.ToString());
                break;
            case Shape.Compare:
                Mnemonic(text, info.Name);
                text.Append(line.HasImm ? line.Rs : line.Rd).Append(", ").Append(line.HasImm ? Address(line.Symbol, line.Imm) : line.Rs.ToString());
                break;
            case Shape.Unary:
                Mnemonic(text, info.Name);
                text.Append(line.Rd);
                if (line.Rd != line.Rs)
                {
                    text.Append(", ").Append(line.Rs);
                }
                break;
            case Shape.Pair:
                Mnemonic(text, info.Name);
                text.Append(line.Rd).Append(", ").Append(line.Rs);
                break;
            case Shape.SetCond:
                Mnemonic(text, "SET" + line.Cond);
                text.Append(line.Rd);
                break;
            case Shape.Jump:
            {
                string name = line.Op == Op.Call ? "CALL" : line.Cond == Cond.AL ? "JMP" : "J";
                Mnemonic(text, name + Suffix(line.Cond));
                if (line.Target >= 0)
                {
                    text.Append(".L").Append(line.Target);
                }
                else if (line.HasImm)
                {
                    text.Append(Address(line.Symbol, line.Imm));
                }
                else
                {
                    text.Append('[').Append(line.Rd).Append(']');
                }
                break;
            }
            case Shape.Return:
                text.Append("RET").Append(Suffix(line.Cond));
                break;
            case Shape.ThreeWay:
                Mnemonic(text, info.Name);
                text.Append(".L").Append(line.Target).Append(", .L").Append(line.Target2);
                break;
            case Shape.CountLoop:
                Mnemonic(text, info.Name);
                text.Append(line.Rd).Append(", .L").Append(line.Target);
                break;
            case Shape.LoadPreDec or Shape.StorePreDec or Shape.LoadPostInc or Shape.StorePostInc when line.Rs == Reg.SP && line.Op is Op.Stm or Op.Ldp:
                Mnemonic(text, line.Op == Op.Stm ? "PUSH" : "POP");
                text.Append(line.Rd);
                break;
            case Shape.Swap:
                Mnemonic(text, info.Name);
                text.Append(line.Rd).Append(", ").Append(Memory(line));
                break;
            case Shape.Load or Shape.LoadAbsolute or Shape.LoadPostInc or Shape.LoadPreDec:
                Mnemonic(text, info.IsTryteAccess ? "LDT" : "LD");
                text.Append(line.Rd).Append(", ").Append(Memory(line));
                break;
            case Shape.Store or Shape.StoreAbsolute or Shape.StorePostInc or Shape.StorePreDec:
                Mnemonic(text, info.IsTryteAccess ? "STT" : "ST");
                text.Append(Memory(line)).Append(", ").Append(line.Rd);
                break;
            case Shape.PortIn:
                Mnemonic(text, info.Name);
                text.Append(line.Rd).Append(", ").Append(line.HasImm ? line.Imm.ToString() : $"[{line.Rs}]");
                break;
            case Shape.PortOut:
                Mnemonic(text, info.Name);
                text.Append(line.HasImm ? line.Imm.ToString() : $"[{line.Rs}]").Append(", ").Append(line.Rd);
                break;
            case Shape.Trap:
                Mnemonic(text, info.Name);
                text.Append(line.Imm);
                break;
            case Shape.ReadSpecial:
                Mnemonic(text, info.Name);
                text.Append(line.Rd).Append(", ").Append(((SpecialReg)line.Rs).ToString().ToUpperInvariant());
                break;
            default:
                throw new InvalidOperationException($"The compiler does not write {info.Name}.");
        }
    }
}
