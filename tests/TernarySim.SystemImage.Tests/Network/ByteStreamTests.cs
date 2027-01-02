using TernarySim.Core.Binary;
using TernarySim.Storage;
using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Network;

/// <summary>stream_write_bytes and stream_read_bytes, and NET COPY with them and with stations that do not know them.</summary>
public sealed class ByteStreamTests
{
    /// <summary>A server on port 9 that runs `serve`, and a client that runs `call`.</summary>
    private static string Talk(string serve, string call)
    {
        const string Start = """
            #include <stdio.h>
            #include <string.h>
            #include <stdlib.h>
            #include <net.h>
            #include <dos.h>
            static struct stream s;
            static char a[3000], b[3000];
            static void fill(int kind)
            {
                srand(4);
                for (int i = 0; i < 3000; i++) a[i] = kind == 0 ? rand() % 256 : kind == 1 ? rand() % 19683 - 9841 : i % 700 == 650 ? -1 : i % 256;
            }

            """;
        string server = Start + "int main(void) {\nint port = dos_netopen(9);\nprintf(\"ready\\n\");\nif (stream_accept(&s, port, -1) == 1) {\n"
            + serve + "\nstream_close(&s);\n}\nprintf(\"end\\n\");\nreturn 0;\n}\n";
        string client = Start + "int main(void) {\nif (stream_open(&s, 1, 9) < 0) return 1;\n" + call + "\nstream_close(&s);\nreturn 0;\n}\n";
        NetworkGroup group = new(ShellSystem.Boot((@"C:\T\S.EXE", server)), ShellSystem.Boot((@"C:\T\C.EXE", client)));
        group.Stations[0].Session.Type("t\\s\n");
        group.Expect(1, "ready");
        string shown = group.Run(2, @"t\c", 4_000_000_000);
        group.Expect(1, "end");
        return shown;
    }

    [Fact]
    public void WhatGoesInComesOut()
    {
        string shown = Talk("""
            for (int kind = 0; kind < 3; kind++) {
                fill(kind);
                stream_write_bytes(&s, a, 0);
                for (int at = 0, n = 1; at < 3000; at += n, n = n * 3 + 1) {
                    if (n > 3000 - at) n = 3000 - at;
                    if (stream_write_bytes(&s, a + at, n) != n) printf("bad\n");
                }
                for (int n = 418; n < 423; n++) stream_write_bytes(&s, a, n);
                stream_puts(&s, "line\n");
            }
            """, """
            for (int kind = 0; kind < 3; kind++) {
                int all = 0, good = 1, n;
                char line[9];
                fill(kind);
                while (all < 3000 && (n = stream_read_bytes(&s, b + all, 1 + all % 500)) > 0) all += n;
                if (all < 3000 || memcmp(a, b, 3000)) good = 0;
                for (int want = 418; want < 423; want++) {
                    memset(b, 0, 3000);
                    for (all = 0; all < want && (n = stream_read_bytes(&s, b + all, want - all)) > 0; ) all += n;
                    if (all != want || memcmp(a, b, want)) good = 0;
                }
                stream_gets(&s, line, 9);
                printf("%d %s ", good, line);
            }
            printf("%d", stream_read_bytes(&s, b, 5));
            """);
        Assert.Equal("1 line 1 line 1 line 0", shown);
    }

    /// <summary>The other side is a stranger. Whatever it sends, nothing is written past the room, and the error stays.</summary>
    [Theory]
    [InlineData("0")]                          // a block of nothing
    [InlineData("243")]                        // more than fits into one
    [InlineData("-243")]
    [InlineData("9841, 1, 1, 1, 1")]
    [InlineData("5, 1, 1, 1, 1")]              // shorter than it says
    [InlineData("-5, 1, 1")]
    [InlineData("5, 1, 1, 1, 1, 5")]           // no such group
    [InlineData("4, 1, 1, 1, 1")]              // the end mark is missing
    [InlineData("6, 1, 1, 1, 1, 0, 1")]        // something behind the end
    [InlineData("5, 1, 1, 1, 1, -2682")]       // a mark for repeated groups
    [InlineData("1, 0")]                       // no byte in it
    public void DamagedBlocksAreRefused(string block)
    {
        string shown = Talk($$"""
            static const char bad[] = { {{block}} };
            stream_write_bytes(&s, "ab", 2);
            stream_write(&s, bad, sizeof(bad));
            """, """
            b[2] = b[10] = -7;
            int n = stream_read_bytes(&s, b, 2);
            printf("%d %c%c ", n, b[0], b[1]);
            n = stream_read_bytes(&s, b + 2, 8);
            printf("%d %d %d ", n, b[2], b[10]);
            printf("%d %d", stream_read_bytes(&s, b, 5), stream_read(&s, b, 5));
            """);
        Assert.Equal("2 ab -16 -7 -7 -16 -16", shown);
    }

