using TernarySim.Core;

namespace TernarySim.Machine;

/// <summary>
/// A chip that can take the place of the processor on the bus. The engine asks <see cref="CyclesUntilHold"/> when it wants the bus, and calls
/// <see cref="Grant"/> as soon as no transaction of the processor is under way. See "Sharing the bus" in docs/spec/02-machine.md.
/// </summary>
internal interface IBusMaster
{
    /// <summary>It has the bus, asks for it, or will ask.</summary>
    bool IsBusy { get; }

    bool Wants { get; }

    bool Owns { get; }

    /// <summary>
    /// Cycles until the chip asks for the bus, if the processor has it all the time. 0 or less when it does already: it began that many cycles ago.
    /// long.MaxValue when it will not ask.
    /// </summary>
    long CyclesUntilHold { get; }

    /// <summary>The chip takes the wires. Returns the cycles until it gives them back.</summary>
    long Grant();

    /// <summary>How long the present burst goes on. Only while the chip owns the bus.</summary>
    long CyclesUntilRelease();

    /// <summary>How long its next burst will take. Only looks.</summary>
    long LoanLength { get; }

    /// <param name="cycles">Clock cycles that have passed.</param>
    /// <param name="lent">The processor did not have the bus. Then no pause goes on.</param>
    void Advance(long cycles, bool lent);
}

/// <summary>The trytes of one transaction, lane 0 lowest.</summary>
internal static class BusMove
{
    /// <summary>Moves in a burst, and cycles between two bursts.</summary>
    public const int Burst = 27;

    /// <summary>The counter of moves and of cycles in the pause runs from -13 to 13.</summary>
    public const int HalfBurst = 13;

    public const long Lane1 = T3.TryteMod;
    public const long Lane2 = (long)T3.TryteMod * T3.TryteMod;

    public static long Load(MemorySystem memory, int address, int size)
    {
        memory.Moves?.Invoke(address, size, 1, memory.CyclesLeft);
        return memory.ReadTryte(address)
            + (size > 1 ? memory.ReadTryte(address + 1) * Lane1 : 0)
            + (size > 2 ? memory.ReadTryte(address + 2) * Lane2 : 0);
    }

    public static void Store(MemorySystem memory, int address, long value, int size)
    {
        memory.BlockWriting?.Invoke(address, size);
        memory.Moves?.Invoke(address, size, -1, memory.CyclesLeft);
        for (int i = 0; i < size; i++)
        {
            int tryte = T3.Wrap9(value);
            memory.WriteTryte(address + i, tryte);
            value = (value - tryte) / Lane1;
        }
        memory.ChangedByChip?.Invoke(address, size);
    }

    /// <summary>Three trytes from a buffer. Behind its end there is 0.</summary>
    public static long Join(ReadOnlySpan<short> buffer, int place)
    {
        long value = 0;
        for (int i = 2; i >= 0; i--)
        {
            value = (value * T3.TryteMod) + (place + i < buffer.Length ? buffer[place + i] : 0);
        }
        return value;
    }

    public static void Split(long value, Span<short> buffer, int place)
    {
        for (int i = 0; i < 3 && place + i < buffer.Length; i++)
        {
            int tryte = T3.Wrap9(value);
            buffer[place + i] = (short)tryte;
            value = (value - tryte) / Lane1;
        }
    }
}

/// <summary>The part of the chips U12 and U16 that borrows the bus, one transaction per move. The gates of it are in BusMasterChip.cs.</summary>
internal abstract class BurstMaster : IBusMaster
{
    private readonly Func<int> _waits;

    // Cycles since the bus was asked for, and cycles of a transaction that is under way.
    private long _waited;
    private int _spent;

    protected BurstMaster(Func<int> waits)
    {
        _waits = waits;
    }

    public abstract bool IsBusy { get; }

    public bool Wants { get; private set; }

    public bool Owns { get; private set; }

    /// <summary>-13 to 13: moves of this burst, or cycles of the pause after it.</summary>
    public int Beat { get; private set; } = -BusMove.HalfBurst;

