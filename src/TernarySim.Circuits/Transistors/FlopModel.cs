using System.Collections.Concurrent;

namespace TernarySim.Circuits.Transistors;

/// <param name="ClockLevel">Level of the clock in this phase.</param>
/// <param name="State">Settled state of the flip-flop.</param>
/// <param name="Flow">Charge that moved when the phase began.</param>
public sealed record ClockPhaseFlow(byte ClockLevel, SwitchSolution State, ElectronFlow Flow);

/// <summary>
/// Solved states of one kind of flip-flop. Between clock phases a flip-flop is fully described by the trits in its two
/// latches, so each combination of stored trits and inputs is solved once and then looked up.
/// </summary>
public sealed class FlopModel
{
    private static readonly ConcurrentDictionary<string, FlopModel> Cache = new();

    private readonly FlopDef _flop;
    private readonly ConcurrentDictionary<(byte Master, byte Slave), SwitchSolution> _holding = new();
    private readonly byte[] _next = new byte[81];

    private FlopModel(FlopDef flop)
    {
        _flop = flop;
        Circuit = TransistorLibrary.For(flop);
        for (int key = 0; key < _next.Length; key++)
        {
            byte d = (byte)(key % 3);
            byte enable = (byte)(key / 3 % 3);
            byte reset = (byte)(key / 9 % 3);
            byte q = (byte)(key / 27);
            SwitchSolution low = Solve(Level.Minus, d, enable, reset, Level.Zero, q);
            SwitchSolution rising = SwitchSolver.Solve(Circuit, Inputs(d, enable, reset, Level.Zero), low);
            SwitchSolution high = SwitchSolver.Solve(Circuit, Inputs(d, enable, reset, Level.Plus), rising);
            _next[key] = low.IsClean && high.IsClean ? high.LevelOf(Circuit.Output) : (byte)(Fault | Rule(d, enable, reset, q));
        }
    }

    /// <summary>Set in a table entry when an input is not at a legal level, so that the network has no proper result.</summary>
    internal const byte Fault = 0x80;

    public TransistorCircuit Circuit { get; }

    internal ReadOnlySpan<byte> NextTable => _next;

    public static FlopModel For(FlopDef flop)
    {
        return Cache.GetOrAdd(flop.Name, (string _) => new FlopModel(flop));
    }

    /// <summary>Index of a combination of inputs and stored trit. Pins the flip-flop does not have are ignored.</summary>
    public static int Key(byte d, byte enable, byte reset, byte q)
    {
        return d + (3 * enable) + (9 * reset) + (27 * q);
    }

    /// <summary>The trit on Q after the clock went from - through 0 to +.</summary>
    public byte Next(int key)
    {
        return (byte)(_next[key] & 3);
    }

    /// <summary>The settled state for given inputs and stored trits.</summary>
    /// <param name="clock">Clock level. At - the master latch follows the input, so <paramref name="master"/> has no effect.</param>
    /// <param name="d">Data input.</param>
    /// <param name="enable">Enable input, ignored when there is none.</param>
    /// <param name="reset">Reset input, ignored when there is none.</param>
    /// <param name="master">Trit held by the master latch.</param>
    /// <param name="slave">Trit held by the slave latch, which is the one on Q.</param>
    public SwitchSolution Solve(byte clock, byte d, byte enable, byte reset, byte master, byte slave)
    {
        SwitchSolution holding = _holding.GetOrAdd((master, slave), Load);
        return SwitchSolver.Solve(Circuit, Inputs(d, enable, reset, clock), holding);
    }

    /// <summary>The state that follows <paramref name="before"/> when pins and clock move to new levels together.</summary>
    internal SwitchSolution Follow(SwitchSolution before, byte clock, int key)
    {
        return SwitchSolver.Solve(Circuit, Inputs((byte)(key % 3), (byte)(key / 3 % 3), (byte)(key / 9 % 3), clock), before);
    }

    /// <summary>Why a table entry is marked with <see cref="Fault"/>.</summary>
    internal string? ProblemOf(int key)
    {
        SwitchSolution low = Solve(Level.Minus, (byte)(key % 3), (byte)(key / 3 % 3), (byte)(key / 9 % 3), Level.Zero, (byte)(key / 27));
        return low.Problem ?? Follow(Follow(low, Level.Zero, key), Level.Plus, key).Problem;
    }

    /// <summary>One whole clock cycle with steady inputs: -, 0, +, 0.</summary>
    /// <param name="d">Data input.</param>
    /// <param name="enable">Enable input, ignored when there is none.</param>
    /// <param name="reset">Reset input, ignored when there is none.</param>
    /// <param name="stored">Trit stored in both latches at the start.</param>
    public IReadOnlyList<ClockPhaseFlow> Cycle(byte d, byte enable, byte reset, byte stored)
    {
        SwitchSolution state = _holding.GetOrAdd((stored, stored), Load);
        List<ClockPhaseFlow> phases = new List<ClockPhaseFlow>();
        foreach (byte clock in new[] { Level.Minus, Level.Zero, Level.Plus, Level.Zero })
        {
            ElectronFlow flow = ElectronFlow.Between(state, Inputs(d, enable, reset, clock));
            state = flow.After;
            phases.Add(new ClockPhaseFlow(clock, state, flow));
        }
        return phases;
    }

    /// <summary>Levels in the order the circuit takes them.</summary>
    public byte[] Inputs(byte d, byte enable, byte reset, byte clock)
    {
        List<byte> levels = [d];
        if (_flop.HasEnable)
        {
            levels.Add(enable);
        }
        if (_flop.ResetTo.HasValue)
        {
            levels.Add(reset);
        }
        levels.Add(clock);
        return levels.ToArray();
    }

    /// <summary>Reaches a pair of stored trits the way the real circuit would: by clocking them in.</summary>
    private SwitchSolution Load((byte Master, byte Slave) stored)
    {
        SwitchSolution? state = null;
        foreach ((byte trit, byte clock) in new[]
        {
            (stored.Slave, Level.Minus), (stored.Slave, Level.Zero), (stored.Slave, Level.Plus), (stored.Slave, Level.Zero),
            (stored.Master, Level.Minus), (stored.Master, Level.Zero),
        })
        {
            state = SwitchSolver.Solve(Circuit, Inputs(trit, Level.Plus, Level.Minus, clock), state);
        }
        return state!;
    }

    private int Rule(byte d, byte enable, byte reset, byte q)
    {
        if (_flop.ResetTo is int value && reset == Level.Plus)
        {
            return Level.FromTrit(value);
        }
        return _flop.HasEnable && enable != Level.Plus ? q : d;
    }
}
