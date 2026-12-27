using TernarySim.Circuits;
using TernarySim.Machine;

namespace TernarySim.Hardware.Chips;

/// <summary>Moves the state of the serial port between U15 and the computer object, register by register, also in the middle of a character.</summary>
internal sealed class SerialTransfer : IDeviceTransfer
{
    private readonly ICircuitSimulator _simulator;
    private readonly SerialPort _device;
    private readonly int[] _rateLow;
    private readonly int[] _rateMiddle;
    private readonly int[] _rateHigh;
    private readonly int[] _listen;
    private readonly int[] _loopback;
    private readonly int[] _sense;
    private readonly int[] _hold;
    private readonly int[] _holdFull;
    private readonly int[] _shift;
    private readonly int[] _sendTrits;
    private readonly int[] _sendWait;
    private readonly int[] _now;
    private readonly int[] _before;
    private readonly int[] _sampled;
    private readonly int[] _receiveTrits;
    private readonly int[] _receiveWait;
    private readonly int[] _half;
    private readonly int[] _sum;
    private readonly int[][] _values;
    private readonly int[][] _used;
    private readonly int[] _wrong;
    private readonly int[] _lost;
    private readonly int[] _request;

    /// <param name="simulator">A running board or chip.</param>
    /// <param name="device">The model of the same chip.</param>
    /// <param name="path">Where the chip is in the design.</param>
    public SerialTransfer(ICircuitSimulator simulator, SerialPort device, string path = "u15")
    {
        _simulator = simulator;
        _device = device;
        int[] Register(string name)
        {
            return simulator.Design.Find($"{path}/{name}").PortNets("Q").ToArray();
        }
        _rateLow = Register("settings/rate_low");
        _rateMiddle = Register("settings/rate_81");
        _rateHigh = Register("settings/rate_high");
        _listen = Register("settings/listen");
        _loopback = Register("settings/loopback");
        _sense = Register("sense");
        _hold = Register("sender/hold");
        _holdFull = Register("sender/hold_full");
        _shift = Register("sender/shift");
        _sendTrits = Register("sender/trits_left/left");
        _sendWait = Register("sender/rate_counter/left");
        _now = Register("receiver/now");
        _before = Register("receiver/before");
        _sampled = Register("receiver/sampled");
        _receiveTrits = Register("receiver/trits_left/left");
        _receiveWait = Register("receiver/rate_counter/left");
        _half = Register("receiver/half");
        _sum = Register("receiver/sum");
        _values = Enumerable.Range(1, 3).Select((int i) => Register($"queue/place{i}/value")).ToArray();
        _used = Enumerable.Range(1, 3).Select((int i) => Register($"queue/place{i}/used")).ToArray();
        _wrong = Register("wrong_checks/count");
        _lost = Register("lost_trytes/count");
        _request = simulator.Design.Find(path).PortNets("IRQ").ToArray();
    }

    public int Line => InterruptController.SerialLine;

    public long CyclesUntilEvent => _device.CyclesUntilEvent;

    /// <summary>
    /// The chip or its cable is in the middle of something. Cheap to ask; false only means that asking <see cref="SerialPort.IsAtRest"/> after a
    /// <see cref="Store"/> would also find nothing going on in the chip itself.
    /// </summary>
    public bool IsBusy => _simulator.Read(_sendTrits) != 0 || _simulator.Read(_receiveTrits) != 0 || Is(_holdFull)
        || _simulator.Read(_now) != 0 || _simulator.Read(_before) != 0 || _simulator.Read(_sense) != _device.Cable.Sense || !_device.Cable.IsAtRest;

    /// <summary>The chip will raise its interrupt line when the character arrives that is on its way.</summary>
    public bool WillAsk => Is(_listen) && !Asks && IsBusy;

    /// <summary>The interrupt line is up.</summary>
    public bool Asks => Is(_request);

    /// <summary>From the computer object into the chip.</summary>
    public void Load()
    {
        SerialState state = _device.State;
        Write(_rateLow, state.Rate);
        Write(_rateMiddle, T3Part(state.Rate, 4));
        Write(_rateHigh, T3Part(state.Rate, 5));
        Write(_listen, state.InterruptOn);
        Write(_loopback, state.Loopback);
        Write(_sense, state.Sense);
        Write(_hold, state.Hold);
        Write(_holdFull, state.HoldFull);
        Write(_shift, state.Sending);
        Write(_sendTrits, state.SendTrits);
        Write(_sendWait, state.SendWait);
        Write(_now, state.Now);
        Write(_before, state.Before);
        Write(_sampled, state.Sampled);
        Write(_receiveTrits, state.ReceiveTrits);
        Write(_receiveWait, state.ReceiveWait);
        Write(_half, state.Half);
        Write(_sum, state.Sum);
        Write(_values[0], state.First);
        Write(_values[1], state.Second);
        Write(_values[2], state.Third);
        for (int i = 0; i < _used.Length; i++)
        {
            Write(_used[i], state.Count > i);
        }
        Write(_wrong, state.CheckErrors);
        Write(_lost, state.Lost);
    }

    public void Skip(long cycles)
    {
        _device.Advance(cycles);
        Load();
    }

    /// <summary>What the chip holds now.</summary>
    public SerialState Read()
    {
        return new SerialState
        {
            Rate = _simulator.Read(_rateLow) + (81 * _simulator.Read(_rateMiddle)) + (243 * _simulator.Read(_rateHigh)),
            InterruptOn = Is(_listen),
            Loopback = Is(_loopback),
            Sense = _simulator.Read(_sense),
            Hold = _simulator.Read(_hold),
            HoldFull = Is(_holdFull),
            Sending = _simulator.Read(_shift),
            SendTrits = _simulator.Read(_sendTrits),
            SendWait = _simulator.Read(_sendWait),
            Now = _simulator.Read(_now),
            Before = _simulator.Read(_before),
            Sampled = _simulator.Read(_sampled),
            ReceiveTrits = _simulator.Read(_receiveTrits),
            ReceiveWait = _simulator.Read(_receiveWait),
            Half = Is(_half),
            Sum = _simulator.Read(_sum),
            First = _simulator.Read(_values[0]),
            Second = _simulator.Read(_values[1]),
            Third = _simulator.Read(_values[2]),
            Count = _used.Count(Is),
            CheckErrors = _simulator.Read(_wrong),
            Lost = _simulator.Read(_lost),
        };
    }

    /// <summary>From the chip into the computer object. Sets the level of the interrupt line there too.</summary>
    public void Store()
    {
        _device.State = Read();
    }

    private static int T3Part(int value, int trit)
    {
        return Core.T3.Shr(value, trit);
    }

    private bool Is(int[] nets)
    {
        return _simulator.Read(nets) > 0;
    }

    private void Write(int[] nets, bool value)
    {
        _simulator.Write(nets, value ? 1 : -1);
    }

    private void Write(int[] nets, int value)
    {
        _simulator.Write(nets, value);
    }
}
