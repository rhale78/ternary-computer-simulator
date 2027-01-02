using System.Numerics;
using TernarySim.Isa;

namespace TernarySim.Toolchain.C;

/// <summary>From this line of the finished code on, a variable is somewhere else.</summary>
/// <param name="Variable">Its number in the function.</param>
/// <param name="Place">As .note writes it: a register, a distance from the return address, = and a number, &amp; and an address, ? for no value yet, or a dash.</param>
internal readonly record struct PlaceNote(int Variable, string Place);

/// <summary>
/// Works out where every variable is at every instruction, for the debugger. It follows the finished instructions on all ways through the
/// function and only believes what is true on each of them. The marks say when the source assigns a variable; which register or slot has
/// that value comes from the instructions themselves. Whatever is not certain is left out: no value is better than a wrong one.
/// </summary>
internal sealed class VariableTracker
{
    /// <summary>Lines times values. A function beyond that says nothing about its registers, so that the compiler stays quick.</summary>
    private const long MostWork = 60_000_000;

    private const int StableRegisters = (1 << Machine.X) | (1 << Machine.Y);

    private enum Status : byte
    {
        Unset,

        /// <summary>In its own place on the stack.</summary>
        Home,

        /// <summary>Wherever the row of the variable says, or a known constant.</summary>
        Value,
    }

    /// <summary>What is known in front of one line.</summary>
    private sealed class State(int rows, int variables)
    {
        /// <summary>One bit for every register and slot that holds the value: first a row for each assignment, then one for each variable.</summary>
        public readonly ulong[] Rows = new ulong[rows];
        public readonly Status[] Status = new Status[variables];
        public readonly Operand[] Known = new Operand[variables];

        public State Copy()
        {
            State copy = new(Rows.Length, Status.Length);
            Rows.CopyTo(copy.Rows, 0);
            Status.CopyTo(copy.Status, 0);
            Known.CopyTo(copy.Known, 0);
            return copy;
        }

        /// <summary>Keeps what both know.</summary>
        /// <returns>True if something was given up.</returns>
        public bool Meet(State other)
        {
            bool changed = false;
            for (int i = 0; i < Rows.Length; i++)
            {
                ulong both = Rows[i] & other.Rows[i];
                changed |= both != Rows[i];
                Rows[i] = both;
            }
            for (int v = 0; v < Status.Length; v++)
            {
                if (Status[v] != other.Status[v])
                {
                    // Either way its own place is where its value will be; for a register nobody can tell.
                    Status met = Status[v] == VariableTracker.Status.Value || other.Status[v] == VariableTracker.Status.Value
                        ? VariableTracker.Status.Value
                        : VariableTracker.Status.Home;
                    changed |= met != Status[v];
                    Status[v] = met;
                }
                if (!Known[v].IsNone && Known[v] != other.Known[v])
                {
                    Known[v] = Operand.None;
                    changed = true;
                }
            }
            return changed;
        }
    }

    private readonly IrFunction _function;
    private readonly List<TrackedVariable> _variables;
    private readonly List<CodeLine> _lines;

    /// <summary>The row of an assignment.</summary>
    private readonly Dictionary<int, int> _rowOf = [];
    private readonly List<int> _assignments = [];

    /// <summary>The slots with a bit, and the bits by offset.</summary>
    private readonly List<int> _slots = [];
    private readonly Dictionary<int, int> _bitAt = [];
    private readonly Dictionary<int, int> _bitOfSlot = [];
    private readonly bool _hasFrame;
    private readonly List<int> _tableTargets = [];

    /// <summary>All rows of values that fit a tryte, by row.</summary>
    private bool[] _isNarrow = [];
    private ulong _ownSlots;
    private bool _tooMuch;

