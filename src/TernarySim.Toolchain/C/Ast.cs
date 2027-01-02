namespace TernarySim.Toolchain.C;

internal enum SymbolKind : byte
{
    Global,
    Function,
    Local,
    Parameter,
    Typedef,
    EnumConstant,
}

internal sealed class Symbol
{
    public required string Name { get; init; }

    public required SymbolKind Kind { get; init; }

    public required CType Type { get; set; }

    public required string File { get; init; }

    public required int Line { get; init; }

    /// <summary>The name in the assembly, for globals and functions.</summary>
    public string Label { get; set; } = "";

    public bool IsStatic { get; set; }

    public bool IsDefined { get; set; }

    public bool IsUsed { get; set; }

    /// <summary>A global that is <c>const</c> itself, and not only what it points to. A shared library keeps it beside its code.</summary>
    public bool IsConstant { get; set; }

    public bool AddressTaken { get; set; }

    public int Value { get; set; }

    /// <summary>Where the block ends that a local variable belongs to, for the debugger; 0 while unknown.</summary>
    public int LastLine { get; set; }

    /// <summary>Position in the argument list.</summary>
    public int Index { get; set; }

    /// <summary>Code-generation handle: the virtual register or stack slot of a local.</summary>
    public int Home { get; set; } = -1;

    public bool InRegister { get; set; }
}

internal enum BinaryOp : byte
{
    Add,
    Sub,
    Mul,
    Div,
    Mod,
    And,
    Or,
    Xor,
    Mask,
    Shl,
    Shr,
    Consensus,
    Dot,
    MulHigh,
    Compare3,
    Eq,
    Ne,
    Lt,
    Le,
    Gt,
    Ge,
}

internal enum UnaryOp : byte
{
    Neg,
    Nti,
    Pti,
}

internal abstract class Expr
{
    public required CType Type { get; init; }

    public required string File { get; init; }

    public required int Line { get; init; }

    /// <summary>Evaluating it changes something, or can trap or wait.</summary>
    public bool HasEffect { get; init; }
}

internal sealed class NumberExpr : Expr
{
    public required int Value { get; init; }
}

/// <summary>The address of a function, a global or a string literal, plus an offset. A link-time constant.</summary>
internal sealed class AddressExpr : Expr
{
    public required string Label { get; init; }

    public int Offset { get; init; }

    public Symbol? Function { get; init; }
}

/// <summary>A string literal before it is known whether its address or its characters are wanted.</summary>
internal sealed class StringExpr : Expr
{
    public required int[] Characters { get; init; }
}

internal sealed class VariableExpr : Expr
{
    public required Symbol Symbol { get; init; }
}

internal sealed class DerefExpr : Expr
{
    public required Expr Pointer { get; init; }
}

internal sealed class MemberExpr : Expr
{
    public required Expr Base { get; init; }

    public required int Offset { get; init; }

    public required string Name { get; init; }
}

/// <summary>&amp;x, or an array turned into a pointer to its first element.</summary>
internal sealed class AddressOfExpr : Expr
{
    public required Expr Target { get; init; }
}

internal sealed class UnaryExpr : Expr
{
    public required UnaryOp Op { get; init; }

    public required Expr Operand { get; init; }
}

internal sealed class BinaryExpr : Expr
{
    public required BinaryOp Op { get; init; }

    public required Expr Left { get; init; }

    public required Expr Right { get; init; }

    /// <summary>The count of a shift is a written constant, so it may be longer than the instruction allows.</summary>
    public bool ConstantCount { get; init; }

    /// <summary>A division known to leave no remainder (pointer differences).</summary>
    public bool Exact { get; init; }
}

internal sealed class LogicalExpr : Expr
{
    public required bool IsAnd { get; init; }

    public required Expr Left { get; init; }

    public required Expr Right { get; init; }
}

internal sealed class ConditionalExpr : Expr
{
    public required Expr Condition { get; init; }

    public required Expr WhenTrue { get; init; }

    public required Expr WhenFalse { get; init; }
}

/// <summary>t ?? n : z : p</summary>
internal sealed class SelectExpr : Expr
{
    public required Expr Selector { get; init; }

    public required Expr Negative { get; init; }

    public required Expr Zero { get; init; }

    public required Expr Positive { get; init; }
}

internal sealed class AssignExpr : Expr
{
    public required Expr Target { get; init; }

    public required Expr Value { get; init; }
}

/// <summary>a op= b, and ++ and -- as a op= 1. The target is evaluated once.</summary>
internal sealed class UpdateExpr : Expr
{
    public required Expr Target { get; init; }

    public required BinaryOp Op { get; init; }

    /// <summary>Already scaled when the target is a pointer.</summary>
    public required Expr Value { get; init; }

    public bool ConstantCount { get; init; }

    /// <summary>The value of the expression is the one from before the change.</summary>
    public bool ReturnsOld { get; init; }

    /// <summary>With floats the operator is a function call, perhaps with conversions around it. Then this is the new value, made of Old and Given.</summary>
    public Expr? Result { get; init; }

