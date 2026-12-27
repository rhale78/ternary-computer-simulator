using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Machine;

/// <summary>
/// One <see cref="Decoded"/> per address, filled the first time an instruction runs and cleared when its trytes
/// change. Writes find out cheaply through <see cref="MemorySystem.CodePages"/>.
///
/// The table begins without the upper RAM, which would make it nearly three times as large. The first instruction that
/// runs up there calls <see cref="Reach"/>.
/// </summary>
internal sealed unsafe class DecodeTable
{
    private readonly MemorySystem _memory;
    private Decoded[] _entries = [];

    public DecodeTable(MemorySystem memory)
    {
        _memory = memory;
        Allocate(MemorySystem.TrackedBelow);
        memory.CodeWritten += Forget;
        memory.CodeReplaced += ForgetAll;
    }

    /// <summary>The entry of address <see cref="MemorySystem.TrackedMin"/>.</summary>
    public Decoded* First { get; private set; }

    /// <summary>How many addresses it covers. The entry behind them stands for all others.</summary>
    public int Size { get; private set; }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public bool Covers(int address)
    {
        // Two questions, because the first needs no register of the inner loop, and nearly every jump ends there.
        uint place = (uint)(address - MemorySystem.TrackedMin);
        return place < MemorySystem.TrackedBelow || place < (uint)Size;
    }

    /// <summary>Makes the table larger when this address is upper RAM that it does not cover yet. Pointers into the old one are void then.</summary>
    public void Reach(int address)
    {
        if (MustGrow(address))
        {
            ForgetAll();
            Allocate(MemorySystem.TrackedSize);
        }
    }

    public bool MustGrow(int address)
    {
        return Size != MemorySystem.TrackedSize && _memory.HasUpper && address is >= MemorySystem.UpperMin and <= MemorySystem.UpperMax;
    }

    private void Allocate(int size)
    {
        _entries = GC.AllocateArray<Decoded>(size + 1, pinned: true);
        First = (Decoded*)System.Runtime.InteropServices.Marshal.UnsafeAddrOfPinnedArrayElement(_entries, 0);
        First[size].Handler = Handler.Outside;
        Size = size;
    }

    public Decoded* At(int address)
    {
        return First + (address - MemorySystem.TrackedMin);
    }

    public Instruction Read(int address)
    {
        return Instruction.Decode(
            (short)_memory.ReadTryte(address),
            (short)_memory.ReadTryte(address + 1),
            (short)_memory.ReadTryte(address + 2));
    }

    public void Fill(int address)
    {
        Instruction instruction = Read(address);
        Handler handler = HandlerTable.For(instruction);
        int value = instruction.Imm;
        switch (handler)
        {
            case Handler.Jmp:
            case Handler.JmpLt:
            case Handler.JmpEq:
            case Handler.JmpGt:
            case Handler.JmpGe:
            case Handler.JmpNe:
            case Handler.JmpLe:
            case Handler.JmpCs:
            case Handler.JmpCc:
            case Handler.Call:
            case Handler.CallIf:
            case Handler.Djnz:
                value = T3.Wrap18((long)address + instruction.Length + value);
                break;
            case Handler.Br3:
                value = (instruction.ImmLow & 0xFFFF) | (instruction.ImmHigh << 16);
                break;
        }
        *At(address) = new Decoded
        {
            Handler = handler,
            Rd = (byte)(instruction.Rd + 4),
            Rs = (byte)(instruction.Rs + 4),
            Length = (byte)instruction.Length,
            Value = value,
        };
        // A word store tests only the page of its first tryte, so the address before the instruction counts too.
        int first = address - 1 - MemorySystem.TrackedMin;
        int last = address + instruction.Length - 1 - MemorySystem.TrackedMin;
        _memory.CodePages[Math.Max(first, 0) >> MemorySystem.PageShift] = 1;
        _memory.CodePages[Math.Min(last, Size - 1) >> MemorySystem.PageShift] = 1;
    }

    private void Forget(int address)
    {
        // Instructions are at most three trytes long. Every mapped address is far from the ends of the table.
        Decoded* entry = At(address);
        entry[0].Handler = Handler.Decode;
        entry[-1].Handler = Handler.Decode;
        entry[-2].Handler = Handler.Decode;
    }

    private void ForgetAll()
    {
        byte[] pages = _memory.CodePages;
        for (int page = 0; page < pages.Length; page++)
        {
            if (pages[page] != 0)
            {
                _entries.AsSpan(page << MemorySystem.PageShift, 1 << MemorySystem.PageShift).Clear();
                pages[page] = 0;
            }
        }
    }
}
