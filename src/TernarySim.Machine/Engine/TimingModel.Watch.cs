namespace TernarySim.Machine;

/// <summary>
/// What the bus watcher U26 has to know: each transaction with its cycles, and when each instruction finishes. Only while the chip runs. Then every
/// instruction is charged with the full calculation, because the shortcuts do not know when a transaction begins.
/// </summary>
internal sealed unsafe partial class TimingModel
{
    /// <summary>A load, a store or a port access that is on its way through the pipeline.</summary>
    private readonly record struct Transfer(bool IsReal, WatchCount Kind, int Address, int Size, bool Swaps, bool IsAcross)
    {
        public int Direction => Kind == WatchCount.Reads ? 1 : -1;
    }

    private WatchDevice? _watcher;

    // Add this to a cycle of the engine to get a cycle of the chip.
    private long _watchShift;

    private Transfer _transfer0;
    private Transfer _transfer1;
    private Transfer _transfer2;

    // These go through Writeback. Number 3 may still be there.
    private bool _retires0;
    private bool _retires1;
    private bool _retires2;
    private bool _retires3;
    private long _watchedLeft3;
    private bool _leavesFetchesOut;

    /// <summary>To be called before each stretch of work.</summary>
    /// <param name="watcher">Null while the chip does not run.</param>
    /// <param name="shift">The cycle of the chip, less that of the engine.</param>
    public void Watch(WatchDevice? watcher, long shift)
    {
        _watchShift = shift;
        if (ReferenceEquals(watcher, _watcher))
        {
            return;
        }
        _watcher?.ForgetGuesses();
        _watcher = watcher;
        // The OUT that has switched the chip on is still on its way.
        _retires1 = _pipe && !_isFresh && _ends1 == Ending.Writeback;
        _retires2 = false;
        _retires3 = false;
        if (!_pipe)
        {
            Tell(WatchCount.Instructions, Now - 1, Now);
        }
        _transfer1 = default;
        _transfer2 = default;
        _smooth = false;
        ChooseShortcuts();
    }

    /// <summary>
    /// The engine stops here for now. If somebody else goes on, or keeps the state, what is still in the pipeline has to count as done. The chip keeps it as
    /// a guess, see <see cref="WatchDevice.Whole"/>.
    /// </summary>
    public void TellUnderWay()
    {
        if (_watcher is null || !_pipe || _isFresh)
        {
            _watcher?.ForgetGuesses();
            return;
        }
        _leavesFetchesOut = true;
        LookAhead(true, out long _, out long _);
        _leavesFetchesOut = false;
    }

    private void ChooseShortcuts()
    {
        bool mayUse = !AlwaysFully && _watcher is null && _pipe && _forward;
        _busBound = mayUse && !_instructionCache && !_dataCache && _waits >= 1;
        _cached = mayUse && _instructionCache;
    }

    /// <summary>The same as <see cref="Charge(Decoded*, Handler, int, bool, int, bool, bool)"/>, with everything that the watcher wants to know.</summary>
    private long ChargeWatched(Decoded* code, Handler handler, int pc, bool taken, int address, bool touchedMemory, bool isAcross)
    {
        Traits traits = _traits[(int)handler];
        _retires0 = (traits & Traits.Dropped) == 0;
        _transfer0 = TransferOf(handler, traits, address, isAcross);
        bool wasPiped = _pipe;
        long result = Charge(code, handler, pc, taken, address, touchedMemory, isAcross);
        if (wasPiped && _bus1 && IsWatched(_transfer1))
        {
            LookAhead(true, out long _, out long memory);
            _watcher!.ForgetGuesses();
            TellTouch(_transfer1, memory);
        }
        return result;
    }

    private Transfer TransferOf(Handler handler, Traits traits, int address, bool isAcross)
    {
        if (handler == Handler.Refused)
        {
            // The page guard keeps it away from the bus.
            return default;
        }
        WatchCount kind = (traits & Traits.Port) != 0 ? WatchCount.Ports : (traits & Traits.Loads) != 0 ? WatchCount.Reads : WatchCount.Writes;
        // What the data cache does not have comes in threes. SWP and words across two pages go past it.
        bool fills = _dataCache && kind == WatchCount.Reads && handler != Handler.Swp && !isAcross && _data.Serves(address);
        return new Transfer(true, kind, address, fills ? 3 : (traits & Traits.Word) != 0 ? 2 : 1, handler == Handler.Swp, isAcross);
    }

