using System.Runtime.CompilerServices;
using TernarySim.Core;

namespace TernarySim.Machine;

/// <summary>
/// RAM, upper RAM, ROM and VRAM behind one signed 18-trit address. Engines and devices write through the methods here,
/// so that instructions the fast engine has already decoded are forgotten when their trytes change.
/// Code that changes the arrays directly must call <see cref="ArraysChanged"/> afterwards.
/// </summary>
public sealed class MemorySystem
{
    public const int RamMax = 797161;
    public const int RamSize = 1594323;
    public const int RomCentre = -1594323;
    public const int RomMax = 9841;
    public const int RomSize = 19683;
    public const int VramCentre = 1594323;
    public const int VramMax = 88573;
    public const int VramSize = 177147;

    /// <summary>The upper RAM: trit 14 is +, and the caches do not keep it.</summary>
    public const int UpperCentre = 4782969;
    public const int UpperMin = UpperCentre - 2391484;
    public const int UpperMax = UpperCentre + 2391484;
    public const int UpperSize = 4782969;

    // The pages that hold decoded instructions are tracked over one straight range that covers every region
    // plus a margin, so that a short jump can never leave it. RAM starts on a page border.
    internal const int PageShift = 6;
    internal const int TrackedMin = -RamMax - (12930 << PageShift);

    /// <summary>Everything but the upper RAM. The table of decoded instructions is this large until code runs up there.</summary>
    internal const int TrackedBelow = 52032 << PageShift;

    // 2026-12-26: was 52032 pages, before there was memory above the VRAM.
    internal const int TrackedSize = 138000 << PageShift;

    // Snapshots, copies and clearing look only at the pieces of the upper RAM that were ever written, and most of it never is.
    internal const int UpperPieces = 2187;
    internal const int PieceSize = UpperSize / UpperPieces;

    private readonly short[] _upper;
    private readonly byte[] _written = new byte[UpperPieces];

    public MemorySystem(bool upperRam = true)
    {
        _upper = upperRam ? GC.AllocateArray<short>(UpperSize, pinned: true) : [];
    }

    /// <summary>One flag per 64 addresses: 1 when an instruction was decoded that a write there could change.</summary>
    internal byte[] CodePages { get; } = GC.AllocateArray<byte>(TrackedSize >> PageShift, pinned: true);

    /// <summary>Called with an address that was written and lies in a flagged page.</summary>
    internal Action<int>? CodeWritten { get; set; }

    /// <summary>Called when everything decoded so far may be stale.</summary>
    internal Action? CodeReplaced { get; set; }

    /// <summary>Called with address and length before a device writes a block, so the undo log can keep the old content.</summary>
    internal Action<int, int>? BlockWriting { get; set; }

    /// <summary>One of the chips that can lead the bus has written these 1 to 3 trytes. The caches of the processor drop them.</summary>
    internal Action<int, int>? ChangedByChip { get; set; }

    /// <summary>One of the chips that can lead the bus moves something: address, trytes, + read or - write, and <see cref="CyclesLeft"/>.</summary>
    internal Action<int, int, int, long>? Moves { get; set; }

    /// <summary>What such a chip says before it moves: how much of the time that is just passing comes after the move.</summary>
    internal long CyclesLeft { get; set; } = OnlyLooks;

    /// <summary>In <see cref="CyclesLeft"/>: nothing moves, the chip only works out how long it will take.</summary>
    internal const long OnlyLooks = -1;

    /// <summary>Index = address + RamMax.</summary>
    public short[] Ram { get; } = GC.AllocateArray<short>(RamSize, pinned: true);

    /// <summary>Index = address - RomCentre + 9841.</summary>
    public short[] Rom { get; } = GC.AllocateArray<short>(RomSize, pinned: true);

    /// <summary>Index = address - VramCentre + 88573.</summary>
    public short[] Vram { get; } = GC.AllocateArray<short>(VramSize, pinned: true);

    /// <summary>Index = address - UpperMin. Empty on a machine without upper RAM. Written only through the methods here.</summary>
    public ReadOnlySpan<short> Upper => _upper;

    public bool HasUpper => _upper.Length > 0;

    public int ReadTryte(int address)
    {
        uint ram = (uint)(address + RamMax);
        if (ram < RamSize)
        {
            return Ram[ram];
        }
        uint vram = (uint)(address - VramCentre + VramMax);
        if (vram < VramSize)
        {
            return Vram[vram];
        }
        uint upper = (uint)(address - UpperMin);
        if (upper < (uint)_upper.Length)
        {
            return _upper[upper];
        }
        uint rom = (uint)(address - RomCentre + RomMax);
        if (rom < RomSize)
        {
            return Rom[rom];
        }
        return IsWord(address) ? 0 : ReadTryte(T3.Wrap18(address));
    }

    /// <summary>False where a write is ignored: ROM and addresses without memory.</summary>
    internal bool Keeps(int address)
    {
        address = T3.Wrap18(address);
        return Math.Abs(address) <= RamMax || Math.Abs(address - VramCentre) <= VramMax || (uint)(address - UpperMin) < (uint)_upper.Length;
    }