    private VariableTracker(IrFunction function, List<CodeLine> lines)
    {
        _function = function;
        _variables = function.Variables!;
        _lines = lines;
        _hasFrame = lines.Exists(line => line is { Kind: LineKind.Instruction, Op: Op.Mov, HasImm: false, Rd: Reg.FP, Rs: Reg.SP });
        foreach (Block block in function.Blocks)
        {
            if (block.End is { Op: IrOp.JumpTable } end)
            {
                _tableTargets.AddRange(end.Table!);
            }
        }
        CollectRows();
        for (int i = 0; i < function.Slots.Count && Machine.RegisterCount + _slots.Count < 64; i++)
        {
            Slot slot = function.Slots[i];
            if (slot.Size > 2 || slot.Escapes || slot.IsStale || !(slot.Used || slot.Argument >= 0))
            {
                continue;
            }
            int bit = Machine.RegisterCount + _slots.Count;
            if (_bitAt.TryAdd(slot.Offset, bit))
            {
                _slots.Add(i);
                _bitOfSlot[i] = bit;
                _ownSlots |= slot.Argument < 0 ? 1ul << bit : 0;
            }
        }
    }

    /// <summary>For every line that changes something, what is written before it.</summary>
    public static Dictionary<int, List<PlaceNote>> Run(IrFunction function, List<CodeLine> lines)
    {
        return function.Variables is { Count: > 0 } ? new VariableTracker(function, lines).Work() : [];
    }

    private void CollectRows()
    {
        List<bool> narrow = [];
        foreach (CodeLine line in _lines)
        {
            foreach (Mark[]? marks in (ReadOnlySpan<Mark[]?>)[line.Before, line.After])
            {
                foreach (Mark mark in marks ?? [])
                {
                    if (mark.Kind == MarkKind.Assigned && _rowOf.TryAdd(mark.Assignment, _assignments.Count))
                    {
                        _assignments.Add(mark.Assignment);
                        narrow.Add(_variables[mark.Variable].Size == 1);
                    }
                }
            }
        }
        _tooMuch = (long)_lines.Count * (_assignments.Count + _variables.Count) > MostWork;
        foreach (TrackedVariable variable in _variables)
        {
            narrow.Add(variable.Size == 1);
        }
        _isNarrow = [.. narrow];
    }


    private int RowOfVariable(int variable)
    {
        return _assignments.Count + variable;
    }

    // ---- the ways through the function ----

    private Dictionary<int, List<PlaceNote>> Work()
    {
        Dictionary<int, int> labels = [];
        for (int i = 0; i < _lines.Count; i++)
        {
            if (_lines[i].Kind == LineKind.Label)
            {
                labels[_lines[i].Target] = i;
            }
        }
        // States are kept where ways can meet and are worked out again in between.
        State?[] at = new State?[_lines.Count];
        at[0] = Start();
        SortedSet<int> waiting = [0];
        while (waiting.Count > 0 && !_tooMuch)
        {
            _function.Stop.ThrowIfCancellationRequested();
            int i = waiting.Min;
            waiting.Remove(i);
            State state = at[i]!.Copy();
            while (true)
            {
                CodeLine line = _lines[i];
                if (line.Kind == LineKind.Instruction)
                {
                    Apply(state, line.Before);
                    Step(state, line);
                    Apply(state, line.After);
                    foreach (int target in Targets(line))
                    {
                        if (labels.TryGetValue(target, out int place))
                        {
                            Arrive(at, waiting, place, state);
                        }
                    }
                    if (line.Op is Op.Jmp or Op.Ret && line.Cond == Cond.AL)
                    {
                        break;
                    }
                }
                else if (line.Kind == LineKind.Verbatim)
                {
                    Apply(state, line.Before);
                    Array.Clear(state.Rows);
                    Apply(state, line.After);
                }
                if (++i >= _lines.Count)
                {
                    break;
                }
                if (_lines[i].Kind == LineKind.Label)
                {
                    // Only this way passes the marks in front of a label.
                    Apply(state, _lines[i].Before);
                    Arrive(at, waiting, i, state);
                    break;
                }
            }
        }
        return Describe(at);
    }

