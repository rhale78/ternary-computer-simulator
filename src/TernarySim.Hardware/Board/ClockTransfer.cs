using TernarySim.Circuits;
using TernarySim.Machine;

namespace TernarySim.Hardware.Chips;

/// <summary>Moves the state of the clock between U23 and the computer object, register by register.</summary>
/// <remarks>2026-12-26: the alarm has an interrupt line. Counting alone is no event: the engine lets the clock count along in any case.</remarks>
internal sealed class ClockTransfer : IDeviceTransfer
{
    private readonly ICircuitSimulator _simulator;
    private readonly ClockDevice _device;
    private readonly int[][] _time;
    private readonly int[]?[] _alarm;
    private readonly int[] _left;
    private readonly int[] _hold;
    private readonly int[] _bank;
    private readonly int[] _armed;
    private readonly int[] _rang;
    private readonly int[] _touched;

    /// <param name="simulator">A running board or chip.</param>
    /// <param name="device">The model of the same chip.</param>
    /// <param name="path">Where the chip is in the design.</param>
    public ClockTransfer(ICircuitSimulator simulator, ClockDevice device, string path = "u23")
    {
        _simulator = simulator;
        _device = device;
        int[] Register(string name)
        {
            return simulator.Design.Find($"{path}/{name}").PortNets("Q").ToArray();
        }
        _time = ClockChip.Fields.Select((ClockChip.Field f) => Register($"time/{f.Name}/value")).ToArray();
        _alarm = ClockChip.Fields.Select((ClockChip.Field f) => f.Name == "weekday" ? null : Register("alarm/" + f.Name)).ToArray();
        _left = Register("divider/count");
        _hold = Register("control/hold");
        _bank = Register("control/bank");
        _armed = Register("control/armed");
        _rang = Register("control/rang");
        _touched = Register("control/touched");
    }

    public int Line => InterruptController.AlarmLine;

    /// <summary>
    /// The alarm will come by itself after a number of cycles. While the host leads the seconds nobody knows that number, and every call of the engine
    /// lets the chip take over the time anew.
    /// </summary>
    public bool IsBusy => Is(_armed) && !Is(_hold) && !_device.FollowsHost;

    public bool WillAsk => IsBusy;

    public bool Asks => Is(_rang);

    public long CyclesUntilEvent => _device.CyclesUntilEvent;

    /// <summary>From the computer object into the chip.</summary>
    public void Load()
    {
        ClockState state = _device.State;
        for (int i = 0; i < _time.Length; i++)
        {
            _simulator.Write(_time[i], Get(state.Time, i));
            if (_alarm[i] is int[] alarm)
            {
                _simulator.Write(alarm, Get(state.Alarm, i));
            }
        }
        _simulator.Write(_left, state.Left);
        Write(_hold, state.IsHeld);
        Write(_bank, state.ShowsAlarm);
        Write(_armed, state.IsArmed);
        Write(_rang, state.Rang);
        Write(_touched, state.IsTouched);
    }

    /// <summary>What the chip holds now.</summary>
    public ClockState Read()
    {
        return new ClockState
        {
            Time = Collect((int i) => _simulator.Read(_time[i])),
            Alarm = Collect((int i) => _alarm[i] is int[] alarm ? _simulator.Read(alarm) : 0),
            Left = _simulator.Read(_left),
            IsHeld = Is(_hold),
            ShowsAlarm = Is(_bank),
            IsArmed = Is(_armed),
            Rang = Is(_rang),
            IsTouched = Is(_touched),
        };
    }

    /// <summary>From the chip into the computer object.</summary>
    public void Store()
    {
        _device.State = Read();
    }

    /// <summary>Lets this many cycles pass at once, in the computer object and in the chip. While the seconds come from outside they change nothing.</summary>
    public void Skip(long cycles)
    {
        if (_device.FollowsHost)
        {
            return;
        }
        Store();
        _device.Advance(cycles);
        Load();
    }

    /// <summary>The field at a place in <see cref="ClockChip.Fields"/>.</summary>
    public static int Get(in ClockFields fields, int place)
    {
        return place switch
        {
            0 => fields.Second,
            1 => fields.Minute,
            2 => fields.Hour,
            3 => fields.Day,
            4 => fields.Weekday,
            5 => fields.Month,
            _ => fields.Year,
        };
    }

    public static ClockFields Collect(Func<int, int> read)
    {
        return new ClockFields(read(0), read(1), read(2), read(3), read(4), read(5), read(6));
    }

    private bool Is(int[] nets)
    {
        return _simulator.Read(nets) > 0;
    }

    private void Write(int[] nets, bool value)
    {
        _simulator.Write(nets, value ? 1 : -1);
    }
}
