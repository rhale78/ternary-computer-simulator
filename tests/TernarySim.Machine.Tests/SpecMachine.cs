using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Machine.Tests;

/// <summary>
/// A second T18 written only from docs/spec/01-isa.md and 02-machine.md. It shares the instruction table and
/// <see cref="Semantics"/> with the product and nothing else: memory map, ports, interrupts and timer are its own.
/// Time comes from outside, because the specification of the instructions does not say how long they take.
/// </summary>
internal sealed class SpecMachine
{
    private const int RegionSize = 1594323; // 3^13

    private readonly Queue<int> _keys = new();
    private readonly (int Page, bool MayWrite, int Frame)?[] _pages = new (int, bool, int)?[81];
    private int _pending;
    private int _enabled;
    private int _levels;
    private int _timerCount;
    private int _timerReload;
    private bool _timerRuns;
    private int _hostRequest;

    public short[] Ram { get; } = new short[1594323];

    public short[] Upper { get; } = new short[3 * RegionSize];

    public short[] Rom { get; } = new short[19683];

    public short[] Vram { get; } = new short[177147];

    /// <summary>SP FP Y X A B C D E.</summary>
    public int[] R { get; } = new int[9];

    public int Pc { get; set; }

    public int S { get; set; }

    public int C { get; set; }

    public int I { get; set; }

    public int Mode { get; set; } = -1;

    /// <summary>The pages in the guard, written like the entries of CpuState.Guard.</summary>
    public IEnumerable<int> Pages => _pages.Select(((int Page, bool MayWrite, int)? p) => p is null ? -1 : (729 * p.Value.Page) + (p.Value.MayWrite ? 1 : 0));

    /// <summary>The frame for the next entry, 12 trits.</summary>
    public int Frame { get; private set; }

    /// <summary>27 sets of three instead of nine.</summary>
    public bool HasLargeGuard { get; init; }

    /// <summary>The frames of the entries that are in use; the others do not matter.</summary>
    public bool HasFrames(int[] frames)
    {
        return Enumerable.Range(0, _pages.Length).All((int i) => _pages[i] is not (int, bool, int frame) || frame == frames[i]);
    }

    private bool IsMapped => Mode >= 0 && Trit(Cfg, 6) > 0;

    /// <summary>The group for the next entry: -1, 0, 1 and again.</summary>
    public int NextGroup { get; private set; } = -1;

    public int Epc { get; set; }

    public int Efl { get; set; }

    public int Ivec { get; set; }

    public int Cfg { get; set; }

    public int Cause { get; set; }

    public int Scr0 { get; set; }

    public int Scr1 { get; set; }

    public bool Halted { get; set; }

    public long Instructions { get; set; }

    public long Interrupts { get; private set; }

    public long Traps { get; private set; }

    /// <summary>A port was read that this model does not know; the value has to be copied into this register.</summary>
    public int UnknownInput { get; private set; } = -1;

    public Instruction Last { get; private set; }

    private int Irq => _pending & _enabled;

    public void PressKey(int word)
    {
        _keys.Enqueue(word);
        _levels |= 2;
        _pending |= 2;
    }

    public void Pulse(int line)
    {
        _pending |= 1 << line;
    }

    /// <summary>How far the timer is.</summary>
    public long Time { get; private set; }

    /// <summary>When the instruction that follows asks its port or the cycle counter. The pipeline decides that, and this model has none.</summary>
    public long AccessCycle { get; set; }

    /// <summary>
    /// The instruction before was an OUT that has switched on a line which was asking already, and the next one had left Decode by then. It runs first.
    /// The pipeline decides that, too. The gates and the fast engine agree about it (InterruptAtWorkTests).
    /// </summary>
    public bool RequestIsLate { get; set; }

    /// <summary>Lets the timer run up to this cycle, if it is not already further.</summary>
    public void PassTime(long cycle)
    {
        long cycles = cycle - Time;
        Time = Math.Max(Time, cycle);
        if (!_timerRuns || _timerReload <= 0)
        {
            return;
        }
        for (long i = 0; i < cycles; i++)
        {
            _timerCount--;
            if (_timerCount <= 0)
            {
                _timerCount = _timerReload;
                _pending |= 1;
            }
        }
    }

