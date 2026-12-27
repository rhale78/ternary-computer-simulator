using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Machine;

namespace TernarySim.Hardware.Chips;

/// <summary>One of the chips U4 to U6 and U20 to U22: every third tryte of the RAM or of the upper RAM.</summary>
internal class RamBehavior : IMacroBehavior
{
    private readonly MemorySystem _memory;
    private readonly int _centre;
    private int _trit;
    private MacroPort? _row;
    private MacroPort? _select;
    private MacroPort? _dataOut;
    private MacroPort _read = null!;
    private MacroPort _write = null!;
    private MacroPort _dataIn = null!;

    public RamBehavior(MemorySystem memory, int centre)
    {
        _memory = memory;
        _centre = centre;
    }

    public void Bind(MacroPins pins)
    {
        BindPins(pins);
    }

    public void Evaluate()
    {
        Answer(IsOn(_read) ? _memory.ReadTryte(Address()) : null);
    }

    public void ClockEdge()
    {
        if (IsOn(_write))
        {
            _memory.WriteTryte(Address(), _dataIn.Read());
        }
    }

    // 2026-12-26: the array inside a chip made of gates has other pins and the same memory behind it (MemoryGates).
    protected virtual void BindPins(MacroPins pins)
    {
        BindBank(pins.Node.Name, pins["READ"], pins["WRITE"], pins["D"]);
        _row = pins["ROW"];
        _select = pins["SELECT"];
        _dataOut = pins["Q"];
    }

    protected void BindBank(string chip, MacroPort read, MacroPort write, MacroPort dataIn)
    {
        _trit = Board.RamBankTrit(chip);
        _read = read;
        _write = write;
        _dataIn = dataIn;
    }

    protected virtual int Row()
    {
        return _row!.Read();
    }

    /// <param name="tryte">Null while nobody asks.</param>
    protected virtual void Answer(int? tryte)
    {
        if (tryte is int value)
        {
            _dataOut!.Drive(value);
        }
        else
        {
            _dataOut!.Release();
        }
    }

    /// <summary>The tryte that is addressed, whether anybody asks for it or not.</summary>
    protected int Peek()
    {
        return _memory.ReadTryte(Address());
    }

    private bool IsOn(MacroPort order)
    {
        return order.Read() > 0 && (_select is null || _select.Read() > 0);
    }

    private int Address()
    {
        return _centre + (3 * Row()) + _trit;
    }
}

/// <summary>The three banks of a ROM or video memory chip.</summary>
internal sealed class BankedArray
{
    private readonly short[] _trytes;
    private readonly int _half;
    private readonly MacroPort[] _rows = new MacroPort[3];
    private readonly MacroPort[] _outputs = new MacroPort[3];
    private MacroPort _select = null!;
    private MacroPort _read = null!;

    public BankedArray(short[] trytes)
    {
        _trytes = trytes;
        _half = trytes.Length / 2;
    }

    public void Bind(MacroPins pins, string select)
    {
        for (int i = 0; i < 3; i++)
        {
            _rows[i] = pins["ROW" + i];
            _outputs[i] = pins["Q" + i];
        }
        _select = pins[select];
        _read = pins["READ"];
    }

    public bool IsSelected(int bank)
    {
        return _select.Read(bank, 1) > 0;
    }

    /// <summary>Distance of the addressed tryte from the centre of the array.</summary>
    public int Offset(int bank)
    {
        return (3 * _rows[bank].Read()) + bank - 1;
    }

    public void Evaluate()
    {
        bool reads = _read.Read() > 0;
        for (int i = 0; i < 3; i++)
        {
            if (reads && IsSelected(i))
            {
                _outputs[i].Drive(_trytes[Offset(i) + _half]);
            }
            else
            {
                _outputs[i].Release();
            }
        }
    }
}

/// <summary>U7.</summary>
internal sealed class RomBehavior : IMacroBehavior
{
    private readonly BankedArray _array;

    public RomBehavior(MemorySystem memory)
    {
        _array = new BankedArray(memory.Rom);
    }

    public void Bind(MacroPins pins)
    {
        _array.Bind(pins, "SELECT");
    }

    public void Evaluate()
    {
        _array.Evaluate();
    }

    public void ClockEdge()
    {
    }
}

/// <summary>
/// The port side of a chip. A read can change the device, for example take a key out of the queue, but the circuit may settle
/// more than once in a cycle. So the device is asked once, in the cycle in which READY ends the transaction, and the answer is
/// kept until the clock rises. Writes happen at that clock edge.
/// </summary>
internal abstract class PortBehavior : IMacroBehavior
{
    private readonly (string Pin, int Base)[] _devices;
    private MacroPort[] _selects = [];
    private MacroPort _register = null!;
    private MacroPort _direction = null!;
    private MacroPort _ready = null!;
    private MacroPort _data = null!;
    private bool _asked;
    private int _answer;

