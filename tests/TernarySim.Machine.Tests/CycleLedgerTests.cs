namespace TernarySim.Machine.Tests;

/// <summary>What <see cref="CycleLedger"/> makes of a register wait while the block mover asks for the bus.</summary>
public sealed class CycleLedgerTests
{
    private static readonly CycleFacts Waits = new CycleFacts { RegisterWait = true, Forwarding = true, Moves = true };

    /// <summary>2026-12-31: the program goes on from the caches while another chip has the bus. Before, every cycle of that time belonged to the chip.</summary>
    [Fact]
    public void Only_who_needs_the_bus_waits_for_the_chip_that_has_it()
    {
        CycleLedger ledger = new CycleLedger();
        ledger.Add(Waits with { Lent = true });
        ledger.Add(new CycleFacts { Lent = true, MulDivBusy = true });
        ledger.Add(new CycleFacts { Lent = true, MemoryWaits = true });
        ledger.Add(new CycleFacts { Lent = true, FetchWaits = true });
        ledger.Add(new CycleFacts { FetchWaits = true, FetchHasBus = true });
        Assert.Equal(1, ledger[CycleCause.LoadUse]);
        Assert.Equal(1, ledger[CycleCause.MulDiv]);
        Assert.Equal(2, ledger[CycleCause.Lent]);
        Assert.Equal(1, ledger[CycleCause.Instructions]);
        Assert.Equal(5, ledger.Total);
    }

    [Fact]
    public void An_instruction_that_goes_on_has_really_waited()
    {
        CycleLedger ledger = new CycleLedger();
        ledger.Add(Waits with { Lent = true });
        ledger.Add(new CycleFacts { Lent = true, FetchWaits = true, Issues = true, Moves = true });
        // The next one is dropped, and what was spent on it, too. But the first wait was not its own.
        ledger.Add(new CycleFacts { Lent = true, FetchWaits = true, Empties = CycleCause.Branch, Moves = true });
        Assert.Equal(1, ledger[CycleCause.LoadUse]);
        Assert.Equal(2, ledger[CycleCause.Branch]);
        Assert.Equal(3, ledger.Total);
    }
}
