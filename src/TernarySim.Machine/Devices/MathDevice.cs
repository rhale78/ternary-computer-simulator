using TernarySim.Core;

namespace TernarySim.Machine;

/// <summary>
/// The math chip U25: calculates with the numbers of type float of Tern C. Base port 144. It does one small step in each clock cycle, and this class does
/// the same steps as the gates, so that both can take over from each other in the middle of a division.
/// </summary>
public sealed class MathDevice : IPortDevice
{
    public const int Base = 144;

    public const int MantissaTrits = 14;

    // The orders, trits 0 and 1 of COMMAND.
    public const int Add = 1;
    public const int Subtract = -1;
    public const int Compare = 2;
    public const int Multiply = 3;
    public const int Divide = -3;
    public const int FromWhole = 4;

    /// <summary>To a whole number. What stands behind the point is cut off.</summary>
    public const int ToWhole = -4;

    /// <summary>To the nearest whole number.</summary>
    public const int Round = -2;

    /// <summary>Added to an order: pulse line 11 at the end.</summary>
    public const int Tells = 9;

    /// <summary>Weight of trit 3 of STATUS: + while the chip works, - when a result is there.</summary>
    public const int StateTrit = 27;

    /// <summary>All registers in a snapshot.</summary>
    internal const int SavedBytes = 15 * 4;

    private const int Unit = 4_782_969;
    private const int MantissaMask = (Unit - 1) / 2;
    private const int LastStep = 13;

    private readonly InterruptController _interrupts;

    internal MathDevice(InterruptController interrupts)
    {
        _interrupts = interrupts;
    }

    /// <summary>False when the socket is empty. All ports read 0 then, and what is written is lost. A chip that is put in again starts as after a reset.</summary>
    public bool IsThere
    {
        get => field;
        internal set
        {
            field = value;
            if (!value)
            {
                State = new MathState();
            }
        }
    } = true;

    public MathState State { get; internal set; }

    public bool IsBusy => State.Phase != MathPhase.Idle;

    /// <summary>Clock cycles until the result is there, 0 when nothing is going on.</summary>
    public int CyclesLeft
    {
        get
        {
            bool whole = IsWhole(State.Order);
            return State.Phase switch
            {
                MathPhase.Idle => 0,
                MathPhase.Load => State.Order switch
                {
                    FromWhole => 2,
                    Multiply => 16,
                    Divide => 34,
                    _ => whole ? 6 : 4,
                },
                MathPhase.Align => whole ? 5 : 3,
                MathPhase.Shift => 4,
                MathPhase.Look => 3,
                MathPhase.Sum => 2,
                MathPhase.Work => State.Order == Divide ? (2 * (LastStep - State.Step + 1)) + 1 : LastStep - State.Step + 2,
                MathPhase.Back => (2 * (LastStep - State.Step)) + 2,
                _ => 1,
            };
        }
    }

    /// <summary>Cycles until the pulse on line 11, or long.MaxValue when none will come.</summary>
    public long CyclesUntilEvent => State.Tells && IsBusy ? CyclesLeft : long.MaxValue;

    /// <summary>What a program reads at STATUS.</summary>
    public static int StatusOf(in MathState state)
    {
        return state.Sign + (3 * state.Range) + (state.ByNothing ? 9 : 0) + (state.Phase != MathPhase.Idle ? StateTrit : state.Finished ? -StateTrit : 0);
    }

    public int Read(int register)
    {
        if (!IsThere)
        {
            return 0;
        }
        return register switch
        {
            0 => StatusOf(State),
            1 => State.A,
            2 => State.B,
            3 => State.Result,
            4 => MantissaTrits,
            _ => 0,
        };
    }

    public void Write(int register, int value)
    {
        if (!IsThere || IsBusy)
        {
            return;
        }
        if (register == 1)
        {
            State = State with { A = value };
        }
        else if (register == 2)
        {
            State = State with { B = value };
        }
        else if (register == 0)
        {
            int order = T3.Mask(value, 4);
            if (order != 0)
            {
                State = State with { Order = order, Tells = T3.GetTrit(value, 2) > 0, Finished = false, Phase = MathPhase.Load };
            }
        }
    }

