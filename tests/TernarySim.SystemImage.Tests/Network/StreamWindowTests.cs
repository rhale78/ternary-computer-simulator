using System.Text.RegularExpressions;
using TernarySim.SystemImage.Tests.Shell;
using Xunit.Abstractions;

namespace TernarySim.SystemImage.Tests.Network;

/// <summary>Several blocks of a stream under way at once (os/lib/net.c): what the wire does to them, who waits for whom, and how fast it is.</summary>
public sealed class StreamWindowTests(ITestOutputHelper output)
{
    private const int Window = 3;
    private const int Data = 4;
    private const int Ack = 6;

    private const string Start = """
        #include <stdio.h>
        #include <string.h>
        #include <stdlib.h>
        #include <net.h>
        #include <dos.h>
        #define ALL 48600
        static struct stream s;
        static char a[ALL], b[ALL];
        static void fill(int seed, int most) { srand(seed); for (int i = 0; i < ALL; i++) a[i] = rand() % most; }

        """;

    /// <summary>A server on port 9 of station 1 that runs `serve`, and a client that runs `call`.</summary>
    private static NetworkGroup Ready(string serve, string call)
    {
        string server = Start + "int main(void) {\nint port = dos_netopen(9);\nprintf(\"ready\\n\");\nif (stream_accept(&s, port, -1) == 1) {\n" + serve + "\n}\nstream_close(&s);\nprintf(\"end\\n\");\nreturn 0;\n}\n";
        string client = Start + "int main(void) {\nif (stream_open(&s, 1, 9) < 0) return 1;\n" + call + "\nstream_close(&s);\nreturn 0;\n}\n";
        NetworkGroup group = new(ShellSystem.Boot((@"C:\T\S.EXE", server)), ShellSystem.Boot((@"C:\T\C.EXE", client)));
        group.Stations[0].Session.Type("t\\s\n");
        group.Expect(1, "ready");
        return group;
    }

    // ------------------------------------------------------------------------------------------ how fast

    private const string Clock = "int start = dos_millis(), n, all = 0;\n";
    private const string Tell = "printf(\"%d trytes %d ms\", all, dos_millis() - start);\n";

    /// <summary>The slice is how long a frame waits before the other computer sees it: 20,000 cycles are 4 ms. `most` lies between what one block and what three blocks need, except in the last case, where nothing is gained.</summary>
    [Theory]
    [InlineData("large", 2_000, 220)]
    [InlineData("large", 20_000, 260)]
    [InlineData("large", 100_000, 600)]
    [InlineData("bytes", 20_000, 290)]
    [InlineData("lines", 20_000, 1400)]
    [InlineData("answers", 20_000, 1800)]
    public void Cycles_for_each_tryte(string what, long slice, int most)
    {
        (string serve, string call) = what switch
        {
            "large" => ("fill(1, 256); stream_write(&s, a, ALL); stream_end(&s);", Clock + "while ((n = stream_read(&s, b, ALL)) > 0) all += n;\n" + Tell),
            "bytes" => ("fill(1, 256); stream_write_bytes(&s, a, ALL); stream_end(&s);", Clock + "while ((n = stream_read_bytes(&s, b, ALL)) > 0) all += n;\n" + Tell),
            "lines" => ("fill(1, 256); for (int i = 0; i < 6000; i += 40) stream_write(&s, a + i, 40); stream_end(&s);", Clock + "while ((n = stream_read(&s, b, ALL)) > 0) all += n;\n" + Tell),
            _ => ("while (stream_read(&s, b, 40) > 0) stream_write(&s, a, 40);", Clock + "for (int i = 0; i < 150; i++) { stream_write(&s, a, 40); for (int k = 0; k < 40; k += n) if ((n = stream_read(&s, b, 40)) <= 0) return 1; all += 40; }\n" + Tell),
        };
        NetworkGroup group = Ready(serve, call);
        group.Slice = slice;
        string shown = group.Run(2, @"t\c", 4_000_000_000);
        Match match = Regex.Match(shown, @"(\d+) trytes (\d+) ms");
        double cycles = double.Parse(match.Groups[2].Value) * 5000 / double.Parse(match.Groups[1].Value);
        output.WriteLine($"MEASURED {what} slice {slice}: {shown.Trim()}, {cycles:F0} cycles a tryte");
        Assert.InRange(cycles, 1, most);
    }

