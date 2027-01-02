using System.Text.RegularExpressions;
using TernarySim.Storage;
using TernarySim.SystemImage.Tests.Shell;
using TernarySim.Toolchain;

namespace TernarySim.SystemImage.Tests.Network;

/// <summary>HTTPD, FTPD with FTP, TELNETD with TELNET: one computer serves, another one asks.</summary>
public sealed class ServerTests
{
    /// <summary>Sends each argument-like text on a connection of its own and prints what comes back.</summary>
    private const string Head = """
        #include <stdio.h>
        #include <string.h>
        #include <stdlib.h>
        #include <dos.h>
        #include <inet.h>
        static struct tcp t;
        static char b[3000];
        static char peer[4] = { 10, 18, 0, 1 };
        static int ask(int port, const char *text)
        {
            int all = 0, n;
            if (tcp_connect(&t, peer, port, 20000) < 0) { printf("no connection\n"); return 0; }
            t.patience = 30000;
            tcp_puts(&t, text);
            while (all < 2999 && (n = tcp_read(&t, b + all, 2999 - all)) > 0) all += n;
            b[all] = 0;
            tcp_close(&t);
            return all;
        }

        """;

    private static NetworkGroup Pair(ShellSystem server, ShellSystem client, string command, string sign)
    {
        NetworkGroup group = new(server, client);
        group.Stations[0].Session.Type(command + "\n");
        group.Expect(1, sign);
        group.Stations[1].Session.RunFor(3_000_000);
        return group;
    }

    /// <summary>C:\W with a hidden file, and a hidden directory in which nothing is hidden itself.</summary>
    private static void WithSecrets(TfsVolume volume)
    {
        volume.WriteText(@"C:\W\A.TXT", "a");
        volume.WriteText(@"C:\W\SUB\B.TXT", "b");
        volume.WriteText(@"C:\W\HIDDEN.TXT", "c");
        volume.WriteText(@"C:\W\SECRET\S.TXT", "d");
        volume.WriteText(@"C:\W\SECRET\IN\T.TXT", "e");
        volume.SetAttributes(@"C:\W\HIDDEN.TXT", TfsEntry.HiddenAttribute);
        volume.SetAttributes(@"C:\W\SECRET", TfsEntry.HiddenAttribute);
    }

    private static void Stop(NetworkGroup group, int station)
    {
        group.Stations[station - 1].Session.Press(67, ctrl: true);
    }

    private static string Fetch(string url, string method = "GET")
    {
        return $"    ask(80, \"{method} {url} HTTP/1.0\\r\\nHost: x\\r\\n\\r\\n\"); puts(b); puts(\"=====\");\n";
    }

    // ------------------------------------------------------------------------------------------ HTTPD

    [Fact]
    public void Httpd_serves_files_lists_and_index_pages()
    {
        string program = Head + "int main(void) {\n" + Fetch("/A.TXT") + Fetch("/a.txt?x=1", "HEAD") + Fetch("/") + Fetch("/SUB") + Fetch("/SUB/") + Fetch("/PAGE/") + Fetch("/NO.TXT") + Fetch("/", "POST") + Fetch("/P.EXE") + "return 0; }";
        NetworkGroup group = Pair(
            ShellSystem.Boot((@"C:\W\A.TXT", "hello Zoë\n"), (@"C:\W\SUB\B&C.TXT", "x"), (@"C:\W\PAGE\INDEX.HTM", "<p>Hi"), (@"C:\W\HIDDEN.TXT", "secret"), (@"C:\T\X.C", "int main(void) { return 0; }")),
            ShellSystem.Boot((@"C:\T\C.EXE", program)), @"attrib +h c:\w\hidden.txt", ">");
        group.Run(1, @"copy c:\bin\ver.exe c:\w\p.exe");
        group.Run(1, @"copy c:\bin\tree.exe c:\w\p.exe");
        group.Stations[0].Session.Type("cls\nhttpd c:\\w\n");
        group.Expect(1, "Everybody on the network can read");
        group.Run(2, @"\t\c > c:\t\out.txt", 4_000_000_000);
        string[] answers = group.Stations[1].CheckedVolume().ReadFile(@"C:\T\OUT.TXT") is short[] trytes
            ? string.Concat(trytes.Select(c => (char)c)).Replace("\r", "").Split("=====\n") : [];
        Assert.StartsWith("HTTP/1.0 200 OK\n", answers[0]);
        Assert.Contains("Content-Type: text/plain; charset=utf-8\nContent-Length: 11\n\nhello Zo\u00c3\u00ab\n", answers[0]);
        Assert.StartsWith("HTTP/1.0 200 OK\n", answers[1]);
        Assert.EndsWith("Content-Length: 11\n\n\n", answers[1]);
        Assert.Contains("<a href=\"SUB/\">SUB/</a>", answers[2]);
        Assert.DoesNotContain("HIDDEN", answers[2]);
        Assert.Contains("301 Moved Permanently", answers[3]);
        Assert.Contains("\nLocation: /SUB/\n", answers[3]);
        Assert.Contains("<a href=\"B%26C.TXT\">B&amp;C.TXT</a>", answers[4]);
        Assert.Contains("text/html; charset=utf-8", answers[5]);
        Assert.Contains("\n\n<p>Hi\n", answers[5]);
        Assert.StartsWith("HTTP/1.0 404", answers[6]);
        Assert.StartsWith("HTTP/1.0 405", answers[7]);
        Assert.Contains("\nAllow: GET, HEAD\n", answers[7]);
        Assert.StartsWith("HTTP/1.0 500 This file has trytes that are no bytes", answers[8]);
        Assert.Contains("10.18.0.2  200  GET /A.TXT HTTP/1.0", group.Stations[0].Screen);
        Stop(group, 1);
    }