    protected PortBehavior(Computer computer, params (string Pin, int Base)[] devices)
    {
        Computer = computer;
        _devices = devices;
    }

    protected Computer Computer { get; }

    /// <summary>The device has been read, but the instruction that asked has not left the Memory stage yet.</summary>
    public bool HasAnswered => _asked;

    public virtual void Bind(MacroPins pins)
    {
        _selects = _devices.Select(((string Pin, int Base) d) => pins[d.Pin]).ToArray();
        _register = pins["REG"];
        _direction = pins["RW"];
        _ready = pins["READY"];
        _data = pins["D"];
    }

    public virtual void Evaluate()
    {
        if (!FindPort(out int port) || _direction.Read() <= 0)
        {
            _data.Release();
            return;
        }
        if (_ready.Read() > 0 && !_asked)
        {
            _answer = Computer.ReadPort(port);
            _asked = true;
        }
        _data.Drive(_asked ? _answer : 0);
    }

    public virtual void ClockEdge()
    {
        // The wait-state switches can be moved in the very cycle that was going to be the last. The answer is then kept for the real last one.
        _asked = _asked && _ready.Read() <= 0 && _direction.Read() > 0 && FindPort(out _);
        if (IsWriting(out int port))
        {
            Computer.WritePort(port, _data.Read());
        }
    }

    /// <summary>Drops a transaction that was cut off because the circuit was loaded with a new state.</summary>
    public virtual void Forget()
    {
        _asked = false;
    }

    /// <summary>Goes on in the middle of the transaction that the same chip of another board is in.</summary>
    public virtual void CopyFrom(PortBehavior other)
    {
        _asked = other._asked;
        _answer = other._answer;
    }

    /// <summary>A write that takes effect when the clock rises next.</summary>
    protected bool IsWriting(out int port)
    {
        return FindPort(out port) && _direction.Read() < 0 && _ready.Read() > 0;
    }

    private bool FindPort(out int port)
    {
        for (int i = 0; i < _selects.Length; i++)
        {
            if (_selects[i].Read() > 0)
            {
                port = _devices[i].Base + _register.Read();
                return true;
            }
        }
        port = 0;
        return false;
    }
}

/// <summary>U8: ports, video memory, and the beam on the monitor wires.</summary>
internal sealed class VideoBehavior : PortBehavior
{
    private const long NoEdge = -1;

    private readonly BankedArray _array;

    /// <summary>
    /// The cycle that the last clock edge ended, or <see cref="NoEdge"/>. The engine counts a cycle only after the circuit has settled behind the edge;
    /// until then the wires already belong to the next one.
    /// </summary>
    private long _ended = NoEdge;
    private MacroPort _red = null!;
    private MacroPort _green = null!;
    private MacroPort _blue = null!;
    private MacroPort _sync = null!;
    private MacroPort _write = null!;
    private MacroPort _bankData = null!;

    public VideoBehavior(Computer computer)
        : base(computer, ("SELECT", VideoDevice.Base))
    {
        _array = new BankedArray(computer.Memory.Vram);
    }

    public override void Bind(MacroPins pins)
    {
        base.Bind(pins);
        _array.Bind(pins, "BANK_SELECT");
        _write = pins["WRITE"];
        _bankData = pins["BANK_D"];
        _red = pins["RED"];
        _green = pins["GREEN"];
        _blue = pins["BLUE"];
        _sync = pins["SYNC"];
    }

    public override void Evaluate()
    {
        base.Evaluate();
        _array.Evaluate();
        long cycle = Computer.Cpu.Cycles;
        BeamMoment beam = VideoBeam.At(Computer.Video, Computer.Memory, cycle == _ended ? cycle + 1 : cycle);
        // Nine trits: three each for red, green and blue.
        _red.Drive(T3.Shr(beam.Colour, 6));
        _green.Drive(T3.ShiftCount(T3.Shr(beam.Colour, 3)));
        _blue.Drive(T3.ShiftCount(beam.Colour));
        _sync.Drive(beam.Sync);
    }

    public override void Forget()
    {
        base.Forget();
        _ended = NoEdge;
    }

    public override void CopyFrom(PortBehavior other)
    {
        base.CopyFrom(other);
        _ended = NoEdge;
    }

    public override void ClockEdge()
    {
        base.ClockEdge();
        _ended = Computer.Cpu.Cycles;
        if (_write.Read() <= 0)
        {
            return;
        }
        for (int i = 0; i < 3; i++)
        {
            if (_array.IsSelected(i))
            {
                Computer.Memory.WriteTryte(MemorySystem.VramCentre + _array.Offset(i), _bankData.Read(9 * i, 9));
            }
        }
    }
}
