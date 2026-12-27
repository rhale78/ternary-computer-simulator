using System.Text;
using TernarySim.Core;
using TernarySim.Isa;
using TernarySim.Machine;
using TernarySim.Server.Debug;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Machine;

/// <summary>
/// Keeps the last instructions with what they read and wrote, and counts how often each address ran. A fast machine is written
/// down thirty times a second for some thousand cycles, so here only numbers are kept; the words are made when somebody reads them.
/// </summary>
public sealed class TraceRecorder(Computer computer, FastEngine engine, DebugInfo debug)
{
    private const int Capacity = 200;
    private const int HeatLimit = 1000;

    private readonly Queue<Executed> _entries = new Queue<Executed>(Capacity);
    private readonly CpuState _seen = new CpuState();
    private bool _hasSeen;
    private long _nextId = 1;

    /// <summary>One execution. All values are numbers read from the machine before and after it.</summary>
    private sealed class Executed
    {
        public required long Id { get; init; }

        public required long Instructions { get; init; }

        public required int Address { get; init; }

        public required Instruction Instruction { get; init; }

        /// <summary>SP to E before it, to work out the addresses.</summary>
        public required int[] Registers { get; init; }

        public required int?[] Read { get; init; }

        public required Place[] Written { get; init; }

        public required int?[] Before { get; init; }

        public required int?[] After { get; init; }

        /// <summary>The vector, when it was refused, or 0.</summary>
        public required int Trap { get; init; }

        /// <summary>For the list, made once.</summary>
        public TraceEntry? Line { get; set; }
    }

    /// <summary>Runs one instruction and writes down its effect.</summary>
    public StopReason Step()
    {
        _hasSeen = false;
        return Step(computer.Cpu, engine.Step);
    }

    /// <summary>The same for one instruction in the circuits.</summary>
    /// <param name="step">Runs one instruction with nothing else in the pipeline and brings <paramref name="state"/> up to date.</param>
    /// <param name="state">What the programmer sees of the circuits.</param>
    public StopReason StepCircuit(CpuState state, Func<StopReason> step)
    {
        StopReason reason = Step(state, step);
        state.CopyTo(_seen);
        _hasSeen = true;
        return reason;
    }

    /// <summary>
    /// A clock cycle of the circuits has passed that belongs to several instructions at once. When the oldest one is done, the states
    /// before and after it tell what it did. Only the old value of a memory cell is gone by then: a store writes while
    /// the instruction before it is still being finished.
    /// </summary>
    public void Observe(CpuState state)
    {
        if (_hasSeen && state.Halted && state.Instructions == _seen.Instructions + 2)
        {
            // The circuits fall asleep with the instruction before HLT still under way, and finish it unseen. HLT itself changes nothing.
            CpuState between = new CpuState();
            state.CopyTo(between);
            between.Instructions--;
            between.Pc = T3.Wrap18((long)state.Pc - 1);
            between.Halted = false;
            Observe(between);
        }
        if (_hasSeen && state.Instructions == _seen.Instructions + 1)
        {
            Instruction instruction = debug.Decode(_seen.Pc);
            int[] registers = (int[])_seen.Registers.Clone();
            Place[] reads = Effects.Reads(instruction);
            int?[] read = Values(reads, _seen, registers);
            int trap = TrapOf(state, instruction, _seen.Pc);
            Place[] written = trap != 0 ? [.. Effects.OfTrap] : Effects.WritesNow(instruction, registers, _seen.S, _seen.C);
            int?[] before = Values(written, _seen, registers);
            int?[] after = Values(written, state, registers);
            for (int i = 0; i < written.Length; i++)
            {
                if (written[i].Kind == PlaceKind.Memory)
                {
                    int sent = instruction.Op == Op.Call ? T3.Wrap18((long)_seen.Pc + instruction.Length) : registers[instruction.Rd + 4];
                    before[i] = null;
                    after[i] = written[i].IsTryte ? T3.Lo(sent) : sent;
                }
            }
            for (int i = 0; i < reads.Length; i++)
            {
                if (reads[i].Kind == PlaceKind.Memory)
                {
                    read[i] = trap != 0 ? null : instruction.Op == Op.Ret ? before.Length == 0 ? null : state.Pc : state.Registers[instruction.Rd + 4];
                }
            }
            Complete(instruction, state, reads, read, written, after, registers);
            Add(state, instruction, _seen.Pc, registers, read, written, before, after, trap);
        }
        state.CopyTo(_seen);
        _hasSeen = true;
    }

    private StopReason Step(CpuState cpu, Func<StopReason> step)
    {
        int address = cpu.Pc;
        long instructions = cpu.Instructions;
        Instruction instruction = debug.Decode(address);
        int[] registers = (int[])cpu.Registers.Clone();
        Place[] reads = Effects.Reads(instruction);
        int?[] read = Values(reads, cpu, registers);
        Place[] written = Effects.WritesNow(instruction, registers, cpu.S, cpu.C);
        int?[] before = Values(written, cpu, registers);
        int?[] trapBefore = Values(Effects.OfTrap, cpu, registers);
        StopReason reason = step();
        if (cpu.Instructions == instructions)
        {
            // An interrupt was accepted or the CPU slept.
            return reason;
        }
        int trap = TrapOf(cpu, instruction, address);
        if (trap != 0)
        {
            written = [.. Effects.OfTrap];
            before = trapBefore;
        }
        int?[] after = Values(written, cpu, registers);
        Complete(instruction, cpu, reads, read, written, after, registers);
        Add(cpu, instruction, address, registers, read, written, before, after, trap);
        return reason;
    }