    private IEnumerable<int> Targets(CodeLine line)
    {
        if (line is { Op: Op.Jmp, Target: < 0, HasImm: false })
        {
            return _tableTargets;
        }
        return line.Target2 >= 0 ? [line.Target, line.Target2] : line.Target >= 0 ? [line.Target] : [];
    }

    private static void Arrive(State?[] at, SortedSet<int> waiting, int place, State state)
    {
        if (at[place] is not { } known)
        {
            at[place] = state.Copy();
            waiting.Add(place);
        }
        else if (known.Meet(state))
        {
            waiting.Add(place);
        }
    }

    private State Start()
    {
        State state = new(_isNarrow.Length, _variables.Count);
        for (int v = 0; v < _variables.Count; v++)
        {
            TrackedVariable variable = _variables[v];
            if (variable.Slot >= 0 && _function.Slots[variable.Slot] is var slot && (slot.IsStale || (variable.AlwaysInMemory && slot is { Used: false, Argument: < 0 })))
            {
                state.Status[v] = Status.Value;
            }
            else if (variable.Symbol.Kind == SymbolKind.Parameter)
            {
                state.Status[v] = variable.Slot >= 0 ? Status.Home : Status.Value;
                int argument = _function.Slots.FindIndex(item => item.Argument == v);
                if (variable.Slot < 0 && _bitOfSlot.TryGetValue(argument, out int bit))
                {
                    state.Rows[RowOfVariable(v)] = 1ul << bit;
                }
            }
        }
        return state;
    }

    // ---- what a line does ----

    private void Apply(State state, Mark[]? marks)
    {
        foreach (Mark mark in marks ?? [])
        {
            int v = mark.Variable;
            switch (mark.Kind)
            {
                case MarkKind.Assigned:
                {
                    ulong places = state.Rows[_rowOf[mark.Assignment]];
                    Operand known = mark.Known;
                    if (mark.Same >= 0 && state.Status[mark.Same] == Status.Value && _variables[mark.Same].Size == _variables[v].Size)
                    {
                        places |= state.Rows[RowOfVariable(mark.Same)];
                        known = known.IsNone ? state.Known[mark.Same] : known;
                    }
                    state.Status[v] = Status.Value;
                    state.Rows[RowOfVariable(v)] = places;
                    state.Known[v] = known;
                    break;
                }
                case MarkKind.Stored when !_function.Slots[_variables[v].Slot].IsStale:
                    state.Status[v] = Status.Home;
                    break;
                case MarkKind.Unset or MarkKind.Lost or MarkKind.Stored:
                    state.Status[v] = mark.Kind == MarkKind.Unset ? Status.Unset : Status.Value;
                    state.Rows[RowOfVariable(v)] = 0;
                    state.Known[v] = Operand.None;
                    break;
                case MarkKind.Holds or MarkKind.InSlot or MarkKind.Forget when _rowOf.TryGetValue(mark.Assignment, out int row):
                {
                    int bit = mark.Kind == MarkKind.Holds ? v : mark.Kind == MarkKind.InSlot ? _bitOfSlot.GetValueOrDefault(v, -1) : -1;
                    if (bit < 0)
                    {
                        state.Rows[row] = 0;
                    }
                    else if ((state.Rows[row] & (1ul << bit)) == 0)
                    {
                        state.Rows[row] = 1ul << bit;
                    }
                    break;
                }
            }
        }
    }