    /// <summary>A whole program: the disks of both computers have a part in it.</summary>
    [Theory]
    [InlineData("cc.exe")]
    [InlineData("text.txt")]
    public void Cycles_for_each_tryte_of_net_copy(string file)
    {
        NetworkGroup group = new(ShellSystem.Boot((@"C:\BIN\TEXT.TXT", new string('t', 60_000))), ShellSystem.Boot());
        group.Stations[0].Session.Type("net share c:\\bin\n");
        group.Expect(1, "Ctrl+C ends it");
        group.Run(2, "cd \\t");
        // NET and its shared libraries come from the disk once. This is about the copying (2027-01-02).
        group.Run(2, "net");
        long before = group.Stations[1].Session.Computer.Cpu.Cycles;
        string shown = group.Run(2, $"net copy 1:{file} c:\\t", 4_000_000_000);
        long cycles = group.Stations[1].Session.Computer.Cpu.Cycles - before;
        int trytes = int.Parse(Regex.Match(shown, @"(\d+) trytes\s*$").Groups[1].Value);
        output.WriteLine($"MEASURED net copy: {trytes} trytes, {cycles} cycles, {(double)cycles / trytes:F0} cycles a tryte");
        Assert.InRange(cycles / trytes, 1, file == "text.txt" ? 65 : 78);
    }

    // ------------------------------------------------------------------------------------------ the window

    private const string SendAll = "fill(1, 19683); stream_write(&s, a, ALL); stream_end(&s);";
    private const string TakeAll = "int n, all = 0;\nfill(1, 19683);\nwhile ((n = stream_read(&s, b + all, ALL - all)) > 0) all += n;\nprintf(\"%d trytes, %s\", all, memcmp(a, b, ALL) ? \"wrong\" : \"right\");\n";
    private const string Good = "48600 trytes, right";

    /// <summary>Kind and number of a frame of a stream: {to, from, to port, from port, kind, id, number ...}.</summary>
    private static bool Is(short[] frame, int kind) => frame.Length > 7 && frame[4] > 0 && frame[4] % 27 == kind;

    /// <summary>More about the kind since 2027-01-01: no ACK is wanted for this block.</summary>
    private static bool IsQuiet(short[] frame) => frame[4] >= 729;

    [Fact]
    public void Several_blocks_are_under_way_and_never_more_than_the_window()
    {
        NetworkGroup group = Ready(SendAll, TakeAll);
        int sent = -1;
        int confirmed = -1;
        int most = 0;
        group.Route = frame =>
        {
            sent = Is(frame, Data) ? Math.Max(sent, frame[6]) : sent;
            confirmed = Is(frame, Ack) && frame[0] == 1 ? Math.Max(confirmed, frame[6]) : confirmed;
            most = Math.Max(most, sent - confirmed);
            return [frame];
        };
        Assert.Contains(Good, group.Run(2, @"t\c", 4_000_000_000));
        Assert.Equal(Window, most);
    }

    /// <summary>{to, from, to port, from port} and five trytes of net.c come before the data, and the check of the chip behind them.</summary>
    [Fact]
    public void Blocks_fill_a_whole_datagram()
    {
        NetworkGroup group = Ready(SendAll, TakeAll);
        int largest = 0;
        group.Route = frame =>
        {
            largest = Is(frame, Data) ? Math.Max(largest, frame.Length - 10) : largest;
            return [frame];
        };
        Assert.Contains(Good, group.Run(2, @"t\c", 4_000_000_000));
        Assert.Equal(354, largest);
    }

