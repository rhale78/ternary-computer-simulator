using TernarySim.Circuits;
using TernarySim.Machine;

namespace TernarySim.Hardware.Chips;

/// <summary>What the registers of U11 hold.</summary>
/// <param name="Next">The oldest key event, or 0.</param>
/// <param name="Count">Key events in the queue.</param>
public sealed record InputState(int Next, int Count, int Modifiers, int Column, int Row, int PixelX, int PixelY, int Buttons, int Wheel, int Events);

/// <summary>
/// Moves the state of the keyboard between U11 and the computer object. The object counts along while the circuit works, see <see cref="KeyMemoryBehavior"/>,
/// so there is nothing to bring back but what the chip has not taken in yet.
/// </summary>
internal sealed class KeyboardTransfer : IDeviceTransfer
{
    private const int Half = KeyboardDevice.Capacity / 2;

    private readonly ICircuitSimulator _simulator;
    private readonly KeyboardDevice _device;
    private readonly int[] _fill;
    private readonly int[] _take;
    private readonly int[] _count;
    private readonly int[] _held;
    private readonly int[] _request;

    /// <param name="simulator">A running board or chip.</param>
    /// <param name="device">The model of the same keyboard.</param>
    /// <param name="path">Where the chip is in the design, with a slash at the end; empty for the chip alone.</param>
    public KeyboardTransfer(ICircuitSimulator simulator, KeyboardDevice device, string path = "u11/")
    {
        _simulator = simulator;
        _device = device;
        int[] Register(string name)
        {
            return simulator.Design.Find(path + name).PortNets("Q").ToArray();
        }
        _fill = Register("queue/fill");
        _take = Register("queue/take");
        _count = Register("queue/count");
        _held = Register("held_keys");
        _request = simulator.Design.Find(path + "queue").PortNets("WAITS").ToArray();
    }

    public int Line => InterruptController.KeyboardLine;

    /// <summary>Somebody has pressed a key, and the chip takes it with the next clock edge.</summary>
    public bool IsBusy => _device.HasArrivals;

    public bool MovesMemory => IsBusy;

    public bool WillAsk => IsBusy;

    public bool Asks => _simulator.Read(_request) > 0;

    public long CyclesUntilEvent => IsBusy ? 0 : long.MaxValue;

    public int Count => _simulator.Read(_count);

    public int Modifiers => _simulator.Read(_held);

    public int Next => Count > 0 ? _device.Cells[_simulator.Read(_take) + Half] : 0;

    public void Load()
    {
        _device.EndGates();
        _simulator.Write(_take, _device.First - Half);
        _simulator.Write(_fill, ((_device.First + _device.Stored) % KeyboardDevice.Capacity) - Half);
        _simulator.Write(_count, _device.Stored);
        _simulator.Write(_held, _device.Modifiers);
        _device.BeginGates();
    }

    public void Store()
    {
        _device.EndGates();
    }

    public void Skip(long cycles)
    {
        throw new InvalidOperationException("No cycle may be skipped while a key is on its way.");
    }
}

/// <summary>Moves the state of the mouse between U11 and the computer object.</summary>
internal sealed class MouseTransfer : IDeviceTransfer
{
    private readonly ICircuitSimulator _simulator;
    private readonly MouseDevice _device;
    private readonly int[] _column;
    private readonly int[] _row;
    private readonly int[] _x;
    private readonly int[] _y;
    private readonly int[] _buttons;
    private readonly int[] _wheel;
    private readonly int[] _events;

    /// <param name="simulator">A running board or chip.</param>
    /// <param name="device">The model of the same mouse.</param>
    /// <param name="path">Where the chip is in the design, with a slash at the end; empty for the chip alone.</param>
    public MouseTransfer(ICircuitSimulator simulator, MouseDevice device, string path = "u11/")
    {
        _simulator = simulator;
        _device = device;
        int[] Register(string name)
        {
            return simulator.Design.Find(path + name).PortNets("Q").ToArray();
        }
        _column = Register("place/column");
        _row = Register("place/line");
        _x = Register("place/px");
        _y = Register("place/py");
        _buttons = Register("place/buttons");
        _wheel = Register("wheel/total");
        _events = Register("events/total");
    }

    public int Line => InterruptController.MouseLine;

    /// <summary>The mouse has moved, and the chip takes it with the next clock edge.</summary>
    public bool IsBusy => _device.HasArrivals;

    public bool MovesMemory => IsBusy;

    public bool WillAsk => IsBusy;

    public bool Asks => _simulator.Read(_events) > 0;

    public long CyclesUntilEvent => IsBusy ? 0 : long.MaxValue;

    public void Load()
    {
        _device.EndGates(_device.Wheel, _device.Events);
        _simulator.Write(_column, _device.Column);
        _simulator.Write(_row, _device.Row);
        _simulator.Write(_x, _device.PixelX);
        _simulator.Write(_y, _device.PixelY);
        _simulator.Write(_buttons, _device.Buttons);
        _simulator.Write(_wheel, _device.Wheel);
        _simulator.Write(_events, _device.Events);
        _device.BeginGates();
    }

    /// <summary>What both halves of the chip hold now.</summary>
    public InputState Read(KeyboardTransfer keyboard)
    {
        return new InputState(keyboard.Next, keyboard.Count, keyboard.Modifiers, _simulator.Read(_column), _simulator.Read(_row), _simulator.Read(_x), _simulator.Read(_y), _simulator.Read(_buttons),
            _simulator.Read(_wheel), _simulator.Read(_events));
    }

    public void Store()
    {
        _device.EndGates(_simulator.Read(_wheel), _simulator.Read(_events));
    }

    public void Skip(long cycles)
    {
        throw new InvalidOperationException("No cycle may be skipped while the mouse tells something.");
    }
}
