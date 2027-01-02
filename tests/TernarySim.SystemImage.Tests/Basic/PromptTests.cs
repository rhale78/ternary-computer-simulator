using TernarySim.Storage;

namespace TernarySim.SystemImage.Tests.Basic;

/// <summary>What somebody at the keyboard does: the prompt, its commands, Ctrl+C, and what BASIC leaves behind.</summary>
public sealed class PromptTests
{
    private static BasicSystem Start(params (string Path, string Text)[] files)
    {
        BasicSystem system = BasicSystem.Boot(files);
        system.Session.Type("CLS\nBASIC\n");
        return system.Expect("Ok");
    }

    [Fact]
    public void Lines_are_stored_listed_and_run()
    {
        BasicSystem system = Start();
        system.Type("20 PRINT i\n10 for i = 1 TO 3\n30 NEXT\n15 GOTO 30\n15\nLIST\n");
        Assert.Contains("LIST\n10 for i = 1 TO 3\n20 PRINT i\n30 NEXT\nOk", system.Screen);
        system.Type("RUN\n").Expect("RUN\n 1\n 2\n 3\nOk");
        system.Type("PRINT i * 10\n").Expect("\n 40\nOk");
        system.Type("LIST 20-\n").Expect("LIST 20-\n20 PRINT i\n30 NEXT\nOk");
        system.Type("DELETE 20\nLIST\n").Expect("LIST\n10 for i = 1 TO 3\n30 NEXT\nOk");
    }

    [Fact]
    public void A_line_without_a_number_runs_at_once()
    {
        BasicSystem system = Start();
        system.Type("a = 5: b$ = \"x\"\nFOR i = 1 TO 3: PRINT a * i; b$: NEXT\n").Expect(" 5 x\n 10 x\n 15 x\nOk");
        system.Type("PRINT 1 +\n").Expect("PRINT 1 +\nI expected a value here: a number, a text or a name\nOk");
        system.Type("PRINT 1 / 0\n").Expect("PRINT 1 / 0\nI cannot divide by zero\nOk");
        system.Type("GOTO 100\n").Expect("GOTO 100\nThere is no line 100\nOk");
    }

    [Fact]
    public void Functions_of_the_program_work_at_the_prompt()
    {
        BasicSystem system = Start();
        system.Type("10 PRINT Twice(4)\n20 FUNCTION Twice (n)\n30 Twice = 2 * n\n40 END FUNCTION\nRUN\n").Expect("RUN\n 8\nOk");
        system.Type("PRINT Twice(21)\n").Expect("\n 42\nOk");
    }

    [Fact]
    public void Renum_changes_the_jumps_too()
    {
        BasicSystem system = Start();
        system.Type("5 ON x GOTO 7, 9\n7 IF x THEN 9 ELSE 5\n9 PRINT 7: GOSUB 5\nRENUM 100, 50\nLIST\n");
        Assert.Contains("LIST\n100 ON x GOTO 150, 200\n150 IF x THEN 200 ELSE 100\n200 PRINT 7: GOSUB 100\nOk", system.Screen);
        system.Type("300 GOTO 5\nRENUM\n").Expect("Line 300 refers to line 5, which is not there");
        system.Type("LIST 300\n").Expect("LIST 300\n300 GOTO 5\nOk");
    }

    [Fact]
    public void Save_and_load()
    {
        BasicSystem system = Start((@"C:\T\PLAIN.BAS", "' a file without numbers\nstart:\n  PRINT \"plain\"\n"));
        system.Type("10 PRINT \"saved\"\nSAVE \"ONE\"\nNEW\nLIST\nLOAD ONE\nRUN\n").Expect("RUN\nsaved\nOk");
        system.Type("CLS\nLOAD \"PLAIN\"\nLIST\nRUN\n").Expect("LIST\n10 ' a file without numbers\n20 start:\n30   PRINT \"plain\"\nOk\nRUN\nplain\nOk");
        system.Type("40 PRINT 2\nSAVE\nFILES\n").Expect("ONE.BAS");
        system.Type("SYSTEM\n").Expect("C:\\T>");
        TfsVolume volume = system.CheckedVolume();
        Assert.Equal("10 PRINT \"saved\"\n", volume.ReadText(@"C:\T\ONE.BAS"));
        Assert.Equal("' a file without numbers\nstart:\n  PRINT \"plain\"\nPRINT 2\n", volume.ReadText(@"C:\T\PLAIN.BAS"));
    }

