using TernarySim.Core;

namespace TernarySim.Isa;

/// <summary>One decoded instruction. Unused fields are 0.</summary>
public readonly record struct Instruction(Op Op, Form Form, int Rd, int Rs, int Imm)
{
    private readonly record struct Fields(sbyte Op, sbyte Form, sbyte Rd, sbyte Rs);

    private static readonly Fields[] Table = BuildTable();

    /// <summary>Length in trytes.</summary>
    public int Length => 2 + (int)Form;

    public bool IsLegal => InstructionSet.IsLegal(Op, Form);

    /// <summary>First immediate tryte: the only one in form I, the low one in form L.</summary>
    public int ImmLow => T3.Lo(Imm);

    public int ImmHigh => T3.Hi(Imm);

    /// <summary>Decodes three consecutive trytes. Trytes beyond the instruction's length are ignored.</summary>
    public static Instruction Decode(short first, short second, short third)
    {
        Fields fields = Table[first + T3.TryteMax];
        int imm = fields.Form < 0 ? 0 : fields.Form == 0 ? second : T3.Join(second, third);
        return new Instruction((Op)fields.Op, (Form)fields.Form, fields.Rd, fields.Rs, imm);
    }

    /// <summary>Writes the instruction and returns its length in trytes.</summary>
    public int Encode(Span<short> destination)
    {
        int first = ((int)Form * 6561) + ((int)Op * 81) + (Rd * 9) + Rs;
        destination[0] = (short)first;
        if (Form == Form.I)
        {
            if (Imm is < -T3.TryteMax or > T3.TryteMax)
            {
                throw new ArgumentOutOfRangeException(nameof(destination), Imm, "The constant does not fit in 9 trits.");
            }
            destination[1] = (short)Imm;
        }
        else if (Form == Form.L)
        {
            destination[1] = (short)T3.Lo(Imm);
            destination[2] = (short)T3.Hi(Imm);
        }
        return Length;
    }

    private static Fields[] BuildTable()
    {
        Fields[] table = new Fields[T3.TryteMod];
        for (int form = -1; form <= 1; form++)
        {
            for (int op = -40; op <= 40; op++)
            {
                for (int rd = -4; rd <= 4; rd++)
                {
                    for (int rs = -4; rs <= 4; rs++)
                    {
                        int tryte = (form * 6561) + (op * 81) + (rd * 9) + rs;
                        table[tryte + T3.TryteMax] = new Fields((sbyte)op, (sbyte)form, (sbyte)rd, (sbyte)rs);
                    }
                }
            }
        }
        return table;
    }
}
