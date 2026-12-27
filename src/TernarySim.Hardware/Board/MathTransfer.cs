using TernarySim.Circuits;
using TernarySim.Machine;

namespace TernarySim.Hardware.Chips;

/// <summary>Moves the registers of the math chip between U25 and the computer object. Both do the same in every cycle, so this is possible at any time.</summary>
internal sealed class MathTransfer : IDeviceTransfer
{
    private readonly ICircuitSimulator _simulator;
    private readonly MathDevice _device;
    private readonly int[] _a;
    private readonly int[] _b;
    private readonly int[] _result;
    private readonly int[] _x;
    private readonly int[] _y;
    private readonly int[] _exponent;
    private readonly int[] _step;
    private readonly int[] _phase;
    private readonly int[] _order;
    private readonly int[] _tells;
    private readonly int[] _aside;
    private readonly int[] _sign;
    private readonly int[] _range;
    private readonly int[] _byNothing;
    private readonly int[] _finished;

    /// <param name="simulator">A running board or chip.</param>
    /// <param name="device">The model of the same chip.</param>
    /// <param name="path">Where the chip is in the design.</param>
    public MathTransfer(ICircuitSimulator simulator, MathDevice device, string path = "u25")
    {
        _simulator = simulator;
        _device = device;
        int[] Register(string name)
        {
            return simulator.Design.Find($"{path}/{name}").PortNets("Q").ToArray();
        }
        _a = Register("a");
        _b = Register("b");
        _result = Register("result");
        _x = Register("work/x");
        _y = Register("work/y");
        _exponent = Register("exponent/exponent");
        _step = Register("counter/step");
        _phase = Register("sequencer/phase");
        _order = Register("sequencer/order");
        _tells = Register("sequencer/tells");
        _aside = Register("aside");
        _sign = Register("packer/sign");
        _range = Register("packer/range");
        _byNothing = Register("packer/by_nothing");
        _finished = Register("answer/finished");
    }

    /// <summary>A pulse in the last cycle of an order. The latch takes it with the same clock edge, so <see cref="Asks"/> is never true between two cycles.</summary>
    public int Line => InterruptController.MathLine;

    public bool Asks => false;

    public bool WillAsk => IsBusy && _simulator.Read(_tells) > 0;

    public bool IsBusy => _simulator.Read(_phase) != 0;

    public long CyclesUntilEvent => _device.CyclesUntilEvent;

    public void Load()
    {
        MathState state = _device.State;
        _simulator.Write(_a, state.A);
        _simulator.Write(_b, state.B);
        _simulator.Write(_result, state.Result);
        _simulator.Write(_x, state.X);
        _simulator.Write(_y, state.Y);
        _simulator.Write(_exponent, state.Exponent);
        _simulator.Write(_step, state.Step);
        _simulator.Write(_phase, (int)state.Phase);
        _simulator.Write(_order, state.Order);
        _simulator.Write(_tells, state.Tells ? 1 : -1);
        _simulator.Write(_aside, state.Aside);
        _simulator.Write(_sign, state.Sign);
        _simulator.Write(_range, state.Range);
        _simulator.Write(_byNothing, state.ByNothing ? 1 : 0);
        _simulator.Write(_finished, state.Finished ? 1 : -1);
    }

    /// <summary>What the chip holds now.</summary>
    public MathState Read()
    {
        return new MathState
        {
            A = _simulator.Read(_a),
            B = _simulator.Read(_b),
            Result = _simulator.Read(_result),
            X = _simulator.Read(_x),
            Y = _simulator.Read(_y),
            Exponent = _simulator.Read(_exponent),
            Step = _simulator.Read(_step),
            Phase = (MathPhase)_simulator.Read(_phase),
            Order = _simulator.Read(_order),
            Tells = _simulator.Read(_tells) > 0,
            Aside = _simulator.Read(_aside),
            Sign = _simulator.Read(_sign),
            Range = _simulator.Read(_range),
            ByNothing = _simulator.Read(_byNothing) > 0,
            Finished = _simulator.Read(_finished) > 0,
        };
    }

    public void Store()
    {
        _device.State = Read();
    }

    public void Skip(long cycles)
    {
        _device.Advance(cycles);
        Load();
    }
}