    [Fact]
    public void Errors_types_and_clear_at_the_prompt()
    {
        BasicSystem system = Start();
        system.Type("DEFINT A-C\na = 2.7: PRINT a; a%\n").Expect("\n 3  3\nOk");
        system.Type("DIM n AS STRING\nn = \"text\": PRINT n\n").Expect("\ntext\nOk");
        system.Type("CLEAR\nPRINT a; n; 7\n").Expect("\n 0  7\nOk");
        system.Type("ERROR 11\n").Expect("ERROR 11\nI cannot divide by zero\nOk");
        system.Type("ON ERROR GOTO 10\n").Expect("ON ERROR works only in a program, not at the prompt");
        system.Type("CLS\nRESUME\n").Expect("RESUME works only in a program, not at the prompt");
        system.Type("NEW\na = 2.7: PRINT a\n").Expect("\n 2.7\nOk");
    }

    [Fact]
    public void Renum_and_save_know_the_lines_of_error_handlers()
    {
        BasicSystem system = Start();
        system.Type("5 ON ERROR GOTO 9\n6 PRINT 1 / 0\n7 ON ERROR GOTO 0\n8 END\n9 PRINT ERL: RESUME 7\nRENUM\nLIST\n");
        Assert.Contains("LIST\n10 ON ERROR GOTO 50\n20 PRINT 1 / 0\n30 ON ERROR GOTO 0\n40 END\n50 PRINT ERL: RESUME 30\nOk", system.Screen);
        system.Type("RUN\n").Expect("RUN\n 20\nOk");
    }

    [Fact]
    public void A_handler_belongs_to_the_running_program()
    {
        BasicSystem system = Start();
        system.Type("10 ON ERROR GOTO 30\n20 READ a: PRINT a: STOP\n25 END\n30 PRINT \"handled\": RESUME NEXT\n40 SUB Bad\n50 PRINT 1 / 0\n60 END SUB\n70 DATA &HFF\nRUN\n");
        system.Expect(" 255\nStopped in line 20\nOk");
        system.Type("Bad\n").Expect("Line 50: I cannot divide by zero\n50 PRINT 1 / 0\nOk");
        system.Type("CLS\nPRINT 1 / 0\n").Expect("I cannot divide by zero\nOk");
        Assert.DoesNotContain("handled", system.Screen);
    }

    /// <summary>Ctrl+C is not an error: it ends the program, also while it looks after an error.</summary>
    [Fact]
    public void Ctrl_C_is_no_error_for_the_program()
    {
        BasicSystem system = Start();
        system.Type("10 ON ERROR GOTO 40\n20 PRINT 1 / z\n30 PRINT \"after\": END\n40 WHILE k = 0: WEND: RESUME NEXT\nRUN\n").CtrlC();
        system.Expect("Stopped in line 40\nOk");
        system.Type("PRINT ERR: k = 1\nCONT\n").Expect(" 11\nOk\nCONT\nafter\nOk");
    }

    [Fact]
    public void Width_makes_the_lines_shorter()
    {
        BasicSystem system = Start();
        system.Type("WIDTH 10: PRINT STRING$(25, \"x\")\n").Expect("\nxxxxxxxxxx\nxxxxxxxxxx\nxxxxx\nOk");
        system.Type("WIDTH 80: PRINT STRING$(25, \"y\")\n").Expect("\n" + new string('y', 25) + "\nOk");
        system.Type("WIDTH 40, 43\n").Expect("The screen has 25 rows and 80 columns\nOk");
    }

    [Fact]
    public void Stop_and_cont()
    {
        BasicSystem system = Start();
        system.Type("10 FOR i = 1 TO 2\n20 STOP\n30 PRINT \"i is\"; i\n40 NEXT\nRUN\n").Expect("Stopped in line 20\nOk");
        system.Type("PRINT i + 100\ni = 7\nCONT\n").Expect(" 101\nOk\ni = 7\nOk\nCONT\ni is 7\nOk");
        system.Type("CONT\n").Expect("There is nothing to go on with");
    }

