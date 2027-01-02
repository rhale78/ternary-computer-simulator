using TernarySim.Core;

namespace TernarySim.Machine;

/// <summary>
/// The binary coprocessor U27: calculates with 32 bits, and turns ternary numbers into binary ones and back. Base port 135. It does one small step in each
/// clock cycle, and this class does the same steps as the gates, so that both can take over from each other at any time.
/// </summary>
public sealed class BinaryDevice : IPortDevice
{
    public const int Base = 135;

    public const int Bits = 32;

    // The registers.
    public const int OrderPort = 0;

    /// <summary>Write: a number becomes the 32 bits of A, two's complement. Read: the number that <see cref="ToNumber"/> or <see cref="ToHalf"/> has made.</summary>
    public const int NumberPort = 1;

    /// <summary>Write: a number becomes the 32 bits of B.</summary>
    public const int SecondPort = 2;

    /// <summary>Write: a number from 0 to 65535 comes into A from below, and what was there moves up by 16 places. Two writes, the upper half first, fill A.</summary>
    public const int HalfPort = 3;

    /// <summary>The same for B.</summary>
    public const int SecondHalfPort = 4;

    /// <summary>Write: a word with two bytes, the first one in the lower tryte. A is a CRC-32 and takes them in.</summary>
    public const int BytesPort = -1;

    /// <summary>The bits 0 to 15 of A as they are, each in a trit: 0 or 1. Reading and writing take no time.</summary>
    public const int LowPort = -2;

    /// <summary>The bits 16 to 31.</summary>
    public const int UpperPort = -3;

    /// <summary>Always reads 32. A board without the chip reads 0.</summary>
    public const int BitsPort = -4;

    // The orders, three trits.
    public const int And = 1;
    public const int Or = 2;
    public const int Xor = 3;
    public const int Not = 4;
    public const int Add = 5;
    public const int Subtract = 6;
    public const int Multiply = 7;
    public const int Divide = 8;
    public const int ShiftLeft = 9;
    public const int ShiftRight = 10;

    /// <summary>To the right, and the sign stays.</summary>
    public const int ShiftSigned = 11;

    public const int Rotate = 12;

    /// <summary>A and the upper half change places.</summary>
    public const int Exchange = 13;

    /// <summary>B becomes what A is.</summary>
    public const int Copy = -1;

    /// <summary>A, seen as two's complement, becomes a ternary number. A stays as it is.</summary>
    public const int ToNumber = -2;

    /// <summary>The upper 16 bits of A become a number from 0 to 65535, and A turns by 16 places. The same order again gives the lower half, and A is as before.</summary>
    public const int ToHalf = -3;

    // What a write to another port starts. As orders they are ignored.
    internal const int FromNumber = -4;
    internal const int SecondFromNumber = -5;
    internal const int FromHalf = -6;
    internal const int SecondFromHalf = -7;
    internal const int FromBytes = -8;

    /// <summary>Weight of trit 3 of STATUS: + while the chip works, - when a result is there.</summary>
    public const int StateTrit = 27;

    /// <summary>All registers in a snapshot.</summary>
    internal const int SavedBytes = 10 * 4;

    /// <summary>The polynomial of CRC-32, the lowest bit first.</summary>
    public const uint Polynomial = 0xEDB88320;

    // A ternary number becomes binary digit by digit: three times what is there, and the next trit. Adding -1 would need a second kind of adder,
    // so each trit counts one more, 0 to 2. All these ones together are the same for every number, and so a start value can take them
    // back in advance: it is a number that, tripled so many times, has just become minus their sum. In 32 bits such a number always exists.
    internal const uint StartOfNumber = 0x8F13187C;
    internal const uint StartOfHalf = 0x48222F99;
    internal const uint StartOfByte = 0x2EB4;

    private const int TritsOfNumber = 18;
    private const int TritsOfHalf = 11;
    private const int TritsOfByte = 6;

    public BinaryState State { get; internal set; }

    public bool IsBusy => State.Phase != BinaryPhase.Idle;

    /// <summary>What a program reads at STATUS: the sign of A, carry, overflow, and whether the chip works.</summary>
    public static int StatusOf(in BinaryState state)
    {
        return Math.Sign((int)state.A) + (state.Carry ? 3 : 0) + (state.Overflow ? 9 : 0) + (state.Phase != BinaryPhase.Idle ? StateTrit : state.Finished ? -StateTrit : 0);
    }

    public int Read(int register)
    {
        return register switch
        {
            OrderPort => StatusOf(State),
            NumberPort => State.Number,
            LowPort => Coded(State.A & 0xFFFF),
            UpperPort => Coded(State.A >> 16),
            BitsPort => Bits,
            _ => 0,
        };
    }

