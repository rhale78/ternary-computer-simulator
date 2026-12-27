using TernarySim.Core;

namespace TernarySim.Machine;

/// <summary>
/// A chip that can take the place of the processor on the bus. The engine asks <see cref="CyclesUntilHold"/> when it has to stop fetching, and calls
/// <see cref="Grant"/> when the pipeline is empty. See "Sharing the bus" in docs/spec/02-machine.md.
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
        return memory.ReadTryte(address)
            + (size > 1 ? memory.ReadTryte(address + 1) * Lane1 : 0)
            + (size > 2 ? memory.ReadTryte(address + 2) * Lane2 : 0);
    }

    public static void Store(MemorySystem memory, int address, long value, int size)
    {
        memory.BlockWriting?.Invoke(address, size);
        for (int i = 0; i < size; i++)
        {
            int tryte = T3.Wrap9(value);
            memory.WriteTryte(address + i, tryte);
            value = (value - tryte) / Lane1;
        }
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

    /// <summary>Pauses that follow the present one before the chip asks.</summary>
    protected virtual int MorePauses => 0;

    protected abstract int MovesLeft { get; }

    public void Advance(long cycles, bool lent)
    {
        while (cycles > 0 && IsBusy)
        {
            if (HasToDecide)
            {
                Decide();
                cycles--;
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
                    Wants = false;
                    Owns = false;
                }
                Move();
                Changed();
            }
        }
    }

    public long Grant()
    {
        Owns = true;
        _waited = 0;
        Changed();
        return CyclesUntilRelease();
    }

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
    }

    /// <summary>The end of a transaction. The turn has already gone on.</summary>
    protected abstract void Move();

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