    /// <summary>A program in the directory PROGRAM writes the page. It gets the way of asking, the question, and what was sent.</summary>
    [Fact]
    public void Httpd_runs_a_program_for_a_page()
    {
        string echo = """
            #include <stdio.h>
            int main(int argc, char **argv) {
                char line[200];
                printf("<p>%d %s [%s]", argc, argv[1], argv[2]);
                while (fgets(line, 200, stdin)) printf("(%s)", line);
                printf("\n");
                return argv[2][0] == 'b';
            }
            """;
        string plain = "#include <stdio.h>\nint main(void) { printf(\"no page, a text\"); return 0; }";
        string program = Head + "int main(void) {\n" + Fetch("/program/echo?x=1&y=%41+b") + Fetch("/PROGRAM/ECHO.EXE") + Fetch("/program/plain") + Fetch("/program/echo?bad") + Fetch("/program/echo", "HEAD")
            + "    ask(80, \"POST /program/echo?q HTTP/1.0\\r\\ncontent-length: 7\\r\\n\\r\\nname=Zo\"); puts(b); puts(\"=====\");\n"
            + "    ask(80, \"POST /program/echo HTTP/1.0\\r\\n\\r\\n\"); puts(b); puts(\"=====\");\n"
            + "    ask(80, \"POST /program/echo HTTP/1.0\\r\\nContent-Length: 99999999999\\r\\n\\r\\n\"); puts(b); puts(\"=====\");\n"
            + "    ask(80, \"POST /A.TXT HTTP/1.0\\r\\nContent-Length: 1\\r\\n\\r\\nx\"); puts(b); puts(\"=====\");\n"
            + Fetch("/A.TXT") + "return 0; }";
        NetworkGroup group = Pair(
            ShellSystem.Boot((@"C:\W\A.TXT", "a"), (@"C:\W\PROGRAM\ECHO.EXE", echo), (@"C:\W\PROGRAM\PLAIN.EXE", plain)),
            ShellSystem.Boot((@"C:\T\C.EXE", program)), "httpd c:\\w /p", "Everybody on the network can read");
        group.Run(2, @"\t\c > c:\t\out.txt", 6_000_000_000);
        string[] answers = Output(group);
        Assert.StartsWith("HTTP/1.0 200 OK\n", answers[0]);
        Assert.Contains("Content-Type: text/html; charset=utf-8\n", answers[0]);
        Assert.Contains("Cache-Control: no-store\n", answers[0]);
        Assert.Contains("\n\n<p>3 GET [x=1&y=%41+b]\n", answers[0]);
        Assert.Contains("\n\n<p>3 GET []\n", answers[1]);
        Assert.Contains("Content-Type: text/plain; charset=utf-8\n", answers[2]);
        Assert.Contains("\n\nno page, a text\n", answers[2]);
        Assert.StartsWith("HTTP/1.0 500 The program has failed\n", answers[3]);
        Assert.StartsWith("HTTP/1.0 200 OK\n", answers[4]);
        Assert.DoesNotContain("HEAD", answers[4]);
        Assert.Contains("\n\n<p>3 POST [q](name=Zo)\n", answers[5]);
        Assert.StartsWith("HTTP/1.0 411 ", answers[6]);
        Assert.StartsWith("HTTP/1.0 413 ", answers[7]);
        Assert.StartsWith("HTTP/1.0 405 ", answers[8]);
        Assert.EndsWith("\n\na\n", answers[9]);
        Stop(group, 1);
    }