    /// <summary>dos_millis goes from the largest number to the smallest after 53.8 hours. Blocks that get lost before, then or afterwards are sent again all the same.</summary>
    [Theory]
    [InlineData(19_371_024 - 150)]
    [InlineData(19_371_024 + 100)]
    public void A_computer_that_has_run_for_days_sends_again(int ticks)
    {
        NetworkGroup group = Ready(SendAll, TakeAll);
        foreach (ShellSystem station in group.Stations)
        {
            station.Session.Computer.Memory.WriteWord(SystemBuilder.KernelBase + Kernel.TestSystem.KernelSymbols.Find("ticks")!.Value, ticks);
        }
        // The last block before a pause is lost: no later one can tell that it is missing, so only the clock can.
        int number = 0;
        group.Route = frame => Is(frame, Data) && ++number % 9 < 3 ? [] : [frame];
        Assert.Contains(Good, group.Run(2, @"t\c", 4_000_000_000));
    }

    [Fact]
    public void A_reader_that_takes_its_time_holds_the_sender_back()
    {
        NetworkGroup group = Ready(SendAll, "dos_sleep(3000);\nprintf(\"awake\\n\");\n" + TakeAll.Replace("all += n;", "{ all += n; if (all / 243 % 40 == 0) dos_sleep(700); }"));
        int highest = -1;
        group.Route = frame =>
        {
            highest = Is(frame, Data) ? Math.Max(highest, frame[6]) : highest;
            return [frame];
        };
        group.Stations[1].Session.Type("cls\nt\\c\n");
        group.Expect(2, "awake");
        Assert.InRange(highest, Window - 1, Window + 1);         // it may just have begun to read
        group.Expect(2, Good, 4_000_000_000);
    }

    /// <summary>Lost, doubled, damaged and held back until others have overtaken them, in both directions at once.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void A_rough_network_changes_nothing(int seed)
    {
        const string Both = "int n, all = 0, sent = 0;\nfill(1, 19683);\nwhile (all < ALL) {\nif (stream_write(&s, a + sent, 300) != 300) break;\nsent += 300;\nwhile (all < sent && (n = stream_read(&s, b + all, sent - all)) > 0) all += n;\nif (all < sent) break;\n}\nprintf(\"%d trytes, %s\", all, memcmp(a, b, ALL) ? \"wrong\" : \"right\");\n";
        NetworkGroup group = Ready(Both, Both);
        Random random = new(seed);
        List<short[]> held = [];
        group.Route = frame =>
        {
            List<short[]> now = [];
            switch (random.Next(20))
            {
                case 0:
                    break;
                case 1:
                    now.AddRange([frame, [.. frame]]);
                    break;
                case 2 or 3:
                    held.Add(frame);
                    return now;
                case 4:
                    short[] bad = [.. frame];
                    bad[random.Next(4, bad.Length)] = (short)random.Next(-9841, 9842);
                    now.Add(bad);
                    break;
                default:
                    now.Add(frame);
                    break;
            }
            if (held.Count > 0 && random.Next(2) == 0)
            {
                now.AddRange(held);
                held.Clear();
            }
            return now;
        };
        Assert.Contains(Good, group.Run(2, @"t\c", 8_000_000_000));
    }

    /// <summary>The other side says what is missing, so nobody has to wait 500 ms for the clock.</summary>
    [Fact]
    public void One_lost_block_is_sent_again_at_once()
    {
        const string Timed = "int start = dos_millis();\n" + TakeAll + "printf(\" in %d ms\", dos_millis() - start);\n";
        int Time(bool lose)
        {
            NetworkGroup group = Ready(SendAll, Timed);
            bool lost = !lose;
            group.Route = frame =>
            {
                if (!lost && Is(frame, Data) && frame[6] == 50)
                {
                    lost = true;
                    return [];
                }
                return [frame];
            };
            string shown = group.Run(2, @"t\c", 4_000_000_000);
            Assert.Contains(Good, shown);
            Assert.True(lost);
            return int.Parse(Regex.Match(shown, @"in (\d+) ms").Groups[1].Value);
        }
        int clean = Time(false);
        Assert.InRange(Time(true), clean - 50, clean + 200);
    }