    public void Advance(long cycles)
    {
        for (long i = 0; i < cycles && IsBusy; i++)
        {
            Step();
        }
    }

    internal void Reset()
    {
        State = new MathState();
    }

    internal void Save(BinaryWriter writer)
    {
        MathState state = State;
        foreach (int value in new[]
        {
            state.A, state.B, state.Result, state.X, state.Y, state.Exponent, state.Step, (int)state.Phase, state.Order, state.Tells ? 1 : 0, state.Aside,
            state.Sign, state.Range, state.ByNothing ? 1 : 0, state.Finished ? 1 : 0,
        })
        {
            writer.Write(value);
        }
    }

    /// <summary>Every register gets only as many trits as it has.</summary>
    internal void Load(BinaryReader reader)
    {
        int Next(int trits)
        {
            return T3.Mask(T3.Wrap18(reader.ReadInt32()), (T3.Pow3(trits) - 1) / 2);
        }
        MathState state = new MathState
        {
            A = Next(18), B = Next(18), Result = Next(18), X = Next(18), Y = Next(18), Exponent = Next(5), Step = Next(3), Phase = (MathPhase)Next(2), Order = Next(2),
            Tells = Next(1) > 0, Aside = Next(1), Sign = Next(1), Range = Next(1), ByNothing = Next(1) > 0, Finished = Next(1) > 0,
        };
        State = IsThere ? state : new MathState();
    }

    private static bool IsWhole(int order)
    {
        return order is ToWhole or Round;
    }

    private void Step()
    {
        MathState now = State;
        switch (now.Phase)
        {
            case MathPhase.Load:
                State = LoadNumbers(now);
                break;
            case MathPhase.Align when IsWhole(now.Order):
                State = now with { Y = T3.Rol(now.X, -now.Step), Phase = MathPhase.Shift };
                break;
            case MathPhase.Align:
                State = now with { Y = T3.Shr(now.Y, now.Step), Phase = MathPhase.Sum };
                break;
            case MathPhase.Shift:
                State = now with { X = T3.Shr(now.X, now.Step), Phase = MathPhase.Look };
                break;
            case MathPhase.Look:
                // The trits that fell out stand at the top of Y. When they pull to the other side, the number that is left is one too far from 0.
                int cut = now.Order == ToWhole ? T3.Consensus(Math.Sign(now.X + now.Y), -SignOf(now.A)) : 0;
                State = now with { Aside = cut, Phase = MathPhase.Sum };
                break;
            case MathPhase.Sum:
                State = now with { X = T3.Wrap18(IsWhole(now.Order) ? now.X + now.Aside : now.X + now.Y), Phase = MathPhase.Pack };
                break;
            case MathPhase.Work when now.Order == Divide:
                int rest = T3.Shl(now.X, 1);
                int side = Math.Sign(now.X);
                State = now with { X = T3.Wrap18(rest - (side * SignOf(now.B) * Divisor(now))), Y = rest, Aside = side, Phase = MathPhase.Back };
                break;
            case MathPhase.Work:
                State = Counted(now with { X = T3.Wrap18(T3.Shr(now.X, 1) + (T3.GetTrit(now.A, now.Step) * Divisor(now))) });
                break;
            case MathPhase.Back:
                State = Counted(FinishDigit(now));
                break;
            case MathPhase.Pack:
                State = PackResult(now);
                if (now.Tells)
                {
                    _interrupts.Pulse(InterruptController.MathLine);
                }
                break;
            default:
                State = now with { Phase = MathPhase.Idle };
                break;
        }
    }

    private static int Mantissa(int word)
    {
        return T3.Mask(word, MantissaMask);
    }

    /// <summary>The first trit of the mantissa. In a number that is not 0 it is never 0.</summary>
    private static int SignOf(int word)
    {
        return T3.GetTrit(word, MantissaTrits - 1);
    }

    private static int Divisor(MathState now)
    {
        return 9 * Mantissa(now.B);
    }

