using TernarySim.Toolchain.Formats;

namespace TernarySim.Toolchain.C;

/// <summary>
/// Phase 6d, only for the code of a shared library (docs/spec/14-shared-libraries.md). That code is in memory once, and every program has the variables
/// somewhere else. So the address of a variable becomes the base word of its library, which the kernel keeps right for the program that is running, plus
/// the distance from the first variable, which is the same for all.
/// </summary>
internal sealed class LibraryVariables
{
    private readonly IrFunction _function;
    private readonly IReadOnlyDictionary<string, string> _libraryOf;
    private readonly Dictionary<string, Operand> _bases = [];
    private readonly bool _hasCalls;
    private List<Ins> _code = [];

    private LibraryVariables(IrFunction function, IReadOnlyDictionary<string, string> libraryOf)
    {
        _function = function;
        _libraryOf = libraryOf;
        _hasCalls = function.Blocks.Exists(block => block.Code.Exists(ins => ins.Op is IrOp.Call or IrOp.Assembly));
    }

    /// <param name="function">What to change.</param>
    /// <param name="libraryOf">The library of every variable that programs have for themselves, by its name in the assembly.</param>
    public static void Run(IrFunction function, IReadOnlyDictionary<string, string> libraryOf)
    {
        if (libraryOf.Count == 0)
        {
            return;
        }
        LibraryVariables work = new(function, libraryOf);
        foreach (Block block in function.Blocks)
        {
            work.Rewrite(block);
        }
        if (!work._hasCalls && work._bases.Count > 0)
        {
            // Nothing disturbs the registers, so one load at the beginning serves the whole function.
            List<Ins> code = function.Blocks[0].Code;
            Ins? first = function.Blocks.SelectMany(block => block.Code).FirstOrDefault(ins => ins.Line > 0);
            foreach ((string library, Operand register) in work._bases)
            {
                Ins load = LoadBase(library, register);
                (load.Line, load.File) = (first?.Line ?? 0, first?.File ?? "");
                code.Insert(0, load);
            }
        }
    }

    private static Ins LoadBase(string library, Operand register)
    {
        return new Ins { Op = IrOp.Load, D = register.Id, A = Operand.Label(SharedNames.Base(library), 0), Size = 2 };
    }

    private void Rewrite(Block block)
    {
        if (_hasCalls)
        {
            _bases.Clear();
        }
        List<Ins> old = [.. block.Code];
        _code = block.Code;
        _code.Clear();
        foreach (Ins ins in old)
        {
            int first = _code.Count;
            Instruction(ins);
            for (int i = first; i < _code.Count; i++)
            {
                (_code[i].Line, _code[i].File) = (ins.Line, ins.File);
            }
            _code.Add(ins);
            if (_hasCalls && ins.Op is IrOp.Call or IrOp.Assembly)
            {
                // A register that is wanted after a call costs more than reading the word again.
                _bases.Clear();
            }
        }
    }

    private void Instruction(Ins ins)
    {
        if (ins.Op is IrOp.Load or IrOp.Store or IrOp.Swap)
        {
            if (Library(ins.A) is string library && !ins.B.IsReg && ins.B.Kind != OperandKind.Label)
            {
                (ins.A, ins.B) = (Base(library), Distance(ins.A.Plus(ins.B.IsConst ? ins.B.Value : 0), library));
            }
            else if (Library(ins.B) is string other)
            {
                Operand from = Base(other);
                if (ins.A.IsReg)
                {
                    Operand sum = Operand.Reg(_function.NewRegister());
                    _code.Add(new Ins { Op = IrOp.Add, D = sum.Id, A = ins.A, B = from });
                    from = sum;
                }
                else if (ins.A.IsConst)
                {
                    ins.B = ins.B.Plus(ins.A.Value);
                }
                (ins.A, ins.B) = (from, Distance(ins.B, other));
            }
        }
        ins.A = InRegister(ins.A);
        ins.B = InRegister(ins.B);
        ins.C = InRegister(ins.C);
        for (int i = 0; i < ins.Arguments?.Length; i++)
        {
            ins.Arguments[i] = InRegister(ins.Arguments[i]);
        }
    }

    private string? Library(Operand operand)
    {
        return operand.Kind == OperandKind.Label ? _libraryOf.GetValueOrDefault(operand.Name!) : null;
    }

    private static Operand Distance(Operand variable, string library)
    {
        return Operand.Label($"{CodePrinter.Address(variable.Name, 0)}-{SharedNames.Variables(library)}", variable.Value);
    }

    private Operand Base(string library)
    {
        if (!_bases.TryGetValue(library, out Operand register))
        {
            register = Operand.Reg(_function.NewRegister());
            _bases[library] = register;
            if (_hasCalls)
            {
                _code.Add(LoadBase(library, register));
            }
        }
        return register;
    }

    private Operand InRegister(Operand operand)
    {
        if (Library(operand) is not string library)
        {
            return operand;
        }
        Operand address = Operand.Reg(_function.NewRegister());
        _code.Add(new Ins { Op = IrOp.Add, D = address.Id, A = Base(library), B = Distance(operand, library) });
        return address;
    }
}