    public void Write(int register, int value)
    {
        if (IsBusy)
        {
            return;
        }
        switch (register)
        {
            case OrderPort:
                int order = T3.Mask(value, 13);
                if (order is >= ToHalf and not 0)
                {
                    Start(order, State.Number);
                }
                break;
            case NumberPort:
                Start(FromNumber, value);
                break;
            case SecondPort:
                Start(SecondFromNumber, value);
                break;
            // The first trit that counts has to be the highest one of the register.
            case HalfPort:
                Start(FromHalf, T3.Shl(value, TritsOfNumber - TritsOfHalf));
                break;
            case SecondHalfPort:
                Start(SecondFromHalf, T3.Shl(value, TritsOfNumber - TritsOfHalf));
                break;
            case BytesPort:
                Start(FromBytes, (T3.Mask(T3.Hi(value), 364) * 27 * T3.TryteMod) + (T3.Mask(T3.Lo(value), 364) * 27));
                break;
            case LowPort:
                State = State with { A = (State.A & 0xFFFF0000) | Plain(value), Finished = true };
                break;
            case UpperPort:
                State = State with { A = (State.A & 0xFFFF) | (Plain(value) << 16), Finished = true };
                break;
        }
    }

    public void Advance(long cycles)
    {
        for (long i = 0; i < cycles && IsBusy; i++)
        {
            Move();
        }
    }

    internal void Reset()
    {
        State = new BinaryState();
    }

    internal void Save(BinaryWriter writer)
    {
        BinaryState state = State;
        foreach (int value in new[]
        {
            (int)state.A, (int)state.B, (int)state.High, state.Number, state.Count, (int)state.Phase, state.Job, state.Carry ? 1 : 0, state.Overflow ? 1 : 0, state.Finished ? 1 : 0,
        })
        {
            writer.Write(value);
        }
    }

    /// <summary>Every register gets only what fits into it. A chip in the middle of something that cannot be starts as after a reset.</summary>
    internal void Load(BinaryReader reader)
    {
        BinaryState state = new BinaryState
        {
            A = reader.ReadUInt32(), B = reader.ReadUInt32(), High = reader.ReadUInt32(), Number = T3.Wrap18(reader.ReadInt32()), Count = reader.ReadInt32() & 63,
            Phase = (BinaryPhase)T3.Mask(T3.Wrap18(reader.ReadInt32()), 4), Job = T3.Mask(T3.Wrap18(reader.ReadInt32()), 13), Carry = reader.ReadInt32() > 0, Overflow = reader.ReadInt32() > 0,
            Finished = reader.ReadInt32() > 0,
        };
        bool canBe = state.Phase switch
        {
            BinaryPhase.Idle or BinaryPhase.Begin or BinaryPhase.End => state.Count <= Bits,
            BinaryPhase.Step => state.Count is > 0 and <= Bits && HasSteps(state.Job),
            BinaryPhase.Join => state.Count == 0,
            BinaryPhase.Sum => state.Count is > 0 and <= 4,
            _ => false,
        };
        State = canBe ? state : new BinaryState();
    }

    private static bool HasSteps(int job)
    {
        return job is (>= Multiply and <= Rotate) or (<= ToNumber and >= FromBytes);
    }

    /// <summary>16 bits as trits.</summary>
    private static int Coded(uint bits)
    {
        int word = 0;
        for (int i = 15; i >= 0; i--)
        {
            word = (3 * word) + (int)((bits >> i) & 1);
        }
        return word;
    }

    /// <summary>Trits as 16 bits. Only + is a 1.</summary>
    private static uint Plain(int word)
    {
        uint bits = 0;
        for (int i = 0; i < 16; i++)
        {
            bits |= T3.GetTrit(word, i) > 0 ? 1u << i : 0;
        }
        return bits;
    }

    private void Start(int job, int number)
    {
        State = State with { Job = job, Number = number, Phase = BinaryPhase.Begin };
    }

    private void Move()
    {
        BinaryState now = State;
        State = now.Phase switch
        {
            BinaryPhase.Begin => First(now),
            BinaryPhase.Step => Counted(StepOf(now), now.Job == FromBytes ? BinaryPhase.Join : BinaryPhase.End),
            BinaryPhase.Join => now with { A = now.A ^ ((now.High & 0xFF) | ((now.High >> 8) & 0xFF00)), Count = 4, Phase = BinaryPhase.Sum },
            BinaryPhase.Sum => Counted(now with { A = Four(now.A) }, BinaryPhase.Idle),
            _ => Last(now) with { Phase = BinaryPhase.Idle, Finished = true },
        };
    }

    /// <summary>One step less is left. After the last one comes the phase <paramref name="then"/>.</summary>
    private static BinaryState Counted(in BinaryState next, BinaryPhase then)
    {
        bool isLast = next.Count == 1;
        return next with { Count = (next.Count - 1) & 63, Phase = isLast ? then : next.Phase, Finished = isLast && then == BinaryPhase.Idle };
    }

