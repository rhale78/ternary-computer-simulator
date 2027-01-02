using TernarySim.Circuits;
using TernarySim.Core;

namespace TernarySim.Hardware.Cpu;

/// <summary>Behaviour of one group of the large page guard: 27 rows of memory cells, each with a right, a tag and a frame.</summary>
public sealed class GuardSram : IMacroBehavior
{
    public const int Rows = 27;

    private const int Empty = -1;

    private readonly int[] _entries = Enumerable.Repeat(Empty, Rows).ToArray();
    private readonly int[] _frames = new int[Rows];
    private int _shownRow = -1;
    private MacroPort _index = null!;
    private MacroPort _newIndex = null!;
    private MacroPort _entryIn = null!;
    private MacroPort _frameIn = null!;
    private MacroPort _write = null!;
    private MacroPort _clear = null!;
    private MacroPort _entryOut = null!;
    private MacroPort _frameOut = null!;

    public void Bind(MacroPins pins)
    {
        _index = pins["INDEX"];
        _newIndex = pins["NEW_INDEX"];
        _entryIn = pins["NEW_ENTRY"];
        _frameIn = pins["NEW_FRAME"];
        _write = pins["WRITE"];
        _clear = pins["CLEAR"];
        _entryOut = pins["ENTRY"];
        _frameOut = pins["FRAME"];
    }

    public void Evaluate()
    {
        int row = _index.Read() + (Rows / 2);
        if (row != _shownRow)
        {
            _shownRow = row;
            _entryOut.Drive(_entries[row]);
            _frameOut.Drive(_frames[row]);
        }
    }

    public void ClockEdge()
    {
        if (_clear.Read() > 0)
        {
            // The line that stores goes up for the lowest trit of every row, and - comes in. The tags stay.
            for (int i = 0; i < Rows; i++)
            {
                _entries[i] += -1 - T3.GetTrit(_entries[i], 0);
            }
            _shownRow = -1;
        }
        else if (_write.Read() > 0)
        {
            int row = _newIndex.Read() + (Rows / 2);
            _entries[row] = _entryIn.Read();
            _frames[row] = _frameIn.Read();
            _shownRow = -1;
        }
    }

    /// <summary>What stands in a row: the right, and above it the tag.</summary>
    internal (int Entry, int Frame) this[int row]
    {
        get => (_entries[row], _frames[row]);
        set
        {
            (_entries[row], _frames[row]) = value;
            _shownRow = -1;
        }
    }

    internal void CopyFrom(GuardSram other)
    {
        other._entries.CopyTo(_entries, 0);
        other._frames.CopyTo(_frames, 0);
        _shownRow = -1;
    }
}
