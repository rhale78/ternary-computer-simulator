using TernarySim.Machine;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>C:\\SAMPLES\\TUMBLE.C: a game in which gravity is a trit.</summary>
public sealed class TumbleTests
{
    /// <summary>
    /// The demo plays the ways that tools/tumble/solve.mjs has found. When it gets through all rooms, each of them has a way out, and the game keeps
    /// the rules that the solver knows.
    /// </summary>
    [Fact]
    public void TheDemoLightsAllRooms()
    {
        ShellSystem system = ShellSystem.BootInMachineTime();
        system.Session.Type("\\samples\\tumble /d\n");
        Assert.True(system.Session.RunUntil(s => s.Computer.Video.Mode != 0, 50_000_000), system.Screen);
        Assert.True(system.Session.RunUntil(s => s.Computer.Video.Mode == 0, 600_000_000), "The demo has not ended.");
        system.Expect("Pip has lit 5 of 5 rooms.");
    }

    /// <summary>Up while Pip stands on the floor: the ceiling is the floor now, and the room looks different after a moment. Esc ends.</summary>
    [Fact]
    public void TheArrowsPlay()
    {
        ShellSystem system = ShellSystem.BootInMachineTime();
        system.Session.Type("\\samples\\tumble\n");
        Assert.True(system.Session.RunUntil(s => s.Computer.Video.Mode != 0, 50_000_000), system.Screen);
        system.Session.RunFor(5_000_000);
        int Colour(int x, int y) => system.Session.Computer.Memory.ReadTryte(MemorySystem.VramCentre + 19683 + (243 * y) + x);
        // The coat of Pip, who begins in column 3 of the last row but one.
        int coat = (729 * 2) - (27 * 7) + 9;
        Assert.Equal(coat, Colour((3 * 9) + 4, (16 * 9) + 6));
        system.Session.Computer.Keyboard.Press(38);
        system.Session.RunFor(5_000_000);
        system.Session.Computer.Keyboard.Release(38);
        Assert.NotEqual(coat, Colour((3 * 9) + 4, (16 * 9) + 6));
        // Below the ledge in row 11 hangs Pip now, feet up.
        Assert.Equal(coat, Colour((3 * 9) + 4, (12 * 9) + 3));
        system.Session.Press(27, (char)27);
        system.Expect("Pip has lit 0 of 5 rooms.");
    }
}
