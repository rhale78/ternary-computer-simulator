using System.Runtime.CompilerServices;
using TernarySim.Circuits;
using TernarySim.Hardware;
using TernarySim.Server.Protocol;
using TernarySim.Server.Web;

namespace TernarySim.Server.Circuits;

/// <summary>Everything that is written down about one clock cycle.</summary>
/// <param name="Number">Clock cycles since the reset.</param>
/// <param name="Levels">The level of every trit of every signal, one signal after the other.</param>
/// <param name="Pipeline">What the stages held and did.</param>
internal sealed record CaptureCycle(long Number, byte[] Levels, PipelineSnapshot Pipeline);

/// <summary>The wires that a capture looks at, found by name.</summary>
internal sealed class CaptureProbe
{
    public const int MaxSignals = 32;

    /// <summary>Clock levels of the four quarters of a cycle as it is drawn: registers change on the way into +, which is where a cycle begins.</summary>
    private static readonly byte[] ClockLevels = [Level.Plus, Level.Zero, Level.Minus, Level.Zero];

    private readonly List<Wire> _wires = new List<Wire>();
    private static readonly ConditionalWeakTable<Design, Dictionary<int, byte[]>> KnownClocks = new ConditionalWeakTable<Design, Dictionary<int, byte[]>>();

    private readonly int[] _nets;

    /// <summary>For each net its levels in the four quarters, or null when it stands still between two rising clocks.</summary>
    private readonly byte[]?[] _clocks;

    private sealed record Wire(CaptureSignal Name, string Title, NetRole Role, bool Binary, int Start, int Width);

    /// <exception cref="ApiException">Some names are wrong. The message lists all of them.</exception>
    public CaptureProbe(Design design, IReadOnlyList<CaptureSignal> signals)
    {
        if (signals.Count > MaxSignals)
        {
            throw ApiException.Bad($"A capture holds at most {MaxSignals} signals, not {signals.Count}.");
        }
        List<string> problems = new List<string>();
        List<int> nets = new List<int>();
        foreach (CaptureSignal signal in signals)
        {
            InstanceNode? node = design.TryFind(signal.Path);
            if (node is null)
            {
                problems.Add($"There is no part at '{signal.Path}'.");
                continue;
            }
            PortDef? port = node.Cell.Ports.FirstOrDefault((PortDef p) => p.Name == signal.Port);
            NetDef? net = port is null ? (node.Cell as ModuleDef)?.Nets.FirstOrDefault((NetDef n) => n.Name == signal.Port) : null;
            if (port is not null)
            {
                _wires.Add(new Wire(signal, node.Cell.Title, port.Role, port.Binary, nets.Count, port.Width));
                nets.AddRange(node.PortNets(port.Name));
            }
            else if (net is not null)
            {
                _wires.Add(new Wire(signal, node.Cell.Title, net.Role, net.Binary, nets.Count, net.Width));
                nets.AddRange(node.Nets.AsSpan(net.Offset, net.Width));
            }
            else
            {
                string known = string.Join(", ", node.Cell.Ports.Select((PortDef p) => p.Name));
                problems.Add($"{(signal.Path.Length == 0 ? "The board" : $"'{signal.Path}'")} has no signal '{signal.Port}'. Its ports are {known}.");
            }
        }
        if (problems.Count > 0)
        {
            throw ApiException.Bad(string.Join(' ', problems.Distinct()));
        }
        _nets = nets.ToArray();
        Dictionary<int, byte[]> clocks = KnownClocks.GetValue(design, FindClocks);
        _clocks = Array.ConvertAll(_nets, (int n) => clocks.GetValueOrDefault(n));
    }

    /// <summary>The wave of the crystal and what the gates behind it make of it, among that the clock that all flip-flops get.</summary>
    private static Dictionary<int, byte[]> FindClocks(Design design)
    {
        Dictionary<int, byte[]> found = new Dictionary<int, byte[]> { [design.Root.PortNets("CLK")[0]] = ClockLevels };
        foreach (InstanceNode node in design.Gates)
        {
            GateDef gate = (GateDef)node.Cell;
            byte[]?[] inputs = gate.InputNames.Select((string name) => found.GetValueOrDefault(node.PortNets(name)[0])).ToArray();
            if (Array.TrueForAll(inputs, (byte[]? levels) => levels is not null))
            {
                found[node.PortNets(GateDef.OutputName)[0]] = Enumerable.Range(0, 4)
                    .Select((int quarter) => gate.Table[inputs.Select((byte[]? levels, int i) => levels![quarter] * Core.T3.Pow3(i)).Sum()]).ToArray();
            }
        }
        return found;
    }

    public CaptureCycle Read(GateEngine engine, long number)
    {
        byte[] levels = new byte[_nets.Length];
        engine.Simulator.CopyLevels(_nets, levels);
        return new CaptureCycle(number, levels, engine.Pipeline.Read());
    }

    /// <summary>The levels of one signal in a recorded cycle.</summary>
    public ReadOnlySpan<byte> LevelsOf(CaptureCycle cycle, int signal)
    {
        return cycle.Levels.AsSpan(_wires[signal].Start, _wires[signal].Width);
    }

    /// <summary>The signal as a number, or null while a trit of it is floating or in conflict.</summary>
    public long? ValueOf(CaptureCycle cycle, int signal)
    {
        long value = 0;
        ReadOnlySpan<byte> levels = LevelsOf(cycle, signal);
        for (int i = levels.Length - 1; i >= 0; i--)
        {
            if (levels[i] > Level.Plus)
            {
                return null;
            }
            value = (value * 3) + levels[i] - 1;
        }
        return value;
    }

    public int WidthOf(int signal)
    {
        return _wires[signal].Width;
    }

    /// <summary>
    /// Writes a signal down as a list of changes. Only clock wires move within a cycle: everything else settles right after the
    /// registers have changed, so one look per cycle is enough for it.
    /// </summary>
    public CapturedSignal Describe(int signal, IReadOnlyList<CaptureCycle> cycles)
    {
        Wire wire = _wires[signal];
        Dictionary<string, int> values = new Dictionary<string, int>();
        List<int> changes = new List<int>();
        bool hasClock = _clocks.AsSpan(wire.Start, wire.Width).ContainsAnyExcept((byte[]?)null);
        char[] text = new char[wire.Width];
        int last = -1;
        for (int cycle = 0; cycle < cycles.Count; cycle++)
        {
            for (int quarter = 0; quarter < (hasClock ? 4 : 1); quarter++)
            {
                for (int i = 0; i < wire.Width; i++)
                {
                    int at = wire.Start + i;
                    text[wire.Width - 1 - i] = "-0+~!"[_clocks[at] is byte[] clock ? clock[quarter] : cycles[cycle].Levels[at]];
                }
                string value = new string(text);
                if (!values.TryGetValue(value, out int index))
                {
                    index = values.Count;
                    values.Add(value, index);
                }
                if (index != last)
                {
                    changes.Add((cycle * 4) + quarter);
                    changes.Add(index);
                    last = index;
                }
            }
        }
        return new CapturedSignal(
            wire.Name.Path, wire.Name.Port, wire.Title, wire.Width, wire.Role.ToString().ToLowerInvariant(), wire.Binary,
            values.Keys.ToArray(), changes.ToArray());
    }
}