    /// <summary>The program of the second computer needs a library that only the first one has: docs/spec/14-shared-libraries.md.</summary>
    [Fact]
    public void A_missing_library_comes_from_another_computer()
    {
        SharedLibrary library = StoreTests.Version("2.0.0");
        NetworkGroup group = Pair(
            ShellSystem.Boot(volume => volume.WriteFile(StoreTests.PathOf(library), library.File.ToTrytes())),
            ShellSystem.Boot(volume => volume.WriteFile(@"C:\T\HELLO.EXE", StoreTests.Hello(library))), @"httpd c:\store", "Everybody on the network can read");
        Assert.Contains("nowhere to be found", group.Run(2, @"\t\hello", 2_000_000_000), StringComparison.Ordinal);
        Assert.Contains("What is missing comes from 1", group.Run(2, "store from 1", 2_000_000_000), StringComparison.Ordinal);
        string answer = group.Run(2, @"\t\hello", 4_000_000_000);
        Assert.Contains("STDC 2.0.0 is in the store now", answer, StringComparison.Ordinal);
        Assert.Contains("good day", answer, StringComparison.Ordinal);
        Assert.Equal(library.File.ToTrytes(), group.Stations[1].CheckedVolume().ReadFile(StoreTests.PathOf(library)));
        Stop(group, 1);
    }

    /// <summary>Only a program that lies in the directory itself, only by its name, and only when the owner has said /P.</summary>
    [Fact]
    public void Httpd_runs_nothing_else()
    {
        string evil = "#include <stdio.h>\nint main(void) { printf(\"RAN\"); return 0; }";
        string[] urls =
        [
            "/program/sub/deep", "/program/../out", "/program/..%5Cout", "/program/%2e%2e/out", "/program/c:%5Cout", "/out", "/out.exe", "/program/note.txt", "/program/echo.", "/program/dir", "/program/ver",
            "/program/hidden", "/program/sub", "/program/a%20b", "/program/con", "/program/echo.exe/", "/program/echo/x", "/program", "/program/",
        ];
        string ask = string.Concat(urls.Select((string url) => $"    ask(80, \"GET {url} HTTP/1.0\\r\\n\\r\\n\"); if (strstr(b, \"RAN\") || !strncmp(b, \"HTTP/1.0 200\", 12)) printf(\"{url.Replace("%", "%%")} -> %.80s\\n\", b);\n"));
        string program = Head + "int main(void) {\n" + ask + "    puts(\"done\"); return 0; }";
        string single = Head + "int main(void) {\n" + Fetch("/program/echo") + "return 0; }";
        NetworkGroup group = Pair(
            ShellSystem.Boot((@"C:\OUT.EXE", evil), (@"C:\W\OUT.EXE", evil), (@"C:\W\PROGRAM\ECHO.EXE", evil), (@"C:\W\PROGRAM\HIDDEN.EXE", evil), (@"C:\W\PROGRAM\SUB\DEEP.EXE", evil), (@"C:\W\PROGRAM\NOTE.TXT", "a")),
            ShellSystem.Boot((@"C:\T\C.EXE", program), (@"C:\T\S.EXE", single)), @"attrib +h c:\w\program\hidden.exe", ">");
        group.Stations[0].Session.Type("httpd c:\\w /p\n");
        group.Expect(1, "PROGRAM");
        Assert.Equal("done", group.Run(2, @"\t\c", 8_000_000_000).Trim());
        Stop(group, 1);
        group.Expect(1, "^C");
        group.Stations[0].Session.Type("cls\nhttpd c:\\w\n");
        group.Expect(1, "Everybody on the network can read");
        Assert.DoesNotContain("RAN", group.Run(2, @"\t\s", 4_000_000_000));
    }

