using TernarySim.Core;

namespace TernarySim.Isa;

public readonly record struct AluResult(int Value, int S, int C, bool DivideByZero);

/// <summary>
/// Reference behaviour of the arithmetic and logic instructions. The fast engine may take shortcuts and the
/// gate-level ALU is built from transistors, but both must agree with this.
/// </summary>
public static class Semantics
{
    /// <summary>Evaluates a condition code against the S and C flags.</summary>
    public static bool Holds(Cond cond, int s, int c)
    {
        return cond switch
        {
            Cond.AL => true,
            Cond.CS => c != 0,
            Cond.CC => c == 0,
            Cond.LT => s < 0,
            Cond.EQ => s == 0,
            Cond.GT => s > 0,
            Cond.GE => s >= 0,
            Cond.NE => s != 0,
            Cond.LE => s <= 0,
            _ => throw new ArgumentOutOfRangeException(nameof(cond), cond, "No such condition."),
        };
    }

    /// <summary>
    /// Computes an ALU operation. <paramref name="a"/> is rd in form R and rs otherwise;
    /// <paramref name="src"/> is rs in form R and the constant otherwise.
    /// <paramref name="sign"/> and <paramref name="carry"/> are the flags S and C from before.
    /// </summary>
    public static AluResult Alu(Op op, int a, int src, int sign, int carry)
    {
        switch (op)
        {
            case Op.Mov:
                return Plain(src);
            case Op.Add:
                return Sum(a, src, 0);
            case Op.Sub:
            case Op.Cmp:
                return Sum(a, -src, 0);
            case Op.Adc:
                return Sum(a, src, carry);
            case Op.Sbb:
                return Sum(a, -src, carry);
            case Op.Neg:
                return Plain(-src);
            case Op.Abs:
                return Plain(Math.Abs(src));
            case Op.Sgn:
                return Plain(Math.Sign(src));
            case Op.And:
                return Plain(T3.Min(a, src));
            case Op.Or:
                return Plain(T3.Max(a, src));
            case Op.Xor:
                return Plain(T3.Sum(a, src));
            case Op.Msk:
                return Plain(T3.Mask(a, src));
            case Op.Cns:
                return Plain(T3.Consensus(a, src));
            case Op.Dot:
                return Plain(T3.Dot(a, src));
            case Op.Shl:
                return Plain(T3.Shl(a, src));
            case Op.Shr:
                return Plain(T3.Shr(a, src));
            case Op.Rol:
                return Plain(T3.Rol(a, src));
            case Op.Nti:
                return Plain(T3.Nti(src));
            case Op.Pti:
                return Plain(T3.Pti(src));
            case Op.Daa:
            case Op.Das:
            {
                int value = CodedDecimal.Adjust(src, sign, op == Op.Daa, out int over);
                return new AluResult(value, over != 0 ? over : Math.Sign(value), over, false);
            }
            case Op.Mul:
            {
                long product = (long)a * src;
                int low = T3.Wrap18(product);
                int high = (int)((product - low) / T3.WordMod);
                int c = Math.Sign(high);
                return new AluResult(low, c != 0 ? c : Math.Sign(low), c, false);
            }
            case Op.Mulh:
            {
                long product = (long)a * src;
                return Plain((int)((product - T3.Wrap18(product)) / T3.WordMod));
            }
            case Op.Div:
                return src == 0 ? new AluResult(0, 0, 0, true) : Plain(a / src);
            case Op.Mod:
                return src == 0 ? new AluResult(0, 0, 0, true) : Plain(a % src);
            default:
                throw new ArgumentOutOfRangeException(nameof(op), op, "Not an ALU operation.");
        }
    }

    /// <summary>MULW and DIVM: one calculation with two results.</summary>
    /// <param name="op">Which of the two.</param>
    /// <param name="rs">The first factor or the dividend.</param>
    /// <param name="rd">The second factor or the divisor.</param>
    /// <returns>First, for rd: the low word or the quotient. Second, for rs: the high word or the remainder, and the flags.</returns>
    public static (int First, AluResult Second) Pair(Op op, int rs, int rd)
    {
        bool multiplies = op == Op.Mulw;
        AluResult second = Alu(multiplies ? Op.Mulh : Op.Mod, rs, rd, 0, 0);
        return (second.DivideByZero ? 0 : Alu(multiplies ? Op.Mul : Op.Div, rs, rd, 0, 0).Value, second);
    }

    private static AluResult Sum(int a, int b, int carry)
    {
        int value = T3.Add(a, b, carry, out int c);
        return new AluResult(value, c != 0 ? c : Math.Sign(value), c, false);
    }

    private static AluResult Plain(int value)
    {
        return new AluResult(value, Math.Sign(value), 0, false);
    }
}