    public int ReadWord(int address)
    {
        uint upper = (uint)(address - UpperMin);
        if (upper < (uint)_upper.Length && upper + 1 < (uint)_upper.Length)
        {
            return _upper[upper] + (_upper[upper + 1] * T3.TryteMod);
        }
        return ReadTryte(address) + (ReadTryte(address + 1) * T3.TryteMod);
    }

    /// <summary>Stores the low tryte of the value.</summary>
    public void WriteTryte(int address, int value)
    {
        short tryte = (short)(value is >= -T3.TryteMax and <= T3.TryteMax ? value : T3.Wrap9(value));
        uint ram = (uint)(address + RamMax);
        uint vram = (uint)(address - VramCentre + VramMax);
        if (ram < RamSize)
        {
            Ram[ram] = tryte;
        }
        else if (vram < VramSize)
        {
            Vram[vram] = tryte;
        }
        else if ((uint)(address - UpperMin) < (uint)_upper.Length)
        {
            uint upper = (uint)(address - UpperMin);
            _upper[upper] = tryte;
            _written[upper / PieceSize] = 1;
        }
        else
        {
            if (!IsWord(address))
            {
                WriteTryte(T3.Wrap18(address), tryte);
            }
            return;
        }
        if (CodePages[(address - TrackedMin) >> PageShift] != 0)
        {
            CodeWritten?.Invoke(address);
        }
    }

    public void WriteWord(int address, int value)
    {
        int high = T3.Hi(value);
        WriteTryte(address, value - (high * T3.TryteMod));
        WriteTryte(address + 1, high);
    }

    /// <summary>Copies trytes in, as a device or a program loader does. Any region but ROM.</summary>
    public void WriteBlock(int address, ReadOnlySpan<short> source)
    {
        BlockWriting?.Invoke(address, source.Length);
        for (int i = 0; i < source.Length; i++)
        {
            WriteTryte(address + i, source[i]);
        }
    }

    public void ReadBlock(int address, Span<short> destination)
    {
        long start = (long)address + RamMax;
        if (start >= 0 && start + destination.Length <= RamSize)
        {
            Ram.AsSpan((int)start, destination.Length).CopyTo(destination);
            return;
        }
        // The screen is read for every frame, and a fine picture has 104,976 trytes.
        start = (long)address - VramCentre + VramMax;
        if (start >= 0 && start + destination.Length <= VramSize)
        {
            Vram.AsSpan((int)start, destination.Length).CopyTo(destination);
            return;
        }
        start = (long)address - UpperMin;
        if (start >= 0 && start + destination.Length <= _upper.Length)
        {
            _upper.AsSpan((int)start, destination.Length).CopyTo(destination);
            return;
        }
        for (int i = 0; i < destination.Length; i++)
        {
            destination[i] = (short)ReadTryte(address + i);
        }
    }

    /// <summary>Reads a string of one code point per tryte that ends with 0.</summary>
    public string ReadText(int address, int limit = 729)
    {
        System.Text.StringBuilder text = new();
        for (int i = 0; i < limit; i++)
        {
            int c = ReadTryte(address + i);
            if (c <= 0)
            {
                break;
            }
            text.Append((char)c);
        }
        return text.ToString();
    }

    /// <summary>Fills ROM from the start; the rest becomes 0.</summary>
    public void LoadRom(ReadOnlySpan<short> image)
    {
        if (image.Length > RomSize)
        {
            throw new ArgumentException($"A ROM image holds at most {RomSize} trytes, not {image.Length}.", nameof(image));
        }
        Rom.AsSpan().Clear();
        image.CopyTo(Rom);
        ArraysChanged();
    }

    /// <summary>The upper RAM as after power on.</summary>
    public void ClearUpper()
    {
        for (int piece = 0; piece < UpperPieces; piece++)
        {
            if (_written[piece] != 0)
            {
                _upper.AsSpan(piece * PieceSize, PieceSize).Clear();
                _written[piece] = 0;
            }
        }
        ArraysChanged();
    }

    /// <summary>The pieces of the upper RAM that hold anything but 0, in order.</summary>
    internal IEnumerable<int> UsedPieces()
    {
        for (int piece = 0; piece < UpperPieces; piece++)
        {
            if (_written[piece] != 0 && ReadPiece(piece).ContainsAnyExcept((short)0))
            {
                yield return piece;
            }
        }
    }

    internal ReadOnlySpan<short> ReadPiece(int piece)
    {
        return _upper.AsSpan(piece * PieceSize, PieceSize);
    }

    /// <summary>The place of a piece, for a caller that fills it and calls <see cref="ArraysChanged"/> at the end.</summary>
    internal Span<short> WritePiece(int piece)
    {
        _written[piece] = 1;
        return _upper.AsSpan(piece * PieceSize, PieceSize);
    }

    /// <summary>Forgets every decoded instruction. Needed after changing Ram, Rom or Vram directly.</summary>
    public void ArraysChanged()
    {
        CodeReplaced?.Invoke();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsWord(int address)
    {
        return address is >= -T3.WordMax and <= T3.WordMax;
    }
}