    /// <summary>After a port access the timer can be further than the CPU's counter. Then it stands still until that has caught up.</summary>
    public void WaitFor(long cycle)
    {
        if (Time > cycle)
        {
            _timerCount += _timerRuns && _timerReload > 0 ? (int)(Time - cycle) : 0;
            Time = cycle;
        }
    }

    /// <summary>One instruction, or one interrupt, or nothing while asleep.</summary>
    public void Step()
    {
        UnknownInput = -1;
        Instruction coming = default;
        if (!Halted)
        {
            try
            {
                coming = Fetch();
            }
            catch (PageFault fault)
            {
                // Nothing has reached Decode, where an interrupt could take its place.
                Traps++;
                Trap(fault.Vector, Pc);
                Cause = fault.Vector + (729 * fault.Page);
                return;
            }
        }
        if (I > 0 && Irq != 0 && !RequestIsLate)
        {
            if (!Halted && coming is { Op: Op.Hlt, Form: Form.R })
            {
                if (Mode > 0)
                {
                    Execute(coming);       // not allowed, and the trap switches interrupts off
                    return;
                }
                // An interrupt never replaces HLT: it counts as executed and wakes at once.
                Pc = Wrap(Pc + 1);
                Instructions++;
            }
            Halted = false;
            int line = 0;
            while ((Irq & (1 << line)) == 0)
            {
                line++;
            }
            Interrupts++;
            Trap(-10 - line, Pc);
            return;
        }
        if (!Halted)
        {
            Execute(coming);
        }
    }

    public int ReadTryte(int address)
    {
        short[]? region = Locate(address, out int index);
        return region is null ? 0 : region[index];
    }

    public void WriteTryte(int address, int value)
    {
        short[]? region = Locate(address, out int index);
        if (region is not null && region != Rom)
        {
            region[index] = (short)T3.Wrap9(value);
        }
    }

    public int ReadWord(int address)
    {
        return ReadTryte(address) + (19683 * ReadTryte(Wrap(address + 1)));
    }

    public void WriteWord(int address, int value)
    {
        int low = T3.Wrap9(value);
        WriteTryte(address, low);
        WriteTryte(Wrap(address + 1), (value - low) / 19683);
    }

    public string Describe()
    {
        return $"{string.Join(' ', R)} pc={Pc} s={S} c={C} i={I} mode={Mode} epc={Epc} efl={Efl} ivec={Ivec} cfg={Cfg} cause={Cause} "
            + $"scr={Scr0},{Scr1} halted={Halted} n={Instructions} irq={_pending},{_enabled} timer={_timerCount},{_timerReload},{_timerRuns} keys={_keys.Count} pages={string.Join(',', Pages)}";
    }

    private static int Wrap(long value)
    {
        return T3.Wrap18(value);
    }

    private short[]? Locate(int address, out int index)
    {
        // Trit 14 and the three above it are what is left after rounding away 14 trits: 1 is the upper RAM.
        if ((int)Math.Round(address / (3.0 * RegionSize)) == 1)
        {
            index = address - (3 * RegionSize) + (Upper.Length / 2);
            return Upper;
        }
        // Trit 13 and the four above it are what is left after rounding away 13 trits.
        int upper = (int)Math.Round(address / (double)RegionSize);
        int offset = address - (upper * RegionSize);
        short[]? region = upper == 0 ? Ram : upper == -1 ? Rom : upper == 1 ? Vram : null;
        int half = region is null ? 0 : region.Length / 2;
        index = offset + half;
        return region is not null && offset >= -half && offset <= half ? region : null;
    }

    /// <summary>Where a tryte of a mapped program really is. Anything may be read, and run, from a page that is there.</summary>
    private int Translate(int address, int vector = -4, bool writes = false)
    {
        int offset = LowTrits(address, 6);
        int page = (address - offset) / 729;
        (int Page, bool MayWrite, int Frame)?[] found = _pages.Where(((int Page, bool, int)? p) => p?.Page == page).ToArray();
        if (found.Length == 0)
        {
            throw new PageFault(vector, page);
        }
        if (writes && !found.Any(((int, bool MayWrite, int)? p) => p!.Value.MayWrite))
        {
            throw new PageFault(-5, page);
        }
        return Wrap((729L * found[^1]!.Value.Frame) + offset);
    }

