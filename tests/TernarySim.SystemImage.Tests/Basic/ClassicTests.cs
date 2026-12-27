using TernarySim.Storage;

namespace TernarySim.SystemImage.Tests.Basic;

/// <summary>What BASIC has of the classic dialects since 2026-12-26: events, SHELL, WRITE, LSET and others. The programs of
/// Classic.txt run in one go; an expected line that begins with @ is an error message, and the program ends with 1 then.</summary>
public sealed class ClassicTests
{
    private static readonly Lazy<Dictionary<string, (string Actual, string Expected)>> Runs = new(() => ProgramTests.RunFile("Classic.txt"));

    public static TheoryData<string> Names => ProgramTests.Names("Classic.txt");

    [Theory]
    [MemberData(nameof(Names))]
    public void A_classic_program_prints_what_it_should(string name)
    {
        (string actual, string expected) = Runs.Value[name];
        int exit = expected.Contains("\n@", StringComparison.Ordinal) ? 1 : 0;
        Assert.Equal(expected.Replace("\n@", "\n") + $"\nexit {exit}", actual);
    }

    [Fact]
    public void Keys_call_their_lines_and_do_not_reach_INKEY()
    {
        BasicSystem system = BasicSystem.Boot((@"C:\T\K.BAS", """
            ON KEY(2) GOSUB F2
            ON KEY(11) GOSUB Up
            ON KEY(15) GOSUB CtrlS
            KEY 15, CHR$(4) + "S"
            KEY(2) ON: KEY(11) ON: KEY(15) ON
            PRINT "ready"
            DO
              k$ = INKEY$
              IF k$ <> "" THEN PRINT "key "; k$
            LOOP UNTIL k$ = "q"
            KEY(2) OFF
            PRINT "off"
            DO: k$ = INKEY$: LOOP UNTIL LEN(k$) = 2
            PRINT "code"; ASC(MID$(k$, 2))
            END
            F2: PRINT "F2 pressed": RETURN
            Up: PRINT "up": RETURN
            CtrlS: PRINT "ctrl s": RETURN
            """));
        system.Session.Type("BASIC K.BAS\n");
        system.Expect("ready");
        system.Press(97);
        system.Expect("F2 pressed");
        system.Press(38);
        system.Expect("up");
        system.Press('S', '\u0013', ctrl: true);
        system.Expect("ctrl s");
        system.Press('S', 's');
        system.Expect("key s");
        system.Press('Q', 'q');
        system.Expect("off");
        system.Press(97);
        system.Expect("code 97");
        Assert.Equal(2, system.Screen.Split("F2 pressed").Length);
    }

    [Fact]
    public void The_words_behind_the_file_are_COMMAND()
    {
        BasicSystem system = BasicSystem.Boot((@"C:\T\C.BAS", "PRINT \"[\"; COMMAND$; \"]\"\n"));
        system.Type("BASIC C.BAS one  \"two words\" /x");
        system.Session.Type("\n");
        system.Expect("[one two words /x]");
    }

    [Fact]
    public void CHAIN_goes_to_a_line_and_leaves_the_files_open()
    {
        BasicSystem system = BasicSystem.Boot(
            (@"C:\T\A.BAS", "OPEN \"F.TXT\" FOR OUTPUT AS #1\nPRINT #1, \"from a\"\nCHAIN \"B\", 100\n"),
            (@"C:\T\B.BAS", "10 PRINT \"wrong\"\n100 PRINT #1, \"from b\"\n110 CLOSE\n120 PRINT \"finished\"\n"));
        system.Session.Type("BASIC A.BAS\n");
        system.Expect("finished");
        Assert.DoesNotContain("wrong", system.Screen);
        TfsVolume volume = system.CheckedVolume();
        Assert.Equal("from a\nfrom b\n", volume.ReadText(@"C:\T\F.TXT"));
    }

    [Fact]
    public void The_check_warns_of_POKE_and_OUT()
    {
        Dictionary<string, string> outputs = BasicSystem.RunAll([("PK", "a = 1\nPOKE 5000, a\nOUT 3, 1\n")], options: "/C ");
        Assert.Equal("PK.BAS(2): warning: POKE and OUT reach into the running machine. A wrong place can stop it\nexit 0", outputs["PK"].TrimEnd());
    }
}
