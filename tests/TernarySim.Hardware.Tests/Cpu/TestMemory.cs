using TernarySim.Core;

namespace TernarySim.Hardware.Tests.Cpu;

public readonly record struct BusWrite(bool Port, int Address, int Value);

/// <summary>The memory map of the TERN-1, held sparsely so that thousands of copies are cheap.</summary>
public sealed class TestMemory
{
    private readonly Dictionary<int, short> _cells = new Dictionary<int, short>();
    private int _portReads;

    /// <summary>Everything written, in order.</summary>
    public List<BusWrite> Writes { get; } = new List<BusWrite>();

    public TestMemory Clone()
    {
        TestMemory copy = new TestMemory();
        copy.CopyFrom(this);
        return copy;
    }

    /// <summary>Takes over the cells and the state of the ports, but not the list of writes.</summary>
    public void CopyFrom(TestMemory other)
    {
        _cells.Clear();
        foreach (KeyValuePair<int, short> cell in other._cells)
        {
            _cells.Add(cell.Key, cell.Value);
        }
        _portReads = other._portReads;
        Writes.Clear();
    }

    public int this[int address]
    {
        get => _cells.GetValueOrDefault(address);
        set => _cells[address] = (short)value;
    }

    public int ReadWord(int address)
    {
        return T3.Join(this[address], this[T3.Wrap18(address + 1L)]);
    }

    /// <summary>A write from the processor: ROM and unmapped addresses ignore it.</summary>
    public void Write(int address, int value)
    {
        Writes.Add(new BusWrite(false, address, value));
        if (IsWritable(address))
        {
            _cells[address] = (short)value;
        }
    }

    public static bool IsWritable(int address)
    {
        bool ram = address is >= -797161 and <= 797161;
        bool vram = address is >= 1594323 - 88573 and <= 1594323 + 88573;
        bool upper = address is >= 2391485 and <= 7174453;
        return ram || vram || upper;
    }

    public void WritePort(int port, int value)
    {
        Writes.Add(new BusWrite(true, port, value));
    }

    /// <summary>What a port will answer next. Every read gives a new value, so a read too many or too few is noticed.</summary>
    public int PeekPort(int port)
    {
        return T3.Wrap18((port * 7919L) + (_portReads * 1_234_567L));
    }

    public int ReadPort(int port)
    {
        int value = PeekPort(port);
        _portReads++;
        return value;
    }

    public IEnumerable<KeyValuePair<int, short>> Cells => _cells;
}