    /// <summary>A page that never ends must not hold the server for ever, and must not fill its disk.</summary>
    [Fact]
    public void Httpd_ends_a_program_that_does_not_come_to_an_end()
    {
        string program = Head + "int main(void) {\n" + Fetch("/program/loop") + Fetch("/program/flood") + Fetch("/A.TXT") + "return 0; }";
        NetworkGroup group = Pair(
            ShellSystem.Boot((@"C:\W\A.TXT", "a"), (@"C:\W\PROGRAM\LOOP.EXE", "int main(void) { while (1) ; }"),
                (@"C:\W\PROGRAM\FLOOD.EXE", "#include <stdio.h>\nint main(void) { while (1) printf(\"0123456789012345678901234567890123456789\"); }")),
            ShellSystem.Boot((@"C:\T\C.EXE", program)), "httpd c:\\w /p", "Everybody on the network can read");
        group.Run(2, @"\t\c > c:\t\out.txt", 6_000_000_000);
        string[] answers = Output(group);
        Assert.StartsWith("HTTP/1.0 504 The program took too long\n", answers[0]);
        Assert.StartsWith("HTTP/1.0 500 The page of the program is too long\n", answers[1]);
        Assert.EndsWith("\n\na\n", answers[2]);
        Stop(group, 1);
        group.Expect(1, "^C");
        string running = group.Run(1, "ps");
        Assert.DoesNotContain("LOOP", running);
        Assert.DoesNotContain("FLOOD", running);
        Assert.DoesNotContain("$$$", group.Run(1, @"dir c:\"));
    }

    private static string[] Output(NetworkGroup group)
    {
        return group.Stations[1].CheckedVolume().ReadFile(@"C:\T\OUT.TXT") is short[] trytes
            ? string.Concat(trytes.Select(c => (char)c)).Replace("\r", "").Split("=====\n") : [];
    }

    [Fact]
    public void Httpd_serves_nothing_outside_its_folder()
    {
        string[] bad =
        [
            "/../README.TXT", "/..", "/../", "/SUB/../../README.TXT", "/SUB/..", "/./A.TXT", "/%2e%2e/README.TXT", "/%2E%2E%5CREADME.TXT", "/..%5CREADME.TXT",
            "/..%2FREADME.TXT", "/C:/README.TXT", "/C:README.TXT", "/C%3A%5CREADME.TXT", "/%5CREADME.TXT", "//README.TXT", "//SUB", "/SUB//B.TXT", "/A.TXT/",
            "/CON", "/con.txt", "/NUL", "/SUB/NUL", "/COM1", "/LPT1.TXT", "/AUX", "/PRN", "/CONIN$", "/conout$.txt", "/*.TXT", "/?.TXT/../..", "/A.TX%3F", "/A.TXT%00", "/A.TXT%0a", "/%", "/%4", "/%zz",
            "/HIDDEN.TXT", "/A.TXT.", "/A.TXT%20", "/12345678901234567", "/" + new string('A', 300), "/" + string.Concat(Enumerable.Repeat("SUB/", 60)),
            "A.TXT", "http://x/A.TXT", "*",
            "/SECRET", "/SECRET/", "/SECRET/S.TXT", "/secret/in/T.TXT", "/SECRET/IN/",
        ];
        string program = Head + "int main(void) {\n" + string.Concat(bad.Select(url => $"    ask(80, \"GET {url} HTTP/1.0\\r\\n\\r\\n\"); if (strncmp(b, \"HTTP/1.0 404 \", 13)) printf(\"{url.Replace("%", "%%")[..Math.Min(url.Length, 40)]} -> %.300s\\n\", b);\n")) + "puts(\"done\"); return 0; }";
        NetworkGroup group = Pair(ShellSystem.Boot(WithSecrets), ShellSystem.Boot((@"C:\T\C.EXE", program)), "ver", ">");
        group.Stations[0].Session.Type("httpd c:\\w\n");
        group.Expect(1, "Everybody on the network can read");
        // "/?.TXT/../.." is the directory itself with a question
        Assert.Matches(new Regex(@"^/\?\.TXT/\.\./\.\. -> HTTP/1\.0 200 OK[^>]*<!DOCTYPE html>.*done$", RegexOptions.Singleline), group.Run(2, @"\t\c", 8_000_000_000));
    }

    [Fact]
    public void Httpd_survives_requests_that_are_none()
    {
        string program = Head + """
            static char big[9000];
            int main(void) {
                static char *bad[] = { "\r\n", "GET\r\n\r\n", "GET /\r\n\r\n", "GET / FTP/1.0\r\n\r\n", " / HTTP/1.0\r\n\r\n", "\u{0}", "GET  HTTP/1.0\r\n\r\n", "get / HTTP/1.0\r\n\r\n" };
                for (int i = 0; i < 8; i++) { ask(80, bad[i]); printf("%.12s|", b); }
                memset(big, 'A', 8000);
                ask(80, big);
                printf("%.12s|", b);
                for (int i = 0; i < 2700; i++) strcpy(big + 3 * i, "A\r\n");
                memcpy(big, "GET / HTTP/1.0\r\nB: ", 19);
                ask(80, big);
                printf("%.12s|", b);
                tcp_connect(&t, peer, 80, 5000);         /* says nothing at all */
                printf("%d", tcp_read(&t, b, 9));
                tcp_close(&t);
                ask(80, "GET /A.TXT HTTP/1.1\r\nHost: x\r\n\r\n");
                printf("|%.12s", b);
                return 0;
            }
            """;
        NetworkGroup group = Pair(ShellSystem.Boot((@"C:\W\A.TXT", "a")), ShellSystem.Boot((@"C:\T\C.EXE", program)), @"httpd c:\w", "Ctrl+C ends it");
        string shown = group.Run(2, @"\t\c", 8_000_000_000).Replace("\n", "");
        // an empty line and a single 0 are no request yet, so there is only silence and an end
        Assert.Equal("|HTTP/1.0 400|HTTP/1.0 400|HTTP/1.0 400|HTTP/1.0 405||HTTP/1.0 404|HTTP/1.0 405|HTTP/1.0 400|HTTP/1.0 400|0|HTTP/1.0 200", shown);
    }

    // ------------------------------------------------------------------------------------------ FTP

    private static readonly string Poem = string.Concat(Enumerable.Range(1, 200).Select(i => $"Line {i} — with an ä and a \u2192.\n"));

    [Fact]
    public void Ftp_lists_gets_and_puts()
    {
        NetworkGroup group = Pair(
            ShellSystem.Boot((@"C:\W\POEM.TXT", Poem), (@"C:\W\SUB\B.TXT", "below\n")),
            ShellSystem.Boot((@"C:\T\MINE.TXT", "mine\n"), (@"C:\T\X.TXT", "")), @"ftpd c:\w /w", "Ctrl+C ends it");
        Assert.Contains("replace and add", group.Stations[0].Screen);
        ShellSystem client = group.Stations[1];
        client.Session.Type("cd \\t\nftp 10.18.0.1\n");
        group.Expect(2, "ftp>");
        void Say(string line, string answer)
        {
            client.Session.Type(line + "\n");
            group.RunUntil(() => client.Screen.LastIndexOf(answer, StringComparison.Ordinal) > client.Screen.LastIndexOf("ftp> " + line, StringComparison.Ordinal)
                && client.Screen.TrimEnd().EndsWith("ftp>", StringComparison.Ordinal), 2_000_000_000);
        }

        Say("dir", "POEM.TXT");
        Say("get POEM.TXT", "C:\\T\\POEM.TXT, " + Poem.Length + " trytes");
        Say("cd sub", "250 ");
        Say("pwd", "\"/sub\"");
        Say("get B.TXT C.TXT", "C.TXT, 6 trytes");
        Say("cd ..", "250 ");
        Say("cd ..", "550 ");
        Say("put MINE.TXT", "6 bytes sent");
        Say("md new", "257 ");
        Say("put MINE.TXT NEW/YOURS.TXT", "6 bytes sent");
        Say("get NONE.TXT", "550 ");
        Say("put \\BIN\\TREE.EXE", "CONVERT makes a .TRB");
        Say("bytes", "ftp>");
        Say("get POEM.TXT", "550 ");                    // characters that are no bytes
        client.Session.Type("quit\n");
        group.Expect(2, "221 ");
        group.Stations[0].Session.RunFor(50_000_000);
        TfsVolume here = client.CheckedVolume();
        Assert.Equal(Poem, Text(here, @"C:\T\POEM.TXT"));
        Assert.Equal("below\n", Text(here, @"C:\T\C.TXT"));
        TfsVolume there = group.Stations[0].CheckedVolume();
        Assert.Equal("mine\n", Text(there, @"C:\W\MINE.TXT"));
        Assert.Equal("mine\n", Text(there, @"C:\W\NEW\YOURS.TXT"));
        Assert.Throws<TfsException>(() => there.ReadFile(@"C:\W\TREE.EXE"));
    }

    private static string Text(TfsVolume volume, string path) => string.Concat(volume.ReadFile(path).Select(c => (char)c));

    [Fact]
    public void Ftpd_lets_nobody_out_of_its_folder_and_nothing_be_written()
    {
        string[] bad =
        [
            "CWD ..", "CDUP", "CWD /..", "CWD SUB/../..", "CWD C:", "CWD C:/", @"CWD \..", "CWD NONE", "CWD A.TXT", "CWD CON",
            "SIZE ../README.TXT", "SIZE /../README.TXT", "SIZE C:/README.TXT", "SIZE C:README.TXT", @"SIZE ..\README.TXT", "SIZE SUB/../../README.TXT", "SIZE CON", "SIZE NUL", "SIZE COM1.TXT", "SIZE *.TXT", "SIZE A.TXT.", "SIZE 12345678901234567", "SIZE", "SIZE SUB",
            "SIZE " + new string('A', 200), "SIZE " + string.Concat(Enumerable.Repeat("SUB/", 45)) + "B.TXT",
            "SIZE HIDDEN.TXT", "SIZE SECRET/S.TXT", "SIZE /secret/in/T.TXT", "CWD SECRET", "CWD SECRET/IN", "LIST SECRET", "LIST HIDDEN.TXT", "NLST SECRET/IN",
            "RETR ../README.TXT", "RETR C:/README.TXT", "RETR CON", "LIST ..", "LIST C:/", "NLST /../", "LIST NONE",
            "STOR X.TXT", "STOR ../X.TXT", "MKD X", "DELE A.TXT", "RMD SUB", "RNFR A.TXT", "SITE CHMOD", "PORT 10,18,0,2,0,80", "EPRT |1|10.18.0.2|80|", "RETR A.TXT", "LIST", "", "\\u{1}\\u{255}", "TYPE", "TYPE E", "REST 5", "PASS" + new string('x', 230),
        ];
        string program = Head + """
            static int say(const char *text) {
                static char line[400];
                tcp_puts(&t, text);
                tcp_puts(&t, "\r\n");
                if (tcp_gets(&t, line, 400) <= 0) { printf("gone after %s\n", text); exit(1); }
                return atoi(line);
            }
            static void bad(const char *text) {
                int code = say(text);
                if (code < 400) printf("%.40s -> %d\n", text, code);
            }
            int main(void) {
                static char line[400];
                tcp_connect(&t, peer, 21, 20000);
                tcp_gets(&t, line, 400);
                printf("%d %d %d ", say("USER x"), say("SIZE A.TXT"), say("SIZE SUB/../SUB//./B.TXT"));

            """ + string.Concat(bad.Select(line => $"    bad(\"{line.Replace(@"\", @"\\").Replace(@"\\u", @"\u")}\");\n")) + "    printf(\"%d done\", say(\"QUIT\")); return 0; }";
        NetworkGroup group = Pair(ShellSystem.Boot(WithSecrets), ShellSystem.Boot((@"C:\T\C.EXE", program)), @"ftpd c:\w", "Ctrl+C ends it");
        Assert.DoesNotContain("replace", group.Stations[0].Screen);
        Assert.Equal("331 213 213 221 done", group.Run(2, @"\t\c", 8_000_000_000));
    }

    [Fact]
    public void Ftpd_with_w_writes_only_inside_and_only_whole_files()
    {
        string program = Head + """
            static struct tcp d;
            static char line[400];
            static int say(const char *text) {
                tcp_puts(&t, text);
                tcp_puts(&t, "\r\n");
                return tcp_gets(&t, line, 400) <= 0 ? 0 : atoi(line);
            }
            static int store(const char *name, int whole) {
                int n[6], code;
                char text[80];
                say("PASV");
                sscanf(strchr(line, '('), "(%d,%d,%d,%d,%d,%d", n, n + 1, n + 2, n + 3, n + 4, n + 5);
                code = tcp_connect(&d, peer, n[4] * 256 + n[5], 5000);
                if (code < 0) return code;
                sprintf(text, "STOR %s", name);
                code = say(text);
                if (code == 150) {
                    tcp_puts(&d, "new");
                    tcp_flush(&d);
                    if (whole) tcp_close(&d); else tcp_abort(&d);
                    tcp_gets(&t, line, 400);
                    code = atoi(line);
                } else tcp_abort(&d);
                return code;
            }
            int main(void) {
                static char *bad[] = { "../EVIL.TXT", "/../EVIL.TXT", "C:/EVIL.TXT", "SUB/../../EVIL.TXT", "CON", "NUL", "COM1", "", "/", "SUB", "*.TXT", "12345678901234567", "NONE/X.TXT", "RO.TXT" };
                tcp_connect(&t, peer, 21, 20000);
                tcp_gets(&t, line, 400);
                for (int i = 0; i < 14; i++) { int code = store(bad[i], 1); if (code != 553) printf("%s -> %d\n", bad[i], code); }
                printf("%d ", store("A.TXT", 0));
                printf("%d ", store("SUB/B.TXT", 1));
                printf("%d ", say("MKD ../EVIL"));
                printf("%d", say("QUIT"));
                return 0;
            }
            """;
        NetworkGroup group = Pair(ShellSystem.Boot((@"C:\W\A.TXT", "old"), (@"C:\W\SUB\B.TXT", "old"), (@"C:\W\RO.TXT", "old")), ShellSystem.Boot((@"C:\T\C.EXE", program)), @"attrib +r c:\w\ro.txt", ">");
        group.Stations[0].Session.Type("ftpd c:\\w /w\n");
        group.Expect(1, "Ctrl+C ends it");
        Assert.Equal("426 226 550 221", group.Run(2, @"\t\c", 8_000_000_000));
        group.Stations[0].Session.RunFor(20_000_000);
        TfsVolume volume = group.Stations[0].CheckedVolume();
        Assert.Equal("old", Text(volume, @"C:\W\A.TXT"));
        Assert.Equal("new", Text(volume, @"C:\W\SUB\B.TXT"));
        Assert.Throws<TfsException>(() => volume.ReadFile(@"C:\EVIL.TXT"));
        Assert.Throws<TfsException>(() => volume.ReadFile(@"C:\W\NETPART.TXT"));
    }

    /// <summary>A server cannot choose where a file goes, nor to whom the client connects.</summary>
    [Fact]
    public void Ftp_does_not_trust_the_server()
    {
        string server = Head + """
            static struct tcp d;
            int main(void) {
                char line[300];
                int l = tcp_listen(21), l2 = tcp_listen(5000);
                printf("ready\n");
                tcp_accept(l, &t, -1);
                tcp_puts(&t, "220-\e[2JHello\r\n 220 not yet\r\n220 now\r\n");
                while (tcp_gets(&t, line, 300) > 0) {
                    if (!strncmp(line, "USER", 4)) tcp_puts(&t, "230 in\r\n");
                    else if (!strncmp(line, "TYPE", 4)) tcp_puts(&t, "200 ok\r\n");
                    else if (!strncmp(line, "PASV", 4)) { tcp_puts(&t, "227 (10,18,0,9,19,136)\r\n"); tcp_accept(l2, &d, 5000); }
                    else if (!strncmp(line, "RETR", 4)) {
                        tcp_puts(&t, "150 comes\r\n");
                        tcp_flush(&t);
                        tcp_puts(&d, "half");
                        tcp_flush(&d);
                        tcp_abort(&d);
                        tcp_puts(&t, "226 that was all\r\n");
                    }
                    else tcp_puts(&t, "221 bye\r\n");
                }
                return 0;
            }
            """;
        NetworkGroup group = Pair(ShellSystem.Boot((@"C:\T\S.EXE", server)), ShellSystem.Boot((@"C:\T\A.TXT", "good")), @"\t\s", "ready");
        ShellSystem client = group.Stations[1];
        client.Session.Type("cd \\t\nftp 10.18.0.1\n");
        group.Expect(2, "ftp>");
        client.Session.Type("get ../../A.TXT\n");
        group.Expect(2, "has not come completely");
        client.Session.Type("quit\n");
        group.Expect(2, "221 bye");
        client.Session.RunFor(20_000_000);
        Assert.Contains("C:\\>", client.Screen);          // ESC [2J did not clear the screen
        Assert.Equal("good", Text(client.CheckedVolume(), @"C:\T\A.TXT"));
    }

    // ------------------------------------------------------------------------------------------ TELNET

    [Fact]
    public void Telnet_gives_a_prompt_on_the_other_computer()
    {
        NetworkGroup group = Pair(ShellSystem.Boot((@"C:\W\ZOE.TXT", "there → ä\n")), ShellSystem.Boot(), "telnetd", "Ctrl+C ends it");
        Assert.Contains("everybody on the network can come in now without", group.Stations[0].Screen);
        ShellSystem client = group.Stations[1];
        client.Session.Type("telnet 10.18.0.1\n");
        group.Expect(2, "C:\\>", 800_000_000);
        group.Expect(2, "EXIT ends it.\nC:\\>");
        client.Session.Type("cd \\w\n");
        group.Expect(2, "C:\\W>");
        client.Session.Type("type zoe.txt\n");
        group.Expect(2, "there → ä");
        client.Session.Type("echo it was here > new.txt\n");
        group.Expect(2, "new.txt\nC:\\W>");
        Assert.DoesNotContain("type zoe.txt\ntype", client.Screen);             // shown once
        client.Session.Type("dir | find \"new\"\n");
        group.RunUntil(() => Regex.IsMatch(client.Screen, @"find ""new""\n.*new\.txt"));
        client.Session.Type("exit\n");
        group.Expect(2, "The other side has closed the connection");
        group.Expect(1, "10.18.0.2 has gone");
        Assert.StartsWith("it was here", Text(group.Stations[0].CheckedVolume(), @"C:\W\NEW.TXT"));

        // and the next visitor
        client.Session.Type("cls\n");
        client.Session.Type("telnet 10.18.0.1\n");
        group.Expect(2, "EXIT ends it.\nC:\\>", 800_000_000);
        client.Session.Press(105);                  // F10
        group.RunUntil(() => Regex.Matches(group.Stations[0].Screen, "has gone").Count == 2);
        Stop(group, 1);
        group.RunUntil(() => group.Stations[0].Screen.TrimEnd().EndsWith("C:\\>", StringComparison.Ordinal));
        // the shells of the visitors are gone: there are as many as on the computer that only visited
        Assert.Equal(Regex.Matches(group.Run(2, "ps"), "COMMAND").Count, Regex.Matches(group.Run(1, "ps"), "COMMAND").Count);
    }

    [Fact]
    public void Ctrl_C_over_telnet_ends_the_program_there_and_nothing_else()
    {
        NetworkGroup group = Pair(ShellSystem.Boot((@"C:\T\LOOP.EXE", "#include <stdio.h>\nint main(void) { printf(\"round\\n\"); fflush(stdout); for (;;) { } }")), ShellSystem.Boot(), "telnetd", "Ctrl+C ends it");
        ShellSystem client = group.Stations[1];
        client.Session.Type("telnet 10.18.0.1\n");
        group.Expect(2, "EXIT ends it.\nC:\\>", 800_000_000);
        client.Session.Type("\\t\\loop\n");
        group.Expect(2, "round");
        client.Session.Press(67, ctrl: true);
        client.Session.Type("echo still here\n");
        group.Expect(2, "still here\nC:\\>", 800_000_000);

        // the server ends while a program of the visitor runs: nothing is left
        client.Session.Type("cls\n");
        client.Session.Type("\\t\\loop\n");
        group.Expect(2, "round");
        group.Stations[0].Session.RunFor(5_000_000);
        Stop(group, 1);
        group.Expect(2, "closed the connection", 800_000_000);
        string left = group.Run(1, "ps");
        Assert.DoesNotContain("LOOP", left);
        Assert.DoesNotContain("TELNETD", left);
    }

    [Fact]
    public void Telnetd_notices_a_visitor_whose_cable_is_pulled()
    {
        NetworkGroup group = Pair(ShellSystem.Boot(), ShellSystem.Boot(), "telnetd", "Ctrl+C ends it");
        group.Stations[1].Session.Type("telnet 10.18.0.1\n");
        group.Expect(2, "EXIT ends it.\nC:\\>", 800_000_000);
        group.Route = _ => [];
        group.Expect(1, "10.18.0.2 has gone", 2_000_000_000);
    }

    /// <summary>Negotiation as RFC 854 wants it: the client agrees to echo, and refuses the rest without end.</summary>
    [Fact]
    public void Telnet_negotiates()
    {
        string server = Head + """
            int main(void) {
                static char got[200];
                int l = tcp_listen(23), all = 0, n;
                char m[] = { 255, 251, 1, 255, 251, 3, 255, 253, 24, 255, 251, 5, 255, 251, 1, 255, 253, 3, 255, 250, 24, 1, 255, 255, 65, 255, 240, 'L', 'o', 195, 188, 255, 241, ':', 0 };
                printf("ready\n");
                tcp_accept(l, &t, -1);
                tcp_write(&t, m, 31);
                tcp_write(&t, m + 31, 3);
                while (all < 21 && (n = tcp_read(&t, got + all, 200 - all)) > 0) all += n;
                for (int i = 0; i < all; i++) printf("%d ", got[i]);
                tcp_close(&t);
                return 0;
            }
            """;
        NetworkGroup group = Pair(ShellSystem.Boot((@"C:\T\S.EXE", server)), ShellSystem.Boot(), @"\t\s", "ready");
        group.Stations[1].Session.Type("telnet 10.18.0.1\n");
        group.Expect(2, "Loü:");
        group.Stations[1].Session.Type("ab");
        group.RunUntil(() => group.Stations[1].Session.KeysWaiting == 0);
        group.Expect(1, "ready");
        group.Stations[1].Session.RunFor(2_000_000);             // Ctrl+C throws away what nobody has read
        group.Stations[1].Session.Press(67, ctrl: true);
        group.Stations[1].Session.Press(38);
        group.Expect(1, "255 253 1 255 253 3 255 252 24 255 254 5 255 251 3 97 98 3 27 91 65");
        Assert.DoesNotContain("Loü:ab", group.Stations[1].Screen);
    }

    [Fact]
    public void Every_program_has_a_help_page_and_says_what_it_wants()
    {
        ShellSystem system = ShellSystem.Boot();
        foreach (string name in new[] { "HTTPD", "FTPD", "FTP", "TELNET", "TELNETD" })
        {
            Assert.StartsWith(name, system.Run(name + " /?"));
        }
        Assert.Contains("is not a directory", system.Run("httpd c:\\none"));
        Assert.Contains("is not a directory", system.Run("ftpd c:\\none"));
        Assert.Contains("TELNET address", system.Run("telnet"));
        Assert.Contains("nobody listens at that port", system.Run("telnet localhost"));
        Assert.Contains("nobody listens at that port", system.Run("ftp 127.0.0.1"));
        Assert.Contains("Nothing is plugged into the network socket", system.Run("ftp anna"));
    }
}
