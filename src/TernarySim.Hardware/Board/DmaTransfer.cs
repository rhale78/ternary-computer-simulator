using TernarySim.Circuits;
using TernarySim.Machine;

namespace TernarySim.Hardware.Chips;

/// <summary>
/// Moves the state of the block mover between U19 and the computer object, register by register. A bus transaction that is under way begins again
/// on the other side: nothing has been read or written before its last cycle.
/// </summary>
internal sealed class DmaTransfer : IDeviceTransfer
{
    private readonly ICircuitSimulator _simulator;
    private readonly DmaDevice _device;
    private readonly int[] _source;
    private readonly int[] _destination;
    private readonly int[] _count;
    private readonly int[] _rows;
    private readonly int[] _sourceStep;
    private readonly int[] _destinationStep;
    private readonly int[] _buffer;
    private readonly int[] _left;
    private readonly int[] _status;
    private readonly int[] _down;
    private readonly int[] _fill;
    private readonly int[] _looks;
    private readonly int[] _found;
    private readonly int[] _tells;
    private readonly int[] _wants;
    private readonly int[] _owns;
    private readonly int[] _beat;
    private readonly int[] _phase;
    private readonly int[] _turns;

    /// <param name="simulator">A running board or chip.</param>
    /// <param name="device">The model of the same chip.</param>
    /// <param name="path">Where the chip is in the design.</param>
    public DmaTransfer(ICircuitSimulator simulator, DmaDevice device, string path = "u19")
    {
        _simulator = simulator;
        _device = device;
        int[] Register(string name)
        {
            return simulator.Design.Find($"{path}/{name}").PortNets("Q").ToArray();
        }
        _source = Register("source/address");
        _destination = Register("destination/address");
        _count = Register("count");
        _rows = [.. Register("rows/lowest"), .. Register("rows/others")];
        _sourceStep = Register("source/step");
        _destinationStep = Register("destination/step");
        _buffer = Register("buffer");
        _left = Register("left/left");
        _status = Register("orders/status");
        _down = Register("orders/down");
        _fill = Register("orders/fill");
        _looks = Register("orders/looks");
        _found = Register("matcher/found");
        _tells = Register("orders/tells");
        _wants = Register("master/wants");
        _owns = Register("master/owns");
        _beat = Register("master/beat");
        _phase = Register("steps/phase");
        _turns = Register("steps/turns");
    }

    /// <summary>A pulse in the last cycle of an order. The latch takes it with the same clock edge, so <see cref="Asks"/> is never true between two cycles.</summary>
    public int Line => InterruptController.BlocksLine;

    public bool Asks => false;

    public bool WillAsk => false;

    public bool IsBusy => _simulator.Read(_status) > 0;

    public bool MovesMemory => IsBusy;

    /// <summary>While it works every cycle has to be computed, because it moves data over the wires of the board.</summary>
    public long CyclesUntilEvent => IsBusy ? 0 : long.MaxValue;

    public void Load()
    {
        DmaState state = _device.State;
        _simulator.Write(_source, state.Source);
        _simulator.Write(_destination, state.Destination);
        _simulator.Write(_count, state.Count);
        _simulator.Write(_rows, state.Rows);
        _simulator.Write(_sourceStep, state.SourceStep);
        _simulator.Write(_destinationStep, state.DestinationStep);
        long buffer = state.Buffer;
        for (int lane = 0; lane < 3; lane++)
        {
            int tryte = Core.T3.Wrap9(buffer);
            _simulator.Write(_buffer.AsSpan(9 * lane, 9), tryte);
            buffer = (buffer - tryte) / Core.T3.TryteMod;
        }
        _simulator.Write(_left, state.Left);
        _simulator.Write(_status, state.Status);
        _simulator.Write(_looks, state.Looks);
        _simulator.Write(_found, state.Found);
        _simulator.Write(_beat, state.Beat);
        _simulator.Write(_phase, (int)state.Phase);
        foreach ((int[] nets, bool yes) in new[] { (_down, state.Down), (_fill, state.Fill), (_tells, state.Tells), (_wants, state.Wants), (_owns, state.Owns), (_turns, state.Turns) })
        {
            _simulator.Write(nets, yes ? 1 : -1);
        }
    }

    /// <summary>What the chip holds now.</summary>
    public DmaState Read()
    {
        long buffer = 0;
        for (int lane = 2; lane >= 0; lane--)
        {
            buffer = (buffer * Core.T3.TryteMod) + _simulator.Read(_buffer.AsSpan(9 * lane, 9));
        }
        return new DmaState
        {
            Source = _simulator.Read(_source),
            Destination = _simulator.Read(_destination),
            Count = _simulator.Read(_count),
            Rows = _simulator.Read(_rows),
            SourceStep = _simulator.Read(_sourceStep),
            DestinationStep = _simulator.Read(_destinationStep),
            Buffer = buffer,
            Left = _simulator.Read(_left),
            Status = _simulator.Read(_status),
            Down = _simulator.Read(_down) > 0,
            Fill = _simulator.Read(_fill) > 0,
            Looks = _simulator.Read(_looks),
            Found = _simulator.Read(_found),
            Tells = _simulator.Read(_tells) > 0,
            Wants = _simulator.Read(_wants) > 0,
            Owns = _simulator.Read(_owns) > 0,
            Beat = _simulator.Read(_beat),
            Phase = (DmaPhase)_simulator.Read(_phase),
            Turns = _simulator.Read(_turns) > 0,
        };
    }

    public void Store()
    {
        _device.State = Read();
    }

    public void Skip(long cycles)
    {
        throw new InvalidOperationException("No cycle may be skipped while the block mover works.");
    }
}
