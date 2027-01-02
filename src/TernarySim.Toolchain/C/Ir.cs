using System.Text;
using TernarySim.Isa;

namespace TernarySim.Toolchain.C;

internal enum OperandKind : byte
{
    None,
    Reg,
    Const,

    /// <summary>The address of a symbol plus Value.</summary>
    Label,

    /// <summary>The address of a stack slot plus Value. Id is the slot.</summary>
    Slot,
}

/// <summary>An operand of the intermediate form: a virtual register, a constant, or an address known at link time.</summary>
internal readonly record struct Operand(OperandKind Kind, int Id, int Value, string? Name)
{
    public static readonly Operand None = default;

    public static readonly Operand Zero = Const(0);

    public bool IsNone => Kind == OperandKind.None;

    public bool IsReg => Kind == OperandKind.Reg;

    public bool IsConst => Kind == OperandKind.Const;

    public static Operand Reg(int id)
    {
        return new Operand(OperandKind.Reg, id, 0, null);
    }

    public static Operand Const(int value)
    {
        return new Operand(OperandKind.Const, 0, value, null);
    }

    public static Operand Label(string name, int offset)
    {
        return new Operand(OperandKind.Label, 0, offset, name);
    }

    public static Operand Slot(int id, int offset)
    {
        return new Operand(OperandKind.Slot, id, offset, null);
    }

    public bool Is(int value)
    {
        return Kind == OperandKind.Const && Value == value;
    }

    public Operand Plus(int delta)
    {
        return this with { Value = Core.T3.Wrap18((long)Value + delta) };
    }

    public override string ToString()
    {
        return Kind switch
        {
            OperandKind.Reg => "r" + Id,
            OperandKind.Const => Value.ToString(),
            OperandKind.Label => Value == 0 ? Name! : $"{Name}{Value:+0;-0}",
            OperandKind.Slot => $"slot{Id}{(Value == 0 ? "" : Value.ToString("+0;-0"))}",
            _ => "-",
        };
    }
}

internal enum IrOp : byte
{
    Nop,

    // D = A
    Mov,

    // D = A op B
    Add,
    Sub,
    Mul,
    MulHigh,
    Div,
    Mod,
    And,
    Or,
    Xor,
    Mask,
    Consensus,
    Dot,
    Shl,
    Shr,

    // D = op A
    Neg,
    Abs,
    Sign,
    Nti,
    Pti,

    // D = 1 if A cond B, else 0
    Set,

    // D = sign of A - B, exact even when the difference does not fit
    Compare3,

    // Memory at [A + B], where B is a constant or a label; Size trytes
    Load,
    Store,

    // Memory at [A], then A += Size
    LoadStep,
    StoreStep,

    // A -= Size, then memory at [A]
    LoadBack,
    StoreBack,

    // Function calls: push C; D = call A with Value argument words
    Push,
    Call,
    SystemCall,
    PortIn,
    PortOut,

    // D = the word at [A + B], which becomes C, in one instruction
    Swap,

    // D was the divisor and becomes the quotient, and A was the number and becomes the remainder. B is D, because it is read. Only Divisions makes it
    DivideBoth,

    // Ends the program unless A is from 0 to B - 1; see Ins.Check. Changes no register
    Check,
    Assembly,

    // Block ends
    Jump,
    Branch,
    Branch3,
    CountDown,
    JumpTable,
    Return,

    // Jump to the function A, which returns to our caller
    TailCall,
}

/// <summary>What the message of an index check needs.</summary>
/// <param name="Count">Elements of the array.</param>
/// <param name="Line">The line of the index.</param>
/// <param name="Helper">The label of the code that knows the name of the file.</param>
internal sealed record IndexCheck(int Count, int Line, string Helper);

/// <summary>
/// One instruction of the linear form. Which fields count depends on <see cref="Op"/>; the comments in
/// <see cref="IrOp"/> say how. Stores and pushes carry the stored value in C.
/// </summary>
internal sealed class Ins
{
    public IrOp Op;

    /// <summary>The register that receives the result, or -1.</summary>
    public int D = -1;

    public Operand A;
    public Operand B;
    public Operand C;

    public Cond Cond;

    /// <summary>Trytes moved by a memory operation; argument count of a call.</summary>
    public int Size;

    /// <summary>The access must stay exactly where it is.</summary>
    public bool Volatile;

    /// <summary>The value certainly fits a tryte (loads of char, results of char functions).</summary>
    public bool Narrow;

    /// <summary>Targets of a block end. Branch: taken, else. Branch3: negative, zero, positive.</summary>
    public int T1 = -1;
    public int T2 = -1;
    public int T3 = -1;

    public int[]? Table;
    public Operand[]? Arguments;
    public IndexCheck? Check;
    public string? Text;
    public int Line;
    public string File = "";

    /// <summary>For the debugger, see <see cref="Mark"/>: what happens to variables before and right behind this instruction.</summary>
    public Mark[]? Before;
    public Mark[]? After;

    /// <summary>Numbers of the assignments whose value the result is, and those whose value the stepping pointer is.</summary>
    public int[]? Makes;
    public int[]? Moves;

    public bool IsEnd => Op >= IrOp.Jump;

