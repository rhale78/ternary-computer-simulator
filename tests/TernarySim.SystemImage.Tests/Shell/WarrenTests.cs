using System.Globalization;
using System.Text.RegularExpressions;
using TernarySim.Machine;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>C:\SAMPLES\WARREN.C: a maze seen from inside, with curtains that let only the opposite charge through.</summary>
public sealed class WarrenTests
{
    /// <summary>The program digs its mazes itself, so it must also know a way through each of them. In the demo it walks that way.</summary>
    [Fact]
    public void TheDemoFindsTheWayOutOfAllMazes()
    {
        ShellSystem system = ShellSystem.BootInMachineTime();
        system.Session.Type("\\samples\\warren /d\n");
        Assert.True(system.Session.RunUntil(s => s.Computer.Video.Mode != 0, 50_000_000), system.Screen);
        Assert.True(system.Session.RunUntil(s => s.Computer.Video.Mode == 0, 2_000_000_000), "The demo has not ended.");
        system.Expect("You are out of 3 of 3 mazes.");
        system.Expect("pictures a second.");
        Match pictures = Regex.Match(system.Screen, @"(\d+) pictures a second");
        Assert.True(pictures.Success, system.Screen);
        Assert.True(int.Parse(pictures.Groups[1].Value, CultureInfo.InvariantCulture) >= 20, system.Screen);
    }

    /// <summary>The arrows turn and walk, and Esc ends.</summary>
    [Fact]
    public void TheArrowsWalk()
    {
        ShellSystem system = ShellSystem.BootInMachineTime();
        system.Session.Type("\\samples\\warren\n");
        Assert.True(system.Session.RunUntil(s => s.Computer.Video.Mode != 0, 50_000_000), system.Screen);
        system.Session.RunFor(10_000_000);
        system.Session.Computer.Keyboard.Press(39);
        system.Session.RunFor(3_000_000);
        system.Session.Computer.Keyboard.Release(39);
        system.Session.Press(27, (char)27);
        system.Expect("You are out of 0 of 3 mazes.");
    }
}
