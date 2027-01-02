using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Hardware.Tests.Cpu;

/// <summary>A plain interpreter written from docs/spec/01-isa.md, one instruction at a time. The gates are checked against it.</summary>
public sealed class ReferenceCpu
{
    private readonly TestMemory _memory;

    /// <summary>Addresses written since the caches were last emptied.</summary>
    private readonly HashSet<int> _changed = new HashSet<int>();

    public ReferenceCpu(TestMemory memory)
    {
        _memory = memory;
        State.Pc = -1594323;
    }

    public CpuState State { get; } = new CpuState();

    public void Reset(int configuration)
    {
        CpuState start = new CpuState { Pc = -1594323, Cfg = configuration };
        start.BuildGuard(State.GuardSets == 27);
        start.CopyTo(State);
        _changed.Clear();
    }

    /// <summary>The value MFS reads from CYC; only the hardware knows it.</summary>
    public int CycleCounter { get; set; }

    public int[] Registers => State.Registers;

    /// <summary>The last step was a load or store that the page guard stopped. The gates find that out one stage later than everything else.</summary>
    public bool PageFaulted { get; private set; }

    /// <summary>It was the second page of a word that stopped it. The gates ask for that one a cycle later.</summary>
    public bool FaultedLater { get; private set; }

    /// <summary>The last step was no instruction, because the page guard did not know the page it lies in.</summary>
    public bool FetchFaulted { get; private set; }

    /// <summary>Whether the program wrote the three trytes at PC without emptying the caches afterwards.</summary>
    public bool NextWasChanged => _changed.Count > 0 && Enumerable.Range(0, 3).Any((int i) => _changed.Contains(Physical(T3.Wrap18(State.Pc + (long)i))));

    /// <summary>The addresses of the program are virtual now.</summary>
    /// <summary>Whether the last instruction had virtual addresses. After a fault <see cref="IsMapped"/> speaks of the kernel already.</summary>
    public bool WasMapped { get; private set; }

    private bool IsMapped => State.Mode >= 0 && T3.GetTrit(State.Cfg, 6) > 0;

    public void Interrupt(int vector)
    {
        State.Halted = false;
        Trap(vector, State.Pc);
    }

