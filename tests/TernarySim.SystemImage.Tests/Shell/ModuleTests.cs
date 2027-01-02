using TernarySim.Machine;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>The modules for the chips, written in Tercet on top of the C library: use bus, sound, blocks and sprites.</summary>
public class ModuleTests
{
    private static string Run(string program)
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\P.TCT", (program + "\nsay \"the end\"\n").ReplaceLineEndings("\n")));
        system.Session.Type("CD \\T\nTCT /R P\n");
        system.Expect("the end\n", 3_000_000_000);
        return system.Screen;
    }

    [Fact]
    public void Bus_counts_what_a_piece_of_a_program_does()
    {
        string screen = Run("""
            use bus
            let numbers = list(400, 0)
            let m = measure(fn() do
                for i in 0..399
                    numbers[i] = i
                end for
            end fn)
            say m.writes >= 400, m.writes < 9000, m.instructions > 2000, m.cycles > m.instructions, m.waited > 0
            say m
            """);
        Assert.Contains("yes yes yes yes yes", screen);
        Assert.Matches(@"\d+ cycles, \d+ instructions, ", screen);
    }

    [Fact]
    public void Sound_plays_three_voices_at_once()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\P.TCT", """
            use sound
            let low = Voice(-1)
            let high = Voice(1)
            low.play(220, side: -1)
            high.play(660, 6, "triangle", 1)
            say "both"
            wait 300 ms
            low.quiet()
            say "one"
            wait 300 ms
            try
                high.play(100, 20)
            catch e
                say e
            end try
            try
                let v = Voice(2)
            catch e
                say e
            end try
            say "the end"
            """.ReplaceLineEndings("\n")));
        system.Session.Type("CD \\T\nTCT /R P\n");
        system.Expect("both\n", 3_000_000_000);
        Assert.Equal((220, -1, 660, 1), Voices(system));
        system.Expect("one\n");
        system.Session.RunFor(500_000);
        Assert.Equal((0, -1, 660, 1), Voices(system));
        system.Expect("the end\n");
        Assert.Contains("a volume is 0 to 13, not 20", system.Screen);
        Assert.Contains("the voices are -1, 0 and 1, not 2", system.Screen);
    }

    [Fact]
    public void Blocks_are_copied_filled_and_searched()
    {
        string screen = Run("""
            use blocks
            let a = buffer("the quick brown fox")
            let b = buffer(20)
            copy_block(b, a, 20)
            say b.to_text(), differ_at(a, b, 20) is nothing
            fill_block(b + 4, tryte("-".code()), 5)
            say b.to_text(), differ_at(a, b, 20), find_block(b, tryte("b".code()), 20), find_block(b, 1, 20)
            let box = buffer(12)
            fill_block(box, 48, 12)
            fill_box(box + 1, 49, 2, 3, 4)
            move_box(box + 8, box, 4, 1, 4, 4)
            say box.to_text()
            try
                copy_block(b, a, 21)
            catch e
                say e
            end try
            """);
        Assert.Contains("the quick brown fox yes", screen);
        Assert.Contains("the ----- brown fox 4 10 nothing", screen);
        Assert.Contains("011001100110", screen);
        Assert.Contains("the pointer shows to place 20, outside of 0..19", screen);
    }

    [Fact]
    public void Sprites_put_back_what_was_under_them()
    {
        string screen = Run("""
            use sprites
            var log = ""
            graphics
                let red = screen.rgb(13, -13, -13)
                let blue = screen.rgb(-13, -13, 13)
                screen.clear(blue)
                screen.fill(0, 0, 10, 8, red)
                let s = cut_out(0, 0, 10, 8)
                s.show(100, 50)
                log += "{screen.at(100, 50) = red} {screen.at(109, 57) = red} {screen.at(110, 57) = blue} "
                s.show(105, 50)
                log += "{screen.at(100, 50) = blue} {screen.at(114, 57) = red} "
                s.stamp(20, 20)
                s.show(240, 158)
                log += "{screen.at(114, 57) = blue} {screen.at(242, 161) = red} "
                s.hide()
                log += "{screen.at(242, 161) = blue} {screen.at(20, 20) = red}"
            end graphics
            say log
            """);
        Assert.Contains("yes yes yes yes yes yes yes yes yes", screen);
    }

    private static (int LowHertz, int LowSide, int HighHertz, int HighSide) Voices(ShellSystem system)
    {
        IReadOnlyList<VoiceState> voices = system.Session.Computer.Sound.Voices;
        return (voices[0].Frequency, voices[0].Side, voices[2].Frequency, voices[2].Side);
    }
}
