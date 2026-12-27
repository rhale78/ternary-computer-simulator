using TernarySim.Circuits;

namespace TernarySim.Hardware.Datapath;

/// <summary>A port of a synthesized truth table. A binary port only ever carries - and +.</summary>
public sealed record LogicPort(string Name, int Width = 1, bool Binary = false, NetRole Role = NetRole.Control);

/// <summary>Turns truth tables into gates.</summary>
public static class Logic
{
    public const int MaxInputTrits = 8;

    private const byte AnyLevel = 7;
    private const byte MinusOrPlus = 5;

    /// <summary>
    /// Builds a truth table as a shared ternary decision diagram: every node asks about one input trit and selects
    /// between three smaller answers, equal answers are built once, and nodes that amount to a simple gate become that gate.
    /// </summary>
    /// <param name="name">Unique module name.</param>
    /// <param name="inputs">Input ports, together at most eight trits.</param>
    /// <param name="outputs">Output ports.</param>
    /// <param name="function">
    /// Gets one number per input port and returns one per output port. A null entry, or null for the whole row, means
    /// the value does not matter. It is never called with 0 on a binary input. Binary outputs are - or + even where they do not matter.
    /// </param>
    public static ModuleDef Synthesize(
        string name,
        IReadOnlyList<LogicPort> inputs,
        IReadOnlyList<LogicPort> outputs,
        Func<int[], int?[]?> function,
        string? title = null,
        string summary = "",
        string doc = "")
    {
        int trits = inputs.Sum((LogicPort p) => p.Width);
        if (trits is < 1 or > MaxInputTrits)
        {
            throw new ArgumentException($"{name}: a truth table takes 1 to {MaxInputTrits} input trits, not {trits}.");
        }
        bool[] binary = inputs.SelectMany((LogicPort p) => Enumerable.Repeat(p.Binary, p.Width)).ToArray();
        byte[][] tables = Tabulate(name, inputs, outputs, function, trits, out bool[] possible);
        LogicNetwork best = FindSmallest(tables, possible, binary);
        return Emit(name, inputs, outputs, best, title, summary, doc);
    }

    /// <summary>One table per output trit. Each entry is a set of allowed levels: bit 0 for -, bit 1 for 0, bit 2 for +.</summary>
    private static byte[][] Tabulate(
        string name,
        IReadOnlyList<LogicPort> inputs,
        IReadOnlyList<LogicPort> outputs,
        Func<int[], int?[]?> function,
        int trits,
        out bool[] possible)
    {
        int size = LogicNetwork.Power(trits);
        byte[][] tables = Enumerable.Range(0, outputs.Sum((LogicPort p) => p.Width)).Select((int _) => new byte[size]).ToArray();
        possible = new bool[size];
        for (int row = 0; row < size; row++)
        {
            int[] values = new int[inputs.Count];
            int rest = row;
            bool reachable = true;
            for (int i = 0; i < inputs.Count; i++)
            {
                int weight = 1;
                for (int k = 0; k < inputs[i].Width; k++)
                {
                    int trit = (rest % 3) - 1;
                    rest /= 3;
                    values[i] += trit * weight;
                    weight *= 3;
                    reachable &= !(inputs[i].Binary && trit == 0);
                }
            }
            possible[row] = reachable;
            int?[]? answers = reachable ? function(values) : null;
            if (answers is not null && answers.Length != outputs.Count)
            {
                throw new ArgumentException($"{name}: the function returned {answers.Length} values for {outputs.Count} outputs.");
            }
            int column = 0;
            for (int i = 0; i < outputs.Count; i++)
            {
                int? answer = answers?[i];
                int left = answer ?? 0;
                for (int k = 0; k < outputs[i].Width; k++)
                {
                    int trit = (((left % 3) + 4) % 3) - 1;
                    left = (left - trit) / 3;
                    if (answer is not null && outputs[i].Binary && trit == 0)
                    {
                        throw new ArgumentException($"{name}: binary output {outputs[i].Name} is 0 for inputs {string.Join(", ", values)}.");
                    }
                    byte free = reachable && outputs[i].Binary ? MinusOrPlus : AnyLevel;
                    tables[column++][row] = answer is null ? free : (byte)(1 << (trit + 1));
                }
                if (left != 0)
                {
                    throw new ArgumentException($"{name}: {answer} does not fit in output {outputs[i].Name}.");
                }
            }
        }
        return tables;
    }

