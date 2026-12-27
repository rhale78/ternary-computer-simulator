using System.Runtime.CompilerServices;
using TernarySim.Storage;
using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Network;

/// <summary>NET.EXE and PING.EXE on one computer, and on two and three with a switch between them.</summary>
public sealed class NetworkProgramTests
{
    private const int Escape = 27;

    private static readonly string Letter = string.Concat(Enumerable.Range(1, 40).Select((int i) => $"{i}. The quick brown fox jumps over the lazy dog, says line {i * i}.\n"));

    [Fact]
    public void Without_a_cable_every_command_says_so()
    {
        ShellSystem system = ShellSystem.Boot();
        Assert.Contains("In the network socket: nothing", system.Run("net"));
        Assert.Contains("0 sent, 0 received, 0 damaged, 0 lost", system.Run("net"));
        foreach (string command in new[] { "ping 2", "net share c:\\t", "net dir 2:", "net copy 2:a.txt c:\\t", "net chat" })
        {
            Assert.Contains("Nothing is plugged into the network socket", system.Run(command));
        }
        Assert.StartsWith("NET [NAME", system.Run("net /?"));
        Assert.StartsWith("PING address", system.Run("ping /?"));
        Assert.Contains("Try HELP NET", system.Run("net dance"));
    }

    [Fact]
    public void Stations_find_each_other_by_number_and_by_name()
    {
        NetworkGroup group = new(ShellSystem.Boot(), ShellSystem.Boot(), ShellSystem.Boot());
        group.Run(2, "net name ANNA");
        Assert.Equal("This computer is called ANNA", group.Run(2, "net name"));
        string text = group.Run(1, "net");
        Assert.Contains("This is station 1, without a name", text);
        Assert.Contains("      2  ANNA\n      3  -", text);
        Assert.Contains("4 sent, 4 answered", group.Run(3, "ping anna"));
        Assert.Contains("Station 1 answers: 81 trytes there and back in", group.Run(3, "ping 1"));
        Assert.Contains("Nobody here is called BERTA", group.Run(3, "ping BERTA"));
        Assert.Contains("1 sent, 0 answered", group.Run(3, "ping 9 1", 800_000_000));
        Assert.Contains("1 sent, 1 answered", group.Run(3, "ping 3 1"));
    }

    /// <summary>2026-12-27: DGECHO and DGSAY of the networking course wrote the 0 behind a datagram that was full.
    /// It did no harm that this test could see, so it only shows that a full one works.</summary>
    [Fact]
    public void The_programs_of_the_course_take_a_full_datagram()
    {
        string full = """
            #include <stdio.h>
            #include <string.h>
            #include <dos.h>
            struct netmsg m;
            int main(void) {
                int port = dos_netopen(0);
                m.station = 1;
                m.port = 100;
                m.length = NET_DATA;
                memset(m.data, 'a', NET_DATA);
                dos_netsend(port, &m);
                printf("%d ", dos_netrecv(port, &m, 3000));
                printf("%d %c%c\n", m.length, m.data[0], m.data[NET_DATA - 1]);
                return 0;
            }
            """;
        NetworkGroup group = new(ShellSystem.Boot((@"C:\T\DGECHO.EXE", CourseProgram("dgecho.c"))),
            ShellSystem.Boot((@"C:\T\FULL.EXE", full), (@"C:\T\DGSAY.EXE", CourseProgram("dgsay.c"))));
        group.Run(1, @"c:\t\dgecho &");
        Assert.Contains("1 359 AA", group.Run(2, @"c:\t\full"));
        Assert.Contains("answer from station 1, port 100, 5 trytes: HELLO", group.Run(2, @"c:\t\dgsay 1 100 hello"));
        Assert.Contains("4 trytes: STOP", group.Run(2, @"c:\t\dgsay 1 100 stop"));
        group.Stations[0].Session.Type("\n");
        group.Expect(1, "dgecho has ended");
    }