    [Fact]
    public void Ctrl_C_stops_a_loop_and_cont_goes_on()
    {
        BasicSystem system = Start();
        system.Type("10 n = n + 1: GOTO 10\nRUN\n", 20_000_000).CtrlC().Expect("Stopped in line 10\nOk");
        system.Type("PRINT n > 100; can\nCONT\n", 20_000_000).CtrlC();
        system.Type("PRINT \"alive\"\n").Expect("\nalive\nOk");
    }

    [Theory]
    [InlineData("SLEEP 1000")]
    [InlineData("SLEEP")]
    [InlineData("INPUT a")]
    [InlineData("WHILE 1: WEND")]
    [InlineData("DO: a$ = INKEY$: LOOP")]
    [InlineData("FOR i = 1 TO 1E9: NEXT")]
    [InlineData("SOUND 0, 100000")]
    public void Ctrl_C_stops_everything_that_waits(string statement)
    {
        BasicSystem system = Start();
        system.Type("10 " + statement + "\nRUN\n", 10_000_000).CtrlC().Expect("Stopped in line 10\nOk", 20_000_000);
        system.Type("PRINT 1 + 1\n").Expect("\n 2\nOk");
    }

    [Fact]
    public void Ctrl_C_works_when_many_keys_are_waiting()
    {
        BasicSystem system = Start();
        system.Type("10 GOTO 10\nRUN\n", 10_000_000);
        for (int i = 0; i < 200; i++)
        {
            system.Session.Computer.Keyboard.Press('X', 'x');
        }
        system.Session.RunFor(50_000_000);
        system.Session.Computer.Keyboard.Press('C', '\u0003', ctrl: true);
        system.Expect("Stopped in line 10\nOk", 50_000_000);
    }

    [Fact]
    public void Held_keys_are_seen_and_old_programs_keep_a_variable_with_this_name()
    {
        BasicSystem system = Start();
        system.Type("""
            NEW
            10 HELD = 5: PRINT HELD; HELD(37)
            20 IF NOT HELD(37) THEN 20
            30 PRINT "down"
            40 IF HELD(37) THEN 40
            50 PRINT "up"
            RUN

            """.ReplaceLineEndings("\n")).Expect(" 5 -1");
        system.Session.Computer.Keyboard.Press(37);
        system.Expect("\ndown");
        system.Session.Computer.Keyboard.Release(37);
        system.Expect("\nup\nOk");
    }

    /// <summary>The page puts a gamepad on bank B of the header: three levels for a stick, two buttons on a pin.</summary>
    [Fact]
    public void A_gamepad_is_read_with_stick_and_strig()
    {
        BasicSystem system = Start();
        system.Session.Computer.Header[9] = -1;
        system.Session.Computer.Header[12] = 1;
        system.Session.Computer.Header[13] = 1;
        system.Session.Computer.Header[17] = -1;
        system.Type("STICK = 7\nPRINT STICK; STICK(0); STICK(1); STICK(3); STRIG(0); STRIG(4); \"end\"\n").Expect(" 7 -1  0  1  1 -1 end");
        system.Type("PRINT STICK(4)\n").Expect("STICK takes 0 to 3");
    }

    [Fact]
    public void Typing_ahead_loses_nothing()
    {
        BasicSystem system = Start();
        string expected = string.Concat(Enumerable.Range(1, 12).Select(i => $"{i * 10} PRINT \"this is line number {i}\"\n"));
        system.Type("CLS\n" + expected + "LIST\n").Expect("LIST\n" + expected + "Ok");
    }

    [Fact]
    public void What_is_typed_during_a_program_goes_to_the_shell()
    {
        BasicSystem system = BasicSystem.Boot((@"C:\T\BUSY.BAS", "FOR i% = 1 TO 60000: NEXT\nSLEEP 1\nINPUT a$\nPRINT \"got \"; a$\n"));
        system.Session.Type("BASIC BUSY.BAS\nanswer\nECHO after\n");
        system.Expect("got answer\n").Expect("\nafter\n");
    }

    [Fact]
    public void A_short_touch_of_ctrl_C_is_enough()
    {
        BasicSystem system = BasicSystem.Boot((@"C:\T\BUSY.BAS", "PRINT \"busy\"\nDO: x = SIN(1): LOOP\n"));
        system.Session.Type("BASIC BUSY.BAS\n");
        system.Expect("\nbusy\n");
        system.Session.Computer.Keyboard.Press('C', '\u0003', ctrl: true);
        system.Session.RunFor(200_000);        // 40 ms
        system.Session.Computer.Keyboard.Release('C', '\u0003');
        system.Expect("Stopped in line 2\nC:\\T>");
    }

