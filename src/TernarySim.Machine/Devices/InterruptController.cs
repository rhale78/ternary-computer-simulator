using TernarySim.Core;

namespace TernarySim.Machine;

/// <summary>
/// Latches nine request lines and offers the lowest enabled one to the CPU. The board has two of them: U9 with the lines 0 to 8 at base port 9, and
/// U24 with the lines 9 to 17 at base port 126. All lines are named by their number on the board; the words for the ports count from trit 0.
/// </summary>
public sealed class InterruptController : IPortDevice
{
    public const int Base = 9;

    /// <summary>Base port of U24.</summary>
    public const int SecondBase = 126;

    /// <summary>Lines of one chip.</summary>
    public const int Lines = 9;
    public const int TimerLine = 0;
    public const int KeyboardLine = 1;
    public const int DiskLine = 2;
    public const int MouseLine = 3;
    public const int HostLine = 4;
    public const int SerialLine = 5;
    public const int NetworkLine = 6;
    public const int CountersLine = 7;
    public const int PinsLine = 8;

    // 2026-12-26: from here on the lines of U24. 13 to 17 are free.
    public const int AlarmLine = 9;
    public const int BlocksLine = 10;
    public const int MathLine = 11;
    public const int WatchLine = 12;

    private const int AllLines = 511;

    /// <param name="first">The number of the first line: 0 for U9, 9 for U24.</param>
    internal InterruptController(int first = 0)
    {
        First = first;
    }

    /// <summary>The number of the first line.</summary>
    public int First { get; }

    /// <summary>Bit i is set while the line i of this chip is latched.</summary>
    public int Pending { get; private set; }

    /// <summary>Bit i is set while the line i of this chip is enabled.</summary>
    public int Enabled { get; private set; }

    /// <summary>Bit i is set while a level device holds the line i of this chip.</summary>
    public int Levels { get; private set; }

    /// <summary>+ on the IRQ wire: some enabled line is latched.</summary>
    public bool Irq => (Pending & Enabled) != 0;

    /// <summary>The winning line, or -1.</summary>
    public int CurrentLine
    {
        get
        {
            int active = Pending & Enabled;
            return active == 0 ? -1 : First + System.Numerics.BitOperations.TrailingZeroCount(active);
        }
    }

    /// <summary>The vector number offered with IRQ.</summary>
    public int Vector => -10 - CurrentLine;

    internal static bool Has(int port)
    {
        return Math.Abs(port - Base) <= 4 || Math.Abs(port - SecondBase) <= 4;
    }

    public void Pulse(int line)
    {
        Pending |= 1 << (line - First);
    }

    public void SetLevel(int line, bool asserted)
    {
        int bit = 1 << (line - First);
        if (asserted)
        {
            Levels |= bit;
            Pending |= bit;
        }
        else
        {
            Levels &= ~bit;
        }
    }

    /// <summary>The latch has seen that a device holds this line.</summary>
    internal bool IsLatched(int line)
    {
        return (Levels & (1 << (line - First))) != 0;
    }

    public int Read(int register)
    {
        return register switch
        {
            0 => T3.FromPlanes((uint)Pending, 0),
            1 => T3.FromPlanes((uint)Enabled, 0),
            2 => CurrentLine,
            _ => 0,
        };
    }

    public void Write(int register, int value)
    {
        T3.ToPlanes(value, out uint plus, out uint _);
        int lines = (int)plus & AllLines;
        if (register == 0)
        {
            Pending = (Pending & ~lines) | Levels;
        }
        else if (register == 1)
        {
            Enabled = lines;
        }
    }

    /// <summary>These lines, bit i for the line i of this chip, go back, latch and wire. The others stay: a key that was pressed in the meantime still asks.</summary>
    internal void GoBack(int lines, int pending, int enabled, int levels)
    {
        Pending = (Pending & ~lines) | (pending & lines);
        Enabled = enabled;
        Levels = (Levels & ~lines) | (levels & lines);
    }

    internal void Reset()
    {
        Pending = 0;
        Enabled = 0;
        Levels = 0;
    }

    internal void Save(BinaryWriter writer)
    {
        writer.Write(Pending);
        writer.Write(Enabled);
        writer.Write(Levels);
    }

    internal void Load(BinaryReader reader)
    {
        Pending = reader.ReadInt32() & AllLines;
        Enabled = reader.ReadInt32() & AllLines;
        Levels = reader.ReadInt32() & AllLines;
    }
}
