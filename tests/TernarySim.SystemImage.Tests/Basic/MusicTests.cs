using TernarySim.Machine;

namespace TernarySim.SystemImage.Tests.Basic;

/// <summary>PLAY "MB", PLAY(0) and SOUND behind a program that goes on, and the silence afterwards.</summary>
public sealed class MusicTests
{
    private const string Prompt = "\nC:\\T>";
    private const string Long = "PLAY \"MB ML T60 O3 L1 A A A A\"\n";

    private static bool Sounds(BasicSystem system)
    {
        return system.Session.Computer.Sound.Voices.Any((VoiceState v) => v.Frequency != 0);
    }

    private static BasicSystem Run(string program)
    {
        BasicSystem system = BasicSystem.Boot((@"C:\T\M.BAS", program));
        system.Session.Type("CLS\nBASIC M\n");
        return system;
    }

    private static void ExpectSilence(BasicSystem system)
    {
        for (int i = 0; i < 40; i++)
        {
            Assert.False(Sounds(system), "There is still a tone.\n" + system.Screen);
            system.Session.RunFor(100_000);
        }
    }

    [Fact]
    public void The_program_goes_on_while_the_music_plays()
    {
        BasicSystem system = Run("""
            t = TIMER
            PLAY "MB T120 O3 L4 A P4 >A"
            PRINT "waiting"; PLAY(0); TIMER - t < 0.3
            DO WHILE PLAY(0): n = n + 1: LOOP
            PRINT "over"; n > 100; TIMER - t > 1.4; TIMER - t < 1.8
            """);
        List<int> heard = [];
        system.Session.Computer.Sound.Changed += (int voice, VoiceState state) =>
        {
            if (state.Frequency != 0 && (heard.Count == 0 || heard[^1] != state.Frequency))
            {
                heard.Add(state.Frequency);
            }
        };
        system.Expect("over 1  1  1");
        Assert.Contains("waiting 3  1", system.Screen);
        Assert.Equal([440, 880], heard);
        system.Expect(Prompt);
        ExpectSilence(system);
    }

    /// <summary>SOUND hertz, milliseconds, side, envelope: both may be left out, and both work behind the program, too.</summary>
    [Fact]
    public void A_sound_has_a_side_and_an_envelope()
    {
        BasicSystem system = Run("""
            SOUND 500, 200, -1
            SOUND 600, 200, 1, 0tTTT
            PLAY "MB": SOUND 700, 200, , 0tT0T
            SOUND 800, 200
            DO WHILE PLAY(0): LOOP
            ON ERROR GOTO wrong
            SOUND 900, 100, 2
            wrong: PRINT "over"; ERR
            """);
        List<(int, int, bool)> heard = [];
        system.Session.Computer.Sound.Changed += (int voice, VoiceState state) =>
        {
            if (state.Frequency != 0)
            {
                bool shaped = state.Row != 0 || heard.Any(h => h.Item1 == state.Frequency && h.Item3);
                heard.RemoveAll(h => h.Item1 == state.Frequency);
                heard.Add((state.Frequency, state.Side, shaped));
            }
        };
        system.Expect("over 5");
        Assert.Equal([(500, -1, false), (600, 1, true), (700, 0, true), (800, 0, false)], heard);
    }

    [Fact]
    public void Foreground_waits_for_what_plays_and_a_tune_needs_no_settings()
    {
        BasicSystem system = Run("""
            t = TIMER: PLAY "C": PRINT "usual"; TIMER - t > 0.45; TIMER - t < 0.6; PLAY(0)
            t = TIMER: PLAY "MB C C": PLAY "MF": PRINT "waited"; TIMER - t > 0.9; PLAY(0)
            t = TIMER: PLAY "MB": SOUND 500, 300: SOUND 600, 300: PRINT "sounds"; PLAY(0); TIMER - t < 0.2
            SOUND 0, 0: PRINT "off"; PLAY(0)
            t = TIMER: PLAY "MF": SOUND 500, 300: PRINT "front"; TIMER - t > 0.29
            PLAY "MB T255 L64": FOR i = 1 TO 300: PLAY "C": NEXT: PRINT "many"; PLAY(0) > 200
            """);
        system.Expect("many 1", 200_000_000);
        Assert.Contains("usual 1  1  0\nwaited 1  0\nsounds 2  1\noff 0\nfront 1\n", system.Screen);
        system.Expect(Prompt);
        ExpectSilence(system);
    }

    [Theory]
    [InlineData("END", Prompt)]
    [InlineData("PRINT 1 / 0", "I cannot divide by zero")]
    [InlineData("PLAY \"Q\"", "PLAY does not know Q")]
    [InlineData("SYSTEM", Prompt)]
    public void Silence_when_the_program_ends(string statement, string answer)
    {
        BasicSystem system = Run(Long + "SLEEP 0.5: PRINT \"now\": SLEEP 0.5\n" + statement + "\n");
        system.Expect("now");
        Assert.True(Sounds(system));
        system.Expect(answer);
        system.Expect(Prompt);
        ExpectSilence(system);
    }

    [Fact]
    public void Silence_after_ctrl_C_and_after_kill()
    {
        BasicSystem system = Run(Long + "DO: LOOP\n");
        Assert.True(system.Session.RunUntil((HeadlessSession _) => Sounds(system), 50_000_000));
        system.CtrlC().Expect("Stopped in line 2");
        system.Expect(Prompt);
        ExpectSilence(system);
        system.Session.Type("CLS\nBASIC M &\n");
        Assert.True(system.Session.RunUntil((HeadlessSession _) => Sounds(system), 50_000_000));
        system.Session.Type("KILL BASIC\n");
        Assert.True(system.Session.RunUntil((HeadlessSession _) => !Sounds(system), 50_000_000));
        ExpectSilence(system);
    }

    [Fact]
    public void At_the_prompt_the_music_goes_on_behind_the_next_line()
    {
        BasicSystem system = BasicSystem.Boot();
        system.Session.Type("CLS\nBASIC\n");
        system.Expect("Ok");
        system.Type(Long).Type("PRINT 1 + 1\n").Expect(" 2\nOk");
        Assert.True(Sounds(system));
        system.Type("NEW\n");
        ExpectSilence(system);
    }

    [Theory]
    [InlineData("ON PEN(3) GOSUB 10")]
    [InlineData("ON STRIG(1) GOSUB 10")]
    public void There_are_no_events_for_missing_devices_and_BASIC_says_so(string statement)
    {
        BasicSystem system = Run("10 " + statement + "\n");
        system.Expect("no light pen and no joystick");
    }
}
