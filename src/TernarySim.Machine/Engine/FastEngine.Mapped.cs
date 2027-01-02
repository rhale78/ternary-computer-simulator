using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Machine;

/// <summary>
/// Programs with virtual addresses: CFG.MAP is on and the mode is not kernel. The hardware runs their instructions one at a time,
/// so this is a plain interpreter that asks the page guard for every page. The fast loop never sees a virtual address.
/// </summary>
public sealed unsafe partial class FastEngine
{
    private const int LastOffset = PageSize / 2;

    // The fetch that belongs to the instruction being executed, and where its data are.
    private MappedFetch _fetched;
    private Place _place;

    // CFG as the pipeline of the instruction being charged has it, while that one changes the mode or CFG itself.
    private int? _pipelineOfNow;

    /// <summary>Addresses of the program are virtual.</summary>
    private bool IsMapped => Map.IsOn(_cpu);

    /// <summary>For the timing: a mapped program runs as if PIPE were off.</summary>
    private int PipelineSwitches => _pipelineOfNow ?? (IsMapped ? _cpu.Cfg - T3.GetTrit(_cpu.Cfg, 0) : _cpu.Cfg);

    /// <summary>An instruction and where it was read. Missing is the page the guard does not know, or null.</summary>
    private readonly record struct MappedFetch(Instruction Instruction, int First, int? Second, int? Missing);

    /// <summary>Where the trytes of a load or store are. A second address only when they are in two pages.</summary>
    private readonly record struct Place(int First, int? Second, int Looks);

    private MappedFetch FetchMapped(int pc)
    {
        if (!Map.TryFind(_cpu, pc, out int first, out int _))
        {
            return new MappedFetch(default, 0, null, Map.PageOf(pc));
        }
        short tryte0 = (short)_memory.ReadTryte(first);
        int length = tryte0 > 3280 ? 3 : tryte0 < -3280 ? 1 : 2;
        int inFirst = LastOffset - Map.OffsetOf(pc) + 1;
        if (length <= inFirst)
        {
            return new MappedFetch(Instruction.Decode(tryte0, (short)_memory.ReadTryte(first + 1), (short)_memory.ReadTryte(first + 2)), first, null, null);
        }
        int border = T3.Wrap18((long)pc + inFirst);
        if (!Map.TryFind(_cpu, border, out int second, out int _))
        {
            return new MappedFetch(default, first, null, Map.PageOf(border));
        }
        short tryte1 = (short)_memory.ReadTryte(inFirst > 1 ? first + 1 : second);
        short tryte2 = (short)_memory.ReadTryte(inFirst > 1 ? second : second + 1);
        return new MappedFetch(Instruction.Decode(tryte0, tryte1, tryte2), first, second, null);
    }

    private bool WillMissFetch()
    {
        return !_cpu.Halted && IsMapped && FetchMapped(_cpu.Pc).Missing is not null;
    }

    /// <summary>Trap -6 comes out of Fetch. There has been no instruction yet, so none is counted, and no interrupt can go first.</summary>
    private void RefuseFetch()
    {
        NoteUnderWay();
        _undo?.Add(_cpu, 0, 0, _deviceTime);
        int pc = _cpu.Pc;
        _pipelineOfNow = PipelineSwitches;
        Statistics.Traps++;
        EnterTrap(-6, pc);
        _cpu.Cause += PageSize * _fetched.Missing!.Value;
        if (ExactTiming)
        {
            PrepareTiming();
            _cpu.Cycles = _timing.RefuseFetch(_fetched.First, looks: _fetched.Missing == Map.PageOf(pc) ? 1 : 2);
        }
        else
        {
            _cpu.Cycles++;
            _timing.Charge(CycleCause.Trap, 1);
        }
        _pipelineOfNow = null;
    }

