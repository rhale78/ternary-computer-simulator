namespace TernarySim.Server.Network.Gateway;

/// <summary>Bytes in a ring of fixed size: added at the end, taken from the beginning.</summary>
internal sealed class ByteQueue(int capacity)
{
    private readonly byte[] _ring = new byte[capacity];
    private int _start;

    public int Count { get; private set; }

    public int Free => _ring.Length - Count;

    public void Add(ReadOnlySpan<byte> bytes)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(bytes.Length, Free);
        int end = (_start + Count) % _ring.Length;
        int first = Math.Min(bytes.Length, _ring.Length - end);
        bytes[..first].CopyTo(_ring.AsSpan(end));
        bytes[first..].CopyTo(_ring);
        Count += bytes.Length;
    }

    /// <summary>A copy of some bytes, which stay in the queue.</summary>
    public byte[] Look(int from, int length)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(from + length, Count);
        byte[] bytes = new byte[length];
        int at = (_start + from) % _ring.Length;
        int first = Math.Min(length, _ring.Length - at);
        _ring.AsSpan(at, first).CopyTo(bytes);
        _ring.AsSpan(0, length - first).CopyTo(bytes.AsSpan(first));
        return bytes;
    }

    public void Drop(int length)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, Count);
        _start = (_start + length) % _ring.Length;
        Count -= length;
    }

    public byte[] Take(int most)
    {
        byte[] bytes = Look(0, Math.Min(most, Count));
        Drop(bytes.Length);
        return bytes;
    }
}