    /// <summary>
    /// The longest block that a datagram can carry has room, whatever the two have agreed on.
    /// 2027-01-01: blocks ended at 243 trytes before, and this was a test that a longer one is not taken.
    /// </summary>
    [Fact]
    public void ABlockThatFillsTheDatagramHasRoom()
    {
        string shown = Talk("""
            struct netmsg *m = s.in;
            int check;
            m->station = s.station;
            m->port = s.port;
            m->length = 5 + 354;
            memset(m->data, 1, NET_DATA);
            m->data[0] = 4;
            m->data[1] = s.id;
            m->data[2] = 0;
            check = m->length;
            for (int i = 0; i < m->length; i++) if (i < 3 || i >= 5) check = (check + m->data[i]) * 797161 + 1;
            m->data[3] = check;
            m->data[4] = check >> 9;
            dos_netsend(s.handle, m);
            """, """
            int n = stream_read(&s, b, 3000);
            printf("%d %d %d %d %d", n, b[0], b[353], s.loose_have, s.loose_taken);
            """);
        Assert.Equal("354 1 1 0 0", shown);
    }

    private static readonly int[] Sizes = [0, 1, 6, 7, 8, 419, 420, 421, 5000];

    private static short[] Bytes(int count)
    {
        Random random = new(count);
        return [.. Enumerable.Range(0, count).Select(_ => (short)random.Next(256))];
    }

    [Fact]
    public void NetCopyBothWays()
    {
        short[] any = [.. Enumerable.Range(0, 5000).Select(i => (short)((i * 71 % 19683) - 9841))];
        NetworkGroup group = new(ShellSystem.Boot(volume =>
        {
            foreach (int size in Sizes)
            {
                volume.WriteFile($@"C:\T\B{size}", Bytes(size));
            }
            volume.WriteFile(@"C:\T\ANY", any);
        }), ShellSystem.Boot());
        group.Stations[0].Session.Type("net share c:\\t /w\n");
        group.Expect(1, "Ctrl+C ends it");
        group.Run(2, @"net copy 1:*.* c:\t", 2_000_000_000);
        group.Run(2, @"md c:\u");
        group.Run(2, @"copy c:\t\*.* c:\u");
        Assert.DoesNotContain("says", group.Run(2, @"net copy c:\u\b5000 1:put"));
        Assert.DoesNotContain("says", group.Run(2, @"net copy c:\u\any 1:put2"));
        TfsVolume here = group.Stations[1].CheckedVolume();
        foreach (int size in Sizes)
        {
            Assert.Equal(Bytes(size), here.ReadFile($@"C:\T\B{size}"));
        }
        Assert.Equal(any, here.ReadFile(@"C:\T\ANY"));
        TfsVolume there = group.Stations[0].CheckedVolume();
        Assert.Equal(Bytes(5000), there.ReadFile(@"C:\T\PUT"));
        Assert.Equal(any, there.ReadFile(@"C:\T\PUT2"));
    }

    /// <summary>NET SHARE from before 2026-12-25, as far as the protocol goes.</summary>
    [Fact]
    public void AnOldServerGetsWhatItAlwaysGot()
    {
        const string Old = """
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
                    char *path;
                    stream_gets(&s, line, 243);
                    path = strchr(line, '\t');
                    *path++ = 0;
                    printf("%s ", line);
                    if (strcmp(line, "GET") == 0) {
                        stream_puts(&s, "OK\t3\nabc");
                    } else if (strcmp(line, "PUT") == 0) {
                        int n;
                        stream_puts(&s, "OK\t\n");
                        while ((n = stream_read(&s, line, 243)) > 0) printf("<%.*s>", n, line);
                        fflush(stdout);
                        stream_puts(&s, "OK\t\n");
                    } else {
                        stream_puts(&s, "NO\tI do not understand that\n");
                    }
                    stream_close(&s);
                }
                return 0;
            }
            """;
        NetworkGroup group = new(ShellSystem.Boot((@"C:\BIN\OLD.EXE", Old)), ShellSystem.Boot((@"C:\T\X.TXT", "hello")));
        group.Stations[0].Session.Type("old\n");
        group.Expect(1, "ready");
        Assert.Contains("3 trytes", group.Run(2, @"net copy 1:a.txt c:\t"));
        string put = group.Run(2, @"net copy c:\t\x.txt 1:");
        Assert.Contains("5 trytes", put);
        Assert.DoesNotContain("understand", put);
        Assert.Contains("<hello>", group.Stations[0].Screen);
        Assert.Equal("abc", group.Stations[1].CheckedVolume().ReadText(@"C:\T\A.TXT"));
    }

