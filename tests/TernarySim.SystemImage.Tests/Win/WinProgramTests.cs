using TernarySim.Storage;
using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Win;

/// <summary>The small programs of WIN: calculator, paint, clock and system.</summary>
public sealed class WinProgramTests
{
    [Fact]
    public void The_calculator_counts_exactly_in_decimal()
    {
        WinSystem win = WinSystem.Start();
        win.DoubleClick("Calculator");
        win.Expect("Ternary");
        (string Keys, string Decimal, string Ternary)[] cases =
        [
            ("12+30=", "42", "1TTT0"),
            ("0.1+0.2=", "0.3", "0.10T010T01…"),
            ("10/4=", "2.5", "1T.111111111…"),
            ("7-10=", "-3", "T0"),
            ("12345*6789=", "83810205", "1T00TTT01000000T00"),
            ("9999.99*9999.99=", "99999800", "1T100T1TTTTT0T110T"),
            ("2/3=", "0.6666667", "1.T00000000…"),
            ("1+2*3=", "9", "100"),
            ("5/0=", "Not by zero", ""),
            ("99999999+1=", "Too large", ""),
            ("99999999*99999999=", "Too large", ""),
            ("0.0000001*0.1=", "0", "0"),
            ("-5=", "", ""),
            // A quotient is kept as a fraction as long as eight digits are enough for it.
            ("1/3*3*42=", "42", "1TTT0"),
            ("1/3=*3=*42=", "42", "1TTT0"),
            ("2/7+5/3*7*3=", "37", "1101"),
            ("1/3-1*3*50=", "-100", "TT10T"),
            ("1/3/9999999*9999999*3*42=", "42", "1TTT0"),
        ];
        foreach ((string keys, string result, string trits) in cases)
        {
            win.Key(WinSystem.Escape, '\u001b');
            win.Type(keys);
            if (result.Length > 0)
            {
                Assert.True(win.Sees(result), $"{keys} does not show {result}");
            }
            if (trits.Length > 0)
            {
                Assert.True(win.Sees(trits), $"{keys} does not show {trits}");
            }
        }
    }

    [Fact]
    public void In_ternary_the_digits_are_trits_and_copying_takes_them_along()
    {
        WinSystem win = WinSystem.Start();
        win.DoubleClick("Calculator");
        win.Click("Ternary");
        win.Type("1T0T+1=");
        win.Expect("18");
        win.Expect("1T00");
        win.Key('C', '\u0003', ctrl: true);
        win.Key(WinSystem.F1 + 11);
        win.DoubleClick("Notes");
        win.Key('V', '\u0016', ctrl: true);
        win.ExpectCells("1T00");
    }

    [Fact]
    public void A_picture_is_drawn_filled_saved_and_opened_again()
    {
        WinSystem win = WinSystem.Start();
        win.DoubleClick("Paint");
        win.Type("o1");
        win.Drag(200, 150, 300, 250);
        win.Type("f");
        win.Key(39);
        win.Key(39);
        win.Key(39);
        win.Click(250, 200);
        win.Mouse(645, 480);
        win.Settle();
        sbyte[] picture = win.Screen.Picture();
        Assert.Equal(-13, picture[(150 * WinScreen.Width) + 250]);
        Assert.Equal(-4, picture[(200 * WinScreen.Width) + 250]);
        Assert.Equal(-4, picture[(151 * WinScreen.Width) + 201]);
        Assert.Equal(-13, picture[(250 * WinScreen.Width) + 300]);
        Assert.Equal(13, picture[(251 * WinScreen.Width) + 301]);
        win.Key('S', '\u0013', ctrl: true);
        win.Type("c:\\t\\one\n");
        win.Expect("one.PIC");
        Assert.Equal(6 + (144 * 288), win.Shell.CheckedVolume().SizeOf(@"C:\T\ONE.PIC"));
        win.Key('Z', '\u001a', ctrl: true);
        win.Key(WinSystem.F1 + 11);
        win.AltF(12);
        win.Expect("one.PIC was changed. Save it?");
        win.Type("d");
        win.Shell.Expect(@"C:\>");
        WinSystem again = WinSystem.Start(win.Shell, "win c:\\t\\one.pic");
        again.Expect("one.pic");
        again.Mouse(645, 480);
        again.Settle();
        Assert.Equal(-4, again.Screen.Picture()[(200 * WinScreen.Width) + 250]);
    }

    [Fact]
    public void Undo_brings_the_picture_back_and_again()
    {
        WinSystem win = WinSystem.Start();
        win.DoubleClick("Paint");
        win.Type("d");
        win.Drag(200, 150, 300, 250);
        win.Mouse(645, 480);
        Assert.Equal(-13, win.Screen.Picture()[(200 * WinScreen.Width) + 250]);
        win.Key('Z', '\u001a', ctrl: true);
        Assert.Equal(13, win.Screen.Picture()[(200 * WinScreen.Width) + 250]);
        win.Key('Z', '\u001a', ctrl: true);
        Assert.Equal(-13, win.Screen.Picture()[(200 * WinScreen.Width) + 250]);
    }

    [Fact]
    public void Something_that_is_no_picture_is_refused()
    {
        WinSystem win = WinSystem.Start("win c:\\t\\bad.pic", (@"C:\T\BAD.PIC", "PIC but only a text"));
        win.Expect("This is not a picture of Paint.");
        win.Key(WinSystem.Enter, '\r');
        win.Leave();
    }

    [Fact]
    public void The_clock_shows_the_time_and_its_hand_moves()
    {
        WinSystem win = WinSystem.Start();
        win.DoubleClick("Clock");
        win.Settle(500);               // until it is painted completely
        DateTime now = DateTime.Now;
        Assert.Contains(Enumerable.Range(-3, 6), i => win.Sees(now.AddSeconds(i).ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture) + ":") || win.Sees(now.Year.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        sbyte[] before = win.Screen.Picture();
        for (int i = 0; i < 100 && before.SequenceEqual(win.Screen.Picture()); i++)
        {
            Thread.Sleep(50);          // the clock of the machine is that of the host
            win.Session.RunFor(2_000_000);
        }
        Assert.NotEqual(before, win.Screen.Picture());
    }

    [Fact]
    public void System_lists_the_programs_and_ends_one()
    {
        WinSystem win = WinSystem.Start("win", (@"C:\T\LONG.EXE", "#include <dos.h>\nint main(void) { for (;;) { dos_sleep(100); } }"));
        win.DoubleClick("Terminal");
        win.ExpectCells(@"C:\>");
        win.Type("c:\\t\\long\n");
        win.Key(WinSystem.F1 + 11);
        win.DoubleClick("System");
        win.Expect("TernDOS 1.0 on a TERN-1");
        win.Click("LONG");
        win.Click("End program");
        win.Expect("End LONG? What it has not saved is lost.");
        win.Key(WinSystem.Enter, '\r');
        win.Gone("End LONG? What it has not saved is lost.");
        win.Session.RunFor(10_000_000);
        win.Mouse(645, 480);
        Assert.Empty(win.Screen.Find("LONG").Where(p => p.X > 100));
        win.Leave();
    }
}
