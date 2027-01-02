using System.Runtime.CompilerServices;

namespace TernarySim.Machine;

/// <summary>
/// Which trytes one cache holds: 729 of them, each in the place given by the low six trits of its address (trit 0 picks
/// the bank, trits 1 to 5 the entry), or 2187 with trits 1 to 6 for the entry in the large cache. The hardware compares tags. Here a flag per address answers the frequent question
/// "is it there", and the list of what is cached is only needed when something is replaced.
/// </summary>
internal sealed unsafe class CacheModel
{
    private const int SmallPlaces = 729;
    private const int LargePlaces = 2187;

    /// <summary>Addresses with a trit other than 0 in 17..14 are never in the small cache. The large one serves those with + in trit 14 as well.</summary>
    private const int Lowest = -2391484;
    private const int Span = 4782969;

    /// <summary>The last row serves nobody, because the row after it, which the hardware works out in any case, is upper RAM. Until 2026-12-26 this was Span - 2.</summary>
    private const int SmallUsable = Span - 3;
    private const int LargeUsable = (2 * Span) - 3;

    // 2026-12-26: longer than Span, because code in the upper RAM asks for its flags too. In the small cache they are always 0.
    private readonly byte[] _present = GC.AllocateArray<byte>(MemorySystem.TrackedMin + MemorySystem.TrackedSize - Lowest + 4, pinned: true);

    /// <summary>1 + the cached address, counted from <see cref="Lowest"/>. 0 is an empty place.</summary>
    private int[] _held = new int[SmallPlaces];

    private uint _usable = SmallUsable;

    /// <summary>Three times as many entries, and the upper RAM. A cache of another size begins empty.</summary>
    public bool IsLarge
    {
        get => _held.Length == LargePlaces;
        set
        {
            if (value != IsLarge)
            {
                Clear();
                _held = new int[value ? LargePlaces : SmallPlaces];
                _usable = value ? (uint)LargeUsable : SmallUsable;
            }
        }
    }

    /// <summary>The flag of address 0. Valid for every address the decode table covers, and then 3 trytes are cached when <see cref="Three"/> is set.</summary>
    public byte* Flags => (byte*)System.Runtime.InteropServices.Marshal.UnsafeAddrOfPinnedArrayElement(_present, 0) - Lowest;

    /// <summary>The flags of three trytes in a row, read as one number.</summary>
    public const uint Three = 0x010101;

    /// <summary>All of 1, 2 or 3 trytes from this address on are cached.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Holds(int address, int length)
    {
        uint line = (uint)(address - Lowest);
        if (line >= _usable)
        {
            return false;
        }
        uint wanted = Three >> (8 * (3 - length));
        return (Unsafe.ReadUnaligned<uint>(ref _present[line]) & wanted) == wanted;
    }

    /// <summary>It keeps what a transaction at this address brings. False: the address goes past the cache.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Serves(int address)
    {
        return (uint)(address - Lowest) < _usable;
    }

    /// <summary>Stores the three trytes that one bus transaction brings.</summary>
    public void Fill(int address)
    {
        uint line = (uint)(address - Lowest);
        if (line >= _usable)
        {
            return;
        }
        uint places = (uint)_held.Length;
        uint place = PlaceOf(line);
        for (int i = 0; i < 3; i++)
        {
            ref int held = ref _held[place];
            if (held != 0)
            {
                _present[held - 1] = 0;
            }
            _present[line] = 1;
            line++;
            held = (int)line;
            place = place == places - 1 ? 0 : place + 1;
        }
    }

    /// <summary>Somebody else has written these trytes: what is cached of them leaves. Another address in the same place stays.</summary>
    public void Drop(int address, int size)
    {
        if (!Serves(address))
        {
            return;
        }
        for (int i = 0; i < size; i++)
        {
            uint line = (uint)(address + i - Lowest);
            if (_present[line] != 0)
            {
                _present[line] = 0;
                _held[PlaceOf(line)] = 0;
            }
        }
    }

    /// <summary>What <see cref="Fill"/> would push out for this address, for <see cref="Undo"/>.</summary>
    public (int First, int Second, int Third) Before(int address)
    {
        uint line = (uint)(address - Lowest);
        return line >= _usable ? default : (_held[PlaceOf(line)], _held[PlaceOf(line + 1)], _held[PlaceOf(line + 2)]);
    }

    /// <summary>Takes back the last <see cref="Fill"/>.</summary>
    public void Undo(int address, (int First, int Second, int Third) before)
    {
        uint line = (uint)(address - Lowest);
        if (line >= _usable)
        {
            return;
        }
        ReadOnlySpan<int> old = [before.First, before.Second, before.Third];
        for (int i = 0; i < 3; i++)
        {
            _present[line + i] = 0;
        }
        for (int i = 0; i < 3; i++)
        {
            _held[PlaceOf(line + (uint)i)] = old[i];
            if (old[i] != 0)
            {
                _present[old[i] - 1] = 1;
            }
        }
    }

    /// <summary>The addresses of the trytes it holds now.</summary>
    public IEnumerable<int> Addresses()
    {
        return _held.Where((int held) => held != 0).Select((int held) => held - 1 + Lowest);
    }

    /// <summary>Holds exactly these trytes, which <see cref="Addresses"/> of another model gave.</summary>
    public void Load(IEnumerable<int> addresses)
    {
        Clear();
        foreach (int address in addresses)
        {
            int line = address - Lowest;
            _present[line] = 1;
            _held[PlaceOf((uint)line)] = line + 1;
        }
    }

    /// <summary>Written as two divisions by a constant, which are multiplications for the machine.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private uint PlaceOf(uint line)
    {
        return IsLarge ? line % LargePlaces : line % SmallPlaces;
    }

    public void Clear()
    {
        foreach (int held in _held)
        {
            if (held != 0)
            {
                _present[held - 1] = 0;
            }
        }
        Array.Clear(_held);
    }
}