    private Instruction Fetch()
    {
        if (IsMapped)
        {
            short first = (short)ReadTryte(Translate(Pc, -6));
            int length = first > 3280 ? 3 : first < -3280 ? 1 : 2;
            short second = length < 2 ? (short)0 : (short)ReadTryte(Translate(Wrap(Pc + 1), -6));
            short third = length < 3 ? (short)0 : (short)ReadTryte(Translate(Wrap(Pc + 2), -6));
            return Instruction.Decode(first, second, third);
        }
        return Instruction.Decode((short)ReadTryte(Pc), (short)ReadTryte(Wrap(Pc + 1)), (short)ReadTryte(Wrap(Pc + 2)));
    }

    private void Trap(int vector, int returnAddress)
    {
        Epc = returnAddress;
        Efl = S + (3 * C) + (9 * I) + (27 * Mode);
        Cause = vector;
        I = -1;
        Mode = -1;
        Pc = Wrap(Ivec + (9L * vector));
    }

    private void Execute(Instruction i)
    {
        Last = i;
        int here = Pc;
        int next = Wrap(here + 2 + (int)i.Form);
        int d = i.Rd + 4;
        int s = i.Rs + 4;
        int size = InstructionSet.Find(i.Op)?.IsTryteAccess == true ? 1 : 2;
        Instructions++;
        Pc = next;
        if (!i.IsLegal)
        {
            Traps++;
            Trap(-1, here);
            return;
        }
        if (Mode > 0 && i.Op is Op.Hlt or Op.Reti or Op.Sei or Op.Mts or Op.In or Op.Out)
        {
            Traps++;
            Trap(-3, here);
            return;
        }
        int[] before = (int[])R.Clone();
        try
        {
            ExecuteLegal(i, here, next, d, s, size);
        }
        catch (PageFault fault)
        {
            before.CopyTo(R, 0);
            Traps++;
            Trap(fault.Vector, here);
            Cause = fault.Vector + (729 * fault.Page);
        }
    }

    private sealed class PageFault(int vector, int page) : Exception
    {
        public int Vector { get; } = vector;

        public int Page { get; } = page;
    }

    /// <summary>Both trytes of a word need a page. Until 2026-12-31 only a mapped program needed the second one.</summary>
    private void Guard(int address, bool writes, int size = 2)
    {
        if (Mode < 0 || (Trit(Cfg, 5) <= 0 && !IsMapped))
        {
            return;
        }
        if (IsMapped)
        {
            Translate(address, -4, writes);
            if (size == 2)
            {
                Translate(Wrap(address + 1), -4, writes);
            }
            return;
        }
        Judge(address, writes);
        if (size == 2)
        {
            Judge(Wrap(address + 1), writes);
        }
    }

    private void Judge(int address, bool writes)
    {
        int page = (address - LowTrits(address, 6)) / 729;
        (int Page, bool MayWrite, int)?[] found = _pages.Where(((int Page, bool, int)? p) => p?.Page == page).ToArray();
        if (found.Length == 0)
        {
            throw new PageFault(-4, page);
        }
        if (writes && !found.Any(((int, bool MayWrite, int)? p) => p!.Value.MayWrite))
        {
            throw new PageFault(-5, page);
        }
    }

