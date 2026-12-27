using System.Text.Json;
using TernarySim.Machine;
using TernarySim.Server.Machine;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Tests;

/// <summary>U23 and the server: how often it follows the real time, and what its battery keeps.</summary>
public sealed class ClockSettingTests
{
    private const string Idle = "_start:\n JMP _start\n";

    /// <summary>Holds the clock, writes the hour 5 and lets go. Then it goes on for ever.</summary>
    private const string SetsTheHour = """
        _start:
            MOV A, 1
            OUT 68, A
            MOV A, 5
            OUT 75, A
            MOV A, -1
            OUT 68, A
        rest:
            JMP rest
        """;

    private static readonly DateTime Noon = new DateTime(2026, 12, 26, 12, 0, 0);

    [Fact]
    public void The_usual_setting_follows_every_second_and_the_status_says_so()
    {
        using HostBench bench = new HostBench(wall: Noon);
        ClientSession client = bench.Connect("status");
        bench.Run(Idle);
        JsonElement clock = bench.StatusAfter(client, 2_000).GetProperty("clock");
        Assert.Equal("second", clock.GetProperty("sync").GetString());
        Assert.Equal(0, clock.GetProperty("ahead").GetInt64());
        Assert.Equal(new DateTime(2026, 12, 26, 12, 0, 2), bench.Computer.Clock.Now, TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void The_other_settings_are_kept_and_the_button_brings_the_time_back()
    {
        List<KeptClock> kept = new List<KeptClock>();
        using HostBench bench = new HostBench(wall: Noon, keepClock: kept.Add);
        ClientSession client = bench.Connect("status");
        bench.Run(Idle);
        bench.Send(client, new ClientMessage { T = "clockSync", Mode = "never" });
        bench.Pass(20);
        Assert.Equal(ClockSync.Never, bench.Computer.Clock.Sync);
        Assert.Equal("never", kept[^1].Sync);
        // The real time jumps, and the chip knows nothing of it.
        bench.Clock.Wall += TimeSpan.FromHours(3);
        bench.Pass(20);
        Assert.Equal(12, bench.Computer.Clock.Now.Hour);
        bench.Send(client, new ClientMessage { T = "syncNow" });
        bench.Pass(20);
        Assert.Equal(15, bench.Computer.Clock.Now.Hour);
        Assert.Equal("never", bench.StatusAfter(client, 100).GetProperty("clock").GetProperty("sync").GetString());
    }

    [Fact]
    public void Every_five_minutes_is_measured_in_real_time()
    {
        using HostBench bench = new HostBench(wall: Noon);
        ClientSession client = bench.Connect("status");
        bench.Run(Idle);
        bench.Send(client, new ClientMessage { T = "clockSync", Mode = "five" });
        bench.Pass(20);
        bench.Send(client, new ClientMessage { T = "clock", Hz = 100 });
        bench.Pass(290_000, 1000);
        Assert.Equal((12, 0), (bench.Computer.Clock.Now.Hour, bench.Computer.Clock.Now.Minute));
        bench.Pass(20_000, 1000);
        Assert.Equal((12, 5), (bench.Computer.Clock.Now.Hour, bench.Computer.Clock.Now.Minute));
    }

    [Theory]
    [InlineData("nonsense")]
    [InlineData(null)]
    public void An_unknown_setting_changes_nothing(string? mode)
    {
        using HostBench bench = new HostBench(wall: Noon);
        ClientSession client = bench.Connect("status");
        bench.Run(Idle);
        bench.Send(client, new ClientMessage { T = "clockSync", Mode = "never" });
        bench.Send(client, new ClientMessage { T = "clockSync", Mode = mode });
        bench.Pass(20);
        Assert.Equal(ClockSync.Never, bench.Computer.Clock.Sync);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_difference_that_a_program_makes_is_shown_and_kept_for_the_next_server(bool onGates)
    {
        List<KeptClock> kept = new List<KeptClock>();
        using (HostBench bench = new HostBench(onGates, wall: Noon, keepClock: kept.Add))
        {
            bench.Clock.Drift = onGates ? 20 : 0;
            ClientSession client = bench.Connect("status");
            if (onGates)
            {
                bench.Send(client, new ClientMessage { T = "engine", Mode = "gates" });
            }
            bench.Run(SetsTheHour);
            Assert.Equal(-7 * 3600, bench.StatusAfter(client, 500).GetProperty("clock").GetProperty("ahead").GetInt64());
            Assert.Equal(-7 * 3600, kept[^1].Battery.Difference);
        }
        using HostBench next = new HostBench(wall: Noon.AddDays(1), keptClock: kept[^1]);
        next.Run(Idle);
        next.Pass(20);
        Assert.Equal(new DateTime(2026, 12, 27, 5, 0, 0), next.Computer.Clock.Now, TimeSpan.FromSeconds(2));
    }

    /// <summary>The computer is off for an hour, and the server is away for another one. The chip has counted on by itself.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_clock_goes_on_while_the_computer_is_off(bool onGates)
    {
        KeptClock? kept = null;
        using (HostBench bench = new HostBench(onGates, wall: Noon, keepClock: (KeptClock k) => kept = k))
        {
            bench.Clock.Drift = onGates ? 20 : 0;
            ClientSession client = bench.Connect("status");
            bench.Run(Idle);
            bench.Send(client, new ClientMessage { T = "clockSync", Mode = "never" });
            bench.Pass(20);
            bench.Clock.Wall += TimeSpan.FromMinutes(-10);
            if (onGates)
            {
                bench.Send(client, new ClientMessage { T = "engine", Mode = "gates" });
                bench.Pass(20);
            }
            bench.Send(client, new ClientMessage { T = "power", On = false });
            bench.Pass(20);
            bench.Clock.Wall += TimeSpan.FromHours(1);
            // There is no disk, so this computer is switched on by putting in the program again.
            bench.Run(Idle);
            bench.Pass(20);
            Assert.Equal(new DateTime(2026, 12, 26, 13, 0, 0), bench.Computer.Clock.Now, TimeSpan.FromSeconds(2));
        }
        using HostBench next = new HostBench(wall: Noon.AddHours(1).AddMinutes(50), keptClock: kept);
        next.Run(Idle);
        next.Pass(20);
        Assert.Equal(ClockSync.Never, next.Computer.Clock.Sync);
        Assert.Equal(new DateTime(2026, 12, 26, 14, 0, 0), next.Computer.Clock.Now, TimeSpan.FromSeconds(3));
    }

    [Fact]
    public void A_reset_on_the_gates_keeps_the_time()
    {
        using HostBench bench = new HostBench(true, wall: Noon);
        bench.Clock.Drift = 20;
        ClientSession client = bench.Connect("status");
        bench.Run(SetsTheHour);
        bench.Send(client, new ClientMessage { T = "clockSync", Mode = "never" });
        bench.Send(client, new ClientMessage { T = "engine", Mode = "gates" });
        bench.Pass(500);
        bench.Host.Post(() => bench.Computer.Memory.WriteBlock(HostBench.Start, HostBench.Assemble(Idle)));
        bench.Send(client, new ClientMessage { T = "reset" });
        bench.Pass(100);
        Assert.Equal(5, bench.Computer.Clock.Now.Hour);
    }

    /// <summary>A server may be ended twice. By the second time its data folder can be gone.</summary>
    [Fact]
    public void Only_the_first_end_writes_what_the_battery_keeps()
    {
        List<KeptClock> kept = new List<KeptClock>();
        using HostBench bench = new HostBench(wall: Noon, keepClock: kept.Add);
        bench.Run(Idle);
        bench.Host.Dispose();
        int written = kept.Count;
        bench.Host.Dispose();
        Assert.True(written > 0);
        Assert.Equal(written, kept.Count);
    }

    /// <summary>The disk of the host is full, for example: the clock then forgets, and nothing else suffers.</summary>
    [Fact]
    public void A_store_that_fails_does_not_stop_the_machine()
    {
        using HostBench bench = new HostBench(wall: Noon, keepClock: (KeptClock _) => throw new IOException("full"));
        ClientSession client = bench.Connect("status");
        bench.Run(SetsTheHour);
        Assert.True(bench.StatusAfter(client, 500).GetProperty("running").GetBoolean());
        bench.Send(client, new ClientMessage { T = "power", On = false });
        Assert.False(bench.StatusAfter(client, 100).GetProperty("powered").GetBoolean());
        bench.Host.Dispose();
    }

    /// <summary>With a real data folder: the settings store is what outlives the server.</summary>
    [Fact]
    public async Task The_store_brings_the_setting_and_the_difference_to_the_next_server()
    {
        string data = Directory.CreateTempSubdirectory("ternarysim-clock-").FullName;
        try
        {
            await using (TestServer first = await TestServer.Start((ServerOptions o) => o with { DataFolder = data }))
            {
                await first.Server.Host.Ask(() =>
                {
                    first.Server.Host.Computer.Clock.Battery = new ClockBattery(Noon, Noon, 3600);
                    first.Server.Host.SetClockSync("never");
                    return 0;
                });
            }
            await using TestServer second = await TestServer.Start((ServerOptions o) => o with { DataFolder = data });
            (ClockSync sync, TimeSpan ahead) = await second.Server.Host.Ask(() => (second.Server.Host.Computer.Clock.Sync, second.Server.Host.Computer.Clock.Difference));
            Assert.Equal((ClockSync.Never, TimeSpan.FromHours(1)), (sync, ahead));
        }
        finally
        {
            Directory.Delete(data, true);
        }
    }
}