    [Fact]
    public void Ctrl_C_at_the_prompt_only_ends_the_line()
    {
        BasicSystem system = Start();
        system.Type("PRINT 12").CtrlC().Expect("PRINT 12^C\nOk");
        system.Type("PRINT 3\n").Expect("\n 3\nOk");
    }

    [Fact]
    public void Lines_are_edited_and_remembered()
    {
        BasicSystem system = Start();
        system.Type("PRINT 125");
        system.Press(37).Press(8, '\b').Press(36).Press(39).Press(35).Type("\n").Expect("\n 15\nOk");
        system.Press(38).Type("0\n").Expect("PRINT 150\n 150\nOk");
    }

    [Fact]
    public void A_file_runs_and_ctrl_C_returns_to_the_shell()
    {
        BasicSystem system = BasicSystem.Boot((@"C:\T\LOOP.BAS", "PRINT \"running\"\nagain: GOTO again\n"));
        system.Session.Type("BASIC LOOP.BAS\n");
        system.Expect("\nrunning\n");
        system.CtrlC().Expect("Stopped in line 2\nC:\\T>");
        system.Type("ECHO code %ERRORLEVEL%\n").Expect("\ncode 1\n");
    }

    [Fact]
    public void Trace_shows_the_lines()
    {
        BasicSystem system = Start();
        system.Type("10 a = 1\n20 PRINT a\nTRON\nRUN\nTROFF\nRUN\n").Expect("RUN\n[10][20] 1\nOk\nTROFF\nOk\nRUN\n 1\nOk");
    }

    [Fact]
    public void Variables_do_not_pile_up_and_errors_leave_the_prompt_usable()
    {
        BasicSystem system = Start();
        for (int i = 0; i < 12; i++)
        {
            system.Session.Type("FOR i = 1 TO 3: a$ = a$ + \"x\": NEXT: DIM q(1000): PRINT 1 / 0\nERASED\n");
        }
        system.Type("CLS\nPRINT LEN(a$)\n").Expect("PRINT LEN(a$)\n 36\nOk");
    }

    /// <summary>Two million elements lie in the upper RAM. A size that no memory has is refused.</summary>
    [Fact]
    public void Large_arrays_go_to_the_upper_RAM()
    {
        BasicSystem system = Start();
        system.Type("DIM big%(2000000)\nbig%(2000000) = 17: big%(0) = 4: PRINT big%(2000000) + big%(0)\n").Expect(" 21");
        system.Type("DIM large%(3000000)\n").Expect("There is not enough memory for an array of this size");
    }

    [Fact]
    public void Memory_and_processes_are_as_before()
    {
        BasicSystem system = BasicSystem.Boot(
            volume =>
            {
                SystemBuilder.InstallProgram(volume, @"C:\BIN\MEM.EXE", BasicSystem.BuildProgram("bin/mem"));
                SystemBuilder.InstallProgram(volume, @"C:\BIN\PS.EXE", BasicSystem.BuildProgram("bin/ps"));
            },
            (@"C:\T\BIG.BAS", "DIM a(5000), t$(500)\nOPEN \"X.DAT\" FOR OUTPUT AS #1\nFOR i = 0 TO 500: t$(i) = STRING$(300, \"x\"): NEXT\nSCREEN 1\nPRINT SQR(-1)\n"));
        // The shared libraries of BASIC stay in memory until somebody needs the room, so the first look comes behind its first start (2027-01-02).
        system.Type("BASIC\n").Expect("Ok");
        system.Type("SYSTEM\n");
        string before = Look(system);
        system.Type("CLS\nBASIC BIG.BAS\n", 50_000_000).Expect("There is no square root");
        Assert.Equal(before, Look(system));
        system.Type("CLS\nBASIC\n").Expect("Ok");
        system.Type("LOAD BIG\nRUN\n", 100_000_000).Expect("There is no square root");
        system.Type("SYSTEM\n");
        Assert.Equal(before, Look(system));
        Assert.Equal(0, system.Session.Computer.Video.Mode);
        system.CheckedVolume();
    }