    private void ExecuteLegal(Instruction i, int here, int next, int d, int s, int size)
    {
        switch (i.Op)
        {
            case Op.Nop:
                return;
            case Op.Hlt:
                Halted = true;
                return;
            case Op.Int:
                Traps++;
                Trap(T3.Mask(i.Imm, 40), next);
                return;
            case Op.Reti:
                Pc = Epc;
                SetFlags(Efl);
                return;
            case Op.Sei:
                I = Trit(i.Rs, 0);
                return;
            case Op.Mfs:
                R[d] = i.Rs switch
                {
                    0 => S + (3 * C) + (9 * I) + (27 * Mode),
                    1 => Epc,
                    2 => Efl,
                    3 => Ivec,
                    4 => Cfg,
                    -1 => Wrap(AccessCycle),
                    -2 => Cause,
                    -3 => Scr0,
                    _ => Scr1,
                };
                return;
            case Op.Mts:
                WriteSpecial(i.Rs, R[d]);
                return;
            case Op.Set:
                R[d] = Semantics.Holds((Cond)i.Rs, S, C) ? 1 : 0;
                return;
            case Op.Jmp:
            case Op.Call:
                if (Semantics.Holds((Cond)i.Rs, S, C))
                {
                    int target = i.Form == Form.R ? R[d] : Wrap((long)next + i.Imm);
                    if (i.Op == Op.Call)
                    {
                        R[0] = Wrap(R[0] - 2);
                        Guard(R[0], writes: true);
                        Put(R[0], next, 2);
                    }
                    Pc = target;
                }
                return;
            case Op.Ret:
                if (Semantics.Holds((Cond)i.Rs, S, C))
                {
                    Guard(R[0], writes: false);
                    Pc = Get(R[0], 2);
                    R[0] = Wrap(R[0] + 2);
                }
                return;
            case Op.Br3:
                Pc = Wrap((long)next + (S < 0 ? i.ImmLow : S > 0 ? i.ImmHigh : 0));
                return;
            case Op.Djnz:
                R[d] = Wrap(R[d] - 1);
                if (R[d] != 0)
                {
                    Pc = Wrap((long)next + i.Imm);
                }
                return;
            case Op.Ld:
            case Op.Ldt:
                R[d] = Load(Wrap((long)R[s] + i.Imm), size);
                return;
            case Op.St:
            case Op.Stt:
                Store(Wrap((long)R[s] + i.Imm), R[d], size);
                return;
            case Op.Swp:
            {
                int address = Wrap((long)R[s] + i.Imm);
                Guard(address, writes: true);
                int value = Load(address, size);
                Store(address, R[d], size);
                R[d] = value;
                return;
            }
            case Op.Lda:
            case Op.Ldta:
                R[d] = Load(i.Imm, size);
                return;
            case Op.Sta:
            case Op.Stta:
                Store(i.Imm, R[d], size);
                return;
            case Op.Ldp:
            case Op.Ldtp:
            {
                int value = Load(R[s], size);
                R[s] = Wrap(R[s] + size);
                R[d] = value;
                return;
            }
            case Op.Ldm:
            case Op.Ldtm:
            {
                R[s] = Wrap(R[s] - size);
                R[d] = Load(R[s], size);
                return;
            }
            case Op.Stp:
            case Op.Sttp:
                Store(R[s], R[d], size);
                R[s] = Wrap(R[s] + size);
                return;
            case Op.Stm:
            case Op.Sttm:
            {
                int value = R[d];
                R[s] = Wrap(R[s] - size);
                Store(R[s], value, size);
                return;
            }
            case Op.Mulw:
            case Op.Divm:
            {
                if (i.Op == Op.Divm && R[d] == 0)
                {
                    Traps++;
                    Trap(-2, here);
                    return;
                }
                (long first, long second) = (R[s], R[d]);
                int whole = i.Op == Op.Divm ? (int)(first / second) : Wrap(first * second);
                int rest = (int)(i.Op == Op.Divm ? first % second : ((first * second) - whole) / T3.WordMod);
                R[s] = rest;
                R[d] = whole;
                S = Math.Sign(rest);
                C = 0;
                return;
            }
            case Op.In:
                PassTime(AccessCycle);
                R[d] = In(i.Form == Form.R ? R[s] : i.Imm, d);
                return;
            case Op.Out:
                PassTime(AccessCycle);
                Out(i.Form == Form.R ? R[s] : i.Imm, R[d]);
                return;
        }
        AluResult result = Semantics.Alu(i.Op, i.Form == Form.R ? R[d] : R[s], i.Form == Form.R ? R[s] : i.Imm, S, C);
        if (result.DivideByZero)
        {
            Traps++;
            Trap(-2, here);
            return;
        }
        if (InstructionSet.Get(i.Op).SetsFlags)
        {
            S = result.S;
            C = result.C;
        }
        if (i.Op != Op.Cmp)
        {
            R[d] = result.Value;
        }
    }

    private int Load(int address, int size)
    {
        Guard(address, writes: false, size);
        return Get(address, size);
    }

    private int Get(int address, int size)
    {
        if (IsMapped)
        {
            return ReadTryte(Translate(address)) + (size == 1 ? 0 : 19683 * ReadTryte(Translate(Wrap(address + 1))));
        }
        return size == 1 ? ReadTryte(address) : ReadWord(address);
    }

    private void Store(int address, int value, int size)
    {
        Guard(address, writes: true, size);
        Put(address, value, size);
    }