    /// <summary>Runs one instruction. Returns false if it was no instruction but ended in a trap.</summary>
    public bool Step()
    {
        PageFaulted = false;
        FaultedLater = false;
        WasMapped = IsMapped;
        FetchFaulted = false;
        int pc = State.Pc;
        Instruction instruction = Instruction.Decode((short)_memory[Physical(pc)], (short)_memory[Physical(T3.Wrap18(pc + 1L))], (short)_memory[Physical(T3.Wrap18(pc + 2L))]);
        // The first tryte says how long it is, so its page is asked for first and alone.
        int end = T3.Wrap18(pc + instruction.Length - 1L);
        if (IsMapped && (!IsKnown(pc) || !IsKnown(end)))
        {
            FetchFaulted = true;
            int missing = IsKnown(pc) ? end : pc;
            Trap(-6, pc);
            State.Cause += missing - LowTrits(missing, 6);
            return false;
        }
        int next = T3.Wrap18((long)pc + instruction.Length);
        if (!instruction.IsLegal)
        {
            Trap(-1, pc);
            return false;
        }
        Op op = instruction.Op;
        Form form = instruction.Form;
        int imm = instruction.Imm;
        if (State.Mode > 0 && op is Op.Hlt or Op.Reti or Op.Sei or Op.Mts or Op.In or Op.Out)
        {
            Trap(-3, pc);
            return false;
        }
        if (Access(instruction) is (int address, bool writes) && Refusal(address, writes) is int refusal and not 0)
        {
            PageFaulted = true;
            Trap(refusal, pc);
            State.Cause += address - LowTrits(address, 6);
            return false;
        }
        // 2026-12-31: both trytes of a word need a page. Before, only a mapped program needed the second one.
        if (!InstructionSet.Get(instruction.Op).IsTryteAccess && Access(instruction) is (int low, bool stores)
            && Refusal(T3.Wrap18(low + 1L), stores) is int secondRefusal and not 0)
        {
            PageFaulted = true;
            FaultedLater = true;
            Trap(secondRefusal, pc);
            int high = T3.Wrap18(low + 1L);
            State.Cause += high - LowTrits(high, 6);
            return false;
        }
        State.Pc = next;
        int stride = InstructionSet.Get(op).IsTryteAccess ? 1 : 2;
        ref int rd = ref Registers[instruction.Rd + 4];
        ref int rs = ref Registers[instruction.Rs + 4];
        ref int sp = ref Registers[0];
        bool holds = Semantics.Holds((Cond)instruction.Rs, State.S, State.C);
        switch (op)
        {
            case Op.Nop:
                break;
            case Op.Hlt:
                State.Halted = true;
                break;
            case Op.Int:
                Trap(LowTrits(imm, 4), next);
                break;
            case Op.Reti:
                State.Pc = State.Epc;
                State.Flags = State.Efl;
                break;
            case Op.Sei:
                State.I = T3.GetTrit(instruction.Rs, 0);
                break;
            case Op.Mfs:
                rd = ReadSpecial((SpecialReg)instruction.Rs);
                break;
            case Op.Mts:
                WriteSpecial((SpecialReg)instruction.Rs, rd);
                break;
            case Op.Set:
                rd = holds ? 1 : 0;
                break;
            case Op.Jmp:
                if (holds)
                {
                    State.Pc = form == Form.R ? rd : T3.Wrap18((long)next + imm);
                }
                break;
            case Op.Call:
                if (holds)
                {
                    int target = form == Form.R ? rd : T3.Wrap18((long)next + imm);
                    sp = T3.Wrap18(sp - 2L);
                    Store(sp, next, 2);
                    State.Pc = target;
                }
                break;
            case Op.Ret:
                if (holds)
                {
                    State.Pc = Load(sp, 2);
                    sp = T3.Wrap18(sp + 2L);
                }
                break;
            case Op.Br3:
                State.Pc = T3.Wrap18((long)next + (State.S < 0 ? instruction.ImmLow : State.S > 0 ? instruction.ImmHigh : 0));
                break;
            case Op.Djnz:
                rd = T3.Wrap18(rd - 1L);
                if (rd != 0)
                {
                    State.Pc = T3.Wrap18((long)next + imm);
                }
                break;
            case Op.Ld or Op.Ldt:
                rd = Load(T3.Wrap18((long)rs + imm), stride);
                break;
            case Op.Swp:
            {
                int place = T3.Wrap18((long)rs + imm);
                int value = Load(place, stride);
                Store(place, rd, stride);
                rd = value;
                break;
            }
            case Op.St or Op.Stt:
                Store(T3.Wrap18((long)rs + imm), rd, stride);
                break;
            case Op.Lda or Op.Ldta:
                rd = Load(imm, stride);
                break;
            case Op.Sta or Op.Stta:
                Store(imm, rd, stride);
                break;
            case Op.Ldp or Op.Ldtp:
            {
                int value = Load(rs, stride);
                rs = T3.Wrap18((long)rs + stride);
                rd = value;
                break;
            }
            case Op.Stp or Op.Sttp:
                Store(rs, rd, stride);
                rs = T3.Wrap18((long)rs + stride);
                break;
            case Op.Ldm or Op.Ldtm:
            {
                int value = Load(T3.Wrap18((long)rs - stride), stride);
                rs = T3.Wrap18((long)rs - stride);
                rd = value;
                break;
            }
            case Op.Stm or Op.Sttm:
                Store(T3.Wrap18((long)rs - stride), rd, stride);
                rs = T3.Wrap18((long)rs - stride);
                break;
            case Op.Mulw or Op.Divm:
            {
                // Its own arithmetic, not that of Semantics.Pair.
                (long first, long second) = (rs, rd);
                if (op == Op.Divm && second == 0)
                {
                    Trap(-2, pc);
                    return false;
                }
                long whole = op == Op.Divm ? first / second : T3.Wrap18(first * second);
                long rest = op == Op.Divm ? first - (whole * second) : ((first * second) - whole) / T3.WordMod;
                rs = (int)rest;
                rd = (int)whole;
                State.S = Math.Sign(rest);
                State.C = 0;
                break;
            }
            case Op.In:
                rd = _memory.ReadPort(form == Form.R ? rs : imm);
                break;
            case Op.Out:
                _memory.WritePort(form == Form.R ? rs : imm, rd);
                break;
            default:
            {
                AluResult result = Semantics.Alu(op, form == Form.R ? rd : rs, form == Form.R ? rs : imm, State.S, State.C);
                if (result.DivideByZero)
                {
                    Trap(-2, pc);
                    return false;
                }
                if (op != Op.Cmp)
                {
                    rd = result.Value;
                }
                if (InstructionSet.Get(op).SetsFlags)
                {
                    State.S = result.S;
                    State.C = result.C;
                }
                break;
            }
        }
        return true;
    }

    /// <summary>The memory that an instruction is going to use.</summary>
    private (int Address, bool Writes)? Access(Instruction instruction)
    {
        Op op = instruction.Op;
        int rs = Registers[instruction.Rs + 4];
        int stride = InstructionSet.Get(op).IsTryteAccess ? 1 : 2;
        bool holds = Semantics.Holds((Cond)instruction.Rs, State.S, State.C);
        return op switch
        {
            Op.Call when holds => (T3.Wrap18(Registers[0] - 2L), true),
            Op.Ret when holds => (Registers[0], false),
            Op.Ld or Op.Ldt or Op.St or Op.Stt or Op.Swp => (T3.Wrap18((long)rs + instruction.Imm), op is Op.St or Op.Stt or Op.Swp),
            Op.Lda or Op.Ldta or Op.Sta or Op.Stta => (instruction.Imm, op is Op.Sta or Op.Stta),
            Op.Ldp or Op.Ldtp or Op.Stp or Op.Sttp => (rs, op is Op.Stp or Op.Sttp),
            Op.Ldm or Op.Ldtm or Op.Stm or Op.Sttm => (T3.Wrap18((long)rs - stride), op is Op.Stm or Op.Sttm),
            _ => null,
        };
    }