    private static string Look(BasicSystem system)
    {
        system.Type("CLS\nMEM\nPS\n", 20_000_000);

        // The processor times and the numbers of the new processes are all that may change.
        string screen = System.Text.RegularExpressions.Regex.Replace(system.Screen, @" *\d+\.\d+ *s?", " time ");
        screen = System.Text.RegularExpressions.Regex.Replace(screen, @"(?m)^ *\d+(?=.*\b(MEM|PS)\b)", "pid");
        return System.Text.RegularExpressions.Regex.Replace(screen, @"(?<=[·.]{20}\d*)\d", "#");       // the map of MEM
    }

    [Fact]
    public void Edit_changes_the_program()
    {
        BasicSystem system = BasicSystem.Boot(volume => SystemBuilder.InstallProgram(volume, @"C:\BIN\EDIT.EXE", BasicSystem.BuildProgram("bin/edit")));
        system.Session.Type("BASIC\n");
        system.Expect("Ok").Type("10 PRINT \"old\"\nEDIT 10\n", 30_000_000).Expect("NONAME.BAS");
        system.Type("5 PRINT \"new\"\n");
        system.Session.Press('S', 's', ctrl: true);
        system.Session.Press('X', 'x', alt: true);
        system.Session.RunFor(50_000_000);
        system.Type("RUN\n", 30_000_000);
        Assert.Contains("RUN\nnew\nold\nOk", system.Screen);
        system.Type("SYSTEM\n");
        Assert.False(system.CheckedVolume().Exists(@"C:\T\NONAME.BAS"));
    }

    [Fact]
    public void A_word_that_contains_tron_does_not_switch_the_trace_on()
    {
        BasicSystem system = Start();
        system.Type("10 PRINT \"ELECTRON\"\nRUN\nCLS\nRUN\n");
        Assert.Contains("RUN\nELECTRON\nOk", system.Screen);
        system.Type("10 TRON\n20 PRINT 2\nRUN\nNEW\n10 PRINT 3\nCLS\nRUN\n");
        Assert.Contains("RUN\n 3\nOk", system.Screen);
    }

    [Fact]
    public void Files_stay_open_between_lines_typed_at_the_prompt()
    {
        BasicSystem system = Start();
        system.Type("OPEN \"Q.DAT\" FOR OUTPUT AS #1\nPRINT #1, \"hello\"\nCLOSE #1\nCLS\n");
        system.Type("OPEN \"Q.DAT\" FOR INPUT AS #1\nLINE INPUT #1, a$\nPRINT a$; EOF(1)\n").Expect("PRINT a$; EOF(1)\nhello 1\nOk");
        system.Type("NEW\nCLOSE #1\n").Expect("The file #1 is not open");
    }

    [Fact]
    public void Cont_sleeps_as_long_as_before()
    {
        BasicSystem system = Start();
        system.Type("10 SLEEP 2\n20 PRINT \"done\"\nRUN\n").CtrlC().Expect("Stopped in line 10");
        system.Type("CONT\n").Expect("CONT\ndone\n", 20_000_000);
    }

    [Fact]
    public void Jumps_from_the_prompt()
    {
        BasicSystem system = Start();
        system.Type("10 PRINT \"one\"\n20 PRINT \"two\"\nGOTO 20\n").Expect("Line 20 is not translated yet. RUN the program first");
        system.Type("CLS\nRUN 20\n").Expect("RUN 20\ntwo\nOk");
        system.Type("CLS\nGOTO 20\n").Expect("GOTO 20\ntwo\nOk");
        system.Type("RUN 30\n").Expect("There is no line 30");
    }

    [Fact]
    public void Help_does_not_disturb_a_stopped_program()
    {
        BasicSystem system = Start();
        system.Type("10 OPEN \"X.DAT\" FOR OUTPUT AS #9\n20 STOP\n30 PRINT #9, \"ok\": PRINT \"written\"\nRUN\nHELP\n  CONT\n").Expect("CONT\nwritten\nOk");
    }

    [Fact]
    public void A_file_that_cannot_be_loaded_leaves_nothing_behind()
    {
        BasicSystem system = Start((@"C:\T\LONG.BAS", "PRINT 1\nPRINT \"" + new string('x', 300) + "\"\n"), (@"C:\T\EDGE.BAS", "PRINT 1: GOTO 30\nREM " + new string('x', 238) + "\nPRINT 2\n"));
        system.Type("LOAD \"LONG\"\n").Expect("Line 2 of this file is too long (242 characters are the limit)");
        system.Type("CLS\nLIST\nRUN\n").Expect("LIST\nOk\nRUN\nOk");
        system.Type("LOAD \"EDGE\"\nSAVE \"EDGE2\"\nLOAD \"EDGE2\"\nCLS\nRUN\n").Expect("RUN\n 1\n 2\nOk");
    }