    // ------------------------------------------------------------------------------------------ a computer from before

    /// <summary>The stream as it was before 2026-12-26: one block, then its ACK. It knows nothing of later blocks.</summary>
    private const string OldPeer = """
        #include <stdio.h>
        #include <string.h>
        #include <stdlib.h>
        #include <dos.h>
        #define ALL 24300
        static struct netmsg m;
        static char a[ALL], b[ALL];
        static int h, id, station, port;
        static int sum(void) { int c = m.length; for (int i = 0; i < m.length; i++) if (i < 3 || i >= 5) c = (c + m.data[i]) * 797161 + 1; return c; }
        static void say(int kind, int number, const char *from, int count)
        {
            m.station = station; m.port = port; m.length = 5 + count;
            m.data[0] = kind; m.data[1] = id; m.data[2] = number;
            memcpy(m.data + 5, from, count);
            int c = sum(); m.data[3] = c; m.data[4] = c >> 9;
            dos_netsend(h, &m);
        }
        static int hear(int ms) { return dos_netrecv(h, &m, ms) == 1 && m.length >= 5 && m.data[3] == (char)sum() && m.data[4] == (char)(sum() >> 9) ? m.data[0] : 0; }
        static void give(int kind, int number, const char *from, int count)
        {
            while (1) {
                int until = dos_millis() + 500;
                say(kind, number, from, count);
                while (dos_millis() < until) {
                    int got = hear(until - dos_millis());
                    if (got == 6 && m.data[2] == number) return;
                    if (got == 4 || got == 5) say(6, m.data[2], NULL, 0);      /* its ACK was lost: the old version answered that at any time */
                }
            }
        }
        int main(void)
        {
            int all = 0, expected = 0, kind = 0;
            srand(1);
            for (int i = 0; i < ALL; i++) a[i] = rand() % 19683;
            h = dos_netopen(9);
            printf("ready\n");
            while (hear(-1) != 1) { }
            station = m.station; port = m.port; id = m.data[1];
            say(2, 0, NULL, 0);
            while (kind != 5) {
                kind = hear(-1);
                if ((kind == 4 || kind == 5) && m.data[2] == expected) {
                    memcpy(b + all, m.data + 5, m.length - 5);
                    all += m.length - 5;
                    say(6, expected++, NULL, 0);
                } else if ((kind == 4 || kind == 5) && m.data[2] == expected - 1) say(6, expected - 1, NULL, 0);
                else kind = 0;
            }
            printf("old: %d %s\n", all, memcmp(a, b, ALL) ? "wrong" : "right");
            for (int i = 0; i < ALL / 243; i++) give(4, i, a + i * 243, 243);
            give(5, ALL / 243, NULL, 0);
            printf("end\n");
            return 0;
        }
        """;

