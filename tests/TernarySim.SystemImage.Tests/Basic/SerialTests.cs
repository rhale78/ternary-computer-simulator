using TernarySim.Machine;

namespace TernarySim.SystemImage.Tests.Basic;

/// <summary>OPEN "COM1:...": the serial port in BASIC, with a loopback plug or with a cable whose other end is the test.</summary>
public sealed class SerialTests
{
    private const string Prompt = "\nC:\\T>";
    private const string Open = "OPEN \"COM1:\" FOR RANDOM AS #1\n";

    private static SerialCable CableOf(BasicSystem system)
    {
        return system.Session.Computer.Serial.Cable;
    }

    private static BasicSystem Boot(SerialPlug plug, string program)
    {
        BasicSystem system = BasicSystem.Boot((@"C:\T\S.BAS", program));
        CableOf(system).Plug = plug;
        return system;
    }

    private static BasicSystem Run(SerialPlug plug, string program)
    {
        BasicSystem system = Boot(plug, program);
        system.Session.Type("CLS\nBASIC S\n");
        return system;
    }

    private static void Send(BasicSystem system, string text)
    {
        foreach (char c in text)
        {
            Assert.True(CableOf(system).ReceiveFrame(SerialCable.Frame(c)));
        }
    }

    private static string Sent(BasicSystem system)
    {
        string text = string.Empty;
        while (CableOf(system).TryTakeSent(out short tryte))
        {
            text += (char)tryte;
        }
        return text;
    }

    private static bool IsFree(BasicSystem system)
    {
        return !system.Session.Computer.Serial.State.InterruptOn;
    }

    [Fact]
    public void What_goes_out_comes_back_through_the_plug()
    {
        BasicSystem system = Run(SerialPlug.Loopback, """
            OPEN "COM1:9600,N,8,1" FOR RANDOM AS #1
            PRINT EOF(1); LOC(1); LOF(1) > 100
            PRINT #1, "one, two"; 3
            PRINT #1, 4; ","; "five"; ","; 6.5
            PRINT #1, "abcdef";
            LINE INPUT #1, a$: PRINT a$
            INPUT #1, n, t$, r: PRINT n; t$; r
            SLEEP 0.1: b$ = INPUT$(4, #1): PRINT b$; LOC(1); EOF(1)
            b$ = INPUT$(2, 1): PRINT b$; LOC(1); EOF(1)
            CLOSE #1
            OPEN "com1" FOR OUTPUT AS #2: CLOSE
            OPEN "COM1:19200" AS #3
            PRINT "end"
            """);
        system.Expect("end");
        Assert.True(system.Screen.Contains(" 1  0  1\none, two 3\n 4 five 6.5\nabcd 2 -1\nef 0  1\nend", StringComparison.Ordinal), system.Screen);
        system.Expect(Prompt);
        Assert.True(IsFree(system));
    }

    [Fact]
    public void What_arrives_calls_the_lines_behind_ON_COM()
    {
        BasicSystem system = Run(SerialPlug.Loopback, """
            OPEN "COM1:" FOR RANDOM AS #1
            ON COM(1) GOSUB come
            COM(1) ON
            PRINT #1, "over the wire"
            DO: SLEEP 1: LOOP UNTIL done
            COM(1) OFF
            PRINT "end"
            END
            come:
            LINE INPUT #1, a$
            PRINT "got "; a$
            done = 1
            RETURN
            """);
        system.Expect("got over the wire\nend");
        system.Expect(Prompt);
        Assert.True(IsFree(system));
    }

    [Fact]
    public void Lines_from_other_computers_end_in_their_own_ways()
    {
        BasicSystem system = Run(SerialPlug.Cable, Open + """
            PRINT "ready"
            FOR i = 1 TO 4: LINE INPUT #1, a$: PRINT "<"; a$; ">": NEXT
            INPUT #1, a, b$: PRINT a; b$
            a$ = INPUT$(3, #1): PRINT ASC(a$); ASC(MID$(a$, 2)); ASC(MID$(a$, 3))
            PRINT #1, "bye"; CHR$(13);
            """);
        system.Expect("ready");
        Send(system, "dos\r\nmac\r\runix\n7,x\r\n\r\n!");
        system.Expect(" 13  10  33");
        Assert.Contains("<dos>\n<mac>\n<>\n<unix>\n 7 x\n", system.Screen);
        system.Expect(Prompt);
        Assert.Equal("bye\r", Sent(system));
    }

    [Theory]
    [InlineData("COM1:9600,N,8,1,CS0,DS0,CD0,RS,BIN,LF,RB2048,TB512", "fine")]
    [InlineData("COM1:,,,", "fine")]
    [InlineData("COM1:300", "The speed of COM1 goes from 600 to 185000. COM1: alone means 61728")]
    [InlineData("COM1:fast", "The speed of COM1 goes from 600 to 185000")]
    [InlineData("COM1:9600,E", "COM1 checks each character by itself: the parity can only be N")]
    [InlineData("COM1:9600,N,7", "COM1 sends whole trytes: the number of data bits can only be 8")]
    [InlineData("COM1:9600,N,8,2", "COM1 has one stop trit: the number of stop bits can only be 1")]
    [InlineData("COM1:9600,N,8,1,CS1000", "COM1 has no such wire: CS can only be 0")]
    [InlineData("COM1:9600,N,8,1,RB5000", "The queue of COM1 for RB has 2187 places")]
    [InlineData("COM1:9600,N,8,1,ASC", "COM1 does not know the option ASC")]
    [InlineData("COM2:9600", "There is only one serial port, COM1")]
    public void Options_that_make_no_sense_are_refused(string name, string answer)
    {
        BasicSystem system = Run(SerialPlug.Loopback, $"OPEN \"{name}\" FOR RANDOM AS #1\nPRINT \"fine\"\n");
        system.Expect(answer);
        system.Expect(Prompt);
        Assert.True(IsFree(system));
    }