    private bool IsWatched(in Transfer transfer)
    {
        if (!transfer.IsReal || transfer.Kind == WatchCount.Ports)
        {
            return false;
        }
        return _watcher!.Touches(transfer.Address, transfer.Size, transfer.Direction) || (transfer.Swaps && _watcher.Touches(transfer.Address, transfer.Size, 1));
    }

    /// <param name="transfer">What touches a place.</param>
    /// <param name="end">Its last cycle, that of the write of an SWP.</param>
    private void TellTouch(in Transfer transfer, long end)
    {
        if (transfer.Swaps)
        {
            _watcher!.Tell(end - 1 - _waits + _watchShift, new WatchSeen(transfer.Address, transfer.Size, 1, false));
        }
        _watcher!.Tell(end + _watchShift, new WatchSeen(transfer.Address, transfer.Size, transfer.Swaps ? -1 : transfer.Direction, false));
    }

    private void Tell(WatchCount which, long from, long to)
    {
        if (_watcher is null || to <= from)
        {
            return;
        }
        if (_looksAhead)
        {
            _watcher.Guess(which, from + _watchShift, to + _watchShift);
        }
        else
        {
            _watcher.Tell(which, from + _watchShift, to + _watchShift);
        }
    }

    /// <summary>One transaction of the processor: it waits, and in its last cycle the memory is ready.</summary>
    private void TellBus(WatchCount kind, long begin)
    {
        Tell(WatchCount.Waits, begin, begin + _waits);
        Tell(kind, begin + _waits, begin + _waits + 1);
    }

    private void TellFetch(long begin)
    {
        if (!_leavesFetchesOut)
        {
            TellBus(WatchCount.Fetches, begin);
        }
    }

    private void TellTransfer(in Transfer transfer, long begin)
    {
        if (_watcher is null || !transfer.IsReal)
        {
            return;
        }
        // The page guard is asked for the second page first.
        begin += transfer.IsAcross ? 1 : 0;
        if (transfer.Swaps)
        {
            TellBus(WatchCount.Reads, begin);
            TellBus(WatchCount.Writes, begin + 1 + _waits);
        }
        else
        {
            TellBus(transfer.Kind, begin);
        }
    }

    /// <summary>What a mapped program moves over the bus in one transaction.</summary>
    /// <param name="address">In memory, behind the translation.</param>
    /// <param name="size">Trytes that the instruction wants.</param>
    /// <param name="moved">Trytes that the bus moves.</param>
    private void TellPiece(int address, int size, int moved, WatchCount kind, long begin)
    {
        if (_watcher is null)
        {
            return;
        }
        TellBus(kind, begin);
        Transfer piece = new Transfer(true, kind, address, Math.Max(size, moved), false, false);
        if (IsWatched(piece))
        {
            TellTouch(piece, begin + _waits);
        }
    }

    private void TellRetire(bool retires, long cycle)
    {
        if (retires)
        {
            Tell(WatchCount.Instructions, cycle, cycle + 1);
        }
    }

    /// <summary>
    /// When an instruction finishes. Writeback comes after Memory, but as long as the next instruction waits in Memory, the one in Writeback does not move
    /// either.
    /// </summary>
    /// <param name="left">When it left Memory.</param>
    /// <param name="nextExecute">When the next one left Execute.</param>
    /// <param name="nextLeft">When the next one left Memory.</param>
    private static long RetiresIn(long left, long nextExecute, long nextLeft)
    {
        return nextExecute == left ? Math.Max(nextLeft, left + 1) : left + 1;
    }

    /// <summary>The way of number 2 is known, so number 3 is through, and the others move on by one.</summary>
    private void MoveWatched(long leftMemory2)
    {
        TellRetire(_retires3, RetiresIn(_watchedLeft3, _leftExecute2, leftMemory2));
        _retires3 = _retires2;
        _watchedLeft3 = leftMemory2;
        _retires2 = _retires1;
        _retires1 = _retires0;
        _transfer2 = _transfer1;
        _transfer1 = _transfer0;
    }

    /// <summary>Nothing comes behind number 1.</summary>
    private void TellLast(long leftMemory2, long leftExecute1, long leftMemory1, bool retires1)
    {
        TellRetire(_retires3, RetiresIn(_watchedLeft3, _leftExecute2, leftMemory2));
        TellRetire(_retires2, RetiresIn(leftMemory2, leftExecute1, leftMemory1));
        TellRetire(retires1, leftMemory1 + 1);
    }

    private void EmptyWatched()
    {
        _retires1 = false;
        _retires2 = false;
        _retires3 = false;
    }
}