    private void Add(
        CpuState now, Instruction instruction, int address, int[] registers, int?[] read, Place[] written, int?[] before, int?[] after, int trap)
    {
        if (_entries.Count == Capacity)
        {
            _entries.Dequeue();
        }
        _entries.Enqueue(new Executed
        {
            Id = _nextId++, Instructions = now.Instructions, Address = address, Instruction = instruction, Registers = registers, Read = read, Written = written, Before = before, After = after,
            Trap = trap,
        });
    }

    public void Clear()
    {
        _hasSeen = false;
        _entries.Clear();
        engine.ClearAddressCounts();
    }

    /// <summary>The present list, and the heat since the last call.</summary>
    public TraceBlock Take()
    {
        HeatEntry[] heat = engine.HottestAddresses(HeatLimit)
            .Select(((int Address, long Count) h) => new HeatEntry(h.Address, (int)Math.Min(h.Count, int.MaxValue))).ToArray();
        engine.ClearAddressCounts();
        ExecutedDto? last = _entries.Count == 0 ? null : Describe(_entries.Last());
        return new TraceBlock(_entries.Select((Executed e) => e.Line ??= LineOf(e)).ToArray(), heat, last);
    }

    /// <summary>One of the entries in detail, or null when it is forgotten.</summary>
    public ExecutedDto? Find(long id)
    {
        Executed? entry = _entries.FirstOrDefault((Executed e) => e.Id == id);
        return entry is null ? null : Describe(entry);
    }

    private ExecutedDto Describe(Executed e)
    {
        ChangeDto[] changes = new ChangeDto[e.Written.Length];
        for (int i = 0; i < changes.Length; i++)
        {
            changes[i] = InstructionCard.Change(debug, e.Written[i], e.Registers, e.Before[i], e.After[i]);
        }
        return new ExecutedDto(e.Id, e.Instructions, InstructionCard.Describe(debug, e.Instruction, e.Address, e.Registers, e.Read), changes, FaultText(e.Trap));
    }

    /// <summary>The short text beside a line of code: only what is another value now, and only what belongs to the program.</summary>
    private TraceEntry LineOf(Executed e)
    {
        StringBuilder text = new StringBuilder();
        // Registers come first, from SP to E, then memory, then the flags.
        foreach (int i in Enumerable.Range(0, e.Written.Length).OrderBy((int i) => (OrderOf(e.Written[i]), e.Written[i].Number)))
        {
            Place place = e.Written[i];
            if (e.Before[i] == e.After[i] || e.Before[i] is not int before || e.After[i] is not int after)
            {
                continue;
            }
            string? change = place switch
            {
                { Kind: PlaceKind.Register } => $"{(Reg)place.Number} {before} to {after}",
                { Kind: PlaceKind.Memory } => $"[{place.AddressWith(e.Registers)}] {before} to {after}",
                { Kind: PlaceKind.Flag, Number: (int)Flag.S } => $"sign {Sign(before)} to {Sign(after)}",
                { Kind: PlaceKind.Flag, Number: (int)Flag.C } => $"carry {Sign(before)} to {Sign(after)}",
                _ => null,
            };
            if (change is not null)
            {
                text.Append(text.Length > 0 ? ", " : "").Append(change);
            }
        }
        return new TraceEntry(e.Id, e.Address, debug.Disassemble(e.Instruction, e.Address), debug.At(e.Address)?.LineAt(e.Address)?.Line, text.ToString());
    }

    private int?[] Values(IReadOnlyList<Place> places, CpuState cpu, int[] registers)
    {
        int?[] values = new int?[places.Count];
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = InstructionCard.ValueOf(places[i], cpu, registers, computer.Memory);
        }
        return values;
    }

    /// <summary>What only the execution itself could tell: the answer of a port, the cycle in which the counter was read, and what was sent.</summary>
    private static void Complete(Instruction i, CpuState cpu, Place[] reads, int?[] read, Place[] written, int?[] after, int[] registers)
    {
        if (i.Op == Op.In || (i.Op == Op.Mfs && (SpecialReg)i.Rs == SpecialReg.Cyc))
        {
            int place = Array.FindIndex(reads, (Place p) => p.Kind is PlaceKind.Port or PlaceKind.Special);
            read[place] = cpu.Registers[i.Rd + 4];
        }
        for (int k = 0; k < written.Length; k++)
        {
            if (written[k].Kind is PlaceKind.Port or PlaceKind.Guard)
            {
                after[k] = registers[i.Rd + 4];
            }
        }
    }

    /// <summary>The vector of the trap that the instruction ran into, or 0. INT traps on purpose.</summary>
    private static int TrapOf(CpuState cpu, Instruction instruction, int address)
    {
        int vector = T3.Mask(cpu.Cause, 40);
        bool refused = instruction.Op != Op.Int && vector is < 0 and >= -5 && cpu.Epc == address && cpu.I < 0 && cpu.Mode < 0
            && cpu.Pc == T3.Wrap18(cpu.Ivec + (9L * vector));
        return refused ? vector : 0;
    }

    private static string? FaultText(int vector)
    {
        return vector switch
        {
            0 => null,
            -1 => "Refused: this is no instruction. Trap to vector -1.",
            -2 => "Refused: the divisor was 0. Trap to vector -2.",
            -3 => "Refused: an ordinary program may not do this. Trap to vector -3.",
            -4 => "Refused: the page guard has no entry for this page. Trap to vector -4; the kernel fills it in and tries again.",
            _ => "Refused: this page may only be read. Trap to vector -5.",
        };
    }

    private static int OrderOf(Place place)
    {
        return place.Kind switch
        {
            PlaceKind.Register => 0,
            PlaceKind.Memory => 1,
            _ => 2,
        };
    }

    private static string Sign(int trit)
    {
        return trit < 0 ? "-" : trit > 0 ? "+" : "0";
    }
}
