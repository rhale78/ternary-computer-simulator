using System.Numerics;

namespace TernarySim.Machine;

/// <summary>
/// What the outside world puts on the header J10: the 18 pins of the chip with the pins and the inputs IN of the three counters. It is not part
/// of the machine: a reset leaves it alone, and a snapshot does not keep it.
/// </summary>
public sealed class PinHeader
{
    /// <summary>Pins A0 to A8 and B0 to B8.</summary>
    public const int Pins = 18;

    /// <summary>The 18 pins, then IN of the counters -1, 0 and +1.</summary>
    public const int Contacts = Pins + CounterDevice.Counters;

    private uint _plus;
    private uint _minus;

    /// <summary>Goes up with every change.</summary>
    public long Version { get; private set; }

    /// <summary>Bit i is set while something outside is connected to contact i.</summary>
    public uint Connected { get; private set; }

    /// <summary>Contacts at +, bit i for contact i.</summary>
    internal uint Plus => _plus;

    /// <summary>Contacts at -, bit i for contact i.</summary>
    internal uint Minus => _minus;

    /// <summary>The level from outside, or null when nothing is connected. Such a wire is pulled to 0 by a resistor.</summary>
    public int? this[int contact]
    {
        get
        {
            uint bit = Bit(contact);
            return (Connected & bit) == 0 ? null : (_plus & bit) != 0 ? 1 : (_minus & bit) != 0 ? -1 : 0;
        }
        set
        {
            uint bit = Bit(contact);
            if (this[contact] == value)
            {
                return;
            }
            if (value is < -1 or > 1)
            {
                throw new ArgumentOutOfRangeException(nameof(value), "A level is -1, 0 or 1.");
            }
            Connected = value is null ? Connected & ~bit : Connected | bit;
            _plus = value > 0 ? _plus | bit : _plus & ~bit;
            _minus = value < 0 ? _minus | bit : _minus & ~bit;
            Version++;
        }
    }

    /// <summary>These contacts as a number, the first one lowest. Where nothing is connected there is a 0.</summary>
    public int Read(int first, int count)
    {
        uint mask = (1u << count) - 1;
        return Core.T3.FromPlanes((_plus >> first) & mask, (_minus >> first) & mask);
    }

    /// <summary>How many contacts have something connected.</summary>
    public int Used => BitOperations.PopCount(Connected);

    internal void CopyFrom(PinHeader other)
    {
        _plus = other._plus;
        _minus = other._minus;
        Connected = other.Connected;
        Version++;
    }

    private static uint Bit(int contact)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(contact);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(contact, Contacts);
        return 1u << contact;
    }
}
