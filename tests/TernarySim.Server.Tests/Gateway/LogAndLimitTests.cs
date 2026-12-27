using TernarySim.Server.Network.Gateway;

namespace TernarySim.Server.Tests.Gateway;

public class LogAndLimitTests
{
    private readonly TestClock _clock = new TestClock();

    /// <summary>The numbers of docs/spec/13-internet.md. Whoever changes them changes that page and the panel too.</summary>
    [Fact]
    public void The_limits_are_those_of_the_contract()
    {
        Assert.Equal((32, 32), (GatewayLimits.Connections, GatewayLimits.Flows));
        Assert.Equal((8, 16), (GatewayLimits.NewPerSecond, GatewayLimits.NewBurst));
        Assert.Equal(10, GatewayLimits.PingsPerSecond);
        Assert.Equal(512 * 1024, GatewayLimits.BytesPerSecond);
        Assert.Equal(64 * 1024, GatewayLimits.Waiting);
        Assert.Equal(TimeSpan.FromMinutes(5), GatewayLimits.Silence);
        Assert.Equal(TimeSpan.FromSeconds(60), GatewayLimits.UdpSilence);
        Assert.Equal(500, GatewayLog.Capacity);
    }

    [Fact]
    public void A_budget_fills_up_with_time_and_not_beyond_its_size()
    {
        Budget budget = new Budget(8, 16, _clock);
        Assert.Equal(16, Enumerable.Range(0, 100).Count((int _) => budget.TryTake(1)));
        _clock.Now += TimeSpan.FromSeconds(0.5);
        Assert.Equal(4, Enumerable.Range(0, 100).Count((int _) => budget.TryTake(1)));
        _clock.Now += TimeSpan.FromHours(1);
        Assert.Equal(16, Enumerable.Range(0, 100).Count((int _) => budget.TryTake(1)));
    }

    /// <summary>Whoever may wait takes what it needs and is told for how long; over time the speed is kept.</summary>
    [Fact]
    public void A_budget_tells_how_long_to_wait()
    {
        Budget budget = new Budget(1000, 500, _clock);
        Assert.Equal(TimeSpan.Zero, budget.Take(500));
        Assert.Equal(TimeSpan.FromSeconds(1), budget.Take(1000));
        Assert.Equal(TimeSpan.FromSeconds(1.5), budget.Take(500));
        Assert.False(budget.TryTake(1));
        _clock.Now += TimeSpan.FromSeconds(1.6);
        Assert.True(budget.TryTake(100));
        Assert.False(budget.TryTake(100));
    }

    [Fact]
    public void The_log_keeps_the_last_500_with_the_newest_first()
    {
        GatewayLog log = new GatewayLog(_clock);
        for (int i = 0; i < 700; i++)
        {
            log.Allowed(1, "tcp", "example.org", 1, i + 1);
        }
        IReadOnlyList<GatewayLogEntry> entries = log.Read();
        Assert.Equal(500, entries.Count);
        Assert.Equal((700, 201), (entries[0].Port, entries[^1].Port));
        Assert.True(entries[0].Id > entries[1].Id);
    }

    [Fact]
    public void An_entry_counts_while_its_connection_lasts()
    {
        GatewayLog log = new GatewayLog(_clock);
        LoggedFlow flow = log.Allowed(3, "tcp", "example.org", 0x5DB8D822, 80);
        flow.Out(100);
        flow.In(2000);
        flow.In(500);
        GatewayLogEntry entry = log.Read().Single();
        Assert.Equal((3, "tcp", "example.org", "93.184.216.34", 80), (entry.Station, entry.Protocol, entry.Name, entry.Address, entry.Port));
        Assert.Equal((100L, 2500L, true, true, (string?)null), (entry.Sent, entry.Received, entry.Allowed, entry.Open, entry.Reason));
        Assert.Equal(_clock.Now, entry.At);
        flow.End("The other side did not answer.");
        flow.End("Later news do not matter.");
        entry = log.Read().Single();
        Assert.Equal((false, "The other side did not answer."), (entry.Open, entry.Reason));
    }

    /// <summary>A program that knocks again and again must not push everything else out of the log.</summary>
    [Fact]
    public void The_same_refusal_is_counted_and_not_repeated()
    {
        GatewayLog log = new GatewayLog(_clock);
        log.Allowed(1, "tcp", null, 5, 80);
        for (int i = 0; i < 1000; i++)
        {
            log.Refused(1, "tcp", null, 6, 80, "It is not in the list.");
            log.Refused(1, "tcp", null, 7, 80, "It is not in the list.");
        }
        IReadOnlyList<GatewayLogEntry> entries = log.Read();
        Assert.Equal([1000, 1000, 1], entries.Select((GatewayLogEntry e) => e.Times));
        Assert.False(entries[0].Allowed);
        log.Refused(2, "tcp", null, 6, 80, "It is not in the list.");
        log.Refused(1, "tcp", null, 6, 80, "Another reason.");
        _clock.Now += TimeSpan.FromMinutes(2);
        log.Refused(1, "tcp", null, 7, 80, "It is not in the list.");
        Assert.Equal(6, log.Read().Count);
    }

    [Fact]
    public void Repeated_pings_and_questions_are_one_line()
    {
        GatewayLog log = new GatewayLog(_clock);
        log.Again(1, "ping", null, 5, 0).Out(32);
        log.Again(1, "ping", null, 5, 0).Out(32);
        log.Again(1, "ping", null, 6, 0).Out(32);
        IReadOnlyList<GatewayLogEntry> entries = log.Read();
        Assert.Equal([1, 2], entries.Select((GatewayLogEntry e) => e.Times));
        Assert.Equal([32L, 64L], entries.Select((GatewayLogEntry e) => e.Sent));
        Assert.False(entries[0].Open);
    }

    /// <summary>What a program asks for ends up on a page and must not fill the memory.</summary>
    [Fact]
    public void Long_names_are_cut()
    {
        GatewayLog log = new GatewayLog(_clock);
        log.Refused(1, "dns", new string('x', 10_000), 0, 0, "It is no name.");
        Assert.InRange(log.Read().Single().Name!.Length, 1, 260);
        Assert.Null(log.Read().Single().Address);
    }
}
