namespace TernarySim.Toolchain.C;

/// <summary>What #pragma bounds said, by the number of the token that follows it.</summary>
internal sealed class BoundsPragmas
{
    private readonly List<(int From, bool Off)> _switches = [];
    private readonly List<(int From, Token At)> _functions = [];

    public bool IsOff { get; private set; }

    /// <summary>Stretches of lines that were switched off.</summary>
    public int Stretches { get; private set; }

    /// <summary>Returns false when the words behind #pragma bounds are no order.</summary>
    public bool Read(List<Token> rest, int next)
    {
        switch (string.Join(' ', rest.Skip(1).Select(token => token.Text)))
        {
            case "on":
                Switch(false, next);
                return true;
            case "off":
                Stretches += IsOff ? 0 : 1;
                Switch(true, next);
                return true;
            case "off function":
                _functions.Add((next, rest[0]));
                return true;
            default:
                return false;
        }
    }

    public void Switch(bool off, int next)
    {
        if (off != IsOff)
        {
            IsOff = off;
            _switches.Add((next, off));
        }
    }

    public bool IsOffAt(int token)
    {
        int low = 0;
        int high = _switches.Count;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (_switches[middle].From <= token)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }
        return low > 0 && _switches[low - 1].Off;
    }

    /// <summary>A function body begins at this token: was there an "off function" in front of it? Each one counts for one function.</summary>
    public bool TakeFunction(int token)
    {
        return _functions.RemoveAll(item => item.From <= token) > 0;
    }

    /// <summary>The orders for a function that no function followed.</summary>
    public IEnumerable<Token> Unused => _functions.Select(item => item.At);
}
