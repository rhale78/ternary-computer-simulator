using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Kernel;

/// <summary>dos_voice(): a voice belongs to the program that has set it last, and is silent when that program has ended.</summary>
public sealed class VoiceTests
{
    private const string Head = "#include <stdio.h>\n#include <dos.h>\n";

    private static int[] Hertz(ShellSystem system)
    {
        return [.. system.Session.Computer.Sound.Voices.Select(v => v.Frequency)];
    }

    private static void Start(ShellSystem system, string command, params int[] hertz)
    {
        system.Session.Type(command + "\n");
        Assert.True(system.Session.RunUntil(_ => Hertz(system).SequenceEqual(hertz), 50_000_000), string.Join(' ', Hertz(system)) + "\n" + system.Screen);
    }

    [Fact]
    public void Only_the_voices_of_the_program_that_ends_fall_silent()
    {
        ShellSystem system = ShellSystem.Boot(
            (@"C:\T\TWO.EXE", Head + "int main(void) { dos_voice(-1, 200, 0, 9); dos_voice(0, 300, -1, 5); while (1) dos_sleep(1000); }"),
            (@"C:\T\ONE.EXE", Head + "int main(void) { dos_voice(1, 400, 1, 13); dos_voice(-1, 0, 0, 0); while (1) dos_sleep(1000); }"),
            (@"C:\T\TAKE.EXE", Head + "int main(void) { dos_voice(0, 500, 0, 7); dos_sleep(300); return 0; }"),
            (@"C:\T\CRASH.EXE", Head + "int main(void) { dos_voice(0, 600, 0, 7); dos_sleep(300); *(int *)-90000 = 1; return 0; }"),
            (@"C:\T\ODD.EXE", Head + "int main(void) { printf(\"%d %d %d %d\\n\", dos_voice(2, 1, 0, 1), dos_voice(0, -1, 0, 1), dos_voice(0, 1, 2, 1), dos_voice(0, 1, 0, 14)); return 0; }"));
        Assert.Equal("-13 -13 -13 -13", system.Run(@"\t\odd"));
        Start(system, @"\t\two &", 200, 300, 0);
        Start(system, @"\t\one &", 200, 300, 400);
        Assert.Equal(new(400, 13, 1), system.Session.Computer.Sound.Voices[2]);
        Start(system, @"\t\take", 200, 500, 400);
        Start(system, string.Empty, 200, 0, 400);
        Start(system, "kill two", 0, 0, 400);
        Start(system, @"\t\crash", 0, 600, 400);
        Start(system, string.Empty, 0, 0, 400);
        Start(system, "kill one", 0, 0, 0);
    }

    /// <summary>A program that ends its last note itself no longer has the voice when it ends. Its side must not stay for the next one.</summary>
    [Fact]
    public void A_side_does_not_stay_for_the_next_program()
    {
        ShellSystem system = ShellSystem.Boot(
            (@"C:\T\LEFT.EXE", Head + "int main(void) { dos_voice(1, 440, 0, 9); dos_side(1, -1); dos_voice(1, 0, 0, 0); return 0; }"),
            (@"C:\T\SAME.EXE", Head + "int main(void) { dos_side(1, 1); dos_voice(1, 440, 0, 9); dos_voice(1, 0, 0, 0); dos_voice(1, 200, 0, 9); while (1) dos_sleep(1000); }"),
            (@"C:\T\NEXT.EXE", Head + "int main(void) { dos_voice(1, 300, 0, 9); while (1) dos_sleep(1000); }"));
        Assert.Equal("", system.Run(@"\t\left"));
        Start(system, @"\t\next &", 0, 0, 300);
        Assert.Equal(0, system.Session.Computer.Sound.Voices[2].Side);
        Start(system, "kill next", 0, 0, 0);
        Start(system, @"\t\same &", 0, 0, 200);
        Assert.Equal(1, system.Session.Computer.Sound.Voices[2].Side);
        Start(system, "kill same", 0, 0, 0);
        // The voice falls silent first, and a few instructions later it stands in the middle again.
        Assert.True(system.Session.RunUntil(_ => system.Session.Computer.Sound.Voices[2].Side == 0, 100_000));
    }

    /// <summary>The bell sounds on both sides, and then the side of the program is there again.</summary>
    [Fact]
    public void The_bell_gives_the_side_back()
    {
        ShellSystem system = ShellSystem.Boot(
            (@"C:\T\BELL.EXE", Head + "int main(void) { dos_side(0, 1); dos_voice(0, 440, 0, 9); dos_beep(700, 100); dos_voice(0, 350, 0, 9); while (1) dos_sleep(1000); }"));
        Start(system, @"\t\bell &", 0, 700, 0);
        Assert.Equal(0, system.Session.Computer.Sound.Voices[1].Side);
        Start(system, "", 0, 350, 0);
        Assert.Equal(1, system.Session.Computer.Sound.Voices[1].Side);
    }

