using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Machine;

namespace TernarySim.Hardware.Chips;

/// <summary>Moves the state of the counters between U17 and the computer object, register by register.</summary>
internal sealed class CounterTransfer : IDeviceTransfer
{
    private readonly ICircuitSimulator _simulator;
    private readonly CounterDevice _device;
    private readonly int[] _channel;
    private readonly int[] _ended;
    private readonly int[] _request;
    private readonly Wires[] _counters;

    /// <param name="simulator">A running board or chip.</param>
    /// <param name="device">The model of the same chip.</param>
    /// <param name="path">Where the chip is in the design.</param>
    public CounterTransfer(ICircuitSimulator simulator, CounterDevice device, string path = "u17")
    {
        _simulator = simulator;
        _device = device;
        _channel = simulator.Design.Find(path + "/channel").PortNets("Q").ToArray();
        _ended = simulator.Design.Find(path + "/ends/ended").PortNets("Q").ToArray();
        _request = simulator.Design.Find(path).PortNets("IRQ").ToArray();
        _counters = CounterChip.Names.Select((string name) => new Wires(simulator.Design, $"{path}/{name}")).ToArray();
    }

    public int Line => InterruptController.CountersLine;

    public long CyclesUntilEvent => _device.CyclesUntilEvent;

    /// <summary>A counter runs, or something is on its way through the flip-flops: idle cycles must be counted.</summary>
    public bool IsBusy
    {
        get
        {
            foreach (Wires counter in _counters)
            {
                if (Is(counter.Running) || Is(counter.JustEnded))
                {
                    return true;
                }
            }
            Store();
            return !_device.IsAtRest;
        }
    }

    /// <summary>The chip will raise its interrupt line by itself.</summary>
    public bool WillAsk
    {
        get
        {
            if (Asks || !Array.Exists(_counters, (Wires c) => Is(c.Asks)))
            {
                return false;
            }
            Store();
            return _device.CyclesUntilEvent != long.MaxValue;
        }
    }

    /// <summary>The interrupt line is up.</summary>
    public bool Asks => Is(_request);

    /// <summary>From the computer object into the chip.</summary>
    public void Load()
    {
        CountersState state = _device.State;
        _simulator.Write(_channel, state.Channel);
        _simulator.Write(_ended, T3.FromPlanes((uint)state.Flags, ~(uint)state.Flags & 7));
        for (int i = 0; i < _counters.Length; i++)
        {
            CounterState counter = state[i];
            Wires wires = _counters[i];
            _simulator.Write(wires.Count, counter.Count);
            _simulator.Write(wires.Reload, counter.Reload);
            _simulator.Write(wires.Compare, counter.Compare);
            _simulator.Write(wires.Source, counter.Source);
            Write(wires.Running, counter.Running);
            Write(wires.Once, counter.Once);
            Write(wires.Asks, counter.Asks);
            Write(wires.JustEnded, counter.Ended);
            _simulator.Write(wires.First, counter.First);
            _simulator.Write(wires.Second, counter.Second);
            _simulator.Write(wires.Before, counter.Before);
        }
    }

    public void Skip(long cycles)
    {
        _device.Advance(cycles);
        Load();
    }

    /// <summary>What the chip holds now.</summary>
    public CountersState Read()
    {
        T3.ToPlanes(_simulator.Read(_ended), out uint flags, out uint _);
        CountersState state = new CountersState { Channel = _simulator.Read(_channel), Flags = (int)flags };
        for (int i = 0; i < _counters.Length; i++)
        {
            Wires wires = _counters[i];
            state[i] = new CounterState
            {
                Count = _simulator.Read(wires.Count),
                Reload = _simulator.Read(wires.Reload),
                Compare = _simulator.Read(wires.Compare),
                Source = _simulator.Read(wires.Source),
                Running = Is(wires.Running),
                Once = Is(wires.Once),
                Asks = Is(wires.Asks),
                Ended = Is(wires.JustEnded),
                First = _simulator.Read(wires.First),
                Second = _simulator.Read(wires.Second),
                Before = _simulator.Read(wires.Before),
            };
        }
        return state;
    }

    /// <summary>From the chip into the computer object. Sets the level of the interrupt line there too.</summary>
    public void Store()
    {
        _device.State = Read();
    }

    private bool Is(int[] nets)
    {
        return _simulator.Read(nets) > 0;
    }

    private void Write(int[] nets, bool value)
    {
        _simulator.Write(nets, value ? 1 : -1);
    }

    /// <summary>The registers of one counter.</summary>
    private sealed class Wires
    {
        public Wires(Design design, string path)
        {
            int[] Register(string name)
            {
                return design.Find($"{path}/{name}").PortNets("Q").ToArray();
            }
            Count = Register("count/count");
            Reload = Register("settings/reload");
            Compare = Register("settings/compare");
            Running = Register("settings/running");
            Once = Register("settings/once");
            Source = Register("settings/source");
            Asks = Register("settings/asks");
            JustEnded = Register("just_ended");
            First = Register("edge/first");
            Second = Register("edge/second");
            Before = Register("edge/before");
        }

        public int[] Count { get; }

        public int[] Reload { get; }

        public int[] Compare { get; }

        public int[] Running { get; }

        public int[] Once { get; }

        public int[] Source { get; }

        public int[] Asks { get; }

        public int[] JustEnded { get; }

        public int[] First { get; }

        public int[] Second { get; }

        public int[] Before { get; }
    }
}
