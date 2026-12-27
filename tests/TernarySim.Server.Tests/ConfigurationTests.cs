using TernarySim.Machine;
using TernarySim.Server.Machine;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Tests;

/// <summary>CFG belongs to the program. The page owns five of its trits, and the guard's one when it says so.</summary>
public sealed class ConfigurationTests
{
    private const int Protected = Computer.GuardSwitch + Computer.MapSwitch;

    // A trit that has no meaning yet. Whoever gives it one must not have to think of the page.
    private const int Later = 2187;

    private static (HostBench Bench, ClientSession Client) Machine(int cfg)
    {
        HostBench bench = new HostBench();
        ClientSession client = bench.Connect("status");
        bench.Run("_start: JMP _start");
        bench.Send(client, new ClientMessage { T = "pause" });
        bench.Host.Tick();
        bench.Computer.Cpu.Cfg = cfg;
        return (bench, client);
    }

    private static int CfgAfter(int cfg, Features features)
    {
        (HostBench bench, ClientSession client) = Machine(cfg);
        using (bench)
        {
            bench.Send(client, new ClientMessage { T = "features", Features = features });
            bench.Host.Tick();
            Assert.Equal(features.WaitStates, bench.Computer.WaitStates);
            return bench.Computer.Cpu.Cfg;
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData(true)]
    public void ASwitchOfThePageLeavesProtectionAndTranslationAlone(bool? guard)
    {
        Assert.Equal(Computer.AllFeatures - 27 + Protected, CfgAfter(Computer.AllFeatures + Protected, new Features { Icache = false, Guard = guard }));
        Assert.Equal(Computer.AllFeatures + Protected, CfgAfter(Computer.AllFeatures + Protected, new Features { WaitStates = 5, Guard = guard }));
        Assert.Equal(Computer.AllFeatures - 1 + Protected, CfgAfter(Protected, new Features { Pipeline = false, Guard = guard }));
    }

    [Theory]
    [InlineData(Later)]
    [InlineData(-Later)]
    [InlineData(-Computer.MapSwitch)]
    [InlineData(-Computer.GuardSwitch)]
    public void NoTritOfTheProgramGetsLost(int others)
    {
        Assert.Equal(Computer.AllFeatures - 81 + others, CfgAfter(Computer.AllFeatures + others, new Features { Dcache = false }));
    }

    [Fact]
    public void TheGuardOfThePageIsOneTrit()
    {
        Assert.Equal(Computer.AllFeatures + Computer.MapSwitch, CfgAfter(Computer.AllFeatures + Protected, new Features { Guard = false }));
        Assert.Equal(Computer.AllFeatures + Protected, CfgAfter(Computer.AllFeatures + Computer.MapSwitch, new Features { Guard = true }));
        Assert.Equal(Computer.AllFeatures - Computer.GuardSwitch, CfgAfter(Computer.AllFeatures - Computer.GuardSwitch, new Features { Guard = false }));
    }

    /// <summary>The debugger writes registers too. CFG has seven trits, whoever writes it.</summary>
    [Fact]
    public void TheDebuggerWritesSevenTrits()
    {
        (HostBench bench, ClientSession client) = Machine(0);
        using (bench)
        {
            bench.Send(client, new ClientMessage { T = "setRegister", Name = "CFG", Value = Protected - Later });
            bench.Host.Tick();
            Assert.Equal(Protected, bench.Computer.Cpu.Cfg);
        }
    }

    /// <summary>What the page shows and gives back with the next change of a switch.</summary>
    [Fact]
    public void ThePageShowsTheGuardTheProgramHasSet()
    {
        (HostBench bench, ClientSession client) = Machine(Computer.AllFeatures + Protected);
        using (bench)
        {
            Assert.True(bench.StatusAfter(client, 200).GetProperty("features").GetProperty("guard").GetBoolean());
        }
    }
}