    private void Step(State state, CodeLine line)
    {
        ulong[] rows = state.Rows;
        bool isFrame = line.Rs == (_hasFrame ? Reg.FP : Reg.SP) && line is { HasImm: true, Symbol: null };
        bool isLoad = line.Op is Op.Ld or Op.Ldt;
        bool isStore = line.Op is Op.St or Op.Stt;
        if (line.Op == Op.Swp && isFrame)
        {
            // A variable that is exchanged in its place: the registers that held the same value no longer do.
            foreach ((int offset, int bit) in _bitAt)
            {
                if (offset < line.Imm + 2 && line.Imm < offset + _function.Slots[_slots[bit - Machine.RegisterCount]].Size)
                {
                    Kill(rows, 1ul << bit);
                }
            }
        }
        int size = line.Op is Op.Ldt or Op.Stt ? 1 : 2;
        int slotBit = isFrame && (isLoad || isStore) ? _bitAt.GetValueOrDefault(line.Imm, -1) : -1;
        if (isStore && isFrame)
        {
            ulong gone = 0;
            foreach ((int offset, int bit) in _bitAt)
            {
                if (offset < line.Imm + size && line.Imm < offset + _function.Slots[_slots[bit - Machine.RegisterCount]].Size)
                {
                    gone |= 1ul << bit;
                }
            }
            Kill(rows, gone);
            if (slotBit >= 0)
            {
                Copy(rows, BitOf(line.Rd), slotBit, size);
            }
            return;
        }

        bool isMove = line is { Op: Op.Mov, HasImm: false };
        int source = isMove ? BitOf(line.Rs) : isLoad ? slotBit : -1;
        int target = isMove || isLoad ? BitOf(line.Rd) : -1;
        if (source >= 0 && target >= 0)
        {
            if (source != target)
            {
                Kill(rows, 1ul << target);
                Copy(rows, source, target, size);
            }
            Make(rows, line.Makes, target, source);
            return;
        }

        ulong written = 0;
        foreach (Reg register in Peephole.Written(line))
        {
            int bit = BitOf(register);
            written |= bit >= 0 ? 1ul << bit : 0;
        }
        if (line is { Op: Op.Mov, HasImm: false, Rd: Reg.SP })
        {
            // The rest of the frame is given back, and an interrupt may write there.
            written |= _ownSlots;
            for (int v = 0; v < _variables.Count; v++)
            {
                if (state.Status[v] == Status.Home && _function.Slots[_variables[v].Slot].Argument < 0)
                {
                    state.Status[v] = Status.Value;
                }
            }
        }
        if (line is { Op: Op.Sub, HasImm: true, Rd: Reg.SP, Rs: Reg.SP })
        {
            for (int v = 0; v < _variables.Count; v++)
            {
                if (_variables[v].AlwaysInMemory && state.Status[v] == Status.Unset)
                {
                    state.Status[v] = Status.Home;
                }
            }
        }
        Kill(rows, written);
        Make(rows, line.Makes, written == 0 ? -1 : line.Op is Op.Call or Op.Int ? Machine.A : BitOf(line.Rd), -1);
        if (line.Moves is not null)
        {
            Make(rows, line.Moves, BitOf(line.Rs), -1);
        }
    }

    private static int BitOf(Reg register)
    {
        return register is Reg.FP or Reg.SP ? -1 : Peephole.NumberOf(register);
    }

    private static void Kill(ulong[] rows, ulong bits)
    {
        if (bits == 0)
        {
            return;
        }
        for (int i = 0; i < rows.Length; i++)
        {
            rows[i] &= ~bits;
        }
    }

    private void Copy(ulong[] rows, int from, int to, int size)
    {
        if (from < 0)
        {
            return;
        }
        for (int i = 0; i < rows.Length; i++)
        {
            if ((rows[i] & (1ul << from)) != 0 && (size == 2 || _isNarrow[i]))
            {
                rows[i] |= 1ul << to;
            }
        }
    }

    /// <param name="rows">Where all values are.</param>
    /// <param name="made">The assignments whose value was made just now.</param>
    /// <param name="bit">Where it is.</param>
    /// <param name="source">Where it was copied from, or -1.</param>
    private void Make(ulong[] rows, int[]? made, int bit, int source)
    {
        foreach (int assignment in made ?? [])
        {
            if (!_rowOf.TryGetValue(assignment, out int row))
            {
                continue;
            }
            if (bit < 0)
            {
                rows[row] = 0;
            }
            else if (source < 0 || (rows[row] & (1ul << source)) == 0)
            {
                rows[row] = (1ul << bit) | (source < 0 ? 0 : 1ul << source);
            }
        }
    }

    // ---- the result ----