    private static BinaryState First(in BinaryState now)
    {
        int steps = now.Job switch
        {
            Multiply or Divide or ToNumber => Bits,
            ToHalf => Bits / 2,
            ShiftLeft or ShiftRight or ShiftSigned or Rotate => (int)(now.B % Bits),
            FromNumber or SecondFromNumber => TritsOfNumber,
            FromHalf or SecondFromHalf => TritsOfHalf,
            FromBytes => TritsOfByte,
            _ => 0,
        };
        return now with
        {
            High = now.Job switch
            {
                Multiply or Divide => 0,
                FromNumber or SecondFromNumber => StartOfNumber,
                FromHalf or SecondFromHalf => StartOfHalf,
                FromBytes => StartOfByte * 0x10001,
                _ => now.High,
            },
            Number = now.Job is ToNumber or ToHalf ? 0 : now.Number,
            Carry = false,
            Overflow = false,
            Count = steps,
            Phase = steps == 0 ? BinaryPhase.End : BinaryPhase.Step,
            Finished = false,
        };
    }

    private static BinaryState StepOf(in BinaryState now)
    {
        uint a = now.A;
        switch (now.Job)
        {
            case Multiply:
                // The lowest bit of A says whether B counts. Then all 64 bits move down, and A makes room for the sum from above.
                ulong sum = (ulong)now.High + ((a & 1) > 0 ? now.B : 0);
                return now with { High = (uint)(sum >> 1), A = (a >> 1) | ((uint)sum << 31) };
            case Divide:
                // All 64 bits move up. Where B fits into the rest, it is taken off and the quotient gets a 1.
                ulong rest = ((ulong)now.High << 1) | (a >> 31);
                bool fits = rest >= now.B;
                return now with { High = (uint)(fits ? rest - now.B : rest), A = (a << 1) | (fits ? 1u : 0) };
            case ShiftLeft:
                return now with { A = a << 1, Carry = a >> 31 > 0 };
            case ShiftRight:
                return now with { A = a >> 1, Carry = (a & 1) > 0 };
            case ShiftSigned:
                return now with { A = (uint)((int)a >> 1), Carry = (a & 1) > 0 };
            case Rotate:
                return now with { A = uint.RotateLeft(a, 1), Carry = a >> 31 > 0 };
            case ToNumber:
            case ToHalf:
                // Twice the number and the next bit. The first bit of two's complement counts -1.
                int bit = (int)(a >> 31);
                int twice = (2 * now.Number) + (now.Count == Bits ? -bit : bit);
                int word = T3.Wrap18(twice);
                return now with { A = uint.RotateLeft(a, 1), Number = word, Overflow = now.Overflow || word != twice };
            case FromBytes:
                // Two sums of 16 bits side by side, one for each tryte.
                uint low = Triple(now.High & 0xFFFF, T3.GetTrit(now.Number, T3.TryteTrits - 1)) & 0xFFFF;
                return now with { High = (Triple(now.High >> 16, T3.GetTrit(now.Number, T3.WordTrits - 1)) << 16) | low, Number = T3.Shl(now.Number, 1) };
            default:
                return now with { High = Triple(now.High, T3.GetTrit(now.Number, T3.WordTrits - 1)), Number = T3.Shl(now.Number, 1) };
        }
    }

    private static uint Triple(uint number, int trit)
    {
        return (3 * number) + (uint)(trit + 1);
    }

    private static uint Four(uint sum)
    {
        for (int i = 0; i < 4; i++)
        {
            sum = (sum >> 1) ^ ((sum & 1) > 0 ? Polynomial : 0);
        }
        return sum;
    }

    private static BinaryState Last(in BinaryState now)
    {
        uint a = now.A;
        uint b = now.B;
        uint sum = a + b;
        uint difference = a - b;
        return now.Job switch
        {
            And => now with { A = a & b },
            Or => now with { A = a | b },
            Xor => now with { A = a ^ b },
            Not => now with { A = ~a },
            Add => now with { A = sum, Carry = sum < a, Overflow = ((a ^ sum) & (b ^ sum)) >> 31 > 0 },
            Subtract => now with { A = difference, Carry = a < b, Overflow = ((a ^ b) & (a ^ difference)) >> 31 > 0 },
            Exchange => now with { A = now.High, High = a },
            Copy => now with { B = a },
            FromNumber => now with { A = now.High },
            SecondFromNumber => now with { B = now.High },
            FromHalf => now with { A = (a << 16) | (now.High & 0xFFFF) },
            SecondFromHalf => now with { B = (b << 16) | (now.High & 0xFFFF) },
            _ => now,
        };
    }
}
