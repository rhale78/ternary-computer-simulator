using TernarySim.Circuits;
using TernarySim.Machine;

namespace TernarySim.Hardware.Chips;

/// <summary>Moves the state of the network controller between U16 and the computer object, register by register, also in the middle of a frame.</summary>
internal sealed class NetworkTransfer : IDeviceTransfer
{
    private static readonly string[] Places = ["minus", "zero", "plus"];

    /// <summary>The counter has five trits. After the last move of the longest frame it has gone round to the lowest number.</summary>
    private const int Rows = 243;

    private const int RowMax = 121;

    private readonly ICircuitSimulator _simulator;
    private readonly NetworkPort _device;
    private readonly int[] _address;
    private readonly int[] _length;
    private readonly int[] _listen;
    private readonly int[] _tell;
    private readonly int[] _station;
    private readonly int[] _sending;
    private readonly int[] _sent;
    private readonly int[] _sendTrit;
    private readonly int[][] _sendCheck;
    private readonly int[] _now;
    private readonly int[] _carrier;
    private readonly int[] _got;
    private readonly int[] _receiveTrit;
    private readonly int[] _collected;
    private readonly int[][] _receiveCheck;
    private readonly int[] _mine;
    private readonly int[] _room;
    private readonly int[][] _used;
    private readonly int[] _fill;
    private readonly int[] _take;
    private readonly int[] _damaged;
    private readonly int[] _lost;
    private readonly int[] _request;
    private readonly int[] _way;
    private readonly int[] _row;
    private readonly int[] _left;
    private readonly int[] _wants;
    private readonly int[] _owns;
    private readonly int[] _beat;

    /// <param name="simulator">A running board or chip.</param>
    /// <param name="device">The model of the same chip.</param>
    /// <param name="path">Where the chip is in the design.</param>
    public NetworkTransfer(ICircuitSimulator simulator, NetworkPort device, string path = "u16")
    {
        _simulator = simulator;
        _device = device;
        int[] Register(string name)
        {
            return simulator.Design.Find($"{path}/{name}").PortNets("Q").ToArray();
        }
        _address = Register("settings/address");
        _length = Register("settings/length");
        _listen = Register("settings/listen");
        _tell = Register("settings/tell");
        _station = Register("station");
        _sending = Register("sender/sending");
        _sent = Register("sender/tryte/count");
        _sendTrit = Register("sender/trit/place");
        _sendCheck = [Register("sender/check/lowest"), Register("sender/check/others")];
        _now = Register("receiver/now");
        _carrier = Register("receiver/carrier");
        _got = Register("receiver/tryte/count");
        _receiveTrit = Register("receiver/trit/place");
        _collected = Register("receiver/collected");
        _receiveCheck = [Register("receiver/check/lowest"), Register("receiver/check/others")];
        _mine = Register("receiver/mine");
        _room = Register("receiver/room");
        _used = Places.Select((string place) => Register("places/place_" + place)).ToArray();
        _fill = Register("places/fill");
        _take = Register("places/take");
        _damaged = Register("damaged_frames/count");
        _lost = Register("lost_frames/count");
        _way = Register("copy/way");
        _row = Register("copy/row");
        _left = Register("copy/left/left");
        _wants = Register("master/wants");
        _owns = Register("master/owns");
        _beat = Register("master/beat");
        _request = simulator.Design.Find(path).PortNets("IRQ").ToArray();
    }

    public int Line => InterruptController.NetworkLine;

    public long CyclesUntilEvent => _device.CyclesUntilEvent;

    /// <summary>The chip or its cable is in the middle of something. Cheap to ask.</summary>
    public bool IsBusy => MovesMemory || Is(_sending) || Is(_carrier) || _simulator.Read(_got) != 0 || _simulator.Read(_receiveTrit) != -4
        || _simulator.Read(_station) != _device.Cable.Station || !_device.Cable.IsAtRest;

    /// <summary>A copy between RAM and the chip is under way.</summary>
    public bool MovesMemory => _simulator.Read(_way) != 0;

    /// <summary>The chip may raise its interrupt line by itself: when the frame that is on its way in is complete, or the one on its way out.</summary>
    public bool WillAsk => !Asks && IsBusy && (Is(_listen) || Is(_tell));