    /// <summary>
    /// The size of a decision diagram depends strongly on the order in which it asks about the inputs. Start with a few
    /// natural orders, then move one input at a time to its best place until nothing improves.
    /// </summary>
    private static LogicNetwork FindSmallest(byte[][] tables, bool[] possible, bool[] binary)
    {
        int trits = binary.Length;
        int budget = trits <= 5 ? 90 : trits == 6 ? 60 : 40;
        HashSet<string> tried = new HashSet<string>();
        int[] natural = Enumerable.Range(0, trits).ToArray();
        LogicNetwork best = new LogicNetwork(tables, possible, binary, natural.Reverse().ToArray());
        tried.Add(string.Join(",", best.Order));
        void Try(int[] order)
        {
            if (budget <= 0 || !tried.Add(string.Join(",", order)))
            {
                return;
            }
            budget--;
            LogicNetwork candidate = new LogicNetwork(tables, possible, binary, order);
            if (candidate.GateCount < best.GateCount || (candidate.GateCount == best.GateCount && candidate.Depth < best.Depth))
            {
                best = candidate;
            }
        }
        Try(natural);
        bool improved = true;
        while (improved && budget > 0)
        {
            LogicNetwork before = best;
            for (int trit = 0; trit < trits; trit++)
            {
                int[] start = best.Order;
                for (int place = 0; place < trits; place++)
                {
                    List<int> order = start.Where((int t) => t != trit).ToList();
                    order.Insert(place, trit);
                    Try(order.ToArray());
                }
            }
            improved = !ReferenceEquals(before, best);
        }
        return best;
    }

    private static ModuleDef Emit(
        string name,
        IReadOnlyList<LogicPort> inputs,
        IReadOnlyList<LogicPort> outputs,
        LogicNetwork network,
        string? title,
        string summary,
        string doc)
    {
        ModuleBuilder b = new ModuleBuilder(name) { Title = title ?? name, Summary = summary, Doc = doc };
        List<Sig> trits = new List<Sig>();
        List<string> tritNames = new List<string>();
        foreach (LogicPort port in inputs)
        {
            Sig signal = b.Input(port.Name, port.Width, port.Role, port.Binary);
            for (int i = 0; i < port.Width; i++)
            {
                trits.Add(signal[i]);
                tritNames.Add(port.Width == 1 ? port.Name : port.Name + i);
            }
        }

        // The gate that makes an output is named after it; the others after the input trit they ask about.
        Dictionary<LogicNetwork.Node, string> names = new Dictionary<LogicNetwork.Node, string>();
        int column = 0;
        foreach (LogicPort port in outputs)
        {
            for (int i = 0; i < port.Width; i++)
            {
                names.TryAdd(network.Outputs[column++], port.Width == 1 ? port.Name : port.Name + i);
            }
        }
        Dictionary<LogicNetwork.Node, Sig> made = new Dictionary<LogicNetwork.Node, Sig>();
        int number = 0;
        Sig Make(LogicNetwork.Node node)
        {
            if (made.TryGetValue(node, out Sig? existing))
            {
                return existing;
            }
            Sig signal;
            if (node.InputTrit >= 0)
            {
                signal = trits[node.InputTrit];
            }
            else if (node.Gate is null)
            {
                signal = b.Const(node.Table[0] - 1, 1);
            }
            else
            {
                Sig[] sources = node.Sources.Select(Make).ToArray();
                string gateName = names.TryGetValue(node, out string? given) ? given : $"by_{tritNames[network.Order[node.Level]]}_{++number}";
                signal = b.Gate(node.Gate, gateName, sources);
            }
            made.Add(node, signal);
            return signal;
        }
        column = 0;
        foreach (LogicPort port in outputs)
        {
            List<Sig> parts = new List<Sig>();
            for (int i = 0; i < port.Width; i++)
            {
                parts.Add(Make(network.Outputs[column++]));
            }
            b.Output(port.Name, Sig.Concat(parts), port.Role, port.Binary);
        }
        return b.Build();
    }
}

/// <summary>A network of gates for a set of truth tables, built for one order of the input trits.</summary>
internal sealed class LogicNetwork
{
    /// <summary>A constant, an input trit or a gate.</summary>
    internal sealed class Node
    {
        public required byte[] Table { get; init; }

        /// <summary>The first position in the order this node may depend on. The table covers that trit and all later ones.</summary>
        public required int Level { get; init; }

        public GateDef? Gate { get; init; }

        public Node[] Sources { get; init; } = [];

        public int InputTrit { get; init; } = -1;

        /// <summary>Never 0 for inputs that can occur.</summary>
        public bool Binary { get; init; }
    }

    private static readonly GateDef[] OneInput = [Gates.Sti, Gates.Nti, Gates.Pti, Gates.IsPlus, Gates.IsZero];