    private void Put(int address, int value, int size)
    {
        if (IsMapped)
        {
            WriteTryte(Translate(address), T3.Wrap9(value));
            if (size == 2)
            {
                WriteTryte(Translate(Wrap(address + 1)), (value - T3.Wrap9(value)) / 19683);
            }
        }
        else if (size == 1)
        {
            WriteTryte(address, value);
        }
        else
        {
            WriteWord(address, value);
        }
    }

    private void SetFlags(int value)
    {
        S = Trit(value, 0);
        C = Trit(value, 1);
        I = Trit(value, 2);
        Mode = Trit(value, 3);
    }

    public void WriteSpecial(int index, int value)
    {
        switch (index)
        {
            case 0:
                SetFlags(value);
                break;
            case 1:
                Epc = value;
                break;
            case 2:
                Efl = LowTrits(value, 4);
                break;
            case 3:
                Ivec = value - LowTrits(value, 6);
                break;
            case 4:
                Cfg = LowTrits(value, 7);
                break;
            case -1:
                Frame = LowTrits(value, 12);
                break;
            case -2:
                if (Trit(value, 0) < 0)
                {
                    Array.Clear(_pages);
                }
                else
                {
                    // The groups take turns. A new page drives out the one of its group whose number has the same low two trits, in the large guard the low three.
                    int page = (value - LowTrits(value, 6)) / 729;
                    int place = HasLargeGuard ? 40 + (27 * NextGroup) + LowTrits(page, 3) : 13 + (9 * NextGroup) + LowTrits(page, 2);
                    _pages[place] = (page, Trit(value, 0) > 0, Frame);
                    NextGroup = NextGroup == 1 ? -1 : NextGroup + 1;
                }
                break;
            case -3:
                Scr0 = value;
                break;
            case -4:
                Scr1 = value;
                break;
        }
    }

    private int In(int port, int register)
    {
        switch (port)
        {
            case 9:
                return Lines(_pending);
            case 10:
                return Lines(_enabled);
            case 11:
                return Irq == 0 ? -1 : System.Numerics.BitOperations.TrailingZeroCount(Irq);
            case 18:
                return _timerCount;
            case 19:
                return _timerReload;
            case 20:
                return _timerRuns ? 1 : 0;
            case 27:
                if (_keys.Count == 0)
                {
                    return 0;
                }
                int word = _keys.Dequeue();
                _levels = _keys.Count > 0 ? _levels | 2 : _levels & ~2;
                return word;
            case 28:
                return _keys.Count;
            case 64:
                return _hostRequest;
        }
        if (port is (>= 29 and <= 121) or (>= -13 and <= 4))
        {
            UnknownInput = register;
        }
        return 0;
    }

    public void Out(int port, int value)
    {
        switch (port)
        {
            case 9:
                _pending = (_pending & ~PlusLines(value)) | _levels;
                break;
            case 10:
                _enabled = PlusLines(value);
                break;
            case 19:
                _timerReload = value;
                break;
            case 20:
                _timerRuns = value > 0;
                if (_timerRuns)
                {
                    _timerCount = Math.Max(_timerReload, 0);
                }
                break;
            case 54:
                // No disk in this machine: the request fails at once.
                _pending |= 4;
                break;
            case 63:
                if (value == 1)
                {
                    // Without a shared folder every request fails.
                    WriteWord(Wrap(_hostRequest + 10L), -1);
                    _pending |= 16;
                }
                break;
            case 64:
                _hostRequest = value;
                break;
        }
    }

    private static int Trit(int value, int index)
    {
        for (int i = 0; i < index; i++)
        {
            value = (value - LowTrits(value, 1)) / 3;
        }
        return LowTrits(value, 1);
    }

    private static int LowTrits(int value, int count)
    {
        int modulus = (int)Math.Pow(3, count);
        int half = modulus / 2;
        return ((((value + half) % modulus) + modulus) % modulus) - half;
    }

    private static int Lines(int bits)
    {
        int value = 0;
        for (int i = 8; i >= 0; i--)
        {
            value = (value * 3) + ((bits >> i) & 1);
        }
        return value;
    }

    private static int PlusLines(int value)
    {
        int bits = 0;
        for (int i = 0; i < 9; i++)
        {
            bits |= Trit(value, i) > 0 ? 1 << i : 0;
        }
        return bits;
    }
}