    /// <summary>Looks up the pages of an access. False when it has to trap; then <paramref name="refused"/> is the page.</summary>
    private bool TryPlace(int address, int size, bool writes, out int vector, out int refused)
    {
        _place = new Place(0, null, 1);
        refused = Map.PageOf(address);
        vector = Judge(address, writes, out int first);
        if (vector != 0)
        {
            return false;
        }
        if (size == 1 || Map.OffsetOf(address) != LastOffset)
        {
            _place = new Place(first, null, 1);
            return true;
        }
        int border = T3.Wrap18(address + 1L);
        refused = Map.PageOf(border);
        vector = Judge(border, writes, out int second);
        _place = new Place(first, second, 2);
        return vector == 0;
    }

    private int Judge(int address, bool writes, out int physical)
    {
        if (!IsMapped)
        {
            physical = address;
            byte rights = _rights[PageOf(address)];
            return rights == 0 ? -4 : writes && (rights & MayWrite) == 0 ? -5 : 0;
        }
        return !Map.TryFind(_cpu, address, out physical, out int right) ? -4 : writes && right <= 0 ? -5 : 0;
    }

    private int LoadPlaced(int size)
    {
        return size == 1 ? _memory.ReadTryte(_place.First) : _place.Second is not int second ? _memory.ReadWord(_place.First)
            : _memory.ReadTryte(_place.First) + (Tryte * _memory.ReadTryte(second));
    }

    private void StorePlaced(int value, int size)
    {
        if (size == 1)
        {
            _memory.WriteTryte(_place.First, T3.Lo(value));
        }
        else if (_place.Second is int second)
        {
            _memory.WriteTryte(_place.First, T3.Lo(value));
            _memory.WriteTryte(second, T3.Hi(value));
        }
        else
        {
            _memory.WriteWord(_place.First, value);
        }
    }

    /// <summary>
    /// Like <see cref="RunLoop{TMode}"/>: true when <see cref="ExecuteSpecial"/> has to do the next instruction. Also returns when the program
    /// has been left for the kernel.
    /// </summary>
    private bool RunMapped(long limit, bool watched)
    {
        while (_cpu.Cycles < limit)
        {
            Decoded code = DecodeNext();
            if (_fetched.Missing is not null)
            {
                RefuseFetch();
                return false;
            }
            if (watched && !Inspect(&code))
            {
                return false;
            }
            if (!ExecuteMapped(&code))
            {
                return true;
            }
            if (_pending.Active)
            {
                return false;
            }
        }
        return false;
    }

    /// <summary>The instruction is a load or store of a word that a program without virtual addresses has across the border of two pages.</summary>
    private bool IsAcross(Decoded* code)
    {
        if (!IsGuarded || IsMapped)
        {
            return false;
        }
        PendingAccess access = FindAccess(code, out int _);
        return access.Active && !access.Port && access.Size == 2 && Map.OffsetOf(access.Address) == LastOffset;
    }