    public Ins Clone()
    {
        return (Ins)MemberwiseClone();
    }

    public override string ToString()
    {
        StringBuilder text = new();
        if (D >= 0)
        {
            text.Append('r').Append(D).Append(" = ");
        }
        text.Append(Op);
        if (Op is IrOp.Set or IrOp.Branch)
        {
            text.Append('.').Append(Cond);
        }
        foreach (Operand operand in (Operand[])[A, B, C])
        {
            if (!operand.IsNone)
            {
                text.Append(' ').Append(operand);
            }
        }
        if (Size != 0)
        {
            text.Append(" size ").Append(Size);
        }
        if (T1 >= 0)
        {
            text.Append(" -> ").Append(T1).Append(' ').Append(T2).Append(' ').Append(T3);
        }
        return text.ToString();
    }
}

/// <summary>A run of instructions entered only at the top and left only at the bottom.</summary>
internal sealed class Block(int id)
{
    public int Id { get; } = id;

    public List<Ins> Code { get; } = [];

    /// <summary>How many loops surround it: the guess for how often it runs.</summary>
    public int Depth { get; set; }

    public List<int> Predecessors { get; } = [];

    public Ins End => Code[^1];

    public void Successors(List<int> into)
    {
        into.Clear();
        Ins end = Code[^1];
        switch (end.Op)
        {
            case IrOp.Jump:
                into.Add(end.T1);
                break;
            case IrOp.Branch:
            case IrOp.CountDown:
                into.Add(end.T1);
                into.Add(end.T2);
                break;
            case IrOp.Branch3:
                into.Add(end.T1);
                into.Add(end.T2);
                into.Add(end.T3);
                break;
            case IrOp.JumpTable:
                into.AddRange(end.Table!);
                break;
        }
    }
}

/// <summary>A piece of the stack frame, or an argument the caller left on the stack.</summary>
internal sealed class Slot
{
    public required string Name { get; init; }

    public required int Size { get; init; }

    /// <summary>Position in the argument list, or -1 for the function's own storage.</summary>
    public int Argument { get; init; } = -1;

    /// <summary>Its address was taken, so pointers may reach it.</summary>
    public bool Escapes { get; set; }

    /// <summary>Offset from FP, set when the frame is laid out.</summary>
    public int Offset { get; set; }

    public bool Used { get; set; }

    /// <summary>Stores to it were left out because nobody reads it, so what is there may be old.</summary>
    public bool IsStale { get; set; }
}

/// <summary>The registers the allocator hands out, numbered so that the ones a call destroys come first.</summary>
internal static class Machine
{
    public const int A = 0;
    public const int B = 1;
    public const int C = 2;
    public const int D = 3;
    public const int E = 4;
    public const int X = 5;
    public const int Y = 6;
    public const int CallerSaved = 5;
    public const int RegisterCount = 7;

    public static readonly string[] Names = ["A", "B", "C", "D", "E", "X", "Y"];
}

internal sealed class IrFunction
{
    public required string Name { get; init; }

    public required string File { get; init; }

    public int Line { get; init; }

    public int EndLine { get; init; }

    /// <summary>In the order of the final code.</summary>
    public List<Block> Blocks { get; set; } = [];

    public List<Slot> Slots { get; } = [];

    /// <summary>Numbers below <see cref="Machine.RegisterCount"/> are the real registers.</summary>
    public int RegisterCount { get; private set; } = Machine.RegisterCount;

    /// <summary>Per register: every value it ever holds fits a tryte.</summary>
    public List<bool> Narrow { get; } = [.. new bool[Machine.RegisterCount]];

    /// <summary>Per register: the slot that already holds its first value (arguments), or -1.</summary>
    public List<int> HomeSlot { get; } = [.. Enumerable.Repeat(-1, Machine.RegisterCount)];

    /// <summary>For the debugger, parameters first. Null when nobody asked for them.</summary>
    public List<TrackedVariable>? Variables { get; init; }

    public bool HasAssembly { get; init; }

    public bool TakesVariableArguments { get; init; }

    /// <summary>The phases that work on this function look at it between their rounds.</summary>
    public CancellationToken Stop { get; init; }

    /// <summary>Called before each step whose cost grows with the square of the size.</summary>
    public void CheckSize()
    {
        Stop.ThrowIfCancellationRequested();
        if (RegisterCount > Limits.FunctionParts || Blocks.Count > Limits.FunctionParts || Blocks.Sum(block => (long)block.Code.Count) > Limits.FunctionInstructions)
        {
            throw new LimitException($"function '{Name}' is too large for the compiler; split it into several functions");
        }
    }

    public int NewRegister(bool narrow = false, int home = -1)
    {
        Narrow.Add(narrow);
        HomeSlot.Add(home);
        return RegisterCount++;
    }

    public override string ToString()
    {
        StringBuilder text = new();
        text.Append(Name).Append('\n');
        foreach (Block block in Blocks)
        {
            text.Append("block ").Append(block.Id).Append(" depth ").Append(block.Depth).Append('\n');
            foreach (Ins ins in block.Code)
            {
                text.Append("    ").Append(ins).Append('\n');
            }
        }
        return text.ToString();
    }
}
