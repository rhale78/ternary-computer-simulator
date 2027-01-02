using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Machine.Tests;

/// <summary>One executed instruction, as the oracle needs it.</summary>
internal sealed record Executed(int Pc, Instruction Instruction, int Next, int Address, bool Accesses, bool Taken, bool Flushes);

/// <summary>
/// The control rules of the gate-level pipeline (src/TernarySim.Hardware/Cpu) cycle by cycle: slow and simple.
/// It is told what the program did and answers in which cycle each instruction left Fetch.
/// </summary>
internal sealed class PipelineOracle(int cfg, int waits, MemorySystem memory, bool large = true)
{
    private const int MulDivCycles = 20;
    private const int DivideByZeroCycles = 2;
    private const int Bubble = -1;

    private readonly bool _pipe = T3.GetTrit(cfg, 0) > 0;
    private readonly bool _forward = T3.GetTrit(cfg, 1) > 0;
    private readonly bool _predict = T3.GetTrit(cfg, 2) > 0;
    private readonly bool _instructionCache = T3.GetTrit(cfg, 3) > 0;
    private readonly bool _dataCache = T3.GetTrit(cfg, 4) > 0;
    private readonly Dictionary<int, int> _instructionTags = [];
    private readonly Dictionary<int, int> _dataTags = [];
    private readonly int[] _counters = new int[27];

    /// <summary>Where the cycles went until the last instruction left Fetch.</summary>
    public CycleLedger Ledger { get; } = new CycleLedger();