    // 2027-01-01: one loss was tried, every 17th. With every 21st the peer above did not answer a repeated block, as the real one did.
    [Theory]
    [InlineData(0)]
    [InlineData(13)]
    [InlineData(17)]
    [InlineData(21)]
    public void An_old_computer_is_still_understood(int loseEvery)
    {
        string client = Start + "int main(void) {\nint n, all = 0;\nfill(1, 19683);\nif (stream_open(&s, 1, 9) < 0) return 1;\nstream_write(&s, a, 24300);\nstream_end(&s);\n"
            + "while ((n = stream_read(&s, b + all, ALL - all)) > 0) all += n;\nprintf(\"new: %d %s\", all, memcmp(a, b, 24300) ? \"wrong\" : \"right\");\nstream_close(&s);\nreturn 0;\n}\n";
        NetworkGroup group = new(ShellSystem.Boot((@"C:\T\S.EXE", OldPeer)), ShellSystem.Boot((@"C:\T\C.EXE", client)));
        group.Stations[0].Session.Type("t\\s\n");
        group.Expect(1, "ready");
        int number = 0;
        group.Route = frame => loseEvery > 0 && ++number % loseEvery == 0 ? [] : [frame];
        Assert.Contains("new: 24300 right", group.Run(2, @"t\c", 4_000_000_000));
        Assert.Contains("old: 24300 right", group.Stations[0].Screen);
    }

    /// <summary>For two hours of 2027-01-01 there was a version that takes 354 trytes and knows nothing of packed blocks, quiet ones and the sum of words.</summary>
    [Fact]
    public void Who_only_takes_larger_blocks_gets_plain_ones()
    {
        string client = Start + "int main(void) {\nint n, all = 0;\nfill(1, 200);\nif (stream_open(&s, 1, 9) < 0) return 1;\nstream_write(&s, a, 24300);\nstream_end(&s);\n"
            + "while ((n = stream_read(&s, b + all, ALL - all)) > 0) all += n;\nprintf(\"new: %d %s\", all, s.error ? \"error\" : \"good\");\nstream_close(&s);\nreturn 0;\n}\n";
        NetworkGroup group = new(ShellSystem.Boot((@"C:\T\S.EXE", OldPeer.Replace("say(2, 0, NULL, 0);", "say(2, 354, NULL, 0);"))), ShellSystem.Boot((@"C:\T\C.EXE", client)));
        group.Stations[0].Session.Type("t\\s\n");
        group.Expect(1, "ready");
        int kinds = 0;
        int longest = 0;
        group.Route = frame =>
        {
            kinds = Math.Max(kinds, frame.Length > 4 ? frame[4] : 0);
            longest = Math.Max(longest, frame.Length);
            return [frame];
        };
        Assert.Contains("new: 24300 good", group.Run(2, @"t\c", 4_000_000_000));
        Assert.Equal((6, 364), (kinds, longest));
    }

    /// <summary>Whoever confirms a block that was never sent is not believed: the sender goes on waiting for the three that were.</summary>
    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(9000)]
    [InlineData(-9000)]
    public void An_ACK_for_a_block_that_was_never_sent_confirms_nothing(int number)
    {
        string peer = OldPeer[..OldPeer.IndexOf("int main(void)", StringComparison.Ordinal)] + $$"""
            int main(void)
            {
                int highest = -1, end;
                h = dos_netopen(9);
                printf("ready\n");
                while (hear(-1) != 1) { }
                station = m.station; port = m.port; id = m.data[1];
                say(2, 0, NULL, 0);
                while (highest < 2) if (hear(-1) == 4 && m.data[2] > highest) highest = m.data[2];
                say(6, {{number}}, NULL, 0);
                for (end = dos_millis() + 1500; dos_millis() < end; ) if (hear(100) == 4 && m.data[2] > highest) highest = m.data[2];
                printf("highest: %d.\n", highest);
                return 0;
            }
            """;
        string client = Start + "int main(void) {\nif (stream_open(&s, 1, 9) < 0) return 1;\nstream_write(&s, a, ALL);\nreturn 0;\n}\n";
        NetworkGroup group = new(ShellSystem.Boot((@"C:\T\S.EXE", peer)), ShellSystem.Boot((@"C:\T\C.EXE", client)));
        group.Stations[0].Session.Type("t\\s\n");
        group.Expect(1, "ready");
        group.Stations[1].Session.Type("t\\c\n");
        group.Expect(1, "highest:");
        Assert.Contains("highest: 2.", group.Stations[0].Screen);
    }
}