    /// <summary>
    /// False: nothing has happened, <see cref="ExecuteSpecial"/> has to look at it. Also for the instructions of <see cref="IsAcross"/>, which go to
    /// memory in one piece but need two pages, too.
    /// </summary>
    private bool ExecuteMapped(Decoded* code)
    {
        Handler handler = code->Handler;
        Traits traits = HandlerTable.TraitsOf[(int)handler];
        Instruction instruction = _fetched.Instruction;
        if (handler is Handler.Illegal or Handler.Halt or Handler.Int or Handler.Reti or Handler.Sei or Handler.Mfs or Handler.Mts or Handler.Swp || (traits & Traits.Port) != 0)
        {
            return false;
        }
        int[] r = _cpu.Registers;
        int pc = _cpu.Pc;
        int next = T3.Wrap18(pc + code->Length);
        bool isRegister = instruction.Form == Form.R;
        PendingAccess access = FindAccess(code, out int value);
        bool stores = (access.Kind & DataAccess.Write) != 0;
        if (access.Active && !TryPlace(access.Address, access.Size, stores, out int _, out int _))
        {
            return false;
        }
        bool taken = false;
        int target = next;
        if ((traits & Traits.Control) != 0)
        {
            taken = handler switch
            {
                Handler.Br3 => _cpu.S != 0,
                Handler.Djnz => r[code->Rd] != 1,
                _ => Semantics.Holds((Cond)instruction.Rs, _cpu.S, _cpu.C),
            };
            target = T3.Wrap18((long)next + (handler == Handler.Br3 ? _cpu.S < 0 ? instruction.ImmLow : instruction.ImmHigh : instruction.Imm));
            target = isRegister && handler != Handler.Ret ? r[code->Rd] : target;
            if (handler == Handler.Djnz)
            {
                r[code->Rd] = T3.Wrap18(r[code->Rd] - 1L);
            }
        }
        if (access.Active)
        {
            int loaded = 0;
            if (stores)
            {
                StorePlaced(value, access.Size);
            }
            else
            {
                loaded = LoadPlaced(access.Size);
            }
            if ((traits & Traits.WritesSp) != 0)
            {
                r[0] = T3.Wrap18(r[0] + (handler == Handler.Ret ? 2L : -2L));
                target = handler == Handler.Ret ? loaded : target;
            }
            else if ((traits & Traits.WritesRs) != 0)
            {
                bool before = handler is Handler.Ldm or Handler.Stm or Handler.Ldtm or Handler.Sttm;
                r[code->Rs] = before ? access.Address : T3.Wrap18((long)access.Address + access.Size);
            }
            if ((traits & Traits.WritesRd) != 0)
            {
                r[code->Rd] = loaded;
            }
        }
        else if (handler == Handler.Set)
        {
            r[code->Rd] = Semantics.Holds((Cond)instruction.Rs, _cpu.S, _cpu.C) ? 1 : 0;
        }
        else if (handler is Handler.Mulw or Handler.Divm)
        {
            (int first, AluResult second) = Semantics.Pair(instruction.Op, r[code->Rs], r[code->Rd]);
            if (second.DivideByZero)
            {
                return false;
            }
            r[code->Rs] = second.Value;
            r[code->Rd] = first;
            _cpu.S = second.S;
            _cpu.C = 0;
        }
        else if ((traits & Traits.Control) == 0 && handler != Handler.Nop)
        {
            AluResult result = Semantics.Alu(instruction.Op, isRegister ? r[code->Rd] : r[code->Rs], isRegister ? r[code->Rs] : instruction.Imm, _cpu.S, _cpu.C);
            if (result.DivideByZero)
            {
                return false;
            }
            if (InstructionSet.Get(instruction.Op).SetsFlags)
            {
                _cpu.S = result.S;
                _cpu.C = result.C;
            }
            if (instruction.Op != Op.Cmp)
            {
                r[code->Rd] = result.Value;
            }
        }
        if (taken)
        {
            Statistics.Counts[(traits & Traits.Conditional) != 0 ? EngineStatistics.TakenSlot : EngineStatistics.JumpSlot]++;
        }
        Statistics.Counts[(int)handler]++;
        _cpu.Pc = taken ? target : next;
        _cpu.Instructions++;
        code->Value = target;
        if (IsMapped)
        {
            ChargeMapped(code, pc, taken, access.Active || (traits & Traits.Memory) == 0);
        }
        else
        {
            _dataAddress = access.Address;
            Charge(*code, pc);
        }
        return true;
    }

    /// <param name="isInterrupt">The instruction is not executed: a trap has taken its place in Decode.</param>
    private void ChargeMapped(Decoded* code, int pc, bool taken, bool touchedMemory, bool isInterrupt = false)
    {
        PrepareTiming();
        if (ExactTiming)
        {
            _cpu.Cycles = _timing.AccountMapped(code, pc, taken, _fetched.First, _fetched.Second, _place.First, _place.Second, touchedMemory ? _place.Looks : 0, isInterrupt);
            return;
        }
        // Looking up costs a cycle here too, but not that a border is crossed.
        QuickCosts(out int fetch, out int data);
        Traits traits = HandlerTable.TraitsOf[(int)code->Handler];
        bool usesMemory = (traits & Traits.Memory) != 0 && touchedMemory;
        int cycles = fetch + 1 + (usesMemory ? 1 : 0) + (usesMemory || (traits & Traits.Port) != 0 ? code->Handler == Handler.Swp ? 2 * data : data : 0);
        _cpu.Cycles += cycles;
        ChargeQuickly(isInterrupt ? 0 : 1, cycles);
    }
}
