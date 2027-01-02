using TernarySim.Circuits;

namespace TernarySim.Hardware.Cpu;

/// <summary>Behaviour of one cache memory bank.</summary>
/// <param name="entries">243 or 729.</param>
public sealed class CacheSram(int entries) : IMacroBehavior
{
    private readonly int _half = entries / 2;

    /// <summary>The value of a tag tryte's top trit, which marks an entry in use.</summary>
    private const int InUse = 6561;

    private readonly short[] _data = new short[entries];
    private readonly short[] _tags = new short[entries];
    private int _shownRow = -1;
    private MacroPort _index = null!;
    private MacroPort _dataIn = null!;
    private MacroPort _tagIn = null!;
    private MacroPort _write = null!;
    private MacroPort _clear = null!;
    private MacroPort _dataOut = null!;
    private MacroPort _tagOut = null!;
    private MacroPort _look = null!;
    private MacroPort _drop = null!;

    /// <summary>Data trytes by row, row = index + half of the entries.</summary>
    public ReadOnlySpan<short> Data => _data;

    /// <summary>Tag trytes by row. The entry is in use when the top trit is +.</summary>
    public ReadOnlySpan<short> Tags => _tags;

    public void Bind(MacroPins pins)
    {
        _index = pins["INDEX"];
        _dataIn = pins["DATA_IN"];
        _tagIn = pins["TAG_IN"];
        _write = pins["WRITE"];
        _clear = pins["CLEAR"];
        _dataOut = pins["DATA"];
        _tagOut = pins["TAG"];
        _look = pins["LOOK"];
        _drop = pins["DROP"];
    }

    public void Evaluate()
    {
        int row = _index.Read() + _half;
        if (row != _shownRow)
        {
            _shownRow = row;
            _dataOut.Drive(_data[row]);
            _tagOut.Drive(_tags[row]);
        }
    }

    public void ClockEdge()
    {
        if (_clear.Read() > 0)
        {
            Clear();
            return;
        }
        if (_write.Read() > 0)
        {
            int row = _index.Read() + _half;
            _data[row] = (short)_dataIn.Read();
            _tags[row] = (short)_tagIn.Read();
            _shownRow = -1;
        }
        if (_drop.Read() > 0)
        {
            int row = _look.Read() + _half;
            if (_tags[row] > InUse / 2)
            {
                _tags[row] -= InUse;
            }
            _shownRow = -1;
        }
    }

    /// <summary>Fetches the data of every entry in use again, after memory was changed by someone else.</summary>
    /// <param name="read">Gets the row, counted from the middle, and the eight tag trits.</param>
    internal void Refresh(Func<int, int, int> read)
    {
        for (int i = 0; i < _tags.Length; i++)
        {
            if (_tags[i] > InUse / 2)
            {
                _data[i] = (short)read(i - _half, _tags[i] - InUse);
            }
        }
        _shownRow = -1;
    }

    /// <summary>Takes over the contents of the same bank in another circuit.</summary>
    internal void CopyFrom(CacheSram other)
    {
        other._data.CopyTo(_data, 0);
        other._tags.CopyTo(_tags, 0);
        _shownRow = -1;
    }

    /// <summary>Puts one tryte into an entry, without the circuit.</summary>
    /// <param name="row">Counted from the middle: -121 to 121, or -364 to 364 in the large cache.</param>
    /// <param name="tag">The eight tag trits.</param>
    /// <param name="data">The tryte.</param>
    internal void Put(int row, int tag, int data)
    {
        _data[row + _half] = (short)data;
        _tags[row + _half] = (short)(tag + InUse);
        _shownRow = -1;
    }

    public void Clear()
    {
        for (int i = 0; i < _tags.Length; i++)
        {
            if (_tags[i] > InUse / 2)
            {
                _tags[i] -= InUse;
            }
        }
        _shownRow = -1;
    }
}

/// <summary>Behaviour of the second copy of the tags of one bank, which the bus listener reads.</summary>
/// <param name="entries">243 or 729.</param>
public sealed class CacheTagCopy(int entries) : IMacroBehavior
{
    private const int InUse = 6561;

    private readonly int _half = entries / 2;
    private readonly short[] _tags = new short[entries];
    private int _shownRow = -1;
    private MacroPort _index = null!;
    private MacroPort _tagIn = null!;
    private MacroPort _write = null!;
    private MacroPort _clear = null!;
    private MacroPort _look = null!;
    private MacroPort _drop = null!;
    private MacroPort _tagOut = null!;

    /// <summary>Tag trytes by row, as in <see cref="CacheSram.Tags"/>.</summary>
    public ReadOnlySpan<short> Tags => _tags;

    public void Bind(MacroPins pins)
    {
        _index = pins["INDEX"];
        _tagIn = pins["TAG_IN"];
        _write = pins["WRITE"];
        _clear = pins["CLEAR"];
        _look = pins["LOOK"];
        _drop = pins["DROP"];
        _tagOut = pins["TAG"];
    }

    public void Evaluate()
    {
        int row = _look.Read() + _half;
        if (row != _shownRow)
        {
            _shownRow = row;
            _tagOut.Drive(_tags[row]);
        }
    }

    public void ClockEdge()
    {
        if (_clear.Read() > 0)
        {
            for (int i = 0; i < _tags.Length; i++)
            {
                Leave(i);
            }
            _shownRow = -1;
            return;
        }
        if (_write.Read() > 0)
        {
            _tags[_index.Read() + _half] = (short)_tagIn.Read();
            _shownRow = -1;
        }
        if (_drop.Read() > 0)
        {
            Leave(_look.Read() + _half);
            _shownRow = -1;
        }
    }

    /// <summary>After the contents of the cache memory were changed without the circuit.</summary>
    internal void CopyFrom(CacheSram bank)
    {
        bank.Tags.CopyTo(_tags);
        _shownRow = -1;
    }

    private void Leave(int row)
    {
        if (_tags[row] > InUse / 2)
        {
            _tags[row] -= InUse;
        }
    }
}
