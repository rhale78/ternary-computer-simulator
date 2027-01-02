using System.Runtime.CompilerServices;
using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Machine;

/// <summary>Picks, at compile time, what the inner loop does besides executing.</summary>
internal interface ILoopMode
{
    static abstract bool Exact { get; }

    static abstract bool Watched { get; }

    /// <summary>Counts bus transactions in the loop itself while nothing else takes time.</summary>
    static abstract bool BusBound { get; }

    /// <summary>Counts through the table of <see cref="TimingModel"/> while instructions come from the cache.</summary>
    static abstract bool Cached { get; }

    /// <summary>Stops before an instruction that may still be in Decode when the next event comes, see <see cref="FastEngine.MeetRequest"/>.</summary>
    static abstract bool Near { get; }
}

internal readonly struct Quick : ILoopMode
{
    public static bool Exact => false;

    public static bool Watched => false;

    public static bool BusBound => false;

    public static bool Cached => false;

    public static bool Near => false;
}

internal readonly struct QuickWatched : ILoopMode
{
    public static bool Exact => false;

    public static bool Watched => true;

    public static bool BusBound => false;

    public static bool Cached => false;

    public static bool Near => false;
}

internal readonly struct Exact : ILoopMode
{
    static bool ILoopMode.Exact => true;

    public static bool Watched => false;

    public static bool BusBound => false;

    public static bool Cached => false;

    public static bool Near => false;
}

/// <summary>Exact timing for caches that are switched off, see <see cref="TimingModel.BusBound"/>.</summary>
internal readonly struct ExactBusBound : ILoopMode
{
    static bool ILoopMode.Exact => true;

    public static bool Watched => false;

    public static bool BusBound => true;

    public static bool Cached => false;

    public static bool Near => false;
}

/// <summary>Exact timing for an instruction cache that is switched on, see <see cref="TimingModel.Cached"/>.</summary>
internal readonly struct ExactCached : ILoopMode
{
    static bool ILoopMode.Exact => true;

    public static bool Watched => false;

    public static bool BusBound => false;

    static bool ILoopMode.Cached => true;

    public static bool Near => false;
}

internal readonly struct ExactWatched : ILoopMode
{
    public static bool Exact => true;

    public static bool Watched => true;

    public static bool BusBound => false;

    public static bool Cached => false;

    public static bool Near => false;
}

/// <summary>Exact timing for the last instructions before an event that may interrupt them.</summary>
internal readonly struct ExactNear : ILoopMode
{
    static bool ILoopMode.Exact => true;

    public static bool Watched => false;

    public static bool BusBound => false;

    public static bool Cached => false;

    static bool ILoopMode.Near => true;
}

public sealed unsafe partial class FastEngine
{
    private const int Max = T3.WordMax;
    private const int Mod = T3.WordMod;
    private const int Tryte = T3.TryteMod;

    /// <summary>What a jump, call or return did.</summary>
    private enum Flow
    {
        Straight,
        Always,
        Taken,
        NotTaken,
        InExecute,
        Return,
    }

