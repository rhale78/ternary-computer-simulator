namespace TernarySim.Machine.Tests;

/// <summary>What <see cref="CycleLedger"/> makes of a register wait while the block mover asks for the bus.</summary>
public sealed class CycleLedgerTests
{
    private static readonly CycleFacts Waits = new CycleFacts { RegisterWait = true, Forwarding = true, Moves = true };

    [Fact]
    public void A_dropped_instruction_does_not_hide_the_block_mover()
    {
        CycleLedger ledger = new CycleLedger();
        ledger.Add(Waits);
        ledger.Add(Waits with { Lent = true });
        ledger.Add(Waits with { Lent = true, Empties = CycleCause.Trap });
        Assert.Equal(1, ledger[CycleCause.Trap]);
        Assert.Equal(2, ledger[CycleCause.Lent]);
        Assert.Equal(3, ledger.Total);
    }

    [Fact]
    public void An_instruction_that_goes_on_has_really_waited()
    {
        CycleLedger ledger = new CycleLedger();
        ledger.Add(Waits with { Lent = true });
        ledger.Add(new CycleFacts { Lent = true, Issues = true, Moves = true });
        // The next one is dropped, but the wait was not its own.
        ledger.Add(new CycleFacts { Lent = true, Empties = CycleCause.Branch, Moves = true });
        Assert.Equal(1, ledger[CycleCause.LoadUse]);
        Assert.Equal(2, ledger[CycleCause.Lent]);
        Assert.Equal(3, ledger.Total);
    }
}