    public KnownExpr? Old { get; init; }

    /// <summary>Stands for Value, which is worked out before the target is read.</summary>
    public KnownExpr? Given { get; init; }
}

/// <summary>An index that has to be inside an array: its value, after a check. Made with <see cref="CompilerOptions.Bounds"/> only.</summary>
internal sealed class CheckExpr : Expr
{
    public required Expr Operand { get; init; }

    /// <summary>Elements of the array.</summary>
    public required int Count { get; init; }

    /// <summary>For &amp;a[i]: the place right behind the last element has an address, too.</summary>
    public bool MayBeBehind { get; set; }
}

/// <summary>A value that is already in a register when the expression around it is worked out.</summary>
internal sealed class KnownExpr : Expr
{
    public int Register { get; set; } = -1;
}

/// <summary>A conversion that can change the value: to char or trit.</summary>
internal sealed class NarrowExpr : Expr
{
    public required Expr Operand { get; init; }
}

internal sealed class CallExpr : Expr
{
    /// <summary>An AddressExpr for a direct call, anything else for a call through a pointer.</summary>
    public required Expr Function { get; init; }

    public required IReadOnlyList<Expr> Arguments { get; init; }
}

internal enum Builtin : byte
{
    In,
    Out,
    SystemCall,
    Swap,
    Trit,
    VaStart,
}

internal sealed class BuiltinExpr : Expr
{
    public required Builtin Which { get; init; }

    public required IReadOnlyList<Expr> Arguments { get; init; }
}

internal sealed class CommaExpr : Expr
{
    public required Expr First { get; init; }

    public required Expr Second { get; init; }
}

internal abstract class Stmt
{
    public required string File { get; init; }

    public required int Line { get; init; }
}

internal sealed class ExprStmt : Stmt
{
    public required Expr Expression { get; init; }
}

internal sealed class BlockStmt : Stmt
{
    public required List<Stmt> Body { get; init; }
}

internal sealed class DeclareStmt : Stmt
{
    public required Symbol Symbol { get; init; }

    public Initializer? Initializer { get; init; }
}

internal sealed class IfStmt : Stmt
{
    public required Expr Condition { get; init; }

    public required Stmt Then { get; init; }

    public Stmt? Else { get; init; }
}

/// <summary>while, do and for. A do loop tests after the body.</summary>
internal sealed class LoopStmt : Stmt
{
    public Stmt? Start { get; init; }

    public Expr? Condition { get; init; }

    public Expr? Step { get; init; }

    public required Stmt Body { get; init; }

    public required bool TestsLast { get; init; }

    public required int EndLine { get; init; }
}

internal sealed class SwitchStmt : Stmt
{
    public required Expr Value { get; init; }

    public required Stmt Body { get; init; }

    public required List<CaseStmt> Cases { get; init; }
}

internal sealed class CaseStmt : Stmt
{
    /// <summary>Null for default.</summary>
    public required int? Value { get; init; }
}

internal sealed class BranchStmt : Stmt
{
    public required Expr Selector { get; init; }

    public Stmt? Negative { get; init; }

    public Stmt? Zero { get; init; }

    public Stmt? Positive { get; init; }
}

internal sealed class BreakStmt : Stmt;

internal sealed class ContinueStmt : Stmt;

internal sealed class ReturnStmt : Stmt
{
    public Expr? Value { get; init; }
}

internal sealed class GotoStmt : Stmt
{
    public required string Label { get; init; }
}

internal sealed class LabelStmt : Stmt
{
    public required string Name { get; init; }
}

internal sealed class AsmStmt : Stmt
{
    public required string Text { get; init; }
}

/// <summary>One value of an initialiser, at its place in the object. Gaps are zero.</summary>
internal sealed record InitializerItem(int Offset, CType Type, Expr Value);

internal sealed class Initializer
{
    public List<InitializerItem> Items { get; } = [];
}

internal sealed class FunctionDefinition
{
    public required Symbol Symbol { get; init; }

    public required List<Symbol> Parameters { get; init; }

    public required BlockStmt Body { get; init; }

    public required List<Symbol> Locals { get; init; }

    /// <summary>Static variables declared inside.</summary>
    public required List<Symbol> Statics { get; init; }

    public bool HasAssembly { get; init; }

    public bool TakesVariableArguments { get; init; }

    public required int EndLine { get; init; }
}

internal sealed record GlobalVariable(Symbol Symbol, Initializer? Initializer);

internal sealed record StringLiteral(string Label, int[] Characters);

/// <summary>Everything one source file defines.</summary>
internal sealed class TranslationUnit
{
    public List<FunctionDefinition> Functions { get; } = [];

    public List<GlobalVariable> Variables { get; } = [];

    public List<StringLiteral> Strings { get; } = [];

    /// <summary>asm("...") outside functions.</summary>
    public List<string> Assembly { get; } = [];

    public List<Symbol> Symbols { get; } = [];

    public HashSet<string> MentionedInAssembly { get; } = [];
}
