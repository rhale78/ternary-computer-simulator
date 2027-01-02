using TernarySim.Isa;

namespace TernarySim.Toolchain.Asm;

/// <summary>Aliases whose operands differ from those of the operation they stand for.</summary>
internal enum Alias
{
    None,
    Push,
    Pop,
    Test,
}

/// <summary>A word that starts an instruction. Rs is preset for condition codes and EI / DI.</summary>
internal sealed record Mnemonic(string Name, Op Op, Shape Shape, int Rs = 0, Alias Alias = Alias.None)
{
    /// <summary>What may follow, for messages.</summary>
    public string Usage => Alias switch
    {
        Alias.Push or Alias.Pop or Alias.Test => $"{Name} A",
        _ => Shape switch
        {
            Shape.Alu when InstructionSet.IsLegal(Op, Form.L) => $"{Name} A, B or {Name} A, 5 or {Name} A, B, 5",
            Shape.Alu => $"{Name} A, B or {Name} A, 2 or {Name} A, B, 2",
            Shape.Pair => $"{Name} A, B",
            Shape.Move or Shape.Compare => $"{Name} A, B or {Name} A, 5",
            Shape.Unary => $"{Name} A or {Name} A, B",
            Shape.SetCond => $"{Name} A",
            Shape.Jump => $"{Name} label or {Name} [B]",
            Shape.ThreeWay => $"{Name} less, greater",
            Shape.CountLoop => $"{Name} B, label",
            Shape.Load => $"{Name} A, [X] or [X+4] or [label] or [X]+ or -[X]",
            Shape.Swap => $"{Name} A, [X] or [X+4]",
            Shape.Store => $"{Name} [X], A, also with [X+4], [label], [X]+ or -[X]",
            Shape.LoadAbsolute => $"{Name} A, [label]",
            Shape.StoreAbsolute => $"{Name} [label], A",
            Shape.LoadPostInc or Shape.LoadPreDec => $"{Name} A, [X]",
            Shape.StorePostInc or Shape.StorePreDec => $"{Name} [X], A",
            Shape.PortIn => $"{Name} A, 27 or {Name} A, [B]",
            Shape.PortOut => $"{Name} 99, A or {Name} [B], A",
            Shape.Trap => $"{Name} 33",
            Shape.ReadSpecial => $"{Name} A, EPC",
            Shape.WriteSpecial => $"{Name} IVEC, A",
            _ => Name,
        },
    };
}

/// <summary>The words of the assembly language, built from the instruction table plus the aliases of 01-isa.md.</summary>
internal static class Mnemonics
{
    private static readonly Dictionary<string, Mnemonic> Table = Build();
    private static readonly Dictionary<string, Mnemonic>.AlternateLookup<ReadOnlySpan<char>> Lookup = Table.GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>What people coming from other processors type, and what it is called here.</summary>
    private static readonly Dictionary<string, string> Foreign = new(StringComparer.OrdinalIgnoreCase)
    {
        ["INC"] = "ADD A, 1",
        ["DEC"] = "SUB A, 1",
        ["NOT"] = "NEG, which inverts every trit",
        ["JZ"] = "JEQ",
        ["JE"] = "JEQ",
        ["BEQ"] = "JEQ",
        ["JNZ"] = "JNE",
        ["BNE"] = "JNE",
        ["JL"] = "JLT",
        ["BLT"] = "JLT",
        ["JG"] = "JGT",
        ["BGT"] = "JGT",
        ["JC"] = "JCS",
        ["JNC"] = "JCC",
        ["JR"] = "JMP",
        ["JP"] = "JMP",
        ["BRA"] = "JMP",
        ["JSR"] = "CALL",
        ["RTS"] = "RET",
        ["IRET"] = "RETI",
        ["HALT"] = "HLT",
        ["LDI"] = "MOV",
        ["LEA"] = "ADD X, FP, -6 for a local or MOV X, label for a global",
        ["STI"] = "EI",
        ["CLI"] = "DI",
        ["SEI"] = "EI or DI",
        ["LDR"] = "LD",
        ["STR"] = "ST",
        ["LDB"] = "LDT",
        ["STB"] = "STT",
        ["DB"] = ".tryte",
        ["DW"] = ".word",
        ["EQU"] = ".equ name, value",
        ["ORG"] = ".org",
    };

    public static IEnumerable<string> Names => Table.Keys;

    public static Mnemonic? Find(ReadOnlySpan<char> name)
    {
        return Lookup.TryGetValue(name, out Mnemonic? mnemonic) ? mnemonic : null;
    }

    public static string? FindForeign(string name)
    {
        return Foreign.GetValueOrDefault(name);
    }

    public static bool TryRegister(ReadOnlySpan<char> name, out sbyte field)
    {
        Reg? register = null;
        if (name.Length == 1)
        {
            register = (char)(name[0] | 0x20) switch
            {
                'a' => Reg.A,
                'b' => Reg.B,
                'c' => Reg.C,
                'd' => Reg.D,
                'e' => Reg.E,
                'x' => Reg.X,
                'y' => Reg.Y,
                _ => null,
            };
        }
        else if (name.Length == 2 && (name[1] | 0x20) == 'p')
        {
            register = (char)(name[0] | 0x20) switch
            {
                's' => Reg.SP,
                'f' => Reg.FP,
                _ => null,
            };
        }
        field = (sbyte)(register ?? 0);
        return register is not null;
    }

    public static bool TrySpecial(ReadOnlySpan<char> name, out sbyte field)
    {
        for (int i = -4; i <= 4; i++)
        {
            if (name.Equals(Disassembler.SpecialName(i), StringComparison.OrdinalIgnoreCase))
            {
                field = (sbyte)i;
                return true;
            }
        }
        field = 0;
        return false;
    }

    private static Dictionary<string, Mnemonic> Build()
    {
        Dictionary<string, Mnemonic> table = new(StringComparer.OrdinalIgnoreCase);
        void Add(Mnemonic mnemonic)
        {
            table.Add(mnemonic.Name, mnemonic);
        }
        foreach (OpInfo info in InstructionSet.All)
        {
            // SEI and SET are only written through their aliases.
            if (info.Shape is not (Shape.SetInterrupt or Shape.SetCond))
            {
                Add(new Mnemonic(info.Name, info.Op, info.Shape));
            }
        }
        foreach (Cond cond in Enum.GetValues<Cond>())
        {
            Add(new Mnemonic($"SET{cond}", Op.Set, Shape.SetCond, (int)cond));
            Add(new Mnemonic($"J{cond}", Op.Jmp, Shape.Jump, (int)cond));
            Add(new Mnemonic($"CALL{cond}", Op.Call, Shape.Jump, (int)cond));
            Add(new Mnemonic($"RET{cond}", Op.Ret, Shape.Return, (int)cond));
        }
        Add(new Mnemonic("EI", Op.Sei, Shape.SetInterrupt, 1));
        Add(new Mnemonic("DI", Op.Sei, Shape.SetInterrupt, -1));
        Add(new Mnemonic("PUSH", Op.Stm, Shape.StorePreDec, (int)Reg.SP, Alias.Push));
        Add(new Mnemonic("POP", Op.Ldp, Shape.LoadPostInc, (int)Reg.SP, Alias.Pop));
        Add(new Mnemonic("TST", Op.And, Shape.Alu, 0, Alias.Test));
        return table;
    }
}