    private static readonly GateDef[] TwoBinary = [Gates.And2, Gates.Or2, Gates.Nand2, Gates.Nor2, Gates.Xnor2, Gates.Xor2];

    private static readonly GateDef[] TwoInput =
    [
        Gates.Min, Gates.Max, Gates.Nmin, Gates.Nmax, Gates.Cons, Gates.Any, Gates.Mul, Gates.Sum, Gates.Same,
    ];

    private readonly int _trits;
    private readonly bool[][] _possible;
    private readonly Node[] _constants;
    private readonly Node[] _variables;
    private readonly List<Node> _pool = new List<Node>();

    public LogicNetwork(byte[][] tables, bool[] possible, bool[] binary, int[] order)
    {
        Order = order;
        _trits = order.Length;
        int size = Power(_trits);
        int[] source = new int[size];
        for (int row = 0; row < size; row++)
        {
            int rest = row;
            for (int level = _trits - 1; level >= 0; level--)
            {
                source[row] += rest % 3 * Power(order[level]);
                rest /= 3;
            }
        }
        _possible = new bool[_trits + 1][];
        for (int level = 0; level <= _trits; level++)
        {
            bool[] rows = new bool[Power(_trits - level)];
            for (int row = 0; row < rows.Length; row++)
            {
                rows[row] = true;
                int rest = row;
                for (int k = _trits - 1; k >= level; k--)
                {
                    rows[row] &= !(binary[order[k]] && rest % 3 == 1);
                    rest /= 3;
                }
            }
            _possible[level] = rows;
        }
        _constants = [Constant(0), Constant(1), Constant(2)];
        _variables = new Node[_trits];
        for (int level = 0; level < _trits; level++)
        {
            byte[] table = new byte[Power(_trits - level)];
            int third = table.Length / 3;
            for (int row = 0; row < table.Length; row++)
            {
                table[row] = (byte)(row / third);
            }
            _variables[level] = new Node { Table = table, Level = level, InputTrit = order[level], Binary = binary[order[level]] };
            _pool.Add(_variables[level]);
        }
        Outputs = new Node[tables.Length];
        for (int i = 0; i < tables.Length; i++)
        {
            byte[] wanted = new byte[size];
            for (int row = 0; row < size; row++)
            {
                wanted[row] = tables[i][source[row]];
            }
            Outputs[i] = Resolve(wanted, 0);
        }
        Dictionary<Node, int> depths = new Dictionary<Node, int>();
        Depth = Outputs.Max((Node n) => Measure(n, depths));
        GateCount = depths.Keys.Count((Node n) => n.Gate is not null);
    }

    /// <summary>Input trits in the order they are asked about.</summary>
    public int[] Order { get; }

    public Node[] Outputs { get; }

    public int GateCount { get; }

    public int Depth { get; }

    public static int Power(int exponent)
    {
        int value = 1;
        for (int i = 0; i < exponent; i++)
        {
            value *= 3;
        }
        return value;
    }

    private static int Measure(Node node, Dictionary<Node, int> depths)
    {
        if (depths.TryGetValue(node, out int known))
        {
            return known;
        }
        int depth = 0;
        foreach (Node source in node.Sources)
        {
            depth = Math.Max(depth, Measure(source, depths));
        }
        depth += node.Gate is null ? 0 : 1;
        depths.Add(node, depth);
        return depth;
    }

    private Node Constant(byte level)
    {
        return new Node { Table = [level], Level = _trits, Binary = level != 1 };
    }