    /// <summary>The interrupt line is up.</summary>
    public bool Asks => Is(_request);

    /// <summary>From the computer object into the chip.</summary>
    public void Load()
    {
        NetworkState state = _device.State;
        NetworkCopy copy = _device.Copy;
        _simulator.Write(_way, copy.Direction);
        _simulator.Write(_row, copy.Row > RowMax ? copy.Row - Rows : copy.Row);
        _simulator.Write(_left, copy.Left);
        Write(_wants, copy.Wants);
        Write(_owns, copy.Owns);
        _simulator.Write(_beat, copy.Beat);
        _simulator.Write(_address, state.Address);
        _simulator.Write(_length, state.Length);
        Write(_listen, state.Listen);
        Write(_tell, state.Tell);
        _simulator.Write(_station, state.Station);
        Write(_sending, state.Sending);
        _simulator.Write(_sent, state.Sent);
        _simulator.Write(_sendTrit, state.SendTrit);
        WriteCheck(_sendCheck, state.SendCheck);
        _simulator.Write(_now, state.Now);
        Write(_carrier, state.Carrier);
        _simulator.Write(_got, state.Got);
        _simulator.Write(_receiveTrit, state.ReceiveTrit);
        _simulator.Write(_collected, state.Collected);
        WriteCheck(_receiveCheck, state.ReceiveCheck);
        Write(_mine, state.Mine);
        Write(_room, state.Room);
        for (int i = 0; i < _used.Length; i++)
        {
            Write(_used[i], (state.Used & (1 << i)) != 0);
        }
        _simulator.Write(_fill, state.Fill);
        _simulator.Write(_take, state.Take);
        _simulator.Write(_damaged, state.DamagedFrames);
        _simulator.Write(_lost, state.LostFrames);
    }

    public void Skip(long cycles)
    {
        if (MovesMemory)
        {
            throw new InvalidOperationException("No cycle may be skipped while the network controller copies.");
        }
        _device.Advance(cycles);
        Load();
    }

    /// <summary>What the chip holds now.</summary>
    public NetworkState Read()
    {
        int used = 0;
        for (int i = 0; i < _used.Length; i++)
        {
            used |= Is(_used[i]) ? 1 << i : 0;
        }
        return new NetworkState
        {
            Address = _simulator.Read(_address),
            Length = _simulator.Read(_length),
            Listen = Is(_listen),
            Tell = Is(_tell),
            Station = _simulator.Read(_station),
            Sending = Is(_sending),
            Sent = _simulator.Read(_sent),
            SendTrit = _simulator.Read(_sendTrit),
            SendCheck = ReadCheck(_sendCheck),
            Now = _simulator.Read(_now),
            Carrier = Is(_carrier),
            Got = _simulator.Read(_got),
            ReceiveTrit = _simulator.Read(_receiveTrit),
            Collected = _simulator.Read(_collected),
            ReceiveCheck = ReadCheck(_receiveCheck),
            Mine = Is(_mine),
            Room = Is(_room),
            Used = used,
            Fill = _simulator.Read(_fill),
            Take = _simulator.Read(_take),
            DamagedFrames = _simulator.Read(_damaged),
            LostFrames = _simulator.Read(_lost),
        };
    }

    /// <summary>The copy between RAM and the chip.</summary>
    public NetworkCopy ReadCopy()
    {
        int row = _simulator.Read(_row);
        return new NetworkCopy
        {
            Direction = _simulator.Read(_way),
            Address = _simulator.Read(_address),
            Row = row < 0 ? row + Rows : row,
            Left = _simulator.Read(_left),
            Wants = Is(_wants),
            Owns = Is(_owns),
            Beat = _simulator.Read(_beat),
        };
    }

    /// <summary>From the chip into the computer object. Sets the level of the interrupt line there too.</summary>
    public void Store()
    {
        _device.Take(Read(), ReadCopy());
    }

    private int ReadCheck(int[][] parts)
    {
        return _simulator.Read(parts[0]) + (3 * _simulator.Read(parts[1]));
    }

    private void WriteCheck(int[][] parts, int value)
    {
        int others = Core.T3.Shr(value, 1);
        _simulator.Write(parts[0], value - (3 * others));
        _simulator.Write(parts[1], others);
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