    [Fact]
    public void AnOldClientGetsWhatItAlwaysGot()
    {
        const string Old = """
            #include <stdio.h>
            #include <string.h>
            #include <net.h>
            static struct stream s;
            static char line[243];
            int main(void)
            {
                int n;
                stream_open(&s, 1, 5);
                stream_puts(&s, "GET\tB.TXT\n");
                stream_gets(&s, line, 243);
                printf("%s ", line);
                while ((n = stream_read(&s, line, 243)) > 0) printf("<%.*s> ", n, line);
                stream_close(&s);
                stream_open(&s, 1, 5);
                stream_puts(&s, "PUT\t\tN.TXT\n");
                stream_gets(&s, line, 243);
                printf("%s ", line);
                stream_puts(&s, "hello");
                stream_end(&s);
                stream_gets(&s, line, 243);
                printf("%s.", line);
                stream_close(&s);
                return 0;
            }
            """;
        NetworkGroup group = new(ShellSystem.Boot((@"C:\T\B.TXT", "below")), ShellSystem.Boot((@"C:\BIN\OLD.EXE", Old)));
        group.Stations[0].Session.Type("net share c:\\t /w\n");
        group.Expect(1, "Ctrl+C ends it");
        Assert.Equal("OK 5 <below> OK OK .", string.Join(' ', group.Run(2, "old").Split(' ', StringSplitOptions.RemoveEmptyEntries)));
        Assert.Equal("hello", group.Stations[0].CheckedVolume().ReadText(@"C:\T\N.TXT"));
    }

    /// <summary>NET COPY from 2026-12-25 to 2026-12-31 asked for packed bytes and sent them.</summary>
    [Fact]
    public void AClientThatPacksBytesIsStillServed()
    {
        const string Packing = """
            #include <stdio.h>
            #include <string.h>
            #include <net.h>
            static struct stream s;
            static char line[243], a[3000];
            int main(void)
            {
                int n, all = 0;
                stream_open(&s, 1, 5);
                stream_puts(&s, "GET\tB.TXT\tB\n");
                stream_gets(&s, line, 243);
                printf("%s ", line);
                while ((n = stream_read_bytes(&s, a + all, 420)) > 0) all += n;
                printf("%d %.5s ", all, a);
                stream_close(&s);
                stream_open(&s, 1, 5);
                stream_puts(&s, "PUTB\t\tN.TXT\n");
                stream_gets(&s, line, 243);
                printf("%s ", line);
                stream_write_bytes(&s, a, all);
                stream_end(&s);
                stream_gets(&s, line, 243);
                printf("%s.", line);
                stream_close(&s);
                return 0;
            }
            """;
        string text = "below" + new string('x', 1000);
        NetworkGroup group = new(ShellSystem.Boot((@"C:\T\B.TXT", text)), ShellSystem.Boot((@"C:\BIN\PACKING.EXE", Packing)));
        group.Stations[0].Session.Type("net share c:\\t /w\n");
        group.Expect(1, "Ctrl+C ends it");
        Assert.Equal("OK 1005 B 1005 below OK OK .", string.Join(' ', group.Run(2, "packing").Split(' ', StringSplitOptions.RemoveEmptyEntries)));
        Assert.Equal(text, group.Stations[0].CheckedVolume().ReadText(@"C:\T\N.TXT"));
    }

    /// <summary>The size is only what the other side says, and half of the contents never becomes a file.</summary>
    [Fact]
    public void ContentsThatBreakOffLeaveTheOldFile()
    {
        const string Rude = """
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
                    stream_puts(&s, "OK\t9\nabcd");
                    stream_flush(&s);
                    stream_abort(&s);
                    stream_close(&s);
                }
                return 0;
            }
            """;
        NetworkGroup group = new(ShellSystem.Boot((@"C:\BIN\RUDE.EXE", Rude)), ShellSystem.Boot((@"C:\T\X.TXT", "old")));
        group.Stations[0].Session.Type("rude\n");
        group.Expect(1, "ready");
        Assert.Contains("Station 1 does not answer", group.Run(2, @"net copy 1:x.txt c:\t"));
        Assert.Equal("old", group.Stations[1].CheckedVolume().ReadText(@"C:\T\X.TXT"));
        Assert.Single(group.Stations[1].CheckedVolume().List(@"C:\T"));
    }
}
