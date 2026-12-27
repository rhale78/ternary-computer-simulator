using TernarySim.Core;

namespace TernarySim.Machine;

/// <summary>
/// The memory inside the network chip: one frame on its way out and three that have come in. Both engines use the
/// same object, so it needs no hand-over.
/// </summary>
public sealed class NetworkFrames
{
    /// <summary>Places for received frames.</summary>
    public const int Places = 3;

    private const int Size = NetworkCable.MaxTrytes;

    private readonly short[] _outgoing = new short[Size];
    private readonly short[][] _received = [new short[Size], new short[Size], new short[Size]];
    private readonly int[] _lengths = new int[Places];

    /// <summary>The frame that a copy works with: + the one that will be sent, - the received one in this place.</summary>
    internal short[] PlaceOf(int direction, int place)
    {
        return direction switch { > 0 => _outgoing, 0 => [], _ => _received[place + 1] };
    }

    /// <summary>A tryte of the frame that is being sent.</summary>
    internal int Outgoing(int index)
    {
        return index is >= 0 and < Size ? _outgoing[index] : 0;
    }

    /// <summary>Stores a received tryte. Places are named by one trit.</summary>
    internal void Put(int place, int index, int tryte)
    {
        if (index == 0)
        {
            // 2026-12-26: after a step back somebody may still have to copy the frame that was here.
            _received[place + 1] = new short[Size];
        }
        if (index is >= 0 and < Size)
        {
            _received[place + 1][index] = (short)tryte;
        }
    }

    /// <summary>The frame in this place is complete and right.</summary>
    internal void Keep(int place, int length)
    {
        _lengths[place + 1] = Math.Clamp(length, 0, Size);
    }

    /// <summary>Trytes of the frame that was kept last in this place, also when it has been fetched already.</summary>
    public int LengthOf(int place)
    {
        return _lengths[place + 1];
    }

    internal void Save(BinaryWriter writer)
    {
        foreach (int length in _lengths)
        {
            writer.Write(length);
        }
        foreach (short[] frame in _received.Append(_outgoing))
        {
            foreach (short tryte in frame)
            {
                writer.Write(tryte);
            }
        }
    }

    internal void Load(BinaryReader reader)
    {
        for (int i = 0; i < _lengths.Length; i++)
        {
            _lengths[i] = Math.Clamp(reader.ReadInt32(), 0, Size);
        }
        foreach (short[] frame in _received.Append(_outgoing))
        {
            for (int i = 0; i < frame.Length; i++)
            {
                frame[i] = (short)T3.Lo(reader.ReadInt16());
            }
        }
    }

    internal void Clear()
    {
        Array.Clear(_lengths);
        Array.Clear(_outgoing);
        foreach (short[] frame in _received)
        {
            Array.Clear(frame);
        }
    }
}