    private static string CourseProgram(string name, [CallerFilePath] string here = "")
    {
        return File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "..", "docs", "courses", "networking", "code", name));
    }

    /// <summary>
    /// A sender that waits for room sleeps in the kernel, and meanwhile another thread can change the message. What was
    /// looked at must then be what is sent, or the kernel copies past the end of its packet. Messages that nobody has read
    /// yet take the room.
    /// </summary>
    [Fact]
    public void A_message_that_grows_while_its_sender_waits_does_no_harm()
    {
        NetworkGroup group = new(ShellSystem.Boot((@"C:\T\T.EXE", """
            #include <stdio.h>
            #include <string.h>
            #include <dos.h>
            #include <thread.h>
            struct netmsg *m;
            struct netmsg other;
            int full[3];
            int port;
            int sends(void *nothing) { return dos_netsend(port, m); }
            int main(void) {
                m = dos_alloc(30000);
                memset(m, 0, 30000);
                m->station = other.station = 1;
                m->length = other.length = 5;
                strcpy(other.data, "full");
                port = dos_netopen(500);
                for (int i = 0; i < 3; i++) {
                    full[i] = dos_netopen(501 + i);
                    other.port = 501 + i;
                    for (int k = 0; k < 9; k++) dos_netsend(port, &other);
                }
                strcpy(m->data, "good");
                m->port = 500;
                int t = thread_start(sends, NULL);
                dos_sleep(50);
                m->length = 20000;
                for (int i = 0; i < 3; i++) dos_netrecv(full[i], &other, 0);
                printf("sent %d, ", thread_join(t));
                other.length = 0;
                printf("came %d, ", dos_netrecv(port, &other, 100));
                printf("%d trytes, %s\n", other.length, other.data);
                return 0;
            }
            """)), ShellSystem.Boot());
        Assert.Contains("sent 0, came 1, 5 trytes, good", group.Run(1, @"\t\t"));
        Assert.Contains("1 sent, 1 answered", group.Run(1, "ping 2 1"));
    }

    [Theory]
    [InlineData("a")]
    [InlineData("2B")]
    [InlineData("A:B")]
    [InlineData("ABCDEFGHIJKLMNOPQ")]
    public void A_name_that_would_not_work_is_refused(string name)
    {
        Assert.Contains("A name has 2 to 16 characters", ShellSystem.Boot().Run("net name " + name));
    }

    [Fact]
    public void Files_go_both_ways_unchanged()
    {
        NetworkGroup group = new(ShellSystem.Boot((@"C:\T\LETTER.TXT", Letter), (@"C:\T\SUB\B.TXT", "below\n")), ShellSystem.Boot((@"C:\T\OWN.TXT", "mine\n")));
        Share(group, 1, "net name HOST", @"net share c:\t /w");
        string listing = group.Run(2, "net dir host:");
        Assert.Matches($@"LETTER\.TXT\s+{Letter.Length}  ", listing);
        Assert.Matches(@"SUB\s+<DIR>", listing);
        Assert.Contains("1 files, 6 trytes", group.Run(2, @"net dir 1:sub\*.txt"));

        Assert.Contains($"{Letter.Length} trytes", group.Run(2, @"net copy 1:letter.txt c:\t"));
        Assert.Contains("trytes", group.Run(2, @"net copy c:\bin\calc.exe host:"));
        Assert.Contains("trytes", group.Run(2, @"net copy c:\t\own.txt 1:sub\new.txt"));
        AssertSame(group.Stations[0], @"C:\T\LETTER.TXT", group.Stations[1], @"C:\T\LETTER.TXT");
        AssertSame(group.Stations[1], @"C:\BIN\CALC.EXE", group.Stations[0], @"C:\T\CALC.EXE");
        AssertSame(group.Stations[1], @"C:\T\OWN.TXT", group.Stations[0], @"C:\T\SUB\NEW.TXT");
    }

    [Fact]
    public void All_files_of_a_directory_come_with_a_wildcard()
    {
        NetworkGroup group = new(ShellSystem.Boot((@"C:\T\A.TXT", "a\n"), (@"C:\T\B.TXT", "b\n"), (@"C:\T\C.C", "c\n")), ShellSystem.Boot());
        Share(group, 1, @"net share c:\t");
        group.Run(2, @"net copy 1:*.txt c:\t");
        string listing = group.Run(2, @"dir c:\t");
        Assert.Contains("A.TXT", listing);
        Assert.Contains("B.TXT", listing);
        Assert.DoesNotContain("C.C", listing);
    }

    [Theory]
    [InlineData(@"net copy 1:..\readme.txt c:\t")]
    [InlineData(@"net copy 1:sub\..\..\readme.txt c:\t")]
    [InlineData(@"net copy 1:c:\readme.txt c:\t\x.txt")]
    [InlineData(@"net copy 1:sub\\..\readme.txt c:\t")]
    [InlineData(@"net copy 1:con c:\t\x.txt")]
    [InlineData(@"net copy 1:nul.txt c:\t")]
    [InlineData(@"net dir 1:..")]
    [InlineData(@"net dir 1:..\*.*")]
    [InlineData(@"net copy c:\readme.txt 1:..\evil.txt")]
    [InlineData(@"net copy c:\readme.txt 1:c:\evil.txt")]
    public void Nobody_gets_out_of_the_shared_directory(string command)
    {
        NetworkGroup group = new(ShellSystem.Boot((@"C:\T\SUB\B.TXT", "below\n")), ShellSystem.Boot());
        Share(group, 1, @"net share c:\t /w");
        Assert.Contains("Station 1 says: that path is not allowed", group.Run(2, command));
        group.Stations[0].Session.Press(3);
        Assert.Throws<TfsException>(() => group.Stations[0].CheckedVolume().ReadFile(@"C:\EVIL.TXT"));
    }

    /// <summary>What is hidden, or lies in a hidden directory, looks as if it were not there, and nobody can replace it.</summary>
    [Fact]
    public void Hidden_files_and_all_of_a_hidden_directory_stay_at_home()
    {
        NetworkGroup group = new(ShellSystem.Boot(volume =>
        {
            volume.WriteText(@"C:\T\A.TXT", "a");
            volume.WriteText(@"C:\T\H.TXT", "hidden");
            volume.WriteText(@"C:\T\SECRET\S.TXT", "secret");
            volume.WriteText(@"C:\T\SECRET\IN\T.TXT", "deeper");
            volume.SetAttributes(@"C:\T\H.TXT", TfsEntry.HiddenAttribute);
            volume.SetAttributes(@"C:\T\SECRET", TfsEntry.HiddenAttribute);
        }), ShellSystem.Boot((@"C:\T\NEW.TXT", "new")));
        Share(group, 1, @"net share c:\t /w");
        foreach (string name in new[] { "h.txt", @"secret\s.txt", @"secret\in\t.txt" })
        {
            Assert.Contains("there is no such file", group.Run(2, $@"net copy 1:{name} c:\t\got.txt"));
            Assert.Contains("not allowed", group.Run(2, $@"net copy c:\t\new.txt 1:{name}"));
        }

        Assert.Contains("there is no such directory", group.Run(2, @"net dir 1:secret"));
        Assert.Contains("there is no such directory", group.Run(2, @"net dir 1:secret\in"));
        Assert.Contains("trytes", group.Run(2, @"net copy 1:a.txt c:\t\got.txt"));
        group.Stations[0].Session.Press(67, ctrl: true);
        group.Stations[0].Session.RunFor(5_000_000);
        TfsVolume volume = group.Stations[0].CheckedVolume();
        Assert.Equal("hidden", volume.ReadText(@"C:\T\H.TXT"));
        Assert.Equal("secret", volume.ReadText(@"C:\T\SECRET\S.TXT"));
        Assert.Equal("deeper", volume.ReadText(@"C:\T\SECRET\IN\T.TXT"));
    }

    /// <summary>NET COPY tidies a path before it asks. This client does not.</summary>
    [Fact]
    public void A_client_that_does_not_keep_the_rules_gets_nothing()
    {
        string[] lines =
        [
            @"GET\t..\\README.TXT", @"GET\t\\README.TXT", @"GET\tC:\\README.TXT", @"GET\tSUB/../../README.TXT", @"GET\tSUB\\..\\..\\README.TXT",
            @"GET\tSUB\\", @"GET\t.", @"GET\tCON", @"GET\tcom1.txt", @"GET\t*.TXT", @"GET\tA\e.TXT", @"GET", @"FORMAT\tC:", @"",
            @"DIR\t..", @"DIR\t\\", @"DIR\tC:", @"DIR\tNONE",
            @"PUT\t..\tEVIL.TXT", @"PUT\t\t..\\EVIL.TXT", @"PUT\tSUB\t..\\..\\EVIL.TXT", @"PUT\t\t", @"PUT\t\tC:\\EVIL.TXT", @"PUT\tEVIL.TXT",
        ];
        string calls = string.Concat(lines.Select(line => $"    ask(\"{line}\\n\");\n"));
        string program = $$"""
            #include <stdio.h>
            #include <string.h>
            #include <net.h>
            static struct stream s;
            static char line[1000];
            static void ask(const char *text)
            {
                if (stream_open(&s, 1, 5) < 0) { printf("no stream\n"); return; }
                stream_puts(&s, text);
                printf(stream_gets(&s, line, 243) <= 0 || strncmp(line, "NO\t", 3) == 0 ? "." : "\n%s -> %s\n", text, line);
                stream_close(&s);
            }
            int main(void)
            {
                memset(line, 'x', 900);
                line[900] = 0;
                ask(line);
            {{calls}}    printf("done\n");
                return 0;
            }
            """;
        NetworkGroup group = new(ShellSystem.Boot((@"C:\T\SUB\B.TXT", "below\n")), ShellSystem.Boot((@"C:\BIN\RUDE.EXE", program)));
        Share(group, 1, @"net share c:\t /w");
        Assert.Equal(new string('.', lines.Length + 1) + "done", group.Run(2, "rude", 2_000_000_000));
        Assert.Contains("1 files, 6 trytes", group.Run(2, @"net dir 1:sub"));
    }

    [Fact]
    public void A_server_cannot_choose_where_files_go()
    {
        const string Program = """
            #include <stdio.h>
            #include <string.h>
            #include <net.h>
            #include <dos.h>
            static struct stream s;
            static char line[243];
            int main(void)
            {
                int port = dos_netopen(5);
                printf("ready\n");
                while (stream_accept(&s, port, -1) == 1) {
                    stream_gets(&s, line, 243);
                    printf("%s\n", line);
                    if (strncmp(line, "DIR", 3) == 0) {
                        stream_puts(&s, "OK\t\n..\\EVIL.TXT\t1\nC:\\EVIL.TXT\t1\n..\t1\n.\t1\nC:EVIL.TXT\t1\n/EVIL.TXT\t1\nGOOD.TXT\t3\n");
                    } else {
                        stream_puts(&s, "OK\t3\nabc");
                    }
                    stream_close(&s);
                }
                return 0;
            }
            """;
        NetworkGroup group = new(ShellSystem.Boot((@"C:\BIN\RUDE.EXE", Program)), ShellSystem.Boot((@"C:\T\SUB\B.TXT", "below\n")));
        group.Stations[0].Session.Type("rude\n");
        group.Expect(1, "ready");
        Assert.Contains(@"Left out, because it is no file name: ..\EVIL.TXT", group.Run(2, @"net copy 1:*.* c:\t\sub"));
        Assert.Matches(@"DIR\s*\nGET\s+GOOD\.TXT\s+B\s*$", group.Stations[0].Screen);
        TfsVolume volume = group.Stations[1].CheckedVolume();
        Assert.Equal(3, volume.ReadFile(@"C:\T\SUB\GOOD.TXT").Length);
        Assert.DoesNotContain("EVIL", group.Run(2, @"dir c:\"));
        Assert.DoesNotContain("EVIL", group.Run(2, @"dir c:\t"));
        Assert.DoesNotContain("EVIL", group.Run(2, @"dir c:\t\sub"));
    }

    /// <summary>A program that polls executes instructions all the time; one that sleeps lets the processor sleep as well.</summary>
    [Theory]
    [InlineData(@"net share c:\t", "Ctrl+C ends it")]
    [InlineData("net chat", "Enter sends to everybody")]
    [InlineData("ping 9", "ping 9")]
    public void Who_waits_for_the_network_sleeps(string command, string ready)
    {
        ShellSystem system = ShellSystem.Boot();
        NetworkGroup.CableOf(system).Station = 1;
        long idle = Instructions(system);
        system.Session.Type(command + "\n");
        system.Expect(ready);
        long waiting = Instructions(system);
        Assert.True(waiting < idle * 2, $"{waiting} instructions instead of {idle}");
    }

    [Fact]
    public void Without_W_nobody_can_write()
    {
        NetworkGroup group = new(ShellSystem.Boot(), ShellSystem.Boot());
        Share(group, 1, @"net share c:\t");
        Assert.Contains("shared for reading only", group.Run(2, @"net copy c:\readme.txt 1:"));
        Assert.Contains("there is no such file", group.Run(2, @"net copy 1:none.txt c:\t"));
        Assert.Contains("Station 2 shares nothing", group.Run(2, @"net dir 2:"));
    }

    /// <summary>Every fifth frame gets lost and every seventh arrives with a wrong trit.</summary>
    [Fact]
    public void A_bad_wire_costs_time_but_no_tryte()
    {
        NetworkGroup group = new(ShellSystem.Boot((@"C:\T\LETTER.TXT", Letter)), ShellSystem.Boot());
        Share(group, 1, @"net share c:\t /w");
        int number = 0;
        group.Disturb = frame =>
        {
            number++;
            if (number % 7 == 0)
            {
                frame[number % frame.Length] += (short)(frame[number % frame.Length] > 0 ? -1 : 1);
            }
            return number % 5 == 0 ? null : frame;
        };
        group.Run(2, @"net copy 1:letter.txt c:\t", 4_000_000_000);
        group.Run(2, @"net copy c:\t\letter.txt 1:back.txt", 4_000_000_000);
        group.Disturb = null;
        AssertSame(group.Stations[0], @"C:\T\LETTER.TXT", group.Stations[1], @"C:\T\LETTER.TXT");
        AssertSame(group.Stations[0], @"C:\T\LETTER.TXT", group.Stations[0], @"C:\T\BACK.TXT");
        Assert.DoesNotContain(" 0 damaged", group.Run(2, "net"));
    }

    [Fact]
    public void When_the_cable_is_pulled_a_copy_gives_up_and_leaves_nothing_behind()
    {
        NetworkGroup group = new(ShellSystem.Boot(), ShellSystem.Boot());
        Share(group, 1, @"net share c:\bin");
        group.Stations[1].Session.Type("cls\nnet copy 1:cc.exe c:\\t\n");
        group.Expect(2, " of ");
        NetworkGroup.CableOf(group.Stations[0]).Station = 0;
        group.Expect(2, "Station 1 does not answer", 4_000_000_000);
        Assert.Contains("is empty", group.Run(2, @"dir c:\t"));
    }

    [Fact]
    public void Three_people_chat()
    {
        NetworkGroup group = new(ShellSystem.Boot(), ShellSystem.Boot(), ShellSystem.Boot());
        group.Run(1, "net name ANNA");
        foreach (ShellSystem system in group.Stations)
        {
            system.Session.Type("net chat\n");
            group.RunUntil(() => system.Screen.Contains("Enter sends to everybody", StringComparison.Ordinal));
        }
        group.Expect(3, "ANNA is here");
        group.Expect(1, "Station 2 has come in");
        group.Stations[0].Session.Type("hello everybody\n");
        group.Expect(2, "ANNA: hello everybody");
        group.Expect(3, "ANNA: hello everybody");
        group.Stations[2].Session.Type("hello Anna\n");
        group.Expect(1, "Station 3: hello Anna");
        group.Stations[0].Session.Press(Escape);
        group.Expect(2, "ANNA has left");
    }

    private static long Instructions(ShellSystem system)
    {
        system.Session.RunFor(3_000_000);
        long before = system.Session.Computer.Cpu.Instructions;
        system.Session.RunFor(3_000_000);
        return system.Session.Computer.Cpu.Instructions - before;
    }

    private static void Share(NetworkGroup group, int station, params string[] commands)
    {
        foreach (string command in commands[..^1])
        {
            group.Run(station, command);
        }
        group.Stations[station - 1].Session.Type(commands[^1] + "\n");
        group.Expect(station, "Ctrl+C ends it");
    }

    private static void AssertSame(ShellSystem from, string source, ShellSystem to, string target)
    {
        Assert.Equal(ReadFile(from, source), ReadFile(to, target));
    }

    private static short[] ReadFile(ShellSystem system, string path)
    {
        return system.CheckedVolume().ReadFile(path);
    }
}