    public long CyclesUntilHold
    {
        get
        {
            if (!IsBusy || WillEnd || NeverAsks)
            {
                return long.MaxValue;
            }
            return Wants ? -_waited : BusMove.HalfBurst + 1 - Beat + ((long)BusMove.Burst * MorePauses);
        }
    }

    /// <summary>The next cycle is one in which the chip decides how to go on.</summary>
    protected virtual bool HasToDecide => false;

    /// <summary>That decision will be the end.</summary>
    protected virtual bool WillEnd => false;

    /// <summary>The work goes on without the bus.</summary>
    protected virtual bool NeverAsks => false;

    /// <summary>The bus stays here when a burst is over, and the next one follows with the next cycle.</summary>
    protected virtual bool GoesOn => false;

    /// <summary>A burst begins: in the next cycle when the bus was just granted, and also when the last one was not the end.</summary>
    /// <param name="left">Cycles that pass after this moment, in the time that is just passing.</param>
    protected virtual void BeginBurst(long left)
    {
    }

    /// <summary>Pauses that follow the present one before the chip asks.</summary>
    protected virtual int MorePauses => 0;

    protected abstract int MovesLeft { get; }

    /// <summary>The work has ended with the very last cycle that has passed. Who writes to the chip in that cycle still finds it busy.</summary>
    public bool HasJustEnded { get; private set; }

    public void Advance(long cycles, bool lent)
    {
        HasJustEnded &= cycles <= 0;
        while (cycles > 0 && IsBusy)
        {
            if (HasToDecide)
            {
                Decide();
                cycles--;
                HasJustEnded = cycles == 0 && !IsBusy;
                if (!Wants && !lent)
                {
                    Rest(1);
                }
            }
            else if (!Wants)
            {
                if (lent)
                {
                    return;
                }
                long pause = Math.Min(cycles, BusMove.HalfBurst + 1 - Beat);
                cycles -= pause;
                Rest((int)pause);
            }
            else if (!Owns)
            {
                _waited += cycles;
                return;
            }
            else
            {
                int needs = 1 + _waits() - _spent;
                if (cycles < needs)
                {
                    _spent += (int)cycles;
                    return;
                }
                cycles -= needs;
                _spent = 0;
                bool isLast = MovesLeft == 1;
                Beat = Beat == BusMove.HalfBurst ? -BusMove.HalfBurst : Beat + 1;
                if (isLast || Beat == -BusMove.HalfBurst)
                {
                    if (GoesOn)
                    {
                        BeginBurst(cycles);
                    }
                    else
                    {
                        Wants = false;
                        Owns = false;
                    }
                }
                Move(cycles);
                Changed();
            }
        }
    }

    public long Grant()
    {
        Owns = true;
        _waited = 0;
        BeginBurst(0);
        Changed();
        return CyclesUntilRelease();
    }

    public long LoanLength => (long)Math.Min(Wants ? BusMove.HalfBurst + 1 - Beat : BusMove.Burst, MovesLeft) * (1 + _waits());

    public long CyclesUntilRelease()
    {
        return ((long)Math.Min(BusMove.HalfBurst + 1 - Beat, MovesLeft) * (1 + _waits())) - _spent;
    }

    /// <summary>A transaction that is under way begins again.</summary>
    protected void SetTurn(bool wants, bool owns, int beat)
    {
        Wants = wants;
        Owns = owns;
        Beat = beat;
        _waited = 0;
        _spent = 0;
        HasJustEnded = false;
    }

    /// <summary>The end of a transaction. The turn has already gone on.</summary>
    /// <param name="left">Cycles that pass after it, in the time that is just passing.</param>
    protected abstract void Move(long left);

    protected virtual void Decide()
    {
    }

    /// <summary>A pause is over.</summary>
    /// <returns>True when the chip asks for the bus now, false when another pause follows.</returns>
    protected virtual bool EndPause()
    {
        return true;
    }

    /// <summary>Something that belongs to the state of the chip is different now.</summary>
    protected abstract void Changed();

    private void Rest(int cycles)
    {
        Beat += cycles;
        if (Beat > BusMove.HalfBurst)
        {
            Beat = -BusMove.HalfBurst;
            Wants = EndPause();
            _waited = 0;
        }
        Changed();
    }
}