    public long[] Run(IReadOnlyList<Executed> trace)
    {
        long[] leftFetch = new long[trace.Count];
        bool[] guessed = new bool[trace.Count];
        int[] counterSeen = new int[trace.Count];
        // Slots hold a trace index, Bubble, or -2 for an instruction from the wrong path.
        int decode = Bubble;
        int execute = Bubble;
        int memorySlot = Bubble;
        int writeback = Bubble;
        int pc = trace[0].Pc;
        int path = 0;
        int held = pc;
        bool inFlight = false;
        bool stale = false;
        int progress = 0;
        int busyCycles = 0;
        bool hasRead = false;
        int done = 0;
        for (long cycle = 0; done < trace.Count; cycle++)
        {
            Assert.True(cycle < 200L * trace.Count + 1000, "The oracle is stuck.");
            Executed? inMemory = memorySlot >= 0 ? trace[memorySlot] : null;
            Executed? inExecute = execute >= 0 ? trace[execute] : null;
            Executed? inDecode = decode >= 0 ? trace[decode] : null;

            // SWP goes past the data cache: it reads, and in the next transaction it writes.
            bool swaps = inMemory is not null && inMemory.Instruction.Op == Op.Swp;
            bool isLoad = inMemory is not null && IsMemory(inMemory) && Loads(inMemory.Instruction.Op) && !swaps;
            int size = inMemory is not null && InstructionSet.Get(inMemory.Instruction.Op).IsTryteAccess ? 1 : 2;
            bool access = inMemory is not null && inMemory.Accesses;
            bool served = access && isLoad && _dataCache && Hit(_dataTags, inMemory!.Address, size);
            bool dataWanted = access && !served;
            bool grantData = dataWanted && !inFlight;

            bool empty = decode == Bubble && execute == Bubble && memorySlot == Bubble && writeback == Bubble;
            bool returning = inMemory is not null && inMemory.Instruction.Op == Op.Ret && inMemory.Accesses;
            bool run = !returning && (_pipe || empty);
            int address = inFlight ? held : pc;
            bool read = run || inFlight;
            bool cacheHit = read && _instructionCache && Hit(_instructionTags, address, 3);
            bool grantFetch = inFlight || (read && !cacheHit && !dataWanted);
            bool ready = false;
            if (grantData || grantFetch)
            {
                ready = progress == waits;
                progress = ready ? 0 : progress + 1;
            }
            bool dataDone = grantData && ready;
            bool fetchDone = grantFetch && ready;
            bool instructionReady = cacheHit || fetchDone;

            bool memoryWaits = access && !(served || (dataDone && (!swaps || hasRead)));
            hasRead = swaps && (dataDone ? !hasRead : hasRead);
            bool multiplies = inExecute is not null && inExecute.Instruction.Op is Op.Mul or Op.Mulh or Op.Div or Op.Mod or Op.Mulw or Op.Divm;
            if (multiplies && !memoryWaits)
            {
                busyCycles++;
            }
            // Told apart from a finished division by where the program went on.
            bool busy = multiplies && busyCycles < (inExecute!.Taken ? DivideByZeroCycles : MulDivCycles);
            bool moveMemory = !memoryWaits;
            bool moveExecute = moveMemory && !busy;
            bool redirect = moveExecute && inExecute is not null && Leaves(inExecute, guessed[execute]);
            bool hazard = inDecode is not null && Hazard(inDecode.Instruction, inExecute?.Instruction, WritesInMemory(inMemory));
            bool leavesDecode = decode != Bubble && !hazard && !redirect && moveExecute;
            bool accept = decode == Bubble || leavesDecode;
            bool predict = false;
            if (inDecode is not null)
            {
                counterSeen[decode] = _counters[T3.ShiftCount(inDecode.Pc) + 13];
                guessed[decode] = Guess(inDecode, counterSeen[decode]);
                predict = guessed[decode] && leavesDecode;
            }
            bool returns = returning && !memoryWaits;
            bool moved = returns || redirect || predict;
            bool usable = instructionReady && !(stale && inFlight) && !moved;

            Ledger.Add(new CycleFacts
            {
                MemoryWaits = memoryWaits,
                FetchHasBus = grantFetch,
                MulDivBusy = busy,
                RegisterWait = hazard,
                Forwarding = _forward,
                FetchWaits = read && !instructionReady,
                FetchIsLost = (stale && inFlight) || (returning && _pipe),
                Delivers = usable && accept,
                Issues = leavesDecode,
                Predicts = predict,
                Empties = redirect ? Reason(inExecute!) : null,
                OneAtATime = !_pipe,
            });

            // The clock edge.
            if (fetchDone && _instructionCache)
            {
                Fill(_instructionTags, address);
            }
            if (dataDone && isLoad && _dataCache)
            {
                Fill(_dataTags, inMemory!.Address);
            }
            if (inExecute is not null && moveExecute && inExecute.Flushes)
            {
                _instructionTags.Clear();
                _dataTags.Clear();
            }
            if (inExecute is not null && moveExecute && _predict && Conditional(inExecute.Instruction))
            {
                int index = T3.ShiftCount(inExecute.Pc) + 13;
                _counters[index] = Math.Sign(counterSeen[execute] + (inExecute.Taken ? 1 : -1));
            }
            if (!inFlight)
            {
                held = pc;
            }
            stale = moved || (stale && inFlight);
            inFlight = grantFetch && !ready;
            int fetchedPath = path;
            int fetchedPc = pc;
            if (returns)
            {
                pc = inMemory!.Next;
                path = memorySlot + 1;
            }
            else if (redirect)
            {
                pc = inExecute!.Next;
                path = inExecute.Instruction.Op == Op.Ret ? -2 : execute + 1;
            }
            else if (predict)
            {
                pc = T3.Wrap18((long)inDecode!.Pc + inDecode.Instruction.Length + inDecode.Instruction.Imm);
                path = pc == inDecode.Next && inDecode.Taken ? decode + 1 : -2;
            }
            else if (usable && accept)
            {
                Instruction here = Instruction.Decode((short)memory.ReadTryte(pc), (short)memory.ReadTryte(pc + 1), (short)memory.ReadTryte(pc + 2));
                pc = T3.Wrap18(pc + here.Length);
                bool straight = path >= 0 && path < trace.Count && !trace[path].Taken && trace[path].Instruction.Op is not (Op.Int or Op.Reti)
                    && !WritesConfiguration(trace[path].Instruction);
                path = straight ? path + 1 : -2;
            }
            if (moveMemory)
            {
                writeback = memorySlot;
                // A fault ends in Execute: nothing of the instruction goes on.
                memorySlot = busy || (multiplies && inExecute!.Taken) ? Bubble : execute;
            }
            if (moveExecute)
            {
                execute = leavesDecode ? decode : Bubble;
                busyCycles = 0;
            }
            if (accept || redirect)
            {
                decode = usable ? (fetchedPath >= 0 && fetchedPath < trace.Count ? fetchedPath : -2) : Bubble;
                if (usable && decode >= 0)
                {
                    Assert.Equal(trace[decode].Pc, fetchedPc);
                    leftFetch[decode] = cycle;
                    done = decode + 1;
                }
            }
        }
        return leftFetch;
    }

    private static CycleCause Reason(Executed e)
    {
        return e.Instruction.Op switch
        {
            Op.Int or Op.Reti or Op.Div or Op.Mod or Op.Divm => CycleCause.Trap,
            Op.Mts => CycleCause.Flush,
            _ => CycleCause.Branch,
        };
    }

    /// <summary>Execute turns a CALL or RET whose condition is false into nothing, so further on it no longer writes SP.</summary>
    private static Instruction? WritesInMemory(Executed? e)
    {
        return e is null || (e.Instruction.Op is Op.Call or Op.Ret && !e.Accesses) ? null : e.Instruction;
    }