    /// <summary>
    /// Executes ordinary instructions until the cycle counter reaches the limit (false) or an instruction needs
    /// <see cref="ExecuteSpecial"/> (true; PC points at it and it has not been counted).
    ///
    /// <c>sign</c> and <c>carry</c> hold exact results before wrapping. Their real flags are only worked out by the
    /// instructions that ask: S is the sign of <c>sign</c>, C tells on which side <c>carry</c> leaves the word range.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private bool RunLoop<TMode>(long limit)
        where TMode : struct, ILoopMode
    {
        _table.Reach(_cpu.Pc);
        fixed (int* r = _cpu.Registers)
        fixed (short* ram = _memory.Ram)
        fixed (byte* allPages = _memory.CodePages)
        fixed (long* counts = Statistics.Counts)
        fixed (sbyte* counters = _timing.Counters)
        fixed (Traits* traitsOf = HandlerTable.TraitsOf)
        {
            byte* pages = allPages + ((-MemorySystem.RamMax - MemorySystem.TrackedMin) >> MemorySystem.PageShift);
            // Address 0 of the table; "origin + address" is the entry of an address.
            Decoded* origin = _table.First - MemorySystem.TrackedMin;
            Decoded* outside = _table.First + _table.Size;
            int outsidePc = 0;
            int sign = _cpu.S;
            int carry = _cpu.C * (Max + 1);
            long cycles = _cpu.Cycles;
            long executed = _cpu.Instructions;
            // While somebody watches, CpuState moves along with every instruction.
            long firstCycle = cycles;
            long firstExecuted = executed;
            QuickCosts(out int fetchCost, out int dataCost);
            Decoded* ip = _table.Covers(_cpu.Pc) ? origin + _cpu.Pc : outside;
            if (ip == outside)
            {
                outsidePc = _cpu.Pc;
            }
            bool special = false;

            // While only bus transactions take time, the loop counts them itself, see TimingModel.TryHandOver. The two
            // amounts are the cycles of data transfers that instructions further down the pipeline still wait for.
            int transaction = 1 + _computer.WaitStates;
            bool simple = false;
            int waiting1 = 0;
            int waiting2 = 0;
            TimingModel.Redirect redirect1 = TimingModel.Redirect.None;
            if (TMode.BusBound)
            {
                simple = _timing.TryHandOver(out bool first, out bool second, out redirect1);
                waiting1 = first ? transaction : 0;
                waiting2 = second ? transaction : 0;
            }
            bool predicts = _timing.Predicts;

            // While instructions come from the cache, one number stands for the state of the pipeline.
            int situation = TimingModel.NoSituation;
            uint late1 = 0;
            int sequential1 = 0;
            int guess1 = TimingModel.NoGuess;
            long dataHits = 0;
            ulong* transitions = _timing.Transitions;
            long* busSteps = _timing.BusSteps;
            byte* cachedCode = _timing.Instructions.Flags;
            CacheModel dataTrytes = _timing.Data;
            bool dataCache = _timing.HasDataCache;
            if (TMode.Cached)
            {
                situation = _timing.EnterTable(out redirect1, out late1, out sequential1, out guess1);
            }

            // Neither can change in here: whatever switches them ends the loop.
            bool guarded = IsGuarded;
            byte* rights = _rights;

            while (cycles < limit)
            {
                if (TMode.Near && _timing.LatestDecode(ip == outside ? outsidePc : (int)(ip - origin)) >= _meets)
                {
                    break;
                }
                if (TMode.Watched)
                {
                    if (ip->Handler == Handler.Decode)
                    {
                        _table.Fill((int)(ip - origin));
                    }
                    _cpu.Pc = ip == outside ? outsidePc : (int)(ip - origin);
                    _cpu.S = Math.Sign(sign);
                    _cpu.C = CarryOf(carry);
                    _cpu.Cycles = cycles;
                    _cpu.Instructions = executed;
                    if (!TMode.Exact)
                    {
                        // The history notes the counters before every instruction.
                        ChargeQuickly(executed - firstExecuted, cycles - firstCycle);
                        firstExecuted = executed;
                        firstCycle = cycles;
                    }
                    if (!Inspect(ip))
                    {
                        break;
                    }
                }
                Decoded* at = ip;
                int address = 0;
                bool touched = true;
                int data = 0;
                Flow flow = Flow.Straight;
                Handler handler = ip->Handler;
                switch (handler)
                {
                    case Handler.Decode:
                        _table.Fill((int)(ip - origin));
                        continue;
                    default:
                        special = true;
                        goto Leave;
                    Refused:
                        // Nothing has changed yet. ExecuteSpecial raises the trap.
                        special = true;
                        goto Leave;
                    case Handler.Nop:
                    {
                        ip++;
                        break;
                    }
                    case Handler.MovReg:
                    {
                        r[at->Rd] = r[at->Rs];
                        ip++;
                        break;
                    }
                    case Handler.MovImm:
                    {
                        r[at->Rd] = at->Value;
                        ip += at->Length;
                        break;
                    }
                    case Handler.AddReg:
                    {
                        int exact = r[at->Rd] + r[at->Rs];
                        sign = exact;
                        carry = exact;
                        r[at->Rd] = Wrap(exact);
                        ip++;
                        break;
                    }
                    case Handler.AddImm:
                    {
                        int exact = r[at->Rs] + at->Value;
                        sign = exact;
                        carry = exact;
                        r[at->Rd] = Wrap(exact);
                        ip += at->Length;
                        break;
                    }
                    case Handler.SubReg:
                    {
                        int exact = r[at->Rd] - r[at->Rs];
                        sign = exact;
                        carry = exact;
                        r[at->Rd] = Wrap(exact);
                        ip++;
                        break;
                    }
                    case Handler.SubImm:
                    {
                        int exact = r[at->Rs] - at->Value;
                        sign = exact;
                        carry = exact;
                        r[at->Rd] = Wrap(exact);
                        ip += at->Length;
                        break;
                    }
                    case Handler.AdcReg:
                    {
                        int exact = r[at->Rd] + r[at->Rs] + CarryOf(carry);
                        sign = exact;
                        carry = exact;
                        r[at->Rd] = Wrap(exact);
                        ip++;
                        break;
                    }
                    case Handler.AdcImm:
                    {
                        int exact = r[at->Rs] + at->Value + CarryOf(carry);
                        sign = exact;
                        carry = exact;
                        r[at->Rd] = Wrap(exact);
                        ip += at->Length;
                        break;
                    }
                    case Handler.SbbReg:
                    {
                        int exact = r[at->Rd] - r[at->Rs] + CarryOf(carry);
                        sign = exact;
                        carry = exact;
                        r[at->Rd] = Wrap(exact);
                        ip++;
                        break;
                    }
                    case Handler.SbbImm:
                    {
                        int exact = r[at->Rs] - at->Value + CarryOf(carry);
                        sign = exact;
                        carry = exact;
                        r[at->Rd] = Wrap(exact);
                        ip += at->Length;
                        break;
                    }
                    case Handler.CmpReg:
                    {
                        sign = r[at->Rd] - r[at->Rs];
                        carry = sign;
                        ip++;
                        break;
                    }
                    case Handler.CmpImm:
                    {
                        sign = r[at->Rs] - at->Value;
                        carry = sign;
                        ip += at->Length;
                        break;
                    }
                    case Handler.Neg:
                    {
                        sign = -r[at->Rs];
                        carry = 0;
                        r[at->Rd] = sign;
                        ip++;
                        break;
                    }
                    case Handler.Abs:
                    {
                        sign = Math.Abs(r[at->Rs]);
                        carry = 0;
                        r[at->Rd] = sign;
                        ip++;
                        break;
                    }
                    case Handler.Sgn:
                    {
                        sign = Math.Sign(r[at->Rs]);
                        carry = 0;
                        r[at->Rd] = sign;
                        ip++;
                        break;
                    }
                    case Handler.Test:
                    {
                        sign = r[at->Rd];
                        carry = 0;
                        ip++;
                        break;
                    }
                    case Handler.AndReg:
                    {
                        sign = T3.Min(r[at->Rd], r[at->Rs]);
                        carry = 0;
                        r[at->Rd] = sign;
                        ip++;
                        break;
                    }
                    case Handler.AndImm:
                    {
                        sign = T3.Min(r[at->Rs], at->Value);
                        carry = 0;
                        r[at->Rd] = sign;
                        ip += at->Length;
                        break;
                    }
                    case Handler.OrReg:
                    {
                        sign = T3.Max(r[at->Rd], r[at->Rs]);
                        carry = 0;
                        r[at->Rd] = sign;
                        ip++;
                        break;
                    }
                    case Handler.OrImm:
                    {
                        sign = T3.Max(r[at->Rs], at->Value);
                        carry = 0;
                        r[at->Rd] = sign;
                        ip += at->Length;
                        break;
                    }
                    case Handler.XorReg:
                    {
                        sign = T3.Sum(r[at->Rd], r[at->Rs]);
                        carry = 0;
                        r[at->Rd] = sign;
                        ip++;
                        break;
                    }
                    case Handler.XorImm:
                    {
                        sign = T3.Sum(r[at->Rs], at->Value);
                        carry = 0;
                        r[at->Rd] = sign;
                        ip += at->Length;
                        break;
                    }
                    case Handler.MskReg:
                    {
                        sign = T3.Mask(r[at->Rd], r[at->Rs]);
                        carry = 0;
                        r[at->Rd] = sign;
                        ip++;
                        break;
                    }
                    case Handler.MskImm:
                    {
                        sign = T3.Mask(r[at->Rs], at->Value);
                        carry = 0;
                        r[at->Rd] = sign;
                        ip += at->Length;
                        break;
                    }
                    case Handler.CnsReg:
                    {
                        sign = T3.Consensus(r[at->Rd], r[at->Rs]);
                        carry = 0;
                        r[at->Rd] = sign;
                        ip++;
                        break;
                    }
                    case Handler.CnsImm:
                    {
                        sign = T3.Consensus(r[at->Rs], at->Value);
                        carry = 0;
                        r[at->Rd] = sign;
                        ip += at->Length;
                        break;
                    }
                    case Handler.DotReg:
                    {
                        r[at->Rd] = T3.Dot(r[at->Rd], r[at->Rs]);
                        ip++;
                        break;
                    }
                    case Handler.DotImm:
                    {
                        r[at->Rd] = T3.Dot(r[at->Rs], at->Value);
                        ip += at->Length;
                        break;
                    }
                    case Handler.ShlReg:
                    {
                        sign = T3.Shl(r[at->Rd], r[at->Rs]);
                        carry = 0;
                        r[at->Rd] = sign;
                        ip++;
                        break;
                    }
                    case Handler.ShlImm:
                    {
                        sign = T3.Shl(r[at->Rs], at->Value);
                        carry = 0;
                        r[at->Rd] = sign;
                        ip += at->Length;
                        break;
                    }
                    case Handler.ShrReg:
                    {
                        sign = T3.Shr(r[at->Rd], r[at->Rs]);
                        carry = 0;
                        r[at->Rd] = sign;
                        ip++;
                        break;
                    }
                    case Handler.ShrImm:
                    {
                        sign = T3.Shr(r[at->Rs], at->Value);
                        carry = 0;
                        r[at->Rd] = sign;
                        ip += at->Length;
                        break;
                    }
                    case Handler.RolReg:
                    {
                        sign = T3.Rol(r[at->Rd], r[at->Rs]);
                        carry = 0;
                        r[at->Rd] = sign;
                        ip++;
                        break;
                    }
                    case Handler.RolImm:
                    {
                        sign = T3.Rol(r[at->Rs], at->Value);
                        carry = 0;
                        r[at->Rd] = sign;
                        ip += at->Length;
                        break;
                    }
                    case Handler.Nti:
                    {
                        sign = T3.Nti(r[at->Rs]);
                        carry = 0;
                        r[at->Rd] = sign;
                        ip++;
                        break;
                    }
                    case Handler.Pti:
                    {
                        sign = T3.Pti(r[at->Rs]);
                        carry = 0;
                        r[at->Rd] = sign;
                        ip++;
                        break;
                    }
                    case Handler.Daa:
                    case Handler.Das:
                    {
                        int value = CodedDecimal.Adjust(r[at->Rs], Math.Sign(sign), handler == Handler.Daa, out int over);
                        // The carry is kept as an exact value: beyond the range of a word when there is one.
                        carry = over * (Max + 1);
                        sign = over != 0 ? over : value;
                        r[at->Rd] = value;
                        ip++;
                        break;
                    }
                    case Handler.MulReg:
                    {
                        r[at->Rd] = Multiply(r[at->Rd], r[at->Rs], out sign);
                        carry = sign;
                        ip++;
                        break;
                    }
                    case Handler.MulImm:
                    {
                        r[at->Rd] = Multiply(r[at->Rs], at->Value, out sign);
                        carry = sign;
                        ip += at->Length;
                        break;
                    }
                    case Handler.MulhReg:
                    {
                        sign = MultiplyHigh(r[at->Rd], r[at->Rs]);
                        carry = 0;
                        r[at->Rd] = sign;
                        ip++;
                        break;
                    }
                    case Handler.MulhImm:
                    {
                        sign = MultiplyHigh(r[at->Rs], at->Value);
                        carry = 0;
                        r[at->Rd] = sign;
                        ip += at->Length;
                        break;
                    }
                    case Handler.Mulw:
                    {
                        int first = r[at->Rs];
                        int second = r[at->Rd];
                        sign = MultiplyHigh(first, second);
                        carry = 0;
                        r[at->Rs] = sign;
                        r[at->Rd] = Multiply(first, second, out int _);
                        ip++;
                        break;
                    }
                    case Handler.Divm:
                    {
                        int divisor = r[at->Rd];
                        if (divisor == 0)
                        {
                            special = true;
                            goto Leave;
                        }
                        int quotient = Math.DivRem(r[at->Rs], divisor, out sign);
                        carry = 0;
                        r[at->Rs] = sign;
                        r[at->Rd] = quotient;
                        ip++;
                        break;
                    }
                    case Handler.DivReg:
                    {
                        int divisor = r[at->Rs];
                        if (divisor == 0)
                        {
                            special = true;
                            goto Leave;
                        }
                        sign = r[at->Rd] / divisor;
                        carry = 0;
                        r[at->Rd] = sign;
                        ip++;
                        break;
                    }
                    case Handler.DivImm:
                    {
                        int divisor = at->Value;
                        if (divisor == 0)
                        {
                            special = true;
                            goto Leave;
                        }
                        sign = r[at->Rs] / divisor;
                        carry = 0;
                        r[at->Rd] = sign;
                        ip += at->Length;
                        break;
                    }
                    case Handler.ModReg:
                    {
                        int divisor = r[at->Rs];
                        if (divisor == 0)
                        {
                            special = true;
                            goto Leave;
                        }
                        sign = r[at->Rd] % divisor;
                        carry = 0;
                        r[at->Rd] = sign;
                        ip++;
                        break;
                    }
                    case Handler.ModImm:
                    {
                        int divisor = at->Value;
                        if (divisor == 0)
                        {
                            special = true;
                            goto Leave;
                        }
                        sign = r[at->Rs] % divisor;
                        carry = 0;
                        r[at->Rd] = sign;
                        ip += at->Length;
                        break;
                    }
                    case Handler.Set:
                    {
                        r[at->Rd] = Holds(at->Rs, sign, carry) ? 1 : 0;
                        ip++;
                        break;
                    }
                    case Handler.Jmp:
                    {
                        if (!_table.Covers(at->Value))
                        {
                            outsidePc = at->Value;
                            goto Far;
                        }
                        ip = origin + at->Value;
                        counts[EngineStatistics.JumpSlot]++;
                        flow = Flow.Always;
                        break;
                    }
                    case Handler.JmpLt:
                    {
                        if (sign < 0)
                        {
                            if (!_table.Covers(at->Value))
                            {
                                outsidePc = at->Value;
                                goto Far;
                            }
                            ip = origin + at->Value;
                            counts[EngineStatistics.TakenSlot]++;
                            flow = Flow.Taken;
                        }
                        else
                        {
                            ip += at->Length;
                            flow = Flow.NotTaken;
                        }
                        break;
                    }
                    case Handler.JmpEq:
                    {
                        if (sign == 0)
                        {
                            if (!_table.Covers(at->Value))
                            {
                                outsidePc = at->Value;
                                goto Far;
                            }
                            ip = origin + at->Value;
                            counts[EngineStatistics.TakenSlot]++;
                            flow = Flow.Taken;
                        }
                        else
                        {
                            ip += at->Length;
                            flow = Flow.NotTaken;
                        }
                        break;
                    }
                    case Handler.JmpGt:
                    {
                        if (sign > 0)
                        {
                            if (!_table.Covers(at->Value))
                            {
                                outsidePc = at->Value;
                                goto Far;
                            }
                            ip = origin + at->Value;
                            counts[EngineStatistics.TakenSlot]++;
                            flow = Flow.Taken;
                        }
                        else
                        {
                            ip += at->Length;
                            flow = Flow.NotTaken;
                        }
                        break;
                    }
                    case Handler.JmpGe:
                    {
                        if (sign >= 0)
                        {
                            if (!_table.Covers(at->Value))
                            {
                                outsidePc = at->Value;
                                goto Far;
                            }
                            ip = origin + at->Value;
                            counts[EngineStatistics.TakenSlot]++;
                            flow = Flow.Taken;
                        }
                        else
                        {
                            ip += at->Length;
                            flow = Flow.NotTaken;
                        }
                        break;
                    }
                    case Handler.JmpNe:
                    {
                        if (sign != 0)
                        {
                            if (!_table.Covers(at->Value))
                            {
                                outsidePc = at->Value;
                                goto Far;
                            }
                            ip = origin + at->Value;
                            counts[EngineStatistics.TakenSlot]++;
                            flow = Flow.Taken;
                        }
                        else
                        {
                            ip += at->Length;
                            flow = Flow.NotTaken;
                        }
                        break;
                    }
                    case Handler.JmpLe:
                    {
                        if (sign <= 0)
                        {
                            if (!_table.Covers(at->Value))
                            {
                                outsidePc = at->Value;
                                goto Far;
                            }
                            ip = origin + at->Value;
                            counts[EngineStatistics.TakenSlot]++;
                            flow = Flow.Taken;
                        }
                        else
                        {
                            ip += at->Length;
                            flow = Flow.NotTaken;
                        }
                        break;
                    }
                    case Handler.JmpCs:
                    {
                        if (CarryOf(carry) != 0)
                        {
                            if (!_table.Covers(at->Value))
                            {
                                outsidePc = at->Value;
                                goto Far;
                            }
                            ip = origin + at->Value;
                            counts[EngineStatistics.TakenSlot]++;
                            flow = Flow.Taken;
                        }
                        else
                        {
                            ip += at->Length;
                            flow = Flow.NotTaken;
                        }
                        break;
                    }
                    case Handler.JmpCc:
                    {
                        if (CarryOf(carry) == 0)
                        {
                            if (!_table.Covers(at->Value))
                            {
                                outsidePc = at->Value;
                                goto Far;
                            }
                            ip = origin + at->Value;
                            counts[EngineStatistics.TakenSlot]++;
                            flow = Flow.Taken;
                        }
                        else
                        {
                            ip += at->Length;
                            flow = Flow.NotTaken;
                        }
                        break;
                    }
                    case Handler.JmpReg:
                    {
                        int target = r[at->Rd];
                        if (Holds(at->Rs, sign, carry))
                        {
                            if (!_table.Covers(target))
                            {
                                outsidePc = target;
                                goto Far;
                            }
                            ip = origin + target;
                            counts[EngineStatistics.JumpSlot]++;
                            flow = Flow.InExecute;
                        }
                        else
                        {
                            ip++;
                        }
                        break;
                    }
                    case Handler.Call:
                    {
                        address = Wrap(r[0] - 2);
                        if (guarded && !IsOpen(rights, address, MayWrite))
                        {
                            goto Refused;
                        }
                        StoreWord(ram, pages, address, (int)(at - origin) + at->Length);
                        r[0] = address;
                        if (TMode.Exact)
                        {
                            data = transaction;
                        }
                        else
                        {
                            cycles += dataCost;
                        }
                        if (!_table.Covers(at->Value))
                        {
                            outsidePc = at->Value;
                            goto Far;
                        }
                        ip = origin + at->Value;
                        counts[EngineStatistics.JumpSlot]++;
                        flow = Flow.Always;
                        break;
                    }
                    case Handler.CallIf:
                    {
                        if (Holds(at->Rs, sign, carry))
                        {
                            address = Wrap(r[0] - 2);
                            if (guarded && !IsOpen(rights, address, MayWrite))
                            {
                                goto Refused;
                            }
                            StoreWord(ram, pages, address, (int)(at - origin) + at->Length);
                            r[0] = address;
                            if (TMode.Exact)
                            {
                                data = transaction;
                            }
                            else
                            {
                                cycles += dataCost;
                            }
                            if (!_table.Covers(at->Value))
                            {
                                outsidePc = at->Value;
                                goto Far;
                            }
                            ip = origin + at->Value;
                            counts[EngineStatistics.TakenSlot]++;
                            flow = Flow.Taken;
                        }
                        else
                        {
                            touched = false;
                            ip += at->Length;
                            flow = Flow.NotTaken;
                        }
                        break;
                    }
                    case Handler.CallReg:
                    {
                        if (Holds(at->Rs, sign, carry))
                        {
                            int target = r[at->Rd];
                            address = Wrap(r[0] - 2);
                            if (guarded && !IsOpen(rights, address, MayWrite))
                            {
                                goto Refused;
                            }
                            StoreWord(ram, pages, address, (int)(at - origin) + at->Length);
                            r[0] = address;
                            if (TMode.Exact)
                            {
                                data = transaction;
                            }
                            else
                            {
                                cycles += dataCost;
                            }
                            if (!_table.Covers(target))
                            {
                                outsidePc = target;
                                goto Far;
                            }
                            ip = origin + target;
                            counts[EngineStatistics.JumpSlot]++;
                            flow = Flow.InExecute;
                        }
                        else
                        {
                            touched = false;
                            ip++;
                        }
                        break;
                    }
                    case Handler.Ret:
                    {
                        if (at->Rs == 4 || Holds(at->Rs, sign, carry))
                        {
                            address = r[0];
                            if (guarded && !IsOpen(rights, address, MayRead))
                            {
                                goto Refused;
                            }
                            int target = LoadWord(ram, address);
                            r[0] = Wrap(address + 2);
                            if (TMode.Exact)
                            {
                                data = transaction;
                            }
                            else
                            {
                                cycles += dataCost;
                            }
                            if (!_table.Covers(target))
                            {
                                outsidePc = target;
                                goto Far;
                            }
                            ip = origin + target;
                            counts[EngineStatistics.JumpSlot]++;
                            flow = Flow.Return;
                        }
                        else
                        {
                            touched = false;
                            ip++;
                        }
                        break;
                    }
                    case Handler.Br3:
                    {
                        ip += 3;
                        if (sign != 0)
                        {
                            // Offsets fit nine trits, and the table has a margin of more than that around every region.
                            ip += sign < 0 ? (short)at->Value : at->Value >> 16;
                            counts[EngineStatistics.JumpSlot]++;
                            flow = Flow.InExecute;
                        }
                        break;
                    }
                    case Handler.Djnz:
                    {
                        int left = Wrap(r[at->Rd] - 1);
                        r[at->Rd] = left;
                        if (left != 0)
                        {
                            if (!_table.Covers(at->Value))
                            {
                                outsidePc = at->Value;
                                goto Far;
                            }
                            ip = origin + at->Value;
                            counts[EngineStatistics.TakenSlot]++;
                            flow = Flow.Taken;
                        }
                        else
                        {
                            ip += at->Length;
                            flow = Flow.NotTaken;
                        }
                        break;
                    }
                    case Handler.Ld:
                    {
                        address = Wrap(r[at->Rs] + at->Value);
                        if (guarded && !IsOpen(rights, address, MayRead))
                        {
                            goto Refused;
                        }
                        r[at->Rd] = LoadWord(ram, address);
                        if (TMode.Exact)
                        {
                            data = transaction;
                        }
                        else
                        {
                            cycles += dataCost;
                        }
                        ip += at->Length;
                        break;
                    }
                    case Handler.St:
                    {
                        address = Wrap(r[at->Rs] + at->Value);
                        if (guarded && !IsOpen(rights, address, MayWrite))
                        {
                            goto Refused;
                        }
                        StoreWord(ram, pages, address, r[at->Rd]);
                        if (TMode.Exact)
                        {
                            data = transaction;
                        }
                        else
                        {
                            cycles += dataCost;
                        }
                        ip += at->Length;
                        break;
                    }
                    case Handler.Ldt:
                    {
                        address = Wrap(r[at->Rs] + at->Value);
                        if (guarded && (rights[PageOf(address)] & MayRead) == 0)
                        {
                            goto Refused;
                        }
                        r[at->Rd] = LoadTryte(ram, address);
                        if (TMode.Exact)
                        {
                            data = transaction;
                        }
                        else
                        {
                            cycles += dataCost;
                        }
                        ip += at->Length;
                        break;
                    }
                    case Handler.Stt:
                    {
                        address = Wrap(r[at->Rs] + at->Value);
                        if (guarded && (rights[PageOf(address)] & MayWrite) == 0)
                        {
                            goto Refused;
                        }
                        StoreTryte(ram, pages, address, r[at->Rd]);
                        if (TMode.Exact)
                        {
                            data = transaction;
                        }
                        else
                        {
                            cycles += dataCost;
                        }
                        ip += at->Length;
                        break;
                    }
                    case Handler.Lda:
                    {
                        address = at->Value;
                        if (guarded && !IsOpen(rights, address, MayRead))
                        {
                            goto Refused;
                        }
                        r[at->Rd] = LoadWord(ram, address);
                        if (TMode.Exact)
                        {
                            data = transaction;
                        }
                        else
                        {
                            cycles += dataCost;
                        }
                        ip += at->Length;
                        break;
                    }
                    case Handler.Sta:
                    {
                        address = at->Value;
                        if (guarded && !IsOpen(rights, address, MayWrite))
                        {
                            goto Refused;
                        }
                        StoreWord(ram, pages, address, r[at->Rd]);
                        if (TMode.Exact)
                        {
                            data = transaction;
                        }
                        else
                        {
                            cycles += dataCost;
                        }
                        ip += at->Length;
                        break;
                    }
                    case Handler.Ldta:
                    {
                        address = at->Value;
                        if (guarded && (rights[PageOf(address)] & MayRead) == 0)
                        {
                            goto Refused;
                        }
                        r[at->Rd] = LoadTryte(ram, address);
                        if (TMode.Exact)
                        {
                            data = transaction;
                        }
                        else
                        {
                            cycles += dataCost;
                        }
                        ip += at->Length;
                        break;
                    }
                    case Handler.Stta:
                    {
                        address = at->Value;
                        if (guarded && (rights[PageOf(address)] & MayWrite) == 0)
                        {
                            goto Refused;
                        }
                        StoreTryte(ram, pages, address, r[at->Rd]);
                        if (TMode.Exact)
                        {
                            data = transaction;
                        }
                        else
                        {
                            cycles += dataCost;
                        }
                        ip += at->Length;
                        break;
                    }
                    case Handler.Ldp:
                    {
                        address = r[at->Rs];
                        if (guarded && !IsOpen(rights, address, MayRead))
                        {
                            goto Refused;
                        }
                        int value = LoadWord(ram, address);
                        r[at->Rs] = Wrap(address + 2);
                        r[at->Rd] = value;
                        if (TMode.Exact)
                        {
                            data = transaction;
                        }
                        else
                        {
                            cycles += dataCost;
                        }
                        ip++;
                        break;
                    }
                    case Handler.Stp:
                    {
                        address = r[at->Rs];
                        if (guarded && !IsOpen(rights, address, MayWrite))
                        {
                            goto Refused;
                        }
                        StoreWord(ram, pages, address, r[at->Rd]);
                        r[at->Rs] = Wrap(address + 2);
                        if (TMode.Exact)
                        {
                            data = transaction;
                        }
                        else
                        {
                            cycles += dataCost;
                        }
                        ip++;
                        break;
                    }
                    case Handler.Ldm:
                    {
                        address = Wrap(r[at->Rs] - 2);
                        if (guarded && !IsOpen(rights, address, MayRead))
                        {
                            goto Refused;
                        }
                        int value = LoadWord(ram, address);
                        r[at->Rs] = address;
                        r[at->Rd] = value;
                        if (TMode.Exact)
                        {
                            data = transaction;
                        }
                        else
                        {
                            cycles += dataCost;
                        }
                        ip++;
                        break;
                    }
                    case Handler.Stm:
                    {
                        address = Wrap(r[at->Rs] - 2);
                        if (guarded && !IsOpen(rights, address, MayWrite))
                        {
                            goto Refused;
                        }
                        StoreWord(ram, pages, address, r[at->Rd]);
                        r[at->Rs] = address;
                        if (TMode.Exact)
                        {
                            data = transaction;
                        }
                        else
                        {
                            cycles += dataCost;
                        }
                        ip++;
                        break;
                    }
                    case Handler.Ldtp:
                    {
                        address = r[at->Rs];
                        if (guarded && (rights[PageOf(address)] & MayRead) == 0)
                        {
                            goto Refused;
                        }
                        int value = LoadTryte(ram, address);
                        r[at->Rs] = Wrap(address + 1);
                        r[at->Rd] = value;
                        if (TMode.Exact)
                        {
                            data = transaction;
                        }
                        else
                        {
                            cycles += dataCost;
                        }
                        ip++;
                        break;
                    }
                    case Handler.Sttp:
                    {
                        address = r[at->Rs];
                        if (guarded && (rights[PageOf(address)] & MayWrite) == 0)
                        {
                            goto Refused;
                        }
                        StoreTryte(ram, pages, address, r[at->Rd]);
                        r[at->Rs] = Wrap(address + 1);
                        if (TMode.Exact)
                        {
                            data = transaction;
                        }
                        else
                        {
                            cycles += dataCost;
                        }
                        ip++;
                        break;
                    }
                    case Handler.Ldtm:
                    {
                        address = Wrap(r[at->Rs] - 1);
                        if (guarded && (rights[PageOf(address)] & MayRead) == 0)
                        {
                            goto Refused;
                        }
                        int value = LoadTryte(ram, address);
                        r[at->Rs] = address;
                        r[at->Rd] = value;
                        if (TMode.Exact)
                        {
                            data = transaction;
                        }
                        else
                        {
                            cycles += dataCost;
                        }
                        ip++;
                        break;
                    }
                    case Handler.Sttm:
                    {
                        address = Wrap(r[at->Rs] - 1);
                        if (guarded && (rights[PageOf(address)] & MayWrite) == 0)
                        {
                            goto Refused;
                        }
                        StoreTryte(ram, pages, address, r[at->Rd]);
                        r[at->Rs] = address;
                        if (TMode.Exact)
                        {
                            data = transaction;
                        }
                        else
                        {
                            cycles += dataCost;
                        }
                        ip++;
                        break;
                    }
                }
                counts[(int)handler]++;
                executed++;
                if (TMode.Exact)
                {
                    if (TMode.BusBound && simple)
                    {
                        busSteps[((int)redirect1 << 2) + (waiting1 != 0 ? 2 : 0) + (waiting2 != 0 ? 1 : 0)]++;
                        int cost = transaction + waiting2;
                        int settled = waiting2;
                        waiting2 = waiting1;
                        if (redirect1 != TimingModel.Redirect.None)
                        {
                            if (settled == 0 || redirect1 != TimingModel.Redirect.Decode)
                            {
                                // One wrong instruction was fetched, and the jump's own transfer came right after it.
                                cost += transaction + waiting1;
                                waiting2 = 0;
                            }
                            redirect1 = TimingModel.Redirect.None;
                        }
                        waiting1 = data;
                        cycles += cost;
                        if (flow != Flow.Straight)
                        {
                            if (flow >= Flow.InExecute)
                            {
                                redirect1 = flow == Flow.Return ? TimingModel.Redirect.Memory : TimingModel.Redirect.Execute;
                            }
                            else if (flow == Flow.Always)
                            {
                                redirect1 = predicts ? TimingModel.Redirect.Decode : TimingModel.Redirect.Execute;
                            }
                            else
                            {
                                bool taken = flow == Flow.Taken;
                                if (!predicts)
                                {
                                    redirect1 = taken ? TimingModel.Redirect.Execute : TimingModel.Redirect.None;
                                }
                                else
                                {
                                    // The same rule as TimingModel.Resolve. The shift makes the address positive.
                                    sbyte* counter = counters + ((uint)((int)(at - origin) + (27 * 100_000) + 13) % 27);
                                    int history = *counter;
                                    bool guess = history > 0 || (history == 0 && at->Value < (int)(at - origin) + at->Length);
                                    *counter = (sbyte)(taken ? Math.Min(history + 1, 1) : Math.Max(history - 1, -1));
                                    if (guess != taken)
                                    {
                                        counts[EngineStatistics.WrongGuessSlot]++;
                                        redirect1 = TimingModel.Redirect.Execute;
                                    }
                                    else
                                    {
                                        redirect1 = taken ? TimingModel.Redirect.Decode : TimingModel.Redirect.None;
                                    }
                                }
                            }
                        }
                        else if (handler is >= Handler.MulReg and <= Handler.Divm)
                        {
                            simple = false;
                            _timing.TakeBack(cycles, waiting1 != 0, waiting2 != 0, redirect1, multiplies: true, handler >= Handler.Mulw ? 1u << at->Rd : 0);
                        }
                    }
                    else if (TMode.Cached
                        && situation >= 0
                        && (Unsafe.ReadUnaligned<uint>(cachedCode + (at - origin)) & CacheModel.Three) == CacheModel.Three
                        && (redirect1 == TimingModel.Redirect.None
                            || (redirect1 == TimingModel.Redirect.Decode
                                ? (Unsafe.ReadUnaligned<uint>(cachedCode + sequential1) & CacheModel.Three) == CacheModel.Three
                                : _timing.WrongPathHits(redirect1, sequential1, guess1))))
                    {
                        Traits traits = traitsOf[(int)handler];
                        uint reads = ((uint)(traits & Traits.ReadsRd) << at->Rd)
                            | ((uint)(traits & Traits.ReadsRs) >> 1 << at->Rs)
                            | ((uint)(traits & Traits.ReadsSp) >> 2);
                        int what = (reads & late1) != 0 ? TimingModel.EventWaits : 0;
                        late1 = (uint)(traits & Traits.LateResult) >> 6 << at->Rd;
                        if (data != 0)
                        {
                            if (!dataCache || (traits & Traits.Loads) == 0)
                            {
                                what |= TimingModel.EventBus;
                            }
                            else if (dataTrytes.Holds(address, (traits & Traits.Word) != 0 ? 2 : 1))
                            {
                                dataHits++;
                            }
                            else
                            {
                                Statistics.DataCacheMisses++;
                                dataTrytes.Fill(address);
                                what |= TimingModel.EventBus;
                            }
                        }
                        if ((traits & Traits.MulDiv) != 0)
                        {
                            what |= TimingModel.EventMulDiv;
                        }
                        sequential1 = (int)(at - origin) + at->Length;
                        redirect1 = TimingModel.Redirect.None;
                        if (flow != Flow.Straight)
                        {
                            guess1 = TimingModel.NoGuess;
                            if (flow >= Flow.InExecute)
                            {
                                redirect1 = flow == Flow.Return ? TimingModel.Redirect.Memory : TimingModel.Redirect.Execute;
                            }
                            else if (flow == Flow.Always)
                            {
                                redirect1 = predicts ? TimingModel.Redirect.Decode : TimingModel.Redirect.Execute;
                            }
                            else
                            {
                                bool taken = flow == Flow.Taken;
                                if (!predicts)
                                {
                                    redirect1 = taken ? TimingModel.Redirect.Execute : TimingModel.Redirect.None;
                                }
                                else
                                {
                                    // The same rule as TimingModel.Resolve. The shift makes the address positive.
                                    sbyte* counter = counters + ((uint)((int)(at - origin) + (27 * 100_000) + 13) % 27);
                                    int history = *counter;
                                    bool guess = history > 0 || (history == 0 && at->Value < sequential1);
                                    *counter = (sbyte)(taken ? Math.Min(history + 1, 1) : Math.Max(history - 1, -1));
                                    if (guess != taken)
                                    {
                                        counts[EngineStatistics.WrongGuessSlot]++;
                                        redirect1 = TimingModel.Redirect.Execute;
                                        guess1 = guess ? at->Value : TimingModel.NoGuess;
                                    }
                                    else
                                    {
                                        redirect1 = taken ? TimingModel.Redirect.Decode : TimingModel.Redirect.None;
                                    }
                                }
                            }
                            what |= (int)redirect1 << TimingModel.EventRedirectShift;
                        }
                        // The upper half of an entry counts its uses. What the cycles were spent on is worked out from that later.
                        ulong* entry = transitions + (situation << TimingModel.EventBits) + what;
                        ulong used = *entry;
                        *entry = used + TimingModel.OneUse;
                        uint step = (uint)used;
                        if (step == 0)
                        {
                            step = _timing.Extend(situation, what);
                        }
                        cycles += step >> TimingModel.CyclesShift;
                        situation = (int)(step & TimingModel.SituationMask);
                    }
                    else
                    {
                        if (TMode.Cached && situation >= 0)
                        {
                            _timing.LeaveTable(situation, cycles, late1, sequential1, guess1);
                        }
                        cycles = _timing.Account(at, handler, (int)(at - origin), flow is not (Flow.Straight or Flow.NotTaken), address, touched);
                        if (TMode.Cached)
                        {
                            situation = _timing.EnterTable(out redirect1, out late1, out sequential1, out guess1);
                        }
                        if (TMode.BusBound)
                        {
                            simple = _timing.TryHandOver(out bool first, out bool second, out redirect1);
                            waiting1 = first ? transaction : 0;
                            waiting2 = second ? transaction : 0;
                        }
                    }
                }
                else
                {
                    cycles += fetchCost;
                }
                if (TMode.Watched && _pending.Active)
                {
                    break;
                }
                continue;

            Far:
                // A jump to an address that no region is near. What it finds there is an illegal instruction.
                ip = outside;
                if (_table.MustGrow(outsidePc))
                {
                    // Or it is the first jump into the upper RAM: the next call of this loop finds a larger table.
                    limit = long.MinValue;
                }
                counts[(traitsOf[(int)handler] & Traits.Conditional) != 0 ? EngineStatistics.TakenSlot : EngineStatistics.JumpSlot]++;
                counts[(int)handler]++;
                executed++;
                if (TMode.Exact)
                {
                    if (TMode.BusBound && simple)
                    {
                        simple = false;
                        _timing.TakeBack(cycles, waiting1 != 0, waiting2 != 0, redirect1, multiplies: false);
                    }
                    if (TMode.Cached && situation >= 0)
                    {
                        _timing.LeaveTable(situation, cycles, late1, sequential1, guess1);
                    }
                    cycles = _timing.Account(at, handler, (int)(at - origin), taken: true, address, touched);
                    if (TMode.Cached)
                    {
                        situation = _timing.EnterTable(out redirect1, out late1, out sequential1, out guess1);
                    }
                }
                else
                {
                    cycles += fetchCost;
                }
                if (TMode.Watched && _pending.Active)
                {
                    break;
                }
            }

        Leave:
            if (TMode.Cached)
            {
                if (situation >= 0)
                {
                    _timing.LeaveTable(situation, cycles, late1, sequential1, guess1);
                }
                Statistics.DataCacheHits += dataHits;
            }
            if (TMode.BusBound && simple)
            {
                _timing.TakeBack(cycles, waiting1 != 0, waiting2 != 0, redirect1, multiplies: false);
            }
            _cpu.Pc = ip == outside ? outsidePc : (int)(ip - origin);
            _cpu.S = Math.Sign(sign);
            _cpu.C = CarryOf(carry);
            if (!TMode.Exact)
            {
                ChargeQuickly(executed - firstExecuted, cycles - firstCycle);
            }
            _cpu.Cycles = cycles;
            _cpu.Instructions = executed;
            return special;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int CarryOf(int exact)
    {
        return exact > Max ? 1 : exact < -Max ? -1 : 0;
    }

    /// <summary>Brings a value that is off by at most one turn back into the word range.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Wrap(int value)
    {
        if ((uint)(value + Max) > 2u * Max)
        {
            value = value > 0 ? value - Mod : value + Mod;
        }
        return value;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int LoadWord(short* ram, int address)
    {
        uint index = (uint)(address + MemorySystem.RamMax);
        return index < MemorySystem.RamSize - 1 ? ram[index] + (ram[index + 1] * Tryte) : _memory.ReadWord(address);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int LoadTryte(short* ram, int address)
    {
        uint index = (uint)(address + MemorySystem.RamMax);
        return index < MemorySystem.RamSize ? ram[index] : _memory.ReadTryte(address);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void StoreWord(short* ram, byte* pages, int address, int value)
    {
        uint index = (uint)(address + MemorySystem.RamMax);
        if (index < MemorySystem.RamSize - 1 && pages[index >> MemorySystem.PageShift] == 0)
        {
            uint shifted = (uint)(value + Max);
            uint high = shifted / Tryte;
            ram[index] = (short)((int)(shifted - (high * Tryte)) - T3.TryteMax);
            ram[index + 1] = (short)((int)high - T3.TryteMax);
        }
        else
        {
            _memory.WriteWord(address, value);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void StoreTryte(short* ram, byte* pages, int address, int value)
    {
        uint index = (uint)(address + MemorySystem.RamMax);
        if (index < MemorySystem.RamSize && pages[index >> MemorySystem.PageShift] == 0)
        {
            ram[index] = (short)((int)((uint)(value + Max) % Tryte) - T3.TryteMax);
        }
        else
        {
            _memory.WriteTryte(address, T3.Lo(value));
        }
    }

    /// <summary>The low word of a product. The flag value is outside the word range when the high word is not 0.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Multiply(int a, int b, out int exact)
    {
        long product = (long)a * b;
        if ((ulong)(product + Max) <= 2ul * Max)
        {
            exact = (int)product;
            return exact;
        }
        exact = product > 0 ? Max + 1 : -Max - 1;
        return T3.Wrap18(product);
    }

    private static int MultiplyHigh(int a, int b)
    {
        long product = (long)a * b;
        return (int)((product - T3.Wrap18(product)) / Mod);
    }

    private static bool Holds(int condition, int sign, int carry)
    {
        return Semantics.Holds((Cond)(condition - 4), Math.Sign(sign), CarryOf(carry));
    }
}
