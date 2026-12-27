using TernarySim.SystemImage.Tests.Shell;
using TernarySim.SystemImage.Tests.Win;

namespace TernarySim.SystemImage.Tests.Tercet;

/// <summary>`graphics` ... `end graphics`: the whole screen for a Tercet program (graphics.txt).</summary>
public sealed class TercetGraphicsTests
{
    public static TheoryData<TercetCase> Programs => TercetTests.Data("graphics");

    [Theory]
    [MemberData(nameof(Programs), DisableDiscoveryEnumeration = true)]
    public void AProgramDrawsAndTheTextComesBack(TercetCase one)
    {
        Assert.Equal(one.Expected, TercetSystem.Run(ShellSystem.Built, TercetTools.Machine(), one.Source));
    }

    /// <summary>Two pictures on the first screen leave no memory for one on the second.</summary>
    [Fact]
    public void WhileAnotherScreenHasTwoPicturesThereIsAnError()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\TWO.TCT", """
            graphics double
                var over = no
                on key(k) do over = yes
                wait until over
            end graphics
            say "two is over"
            """));
        Assert.Equal("", system.Run("tct two.tct", 4_000_000_000));
        system.Session.Type("two\n");
        Assert.True(system.Session.RunUntil(s => s.Computer.Video.Mode != 0, 100_000_000));
        system.Session.Press(WinSystem.F1 + 1, '\0', false, false, true);
        system.Session.RunFor(2_000_000);
        Assert.Contains("two.tct(1): error: another program shows a picture now", system.Run("two"));
        system.Session.Press(WinSystem.F1, '\0', false, false, true);
        system.Session.RunFor(2_000_000);
        system.Session.Type(" ");
        Assert.True(system.Session.RunUntil(s => s.Screen.Contains("two is over", StringComparison.Ordinal), 100_000_000), system.Session.Screen);
    }

    /// <summary>A terminal of WIN: the program gets the whole screen, and WIN has it back also when the program ends with an error.</summary>
    [Fact]
    public void InATerminalOfWinItHasTheWholeScreen()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\RED.TCT", """
            graphics fine
                screen.clear(5)
                var over = no
                on key(k) do over = yes
                wait until over
                fail "no more paint"
            end graphics
            """));
        Assert.Equal("", system.Run("tct red.tct", 4_000_000_000));
        WinSystem win = WinSystem.Start(system, "win command");
        win.Type("c:\\red\n");
        win.Session.RunFor(5_000_000);
        Assert.All(win.Screen.Picture(), point => Assert.Equal(5, point));
        win.Type(" ");
        win.ExpectCells("red.tct(6): error: no more paint");
        win.Expect("Programs");
        win.Leave();
    }
}