    private bool Hazard(Instruction decoded, Instruction? execute, Instruction? inMemory)
    {
        bool stall = false;
        foreach (int register in Reads(decoded))
        {
            if (_forward)
            {
                stall |= execute is Instruction x && (Loads(x.Op) || x.Op is Op.In or Op.Mulw or Op.Divm or Op.Dot) && x.Op != Op.Ret && x.Rd == register;
            }
            else
            {
                stall |= execute is Instruction a && Writes(a).Contains(register);
                stall |= inMemory is Instruction b && Writes(b).Contains(register);
            }
        }
        return stall;
    }

    private bool Guess(Executed e, int counter)
    {
        Instruction i = e.Instruction;
        if (!_predict || i.Form == Form.R || i.Op is not (Op.Jmp or Op.Call or Op.Djnz))
        {
            return false;
        }
        return !Conditional(i) || counter > 0 || (counter == 0 && i.Imm < 0);
    }

    private static bool Conditional(Instruction i)
    {
        return i.Form != Form.R && (i.Op == Op.Djnz || (i.Op is Op.Jmp or Op.Call && i.Rs != 0));
    }

    private static bool Leaves(Executed e, bool guessed)
    {
        return e.Instruction.Op switch
        {
            Op.Ret => e.Accesses,
            Op.Int or Op.Reti => true,
            Op.Mts => WritesConfiguration(e.Instruction),
            Op.Div or Op.Mod or Op.Divm => e.Taken,
            Op.Jmp or Op.Call or Op.Djnz or Op.Br3 => e.Taken != guessed,
            _ => false,
        };
    }

    private static bool WritesConfiguration(Instruction i)
    {
        return i.Op == Op.Mts && (SpecialReg)i.Rs == SpecialReg.Cfg;
    }

    private static bool IsMemory(Executed e)
    {
        return e.Instruction.Op is not (Op.In or Op.Out);
    }

    public static bool Loads(Op op)
    {
        return op is Op.Ld or Op.Ldt or Op.Lda or Op.Ldta or Op.Ldp or Op.Ldtp or Op.Ldm or Op.Ldtm or Op.Ret or Op.Swp;
    }

    public static bool Stores(Op op)
    {
        return op is Op.St or Op.Stt or Op.Sta or Op.Stta or Op.Stp or Op.Sttp or Op.Stm or Op.Sttm or Op.Call or Op.Swp;
    }

    private static List<int> Reads(Instruction i)
    {
        bool reg = i.Form == Form.R;
        return i.Op switch
        {
            Op.Nop or Op.Int or Op.Reti or Op.Sei or Op.Mfs or Op.Set or Op.Br3 or Op.Lda or Op.Ldta => [],
            Op.Mts or Op.Djnz or Op.Sta or Op.Stta => [i.Rd],
            Op.Mov or Op.Neg or Op.Abs or Op.Sgn or Op.Nti or Op.Pti or Op.Daa or Op.Das => reg ? [i.Rs] : [],
            Op.Jmp => reg ? [i.Rd] : [],
            Op.Call => reg ? [Asm.SP, i.Rd] : [Asm.SP],
            Op.Ret => [Asm.SP],
            Op.In => reg ? [i.Rs] : [],
            Op.Out => reg ? [i.Rs, i.Rd] : [i.Rd],
            _ when Stores(i.Op) => [i.Rs, i.Rd],
            _ when Loads(i.Op) => [i.Rs],
            _ => reg ? [i.Rd, i.Rs] : [i.Rs],
        };
    }

    private static List<int> Writes(Instruction i)
    {
        return i.Op switch
        {
            Op.Call or Op.Ret => [Asm.SP],
            Op.Ldp or Op.Ldtp or Op.Ldm or Op.Ldtm or Op.Mulw or Op.Divm => [i.Rd, i.Rs],
            Op.Stp or Op.Sttp or Op.Stm or Op.Sttm => [i.Rs],
            Op.Nop or Op.Int or Op.Reti or Op.Sei or Op.Mts or Op.Cmp or Op.Jmp or Op.Br3 or Op.Out or Op.St or Op.Stt or Op.Sta or Op.Stta => [],
            _ => [i.Rd],
        };
    }

    private bool Hit(Dictionary<int, int> tags, int address, int size)
    {
        if (!IsServed(address))
        {
            return false;
        }
        for (int i = 0; i < size; i++)
        {
            if (!tags.TryGetValue(Line(address + i), out int cached) || cached != address + i)
            {
                return false;
            }
        }
        return true;
    }

    private bool IsServed(int address)
    {
        return address >= -2_391_484 && address <= (large ? 7_174_450 : 2_391_481);
    }

    private void Fill(Dictionary<int, int> tags, int address)
    {
        if (!IsServed(address))
        {
            return;
        }
        for (int i = 0; i < 3; i++)
        {
            tags[Line(address + i)] = address + i;
        }
    }

    /// <summary>The low six trits: bank and row. Seven in the large cache.</summary>
    private int Line(int address)
    {
        int trits = large ? 7 : 6;
        return address - (T3.Shr(address, trits) * T3.Pow3(trits));
    }
}