    /// <summary>0, or the vector of the trap.</summary>
    private int Refusal(int address, bool writes)
    {
        if (State.Mode < 0 || (T3.GetTrit(State.Cfg, 5) <= 0 && !IsMapped))
        {
            return 0;
        }
        int page = address - LowTrits(address, 6);
        return State.Guard.Contains(page + 1) || (!writes && State.Guard.Contains(page)) ? 0 : State.Guard.Contains(page) ? -5 : -4;
    }

    private void Trap(int vector, int returnAddress)
    {
        State.Epc = returnAddress;
        State.Efl = State.Flags;
        State.Cause = vector;
        State.I = -1;
        State.Mode = -1;
        State.Pc = T3.Wrap18(State.Ivec + (9L * vector));
    }

    private int Load(int address, int size)
    {
        return size == 1 ? _memory[Physical(address)] : T3.Join(_memory[Physical(address)], _memory[Physical(T3.Wrap18(address + 1L))]);
    }

    private bool IsKnown(int address)
    {
        int page = address - LowTrits(address, 6);
        return State.Guard.Contains(page) || State.Guard.Contains(page + 1);
    }

    /// <summary>Where the memory of this address is. The last group that knows the page says so. An unknown page stays where it is; nobody uses it then.</summary>
    private int Physical(int address)
    {
        int page = address - LowTrits(address, 6);
        int entry = Array.FindLastIndex(State.Guard, (int e) => e == page || e == page + 1);
        return IsMapped && entry >= 0 ? T3.Wrap18((729L * State.Frames[entry]) + LowTrits(address, 6)) : address;
    }

    private void Store(int address, int value, int size)
    {
        WriteTryte(address, T3.Lo(value));
        if (size == 2)
        {
            WriteTryte(T3.Wrap18(address + 1L), T3.Hi(value));
        }
    }

    private void WriteTryte(int program, int value)
    {
        int address = Physical(program);
        _memory.Write(address, value);
        if (TestMemory.IsWritable(address))
        {
            _changed.Add(address);
        }
    }

    private int ReadSpecial(SpecialReg register)
    {
        return register switch
        {
            SpecialReg.Flags => State.Flags,
            SpecialReg.Epc => State.Epc,
            SpecialReg.Efl => State.Efl,
            SpecialReg.Ivec => State.Ivec,
            SpecialReg.Cfg => State.Cfg,
            SpecialReg.Cyc => CycleCounter,
            SpecialReg.Cause => State.Cause,
            SpecialReg.Scr0 => State.Scratch0,
            _ => State.Scratch1,
        };
    }

    private void WriteSpecial(SpecialReg register, int value)
    {
        switch (register)
        {
            case SpecialReg.Flags:
                State.Flags = value;
                break;
            case SpecialReg.Epc:
                State.Epc = value;
                break;
            case SpecialReg.Efl:
                State.Efl = LowTrits(value, 4);
                break;
            case SpecialReg.Ivec:
                State.Ivec = value - LowTrits(value, 6);
                break;
            case SpecialReg.Cfg:
                State.Cfg = LowTrits(value, 7);
                if (T3.GetTrit(value, 8) > 0)
                {
                    _changed.Clear();
                }
                break;
            case SpecialReg.Cyc:
                State.Frame = LowTrits(value, 12);
                break;
            case SpecialReg.Cause:
                if (T3.GetTrit(value, 0) < 0)
                {
                    Array.Fill(State.Guard, CpuState.NoPage);
                }
                else
                {
                    int page = value - LowTrits(value, 6);
                    bool large = State.GuardSets == 27;
                    int set = (LowTrits(value, large ? 9 : 8) - LowTrits(value, 6)) / 729;
                    int place = large ? (27 * State.GuardNext) + 40 + set : (9 * State.GuardNext) + 13 + set;
                    State.Guard[place] = page + T3.GetTrit(value, 0);
                    State.Frames[place] = State.Frame;
                    State.GuardNext = State.GuardNext switch { -1 => 0, 0 => 1, _ => -1 };
                }
                break;
            case SpecialReg.Scr0:
                State.Scratch0 = value;
                break;
            case SpecialReg.Scr1:
                State.Scratch1 = value;
                break;
        }
    }

    private static int LowTrits(int value, int count)
    {
        int result = 0;
        for (int i = 0; i < count; i++)
        {
            result += T3.GetTrit(value, i) * T3.Pow3(i);
        }
        return result;
    }
}