    [Fact]
    public void Renum_never_writes_past_the_end_of_a_line()
    {
        BasicSystem system = Start((@"C:\T\WIDE.BAS", "1 ON x GOTO " + string.Join(',', Enumerable.Repeat("1", 28)) + ": REM " + new string('y', 160) + "\n2 PRINT 0t: PRINT 1E9999\n"));
        system.Type("LOAD \"WIDE\"\nRENUM 1000000\n").Expect("Line 1 would become too long");
        system.Type("SAVE \"WIDE2\"\nPRINT 5\n").Expect("PRINT 5\n 5\nOk");
    }

    /// <summary>A disk with room for the system and little else.</summary>
    [Fact]
    public void A_full_disk_is_reported_and_never_ignored()
    {
        BasicSystem system = BasicSystem.Boot(
            volume => volume.WriteText(@"C:\FILL.DAT", new string('x', (volume.FreeSectors - 4) * 729)),
            (@"C:\T\LOOP.BAS", "OPEN \"L.DAT\" FOR OUTPUT AS #1\nDO: PRINT #1, STRING$(200, \"x\"): LOOP\n"),
            (@"C:\T\END.BAS", "OPEN \"E.DAT\" FOR OUTPUT AS #1\nPRINT #1, STRING$(100, \"x\")\n"),
            (@"C:\T\SHOW.BAS", "DO: PRINT STRING$(200, \"x\"): LOOP\n"),
            (@"C:\T\TYPED.TXT", "PRINT STRING$(5000, \"x\")\nPRINT STRING$(5000, \"x\")\nPRINT 5\nSYSTEM\n"));
        system.Type("CLS\nBASIC LOOP\n", 30_000_000).Expect("Line 2: The disk is full\n");
        system.Type("CLS\nBASIC END\nECHO code %ERRORLEVEL%\n", 30_000_000).Expect("The file could not be written to its end. Is the disk full?\n").Expect("\ncode 1\n");
        system.Type("CLS\nDEL E.DAT\nBASIC SHOW > S.TXT\nECHO code %ERRORLEVEL%\n", 30_000_000).Expect("Line 1: The disk is full\n").Expect("\ncode 1\n");
        system.Type("CLS\nBASIC < TYPED.TXT > S.TXT\nECHO code %ERRORLEVEL%\n", 60_000_000).Expect("\ncode 1\n");
        system.Type("CLS\nBASIC\n10 PRINT 1\nSAVE \"Q\"\n", 10_000_000).Expect("Is the disk full?");
        system.Type("SYSTEM\n").Expect("C:\\T>");
    }

    /// <summary>
    /// One touch of Ctrl+C, at many different moments of a program that does a little of everything. At the prompt BASIC
    /// takes every key and hears the shortest touch. After BASIC FILE the keys typed ahead belong to the shell, and BASIC
    /// looks only while Ctrl is down; so the touch has to last longer than one operation of the disk.
    /// </summary>
    [Theory]
    [InlineData("BASIC\nLOAD ALL\nRUN\n", 100_000, "Ok")]
    [InlineData("BASIC ALL\n", 400_000, "C:\\T>")]
    public void Ctrl_C_at_any_moment(string start, int cycles, string prompt)
    {
        const string Program = """
            DO
              n% = n% + 1
              OPEN "T.DAT" FOR OUTPUT AS #1
              FOR i% = 1 TO 5: PRINT #1, SQR(i%); STRING$(i%, "x"): NEXT
              CLOSE #1
              OPEN "T.DAT" FOR INPUT AS #1
              WHILE NOT EOF(1): LINE INPUT #1, a$: b$ = LEFT$(b$ + a$, 500): WEND
              CLOSE #1
              Deep 5
              SCREEN 1: LINE (0, 0)-(242, 161), n%, BF: PAINT (5, 5), 77: PRINT "picture": SCREEN 0
              PRINT n%; Used(3)
            LOOP
            SUB Deep (n)
              DIM t$(5): t$(n) = STRING$(n, "*")
              IF n > 0 THEN Deep n - 1 ELSE SLEEP 0.05
            END SUB
            FUNCTION Used (n)
              Used = SIN(n) + EXP(n)
            END FUNCTION
            """;
        BasicSystem system = BasicSystem.Boot((@"C:\T\ALL.BAS", Program));
        for (int i = 0; i < 25; i++)
        {
            system.Session.Type("CLS\n" + start);
            system.Session.RunUntil(s => s.KeysWaiting == 0);
            system.Session.RunFor(5_000_000 + (i * 377_777));   // BASIC itself is loaded by then
            system.Session.Computer.Keyboard.Press('C', '\u0003', ctrl: true);
            system.Session.RunFor(cycles);
            system.Session.Computer.Keyboard.Release('C', '\u0003');
            Assert.True(system.Session.RunUntilScreenContains("Stopped in line", 20_000_000), $"Moment {i}: mode {system.Session.Computer.Video.Mode}\n{system.Screen}");
            system.Expect(prompt, 20_000_000);
            Assert.Equal(0, system.Session.Computer.Video.Mode);
            if (prompt == "Ok")
            {
                system.Type("SYSTEM\n", 20_000_000);
            }
        }
        system.CheckedVolume();
    }