    private static MathState LoadNumbers(MathState now)
    {
        int order = now.Order;
        bool whole = IsWhole(order);
        bool sums = order is Add or Subtract or Compare;
        int a = Mantissa(now.A);
        int b = order is Subtract or Compare ? -Mantissa(now.B) : Mantissa(now.B);
        int exponentA = (now.A - a) / Unit;
        int exponentB = (now.B - Mantissa(now.B)) / Unit;
        int exponent = whole ? exponentA - LastStep : order == Multiply ? exponentA + exponentB + 1 : exponentA - exponentB;
        // The number with the larger exponent goes to X. A 0 has none, so it is always the smaller one.
        bool swaps = sums && (SignOf(now.A) == 0 || (exponent < 0 && SignOf(now.B) != 0));
        bool isFar = Math.Abs(exponent) > LastStep;
        int first = 27 * (swaps ? b : a);
        int second = 27 * (swaps ? a : b);
        int shift = T3.ShiftCount(whole || swaps ? -exponent : exponent);
        return now with
        {
            X = sums ? first : order == Multiply || (whole && isFar) ? 0 : order == FromWhole ? now.A : a,
            Y = isFar ? 0 : second,
            Exponent = order == FromWhole ? 16 : !sums ? exponent : swaps ? exponentB : exponentA,
            Step = order == Multiply ? 0 : order == Divide ? -2 : shift,
            Range = whole && exponent > 4 ? 1 : 0,
            Phase = order == FromWhole ? MathPhase.Pack : order is Multiply or Divide ? MathPhase.Work : MathPhase.Align,
        };
    }

    /// <summary>
    /// Y is the rest without the divisor, X the rest with it. The one nearer to 0 stays. When both are equally near, the one with the sign of the first
    /// number stays: so a result in the middle between two numbers goes towards 0, as in the software.
    /// </summary>
    private static MathState FinishDigit(MathState now)
    {
        int nearer = Math.Sign((long)now.X + now.Y);
        nearer = nearer != 0 ? nearer : -SignOf(now.A);
        bool takes = now.Aside != 0 && nearer == now.Aside;
        int digit = now.Aside * SignOf(now.B);
        return now with
        {
            X = takes ? now.X : T3.Wrap18(now.X + (digit * Divisor(now))),
            Result = T3.Shl(now.Result, 1) + (takes ? digit : 0),
        };
    }

    private static MathState Counted(MathState next)
    {
        return next with
        {
            Step = T3.ShiftCount(next.Step + 1),
            Phase = next.Step == LastStep ? MathPhase.Pack : MathPhase.Work,
        };
    }

    private static MathState PackResult(MathState now)
    {
        bool whole = IsWhole(now.Order);
        bool compares = now.Order == Compare;
        int number = now.Order == Divide ? T3.Shl(now.Result, 2) : now.X;
        int first = T3.WordTrits - 1;
        while (first > 0 && T3.GetTrit(number, first) == 0)
        {
            first--;
        }
        int mantissa = Mantissa(T3.Shr(number, first - LastStep));
        int exponent = now.Exponent + first - 16;
        bool byNothing = now.Order == Divide && SignOf(now.B) == 0;
        bool isEnd = byNothing || now.Range > 0;
        int sign = isEnd ? SignOf(now.A) : SignOf(mantissa);
        int range = sign == 0 ? 0 : isEnd ? now.Range : whole || compares ? 0 : exponent > 40 ? 1 : exponent < -40 ? -1 : 0;
        int result;
        if (sign == 0 || range < 0)
        {
            sign = 0;
            result = 0;
        }
        else if (compares)
        {
            result = sign;
        }
        else if (range > 0 || isEnd)
        {
            result = whole ? sign * T3.WordMax : (40 * Unit) + (sign * MantissaMask);
        }
        else
        {
            result = whole ? now.X : (exponent * Unit) + mantissa;
        }
        return now with { Result = result, Sign = sign, Range = range, ByNothing = byNothing, Finished = true, Phase = MathPhase.Idle };
    }
}
