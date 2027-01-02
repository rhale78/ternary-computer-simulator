using TernarySim.SystemImage.Tests.Link;
using TernarySim.SystemImage.Tests.Network;
using TernarySim.SystemImage.Tests.Shell;
using TernarySim.SystemImage.Tests.Win;
using Xunit;

namespace TernarySim.SystemImage.Tests.Tercet;

/// <summary>Tercet programs that watch the system, behind the real prompt.</summary>
public class TercetSystemTests
{
    public static TheoryData<TercetCase> Programs => TercetTests.Data("system");

    public static TheoryData<TercetCase> Windows => TercetTests.Data("windows");

    [Theory]
    [MemberData(nameof(Programs), DisableDiscoveryEnumeration = true)]
    [MemberData(nameof(Windows), DisableDiscoveryEnumeration = true)]
    public void AProgramSeesWhatHappensOutside(TercetCase one)
    {
        Assert.Equal(one.Expected, TercetSystem.Run(ShellSystem.Built, TercetTools.Machine(), one.Source));
    }

    [Theory]
    [InlineData("on change(pin[9]) do say \"pin\"")]
    [InlineData("on input(x) from serial do say x.text")]
    [InlineData("every 10 s do say \"tick\"")]
    [InlineData("on change(file(\"C:\\\\T\\\\X.TXT\").size) do say \"file\"")]
    public void AProgramThatOnlyWaitsUsesLessThanOnePercentOfTheProcessor(string watch)
    {
        double nothing = TercetSystem.Load(ShellSystem.Built, TercetTools.Machine(), "say \"ready\"\nsay ask \"\"\n");
        double waiting = TercetSystem.Load(ShellSystem.Built, TercetTools.Machine(), watch + "\nsay \"ready\"\n");
        Assert.InRange(waiting - nothing, 0.0, 0.01);
    }

    /// <summary>`at` waits for the alarm of the clock and does not look at it again and again.</summary>
    [Fact]
    public void AProgramThatWaitsForATimeOfTheDayIsNotWokenBeforeIt()
    {
        double nothing = TercetSystem.Load(ShellSystem.Built, TercetTools.Machine(), "say \"ready\"\nsay ask \"\"\n", settle: 5_000_000);
        double waiting = TercetSystem.Load(ShellSystem.Built, TercetTools.Machine(), "at clock_text() do say \"late\"\nfun clock_text() = \"{(clock.hour + 12) % 24}:30\"\nsay \"ready\"\n", settle: 5_000_000);
        // Looking twice a second took 0.0017 and two threads more at each tick 0.0003. Since 2027-01-01 the kernel looks only at the lines of its table
        // that are in use, so the threads count: 0.0011, and both loads are a third smaller than before (0.0192 and 0.0204).
        Assert.InRange(waiting - nothing, -0.0005, 0.0015);
    }

    /// <summary>The clock is set twice, once by the program itself: `at` follows what it shows.</summary>
    [Fact]
    public void ATimeOfTheDayIsThatOfTheClockAlsoWhenItIsSet()
    {
        ShellSystem system = ShellSystem.BootAt(new DateTime(2028, 12, 31, 12, 29, 0), (@"C:\A.TCT", """
            run("time 12:29:55")
            at "18:00" do say "evening", clock.day, clock.hour
            at "12:29" do say "too early", clock.day, clock.month, clock.year
            at "12:30" do say "noon and a half", clock.hour, clock.minute
            after 8 s do run("time 17:59:58")
            after 13 s
                run("time 23:59:58")
                run("time 12:28:58")
            end after
            after 20 s do stop
            say "ready"
            """));
        system.Run("tct a.tct", 4_000_000_000);
        Assert.Equal("ready\nnoon and a half 12 30\nevening 31 18", system.Run("a"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("while yes\n    pass\nend while\n")]
    public void AReactionToAPinComesWithinTenMilliseconds(string work)
    {
        long delay = TercetSystem.Delay(ShellSystem.Built, TercetTools.Machine(), "on change(pin[9]) do say \"seen\"\nsay \"ready\"\n" + work);
        Assert.InRange(delay, 1, 50_000);
    }

    [Fact]
    public void MessagesGoFromOneStationToTheOther()
    {
        NetworkGroup group = new(
            ShellSystem.Boot((@"C:\A.TCT", """
                on input(x) from network(5)
                    say "from", x.station, x.device, x.text
                    send("back: " + x.text, x.station, 6)
                    if x.text = "end" then stop
                end on
                say "ready"
                """)),
            ShellSystem.Boot((@"C:\B.TCT", """
                on input(x) from network(6) where x.text.length > 3 do say x.text
                on output(t) to network(5) do say "sent", t
                send("one", 1, 5)
                send("end", 1, 5)
                wait 1 s
                stop
                """)));
        group.Run(1, "tct a.tct");
        group.Run(2, "tct b.tct");
        group.Stations[0].Session.Type("a\n");
        group.Expect(1, "ready");
        string text = group.Run(2, "b");
        Assert.Equal("sent one\nsent end\nback: one\nback: end", text);
        Assert.Contains("ready\nfrom 2 network one\nfrom 2 network end\n", group.Stations[0].Screen);
    }

    [Fact]
    public void LinesGoFromOneComputerToTheOtherOverTheSerialCable()
    {
        LinkPair pair = new(
            ShellSystem.Boot((@"C:\A.TCT", """
                on input(x) from serial
                    say "heard", x.device, x.text
                    send_serial("back: " + x.text + "\n")
                    if x.text = "end" then stop
                end on
                say "ready"
                """)),
            ShellSystem.Boot((@"C:\B.TCT", """
                on input(x) from serial where x.text.length > 3
                    say x.text
                    if x.text = "back: end" then stop
                end on
                on output(t) to serial do say "sent", t.trim()
                send_serial("one\ntw")
                send_serial("o\n")
                send_serial("end\n")
                """)));
        pair.Left.Run("tct a.tct");
        pair.Right.Run("tct b.tct");
        pair.Left.Session.Type("cls\na\n");
        pair.Expect(pair.Left, "ready");
        pair.Right.Session.Type("cls\nb\n");
        pair.Expect(pair.Right, "back: end");
        Assert.Contains("ready\nheard serial one\nheard serial two\nheard serial end\n", pair.Left.Screen);
        Assert.Contains("sent one\ntw\nsent o\nsent end\nback: one\nback: two\nback: end\n", pair.Right.Screen);
        pair.RunUntil(() => pair.Left.Screen.TrimEnd().EndsWith(">", StringComparison.Ordinal));
        Assert.DoesNotContain("In use", pair.Left.Run("link"));          // the port is free again
    }

    /// <summary>The same program that windows.txt runs on the text screen, on the desktop.</summary>
    [Fact]
    public void AWindowOpensOnTheDesktop()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\COUNT.TCT", """
            window Counter "Tercet counts" size 30 by 8
                var n = 0
                label shown at 2, 1 "Count: {n}"
                button more at 12, 3 "More"
                on more.clicked do n += 1
            end window
            show Counter()
            """));
        Assert.Equal("", system.Run("tct count.tct", 4_000_000_000));
        WinSystem win = WinSystem.Start(system, @"win c:\count.exe");
        win.Expect("Count: 0");
        win.Key(WinSystem.Enter, '\r');
        win.Expect("Count: 1");
        win.Click("More");
        win.Expect("Count: 2");
        win.AltF(4);
        win.Gone("Tercet counts");
        win.Leave();
    }
}