    private Dictionary<int, List<PlaceNote>> Describe(State?[] at)
    {
        Dictionary<int, List<PlaceNote>> notes = [];
        string[] last = new string[_variables.Count];
        for (int v = 0; v < last.Length; v++)
        {
            // The reader knows these without a word.
            last[v] = _variables[v].Symbol.Kind == SymbolKind.Parameter ? (2 + (2 * v)).ToString() : "?";
        }
        State? state = null;
        for (int i = 0; i < _lines.Count; i++)
        {
            CodeLine line = _lines[i];
            if (at[i] is { } known)
            {
                state = known.Copy();
            }
            else if (line.Kind == LineKind.Label)
            {
                state = null;
            }
            if (line.Kind is not (LineKind.Instruction or LineKind.Verbatim))
            {
                continue;
            }
            if (state is not null)
            {
                Apply(state, line.Before);
            }
            for (int v = 0; v < last.Length; v++)
            {
                string place = state is null ? "-" : PlaceOf(state, v, last[v], line);
                if (place != last[v])
                {
                    if (!notes.TryGetValue(i, out List<PlaceNote>? here))
                    {
                        notes[i] = here = [];
                    }
                    here.Add(new PlaceNote(v, place));
                    last[v] = place;
                }
            }
            if (state is null)
            {
                continue;
            }
            if (line.Kind == LineKind.Verbatim)
            {
                Array.Clear(state.Rows);
            }
            else
            {
                Step(state, line);
            }
            Apply(state, line.After);
            if (line.Kind == LineKind.Instruction && line.Op is Op.Jmp or Op.Ret && line.Cond == Cond.AL)
            {
                state = null;
            }
        }
        return notes;
    }

    private string PlaceOf(State state, int variable, string last, CodeLine line)
    {
        TrackedVariable tracked = _variables[variable];
        switch (state.Status[variable])
        {
            case Status.Unset:
                return "?";
            case Status.Home:
                return Distance(_function.Slots[tracked.Slot]);
        }
        ulong places = state.Rows[RowOfVariable(variable)];
        if (tracked.Size > 1)
        {
            places &= ~PlacesOfCharArguments();
        }
        Operand known = state.Known[variable];
        if (places == 0)
        {
            return known.Kind switch
            {
                OperandKind.Const => "=" + known.Value,
                OperandKind.Label => "&" + (known.Value == 0 ? known.Name : $"{known.Name}{known.Value:+0;-0}"),
                _ => "-",
            };
        }
        // Few changes keep the file small. But a call leaves nothing in A to E, and the caller's variables should be seen from inside.
        ulong safe = places & ~(ulong)((1 << Machine.CallerSaved) - 1);
        ulong wanted = line.Op == Op.Call && line.Kind == LineKind.Instruction && safe != 0 ? safe : places;
        for (ulong rest = wanted; rest != 0; rest &= rest - 1)
        {
            string place = Name(BitOperations.TrailingZeroCount(rest));
            if (place == last)
            {
                return place;
            }
        }
        ulong best = (wanted & StableRegisters) != 0 ? wanted & StableRegisters : safe != 0 ? safe : wanted;
        return Name(BitOperations.TrailingZeroCount(best));
    }

    /// <summary>A caller leaves a word for a char parameter, and only its low tryte counts. An int that is a copy of the parameter must not be read there.</summary>
    private ulong PlacesOfCharArguments()
    {
        ulong places = 0;
        for (int i = 0; i < _slots.Count; i++)
        {
            int argument = _function.Slots[_slots[i]].Argument;
            places |= argument >= 0 && _variables[argument].Size == 1 ? 1ul << (Machine.RegisterCount + i) : 0;
        }
        return places;
    }

    private string Name(int bit)
    {
        return bit < Machine.RegisterCount ? Machine.Names[bit] : Distance(_function.Slots[_slots[bit - Machine.RegisterCount]]);
    }

    private static string Distance(Slot slot)
    {
        return (slot.Argument >= 0 ? 2 + (2 * slot.Argument) : slot.Offset - 2).ToString();
    }
}
