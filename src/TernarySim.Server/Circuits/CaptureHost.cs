using TernarySim.Hardware;
using TernarySim.Isa;
using TernarySim.Machine;
using TernarySim.Server.Circuits;
using TernarySim.Server.Protocol;
using TernarySim.Server.Web;

namespace TernarySim.Server.Machine;

/// <summary>What the machine is like when a capture begins.</summary>
/// <param name="Circuit">The board to copy.</param>
/// <param name="Running">False: it stands still.</param>
/// <param name="ClockHz">Its clock, 0 without a limit.</param>
/// <param name="DesignHash">Which circuit it is.</param>
/// <param name="Address">The address the trigger names.</param>
internal sealed record CaptureMoment(GateCircuit Circuit, bool Running, double ClockHz, string DesignHash, int? Address);

/// <summary>Somebody waits until the running program comes to one of these addresses.</summary>
internal sealed class CaptureWatch(Func<int, int[]> addresses, CaptureCheckpoints checkpoints)
{
    /// <summary>Which addresses, given the vector base.</summary>
    public Func<int, int[]> Addresses { get; } = addresses;

    public CaptureCheckpoints Checkpoints { get; } = checkpoints;

    /// <summary>Gives the addresses that were watched. The saved moments then lead to the event.</summary>
    public TaskCompletionSource<int[]> Seen { get; } = new TaskCompletionSource<int[]>(TaskCreationOptions.RunContinuationsAsynchronously);
}

/// <summary>The machine's side of a capture. All of it runs on the machine thread and takes a few milliseconds at most.</summary>
public sealed partial class MachineHost
{
    private CaptureWatch? _captureWatch;
    private (int Keys, int Column, int Row, int X, int Y, int Buttons, long State, long Cycles) _seenInput;

    /// <exception cref="ApiException">There is nothing to capture.</exception>
    internal CaptureMoment DescribeForCapture(string? address)
    {
        if (!_powered)
        {
            throw ApiException.Conflict("The machine is switched off, so there is nothing to capture.");
        }
        if (_circuits.Source is not GateCircuit circuit)
        {
            throw ApiException.Conflict("The circuits of the computer are not available.");
        }
        int? target = null;
        if (address is not null)
        {
            if (string.IsNullOrWhiteSpace(address))
            {
                throw ApiException.Bad("This trigger needs an address: a number, or a name from the program.");
            }
            EvaluateResult found = _debug.Evaluate(address);
            if (found.Value is not double value || Math.Abs(value) > TernarySim.Core.T3.WordMax)
            {
                throw ApiException.Bad($"There is no address '{address}'. {found.Error}".TrimEnd());
            }
            target = (int)value;
        }
        return new CaptureMoment(circuit, _running, _clockHz, _circuits.Catalog.Hash, target);
    }

    /// <returns>Whether the machine runs, and whether all of its cycles are computed in the circuits.</returns>
    internal (bool Running, bool OnCircuits) CopyForCapture(CaptureBench bench)
    {
        GateEngine? live = _onGates && Circuit is GateCircuit circuit ? circuit.Engine : null;
        bench.Take(_computer, _fast, live, _clockHz > 0 ? _clockHz : NominalHz, _time.GetLocalNow());
        return (_running, _onGates && CircuitsOnly);
    }

    /// <summary>The real machine has come as far as this cycle.</summary>
    internal bool HasPassed(long cycle)
    {
        return _cpu.Cycles >= cycle;
    }

    /// <summary>
    /// From now on the running program is watched on its way through the fast engine.
    /// </summary>
    /// <returns>False when it does not run there: then looking ahead in a copy is the better way.</returns>
    internal bool BeginWatch(CaptureBench bench, CaptureWatch watch)
    {
        if (!CanWatch)
        {
            return false;
        }
        bench.Prepare(_computer, _clockHz > 0 ? _clockHz : NominalHz, _time.GetLocalNow());
        _captureWatch = watch;
        return true;
    }

    internal bool StillWatching(CaptureWatch watch)
    {
        return CanWatch && ReferenceEquals(_captureWatch, watch);
    }

    internal void EndWatch(CaptureWatch watch)
    {
        if (ReferenceEquals(_captureWatch, watch))
        {
            _captureWatch = null;
        }
    }

    internal string[] DisassembleForCapture(IReadOnlyList<(int Address, Instruction Instruction)> list)
    {
        return list.Select(((int Address, Instruction Instruction) i) => _debug.Disassemble(i.Instruction, i.Address)).ToArray();
    }

    internal string NameForCapture(int address)
    {
        return _debug.NameWithOffset(address);
    }

    /// <summary>What can change between two runs of the engine. The cycles do when the circuits have had a turn.</summary>
    private (int Keys, int Column, int Row, int X, int Y, int Buttons, long State, long Cycles) Input => (
        _computer.Keyboard.Count, _computer.Mouse.Column, _computer.Mouse.Row, _computer.Mouse.PixelX, _computer.Mouse.PixelY,
        _computer.Mouse.Buttons, _stateVersion, _cpu.Cycles);

    /// <summary>The circuits may have a turn of some cycles in every frame. The rest is the work of the fast engine.</summary>
    private bool CanWatch => _powered && _running && !CircuitsOnly && _goal is null && _batch is null;

    /// <summary>
    /// Runs the fast engine as always, but saves the machine from time to time and notes when a watched address comes up. The
    /// program does not stop there, and the user does not see any of it.
    /// </summary>
    private StopReason RunWatched(long cycles)
    {
        long end = _cpu.Cycles + cycles;
        while (_captureWatch is CaptureWatch watch && _cpu.Cycles < end)
        {
            SaveMoment(watch);
            int[] addresses = watch.Addresses(_cpu.Ivec);
            Breakpoint[] stops = Array.ConvertAll(addresses, (int a) => _fast.Breakpoints.AddCode(a));
            StopReason reason;
            try
            {
                reason = RunFast(Math.Min(end - _cpu.Cycles, CaptureBench.Chunk));
            }
            finally
            {
                foreach (Breakpoint stop in stops)
                {
                    _fast.Breakpoints.Remove(stop.Id);
                }
            }
            _seenInput = Input;
            if (reason == StopReason.Breakpoint && Array.IndexOf(addresses, _cpu.Pc) >= 0)
            {
                _captureWatch = null;
                watch.Seen.SetResult(addresses);
                if (Array.IndexOf(stops, _fast.Breakpoints.LastHit) >= 0)
                {
                    continue;
                }
            }
            if (reason != StopReason.Budget)
            {
                return reason;
            }
        }
        return _cpu.Cycles < end ? RunFast(end - _cpu.Cycles) : StopReason.Budget;
    }

    /// <summary>Saves the machine when the last saved moment is long ago, or does not lead here because the user did something.</summary>
    private void SaveMoment(CaptureWatch watch)
    {
        bool same = Input == _seenInput;
        long? last = watch.Checkpoints.LastCycle;
        if (last is null || !same || _cpu.Cycles - last >= CaptureBench.Chunk)
        {
            watch.Checkpoints.Take(_computer, _fast, same && last is not null);
        }
    }
}
