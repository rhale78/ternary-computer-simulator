using TernarySim.Isa;

namespace TernarySim.Hardware.Tests.Datapath;

/// <summary>
/// The arithmetic of docs/spec/01-isa.md written out trit by trit on plain arrays. It shares no code with Semantics
/// or T3, so a mistake would have to be made twice to go unnoticed.
/// </summary>
internal static class WordOracle
{
    public const long Max = 193_710_244;
    private const int Width = 18;

    public static (long Y, int S, int C) Compute(Op op, long a, long src, int sign, int carry)
    {
        switch (op)
        {
            case Op.Mov:
                return Plain(src);
            case Op.Add:
                return Exact(a + src);
            case Op.Sub:
            case Op.Cmp:
                return Exact(a - src);
            case Op.Adc:
                return Exact(a + src + carry);
            case Op.Sbb:
                return Exact(a - src + carry);
            case Op.Neg:
                return Plain(-src);
            case Op.Abs:
                return Plain(src < 0 ? -src : src);
            case Op.Sgn:
                return Plain(Math.Sign(src));
            case Op.And:
                return PerTrit(a, src, (int x, int y) => x < y ? x : y);
            case Op.Or:
                return PerTrit(a, src, (int x, int y) => x > y ? x : y);
            case Op.Xor:
                return PerTrit(a, src, (int x, int y) => x + y == 2 ? -1 : x + y == -2 ? 1 : x + y);
            case Op.Msk:
                return PerTrit(a, src, (int x, int y) => x * y);
            case Op.Cns:
                return PerTrit(a, src, (int x, int y) => x == y ? x : 0);
            case Op.Dot:
                return Plain(SumOfProducts(a, src));
            case Op.Nti:
                return PerTrit(a, src, (int _, int y) => y == -1 ? 1 : -1);
            case Op.Pti:
                return PerTrit(a, src, (int _, int y) => y == 1 ? -1 : 1);
            case Op.Shl:
                return Move(a, Count(src), false);
            case Op.Shr:
                return Move(a, -Count(src), false);
            case Op.Rol:
                return Move(a, Count(src), true);
            case Op.Daa:
            case Op.Das:
                return Decimal(src, op == Op.Daa, sign);
            case Op.Mul:
                return Exact(a * src);
            case Op.Mulh:
                return Plain((a * src - Low(a * src)) / 387_420_489);
            case Op.Div:
                return Plain(SignedQuotient(a, src));
            case Op.Mod:
                return Plain(a - (SignedQuotient(a, src) * src));
            default:
                throw new ArgumentOutOfRangeException(nameof(op));
        }
    }

    /// <summary>
    /// Digit by digit from the right, for the number without its sign. After a sum a digit is too large when it is 10 or more, or when it
    /// has turned negative because three trits end at 13; after a difference when it is negative. Three trits keep what is left modulo 27.
    /// </summary>
    private static (long Y, int S, int C) Decimal(long word, bool sum, int sign)
    {
        int[] trits = Trits(word * sign);
        long result = 0;
        long place = 1;
        int over = 0;
        bool wrong = false;
        for (int i = 0; i < Width; i += 3)
        {
            int digit = trits[i] + (3 * trits[i + 1]) + (9 * trits[i + 2]);
            wrong = sum ? digit < 0 || digit + over >= 10 : digit + over < 0;
            int right = digit + over + (wrong ? (sum ? -10 : 10) : 0);
            over = wrong && (!sum || digit >= 0) ? (sum ? 1 : -1) : 0;
            result += (right < -13 ? right + 27 : right) * place;
            place *= 27;
        }
        int left = wrong ? (sum ? sign : -sign) : 0;
        return (result * sign, left != 0 ? left : Math.Sign(result * sign), left);
    }

    /// <summary>S is the sign of the exact value, C the sign of what does not fit.</summary>
    private static (long Y, int S, int C) Exact(long value)
    {
        return (Low(value), Math.Sign(value), value > Max ? 1 : value < -Max ? -1 : 0);
    }

    private static (long Y, int S, int C) Plain(long value)
    {
        return (value, Math.Sign(value), 0);
    }

    private static long SignedQuotient(long a, long b)
    {
        long size = Math.Abs(a) / Math.Abs(b);
        return (a < 0) == (b < 0) ? size : -size;
    }

    private static int Count(long src)
    {
        int[] trits = Trits(src);
        return trits[0] + (3 * trits[1]) + (9 * trits[2]);
    }

    private static (long Y, int S, int C) Move(long a, int up, bool around)
    {
        int[] from = Trits(a);
        int[] to = new int[Width];
        for (int i = 0; i < Width; i++)
        {
            int place = i + up;
            if (around)
            {
                to[(place + Width) % Width] = from[i];
            }
            else if (place is >= 0 and < Width)
            {
                to[place] = from[i];
            }
        }
        return Plain(Value(to));
    }

    private static (long Y, int S, int C) PerTrit(long a, long b, Func<int, int, int> function)
    {
        return Plain(Value(Trits(a).Zip(Trits(b), function).ToArray()));
    }

    private static long Low(long value)
    {
        return Value(Trits(value));
    }

    private static int[] Trits(long value)
    {
        int[] trits = new int[Width];
        for (int i = 0; i < Width; i++)
        {
            long rest = value % 3;
            trits[i] = rest == 2 ? -1 : rest == -2 ? 1 : (int)rest;
            value = (value - trits[i]) / 3;
        }
        return trits;
    }

    private static long Value(int[] trits)
    {
        long value = 0;
        for (int i = trits.Length - 1; i >= 0; i--)
        {
            value = (value * 3) + trits[i];
        }
        return value;
    }

    private static long SumOfProducts(long a, long b)
    {
        long sum = 0;
        for (int i = 0; i < Width; i++)
        {
            // The lowest trit is the remainder that is nearest to 0.
            long x = ((a % 3) + 4) % 3 - 1;
            long y = ((b % 3) + 4) % 3 - 1;
            sum += x * y;
            a = (a - x) / 3;
            b = (b - y) / 3;
        }
        return sum;
    }
}