    /// <summary>1,000 lines with 2,000 statements: translated in a few seconds of the machine's time.</summary>
    [Fact]
    public void A_program_of_a_thousand_lines()
    {
        System.Text.StringBuilder program = new();
        for (int i = 1; i < 1000; i++)
        {
            string next = $"{(i + 1) * 10}";
            string line = (i % 8) switch
            {
                0 => $"REM PART {i}",
                1 => $"LET A{i}=A{i}+{i}:B=B+1:C(I)=C(I)+I*2.5:PRINT;",
                2 => $"IF B>{i} THEN PRINT \"WRONG\":GOTO {next} ELSE GOSUB {(i + 5) * 10 - ((i + 5 > 999) ? (i + 5 - 999) * 10 : 0)}",
                3 => $"FOR I=1 TO 3:S=S+I*2:NEXT I:N$=LEFT$(\"ABCDEFGH\",{i % 8})+STR$(B)",
                4 => $"READ D:T=T+D/2:IF N$=\"\" THEN PRINT \"EMPTY\"",
                5 => $"DATA {i}:X=X+SQR(16)*(2+3)-ABS(-1):X%=X%+1",
                6 => $"GOTO {(i + 2 > 999 ? 1000 : i + 2) * 10}",
                _ => "Z=Z+1:RETURN",
            };
            program.Append($"{i * 10} {line}\n");
        }
        program.Append("10000 PRINT \"SUMS\";B;Z;S;X%;T;INT(TIMER)\n");
        BasicSystem system = BasicSystem.Boot((@"C:\T\BIG.BAS", program.ToString()));
        long before = system.Session.Computer.Cpu.Cycles;
        system.Session.Type("CLS\nBASIC BIG\n");
        system.Expect("SUMS 125  125  1500  125  31312.5", 200_000_000);
        double seconds = (system.Session.Computer.Cpu.Cycles - before) / 5e6;
        // 9 until 2026-12-24. Filling the page guard cost about 7 percent here: the stack and a page of data shared an entry.
        // 2026-12-26: 3 percent, with three entries for such pages (9.09 seconds, 8.83 without the guard).
        Assert.True(seconds < 10, $"{seconds:0.0} seconds");
    }

    [Fact]
    public void Check_reports_mistakes_like_the_compiler()
    {
        BasicSystem system = BasicSystem.Boot((@"C:\T\BAD.BAS", "PRINT 1\nPRINT (2\n"), (@"C:\T\GOOD.BAS", "PRINT 1\n"));
        system.Type("CLS\nBASIC /C BAD.BAS\nECHO %ERRORLEVEL%\nBASIC /C GOOD.BAS\nECHO %ERRORLEVEL%\n", 20_000_000);
        Assert.Contains("BASIC /C BAD.BAS\nBAD.BAS(2): error: I expected ) here\nC:\\T>ECHO %ERRORLEVEL%\n1\nC:\\T>BASIC /C GOOD.BAS\nC:\\T>ECHO %ERRORLEVEL%\n0\n", system.Screen);
    }
}