    /// <summary>Finds or builds a signal that satisfies a table of allowed levels.</summary>
    private Node Resolve(byte[] wanted, int level)
    {
        int common = 7;
        foreach (byte allowed in wanted)
        {
            common &= allowed;
        }
        if (common != 0)
        {
            return _constants[(common & 2) != 0 ? 1 : (common & 1) != 0 ? 0 : 2];
        }
        foreach (Node node in _pool)
        {
            if (node.Level >= level && Fits(wanted, node))
            {
                return node;
            }
        }
        Node variable = _variables[level];
        foreach (GateDef gate in OneInput)
        {
            if (Fits(wanted, gate, variable, variable))
            {
                return AddGate(variable.Binary && gate == Gates.Sti ? Gates.Inv : gate, level, variable);
            }
        }

        // Does the answer depend on this trit at all?
        int third = wanted.Length / 3;
        byte[][] parts = [wanted[..third], wanted[third..(2 * third)], wanted[(2 * third)..]];
        byte[]? all = Intersect(parts[0], parts[1]) is byte[] firstTwo ? Intersect(firstTwo, parts[2]) : null;
        if (all is not null)
        {
            return Resolve(all, level + 1);
        }
        for (int i = 0; i < _pool.Count; i++)
        {
            Node node = _pool[i];
            if (node.Level < level)
            {
                continue;
            }
            if (Fits(wanted, Gates.Sti, node, node))
            {
                return AddGate(node.Binary ? Gates.Inv : Gates.Sti, level, node);
            }
            if (node != variable && TryTwoInputGate(wanted, level, variable, node) is Node simple)
            {
                return simple;
            }
        }
        foreach ((int a, int c) in new[] { (0, 1), (1, 2), (0, 2) })
        {
            if (Intersect(parts[a], parts[c]) is byte[] shared)
            {
                parts[a] = shared;
                parts[c] = shared;
            }
        }
        Node[] answers = new Node[3];
        for (int i = 0; i < 3; i++)
        {
            answers[i] = Resolve(parts[i], level + 1);
        }
        if (answers[0] == answers[1] && answers[1] == answers[2])
        {
            return answers[0];
        }
        foreach (Node answer in answers)
        {
            if (answer.Level < _trits && TryTwoInputGate(wanted, level, variable, answer) is Node simple)
            {
                return simple;
            }
        }
        return variable.Binary
            ? AddGate(Gates.Mux2, level, variable, answers[0], answers[2])
            : AddGate(Gates.Mux3, level, variable, answers[0], answers[1], answers[2]);
    }

    private Node? TryTwoInputGate(byte[] wanted, int level, Node a, Node c)
    {
        if (a.Binary && c.Binary)
        {
            foreach (GateDef gate in TwoBinary)
            {
                if (Fits(wanted, gate, a, c))
                {
                    return AddGate(gate, level, a, c);
                }
            }
        }
        foreach (GateDef gate in TwoInput)
        {
            if (Fits(wanted, gate, a, c))
            {
                return AddGate(gate, level, a, c);
            }
        }
        if (Fits(wanted, Gates.Lead, a, c))
        {
            return AddGate(Gates.Lead, level, a, c);
        }
        if (Fits(wanted, Gates.Lead, c, a))
        {
            return AddGate(Gates.Lead, level, c, a);
        }
        if (a.Binary && Fits(wanted, Gates.Gate0, a, c))
        {
            return AddGate(Gates.Gate0, level, a, c);
        }
        if (c.Binary && Fits(wanted, Gates.Gate0, c, a))
        {
            return AddGate(Gates.Gate0, level, c, a);
        }
        return null;
    }

    private Node AddGate(GateDef gate, int level, params Node[] sources)
    {
        byte[] table = new byte[Power(_trits - level)];
        bool binary = true;
        for (int row = 0; row < table.Length; row++)
        {
            int index = 0;
            for (int i = sources.Length - 1; i >= 0; i--)
            {
                index = (index * 3) + sources[i].Table[row % sources[i].Table.Length];
            }
            table[row] = gate.Table[index];
            binary &= table[row] != 1 || !_possible[level][row];
        }
        Node node = new Node { Table = table, Level = level, Gate = gate, Sources = sources, Binary = binary };
        _pool.Add(node);
        return node;
    }

    private static byte[]? Intersect(byte[] a, byte[] c)
    {
        byte[] result = new byte[a.Length];
        for (int i = 0; i < a.Length; i++)
        {
            result[i] = (byte)(a[i] & c[i]);
            if (result[i] == 0)
            {
                return null;
            }
        }
        return result;
    }

    private static bool Fits(byte[] wanted, Node node)
    {
        byte[] table = node.Table;
        for (int row = 0, k = 0; row < wanted.Length; row++)
        {
            if (((wanted[row] >> table[k]) & 1) == 0)
            {
                return false;
            }
            k = k + 1 == table.Length ? 0 : k + 1;
        }
        return true;
    }

    private static bool Fits(byte[] wanted, GateDef gate, Node a, Node c)
    {
        byte[] first = a.Table;
        byte[] second = c.Table;
        byte[] outcome = gate.Table;
        bool single = gate.InputNames.Count == 1;
        for (int row = 0, i = 0, k = 0; row < wanted.Length; row++)
        {
            int index = single ? first[i] : first[i] + (3 * second[k]);
            if (((wanted[row] >> outcome[index]) & 1) == 0)
            {
                return false;
            }
            i = i + 1 == first.Length ? 0 : i + 1;
            k = k + 1 == second.Length ? 0 : k + 1;
        }
        return true;
    }
}