    /// <summary>dos_note() waits for the end, and the sixteen steps take as long as the note.</summary>
    [Fact]
    public void A_note_has_a_side_and_dies_away_until_its_end()
    {
        ShellSystem system = ShellSystem.Boot(
            (@"C:\T\NOTE.EXE", Head + "int main(void) { int t = dos_millis(); dos_note(440, 560, -1, 0tTTTTTTTTTTTTT); t = dos_millis() - t; printf(\"%d\\n\", t > 540 && t < 640); return 0; }"));
        Start(system, @"\t\note", 0, 440, 0);
        Assert.True(system.Session.RunUntil(s => s.Computer.Sound.Voices[1] is { Side: -1, Volume: 1 }, 5_000_000), system.Session.Computer.Sound.Voices[1].ToString());
        Assert.Equal(440, system.Session.Computer.Sound.Voices[1].Frequency);
        system.Expect("\n1\n");
        Assert.True(system.Session.RunUntil(s => s.Computer.Sound.Voices[1] is { Frequency: 0, Side: 0 }, 5_000_000), system.Session.Computer.Sound.Voices[1].ToString());
    }

    /// <summary>Envelope and side stay with the voice until the program ends, and the next one finds a voice like after a reset.</summary>
    [Fact]
    public void A_program_gives_its_voice_an_envelope_and_a_side()
    {
        ShellSystem system = ShellSystem.Boot(
            (@"C:\T\FADE.EXE", Head + "int main(void) { dos_side(1, -1); dos_voice(1, 440, -1, 9); dos_envelope(1, 0t---0-, -1); while (1) dos_sleep(1000); }"),
            (@"C:\T\OTHER.EXE", Head + "int main(void) { printf(\"%d %d\\n\", dos_side(1, 1), dos_envelope(1, 1, 0)); dos_voice(1, 300, 0, 5); while (1) dos_sleep(1000); }"),
            (@"C:\T\ODD.EXE", Head + "int main(void) { printf(\"%d %d %d %d %d\\n\", dos_side(2, 0), dos_side(0, 2), dos_envelope(-2, 1, 0), dos_envelope(0, 21523361, 0), dos_envelope(0, 1, 5)); return 0; }"));
        Assert.Equal("-13 -13 -13 -13 -13", system.Run(@"\t\odd"));
        Start(system, @"\t\fade &", 0, 0, 440);
        Assert.True(system.Session.RunUntil(s => s.Computer.Sound.Voices[2] is { Volume: 5, Side: -1, Row: 0 }, 5_000_000), system.Session.Computer.Sound.Voices[2].ToString());
        // While it belongs to somebody, nobody else changes how it sounds. Who takes it over begins in the middle.
        Start(system, @"\t\other &", 0, 0, 300);
        Assert.True(system.Screen.Contains("-5 -5", StringComparison.Ordinal), system.Screen);
        Assert.Equal((5, 0), (system.Session.Computer.Sound.Voices[2].Volume, system.Session.Computer.Sound.Voices[2].Side));
        Start(system, "kill other", 0, 0, 0);
        Assert.Equal(new(0, 5, 0), system.Session.Computer.Sound.Voices[2]);
    }

    /// <summary>The sample C:\SAMPLES\BELLS.C: six orders of three bells, each on its own side, and the first one once more.</summary>
    [Fact]
    public void Three_bells_ring_all_their_orders()
    {
        ShellSystem system = ShellSystem.BootAsShipped();
        List<int> heard = [];
        HashSet<(int, int)> sides = [];
        system.Session.Computer.Sound.Changed += (int voice, TernarySim.Machine.VoiceState state) =>
        {
            if (state.Row != 0)
            {
                heard.Add(voice);
                sides.Add((voice, state.Side));
            }
        };
        system.Session.Type("\\samples\\bells\n");
        system.Session.RunFor(80_000_000);
        Assert.True(heard.Count == 21, $"{heard.Count} strikes\n{system.Screen}");
        Assert.Equal([(-1, -1), (0, 0), (1, 1)], sides.Order());
        string[] orders = [.. heard.Chunk(3).Select(order => string.Join(' ', order))];
        Assert.Equal(7, orders.Length);
        Assert.Equal(6, orders.Distinct().Count());
        Assert.Equal(orders[0], orders[6]);
    }
}