    [Theory]
    [InlineData("9600,N,8,1", 521)]
    [InlineData("", 81)]
    [InlineData("61728", 81)]
    public void The_speed_reaches_the_chip(string speed, int rate)
    {
        BasicSystem system = Run(SerialPlug.Loopback, $"OPEN \"COM1:{speed}\" FOR RANDOM AS #1\nPRINT \"open\": SLEEP\n");
        system.Expect("\nopen");
        Assert.Equal(rate, system.Session.Computer.Serial.State.Rate);
    }

    [Theory]
    [InlineData("LINE INPUT #1, a$")]
    [InlineData("INPUT #1, a")]
    [InlineData("a$ = INPUT$(5, #1)")]
    [InlineData("DO: PRINT #1, STRING$(5000, \"x\"): LOOP")]
    [InlineData("DO UNTIL LOC(1): LOOP")]
    public void Ctrl_C_ends_the_waiting_and_frees_the_port(string statement)
    {
        BasicSystem system = Run(SerialPlug.Cable, "OPEN \"COM1:600\" FOR RANDOM AS #1\nPRINT \"ready\"\n" + statement + "\n");
        system.Expect("ready");
        system.Session.RunFor(3_000_000);
        Assert.False(IsFree(system));
        system.CtrlC().Expect("Stopped in line 3", 5_000_000);
        system.Expect(Prompt, 10_000_000);
        Assert.True(IsFree(system));
    }

    [Fact]
    public void Cont_sends_the_rest_and_nothing_twice()
    {
        BasicSystem system = BasicSystem.Boot();
        CableOf(system).Plug = SerialPlug.Cable;
        system.Session.Type("CLS\nBASIC\n");
        system.Expect("Ok");
        system.Type("10 OPEN \"COM1:600\" FOR OUTPUT AS #1\n20 FOR i% = 100 TO 199: PRINT #1, i%;: NEXT: PRINT \"all\"\nRUN\n");
        system.CtrlC().Expect("Stopped in line 20");
        Assert.False(IsFree(system));
        system.Type("CONT\n").Expect("\nall");
        system.Type("CLOSE\n", 20_000_000);
        Assert.Equal(string.Concat(Enumerable.Range(100, 100).Select((int i) => $" {i} ")), Sent(system));
        Assert.True(IsFree(system));
    }

    [Fact]
    public void Another_program_may_have_the_port()
    {
        BasicSystem system = BasicSystem.Boot((@"C:\T\HOLD.BAS", Open + "SLEEP 1000\n"), (@"C:\T\S.BAS", """
            ON ERROR GOTO busy
            OPEN "COM1:9600,N,8,1" FOR RANDOM AS #1
            PRINT "open": END
            busy: PRINT "error"; ERR: ON ERROR GOTO 0
            """));
        system.Session.Type("BASIC HOLD &\n");
        system.Session.RunFor(20_000_000);
        system.Session.Type("CLS\nBASIC S\n");
        system.Expect("error 68");
        system.Expect("COM1 is in use by another program");
        system.Session.Type("KILL BASIC\n");
        system.Session.RunFor(5_000_000);
        system.Session.Type("CLS\nBASIC S\n");
        system.Expect("open");
    }

    [Theory]
    [InlineData("PRINT SQR(-1)", "There is no square root")]
    [InlineData("END", Prompt)]
    [InlineData("SYSTEM", Prompt)]
    [InlineData("GET #1, 1, a%", "GET and PUT do not work with COM1")]
    [InlineData("SEEK #1, 4", "COM1 has no places to go to")]
    public void The_port_is_free_when_the_program_has_ended(string statement, string answer)
    {
        BasicSystem system = Run(SerialPlug.None, Open + "PRINT #1, \"last words\"\n" + statement + "\n");
        system.Expect(answer);
        system.Expect(Prompt);
        system.Session.RunFor(2_000_000);
        Assert.True(IsFree(system));
    }

    [Fact]
    public void Too_much_at_once_is_an_error_and_not_a_silent_loss()
    {
        BasicSystem system = Run(SerialPlug.Cable, "ON ERROR GOTO lost\n" + Open + """
            PRINT "ready": SLEEP
            a$ = INPUT$(1, #1): PRINT "got "; a$; LOC(1)
            CLOSE: END
            lost: PRINT "error"; ERR: RESUME
            """);
        system.Expect("ready");
        for (int i = 0; i < 3000; i++)
        {
            Send(system, "x");
            system.Session.RunFor(1000);
        }
        system.Session.Type(" ");
        system.Expect("got x 2186");
        Assert.Contains("error 69\n", system.Screen);
    }

    [Fact]
    public void The_sample_talks_and_listens()
    {
        BasicSystem system = Run(SerialPlug.Cable, File.ReadAllText(Path.Combine(BasicSystem.SampleFolder, "CHAT.BAS")));
        system.Expect("Esc");
        system.Type("hello\n");
        system.Session.RunFor(3_000_000);
        Assert.Equal("hello\n", Sent(system));
        Send(system, "good morning\r\n");
        system.Expect("   > good morning");
        Assert.True(system.Session.RunUntil((HeadlessSession s) => s.Computer.Sound.Voices.Any((VoiceState v) => v.Frequency != 0), 5_000_000));
        system.Session.Press(27, '\u001b');
        system.Expect(Prompt);
        Assert.True(IsFree(system));
    }
}
