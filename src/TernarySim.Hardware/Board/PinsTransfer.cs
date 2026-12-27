using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Machine;

namespace TernarySim.Hardware.Chips;

/// <summary>Moves the state of the pins between U18 and the computer object, register by register.</summary>
internal sealed class PinsTransfer : IDeviceTransfer
{
    private readonly ICircuitSimulator _simulator;
    private readonly PinsDevice _device;
    private readonly int[] _latch;
    private readonly int[] _output;
    private readonly int[] _enabled;
    private readonly int[] _changed;
    private readonly int[] _first;
    private readonly int[] _second;
    private readonly int[] _before;
    private readonly int[] _request;

    /// <param name="simulator">A running board or chip.</param>
    /// <param name="device">The model of the same chip.</param>
    /// <param name="path">Where the chip is in the design.</param>
    public PinsTransfer(ICircuitSimulator simulator, PinsDevice device, string path = "u18")
    {
        _simulator = simulator;
        _device = device;
        int[] Register(string name)
        {
            return [.. simulator.Design.Find($"{path}/bank_a/{name}").PortNets("Q"), .. simulator.Design.Find($"{path}/bank_b/{name}").PortNets("Q")];
        }
        _latch = Register("latch");
        _output = Register("output");
        _enabled = Register("enabled");
        _changed = Register("changes/changed");
        _first = Register("inputs/first");
        _second = Register("inputs/second");
        _before = Register("inputs/before");
        _request = simulator.Design.Find(path).PortNets("IRQ").ToArray();
    }

    public int Line => InterruptController.PinsLine;

    public long CyclesUntilEvent => _device.CyclesUntilEvent;

    /// <summary>A change is on its way through the flip-flops, or the next clock edge will see one.</summary>
    public bool IsBusy
    {
        get
        {
            int first = _simulator.Read(_first);
            if (first != _simulator.Read(_second) || first != _simulator.Read(_before))
            {
                return true;
            }
            Store();
            return !_device.IsAtRest;
        }
    }

    /// <summary>The chip will raise its interrupt line when a change has come through.</summary>
    public bool WillAsk => !Asks && IsBusy && _device.CyclesUntilEvent != long.MaxValue;

    /// <summary>The interrupt line is up.</summary>
    public bool Asks => _simulator.Read(_request) > 0;

    /// <summary>From the computer object into the chip.</summary>
    public void Load()
    {
        PinsState state = _device.State;
        _simulator.Write(_latch, state.Latch);
        _simulator.Write(_output, YesOrNo(state.Direction));
        _simulator.Write(_enabled, YesOrNo(state.Enable));
        _simulator.Write(_changed, state.Changed);
        _simulator.Write(_first, state.First);
        _simulator.Write(_second, state.Second);
        _simulator.Write(_before, state.Before);
    }

    public void Skip(long cycles)
    {
        _device.Advance(cycles);
        Load();
    }

    /// <summary>What the chip holds now.</summary>
    public PinsState Read()
    {
        return new PinsState
        {
            Latch = _simulator.Read(_latch),
            Direction = PlusOnly(_simulator.Read(_output)),
            Enable = PlusOnly(_simulator.Read(_enabled)),
            Changed = _simulator.Read(_changed),
            First = _simulator.Read(_first),
            Second = _simulator.Read(_second),
            Before = _simulator.Read(_before),
        };
    }

    /// <summary>From the chip into the computer object. Sets the level of the interrupt line there too.</summary>
    public void Store()
    {
        _device.State = Read();
    }

    /// <summary>+ and 0 as a program sees them become + and - as they are in the chip.</summary>
    private static int YesOrNo(int value)
    {
        T3.ToPlanes(value, out uint plus, out uint _);
        return T3.FromPlanes(plus, ~plus);
    }

    private static int PlusOnly(int value)
    {
        T3.ToPlanes(value, out uint plus, out uint _);
        return T3.FromPlanes(plus, 0);
    }
}
