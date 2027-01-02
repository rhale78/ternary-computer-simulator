using TernarySim.Circuits;
using TernarySim.Machine;

namespace TernarySim.Hardware.Chips;

/// <summary>
/// Moves the state of the disk controller between U12 and the computer object, register by register. A bus transaction that is under way begins again
/// on the other side. The sector buffer stays where it is: both sides use the same one.
/// </summary>
internal sealed class DiskTransfer : IDeviceTransfer
{
    private readonly ICircuitSimulator _simulator;
    private readonly DiskController _device;
    private readonly int[] _command;
    private readonly int[] _sector;
    private readonly int[] _address;
    private readonly int[] _count;
    private readonly int[] _status;
    private readonly int[] _verdict;
    private readonly int[] _wants;
    private readonly int[] _owns;
    private readonly int[] _stays;
    private readonly int[] _beat;
    private readonly int[] _burst;
    private readonly int[] _round;
    private readonly int[] _request;

    /// <param name="simulator">A running board or chip.</param>
    /// <param name="device">The model of the same chip.</param>
    /// <param name="path">Where the chip is in the design.</param>
    public DiskTransfer(ICircuitSimulator simulator, DiskController device, string path = "u12")
    {
        _simulator = simulator;
        _device = device;
        int[] Register(string name)
        {
            return simulator.Design.Find($"{path}/{name}").PortNets("Q").ToArray();
        }
        _command = Register("order/command");
        _sector = Register("places/sector");
        _address = Register("places/address");
        _count = Register("places/count");
        _status = Register("progress/status");
        _verdict = Register("progress/verdict");
        _wants = Register("master/wants");
        _owns = Register("master/owns");
        _stays = Register("master/stays");
        _beat = Register("master/beat");
        _burst = Register("round/burst");
        _round = Register("round/round");
        _request = simulator.Design.Find(path).PortNets("IRQ").ToArray();
    }

    public int Line => InterruptController.DiskLine;

    public bool IsBusy => _simulator.Read(_status) > 0;

    public bool MovesMemory => IsBusy;

    /// <summary>Every transfer ends with a pulse.</summary>
    public bool WillAsk => IsBusy;

    public bool Asks => _simulator.Read(_request) > 0;

    /// <summary>While it works every cycle has to be computed, because it moves data over the wires of the board.</summary>
    public long CyclesUntilEvent => IsBusy ? 0 : long.MaxValue;

    public void Load()
    {
        DiskState state = _device.State;
        _simulator.Write(_command, state.Command);
        _simulator.Write(_sector, state.Sector);
        _simulator.Write(_address, state.Address);
        _simulator.Write(_count, state.Count);
        _simulator.Write(_status, state.Status);
        _simulator.Write(_verdict, (int)state.Verdict);
        _simulator.Write(_wants, state.Wants ? 1 : -1);
        _simulator.Write(_owns, state.Owns ? 1 : -1);
        _simulator.Write(_stays, state.Stays ? 1 : -1);
        _simulator.Write(_beat, state.Beat);
        _simulator.Write(_burst, state.Burst);
        _simulator.Write(_round, state.Round);
    }

    /// <summary>What the chip holds now.</summary>
    public DiskState Read()
    {
        return new DiskState
        {
            Command = _simulator.Read(_command),
            Sector = _simulator.Read(_sector),
            Address = _simulator.Read(_address),
            Count = _simulator.Read(_count),
            Status = _simulator.Read(_status),
            Verdict = (DiskVerdict)_simulator.Read(_verdict),
            Wants = _simulator.Read(_wants) > 0,
            Owns = _simulator.Read(_owns) > 0,
            Stays = _simulator.Read(_stays) > 0,
            Beat = _simulator.Read(_beat),
            Burst = _simulator.Read(_burst),
            Round = _simulator.Read(_round),
            Buffer = _device.Buffer,
            HasFailed = _device.HasFailed,
        };
    }

    public void Store()
    {
        _device.State = Read();
    }

    public void Skip(long cycles)
    {
        throw new InvalidOperationException("No cycle may be skipped while the disk controller works.");
    }
}
