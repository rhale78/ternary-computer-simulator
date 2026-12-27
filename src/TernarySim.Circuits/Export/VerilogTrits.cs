namespace TernarySim.Circuits.Export;

/// <summary>
/// The two bits that stand for a trit in Verilog: 10 is -, 00 is 0, 01 is +. The upper bit says "minus", the lower one "plus",
/// so swapping them negates, and a wire that a resistor pulls to ground reads 0. The code 11 is never made.
/// </summary>
public static class VerilogTrits
{
    public static string Code(int trit)
    {
        return trit < 0 ? "10" : trit > 0 ? "01" : "00";
    }

    /// <summary>A constant, highest trit first, with _ between the trits.</summary>
    public static string Literal(int value, int width)
    {
        string[] codes = new string[width];
        int rest = value;
        for (int i = 0; i < width; i++)
        {
            int trit = (((rest % 3) + 4) % 3) - 1;
            rest = (rest - trit) / 3;
            codes[width - 1 - i] = Code(trit);
        }
        return $"{2 * width}'b{string.Join("_", codes)}";
    }

    /// <summary>The constant as hexadecimal digits, for $readmemh.</summary>
    public static string Hex(int value, int width)
    {
        ulong bits = 0;
        int rest = value;
        for (int i = 0; i < width; i++)
        {
            int trit = (((rest % 3) + 4) % 3) - 1;
            rest = (rest - trit) / 3;
            bits |= (trit < 0 ? 2UL : trit > 0 ? 1UL : 0UL) << (2 * i);
        }
        return bits.ToString("x" + (((2 * width) + 3) / 4));
    }
}
