using System.Text;
using TernarySim.Storage;
using TernarySim.SystemImage.Tests.Shell;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;

namespace TernarySim.SystemImage.Tests.Browse;

/// <summary>http.c against a server in the same machine that says what a test wants, right or wrong.</summary>
public sealed class BrowseHttpTests
{
    /// <summary>Answers connection n with the file R(n).TXT, letter for byte. The first line may tell it what to do at the end:
    /// !close (as usual), !abort, or !hold: the other side has to end it. Whatever is asked goes to ASKED.TXT.</summary>
    internal const string Server = """
        #include <stdio.h>
        #include <string.h>
        #include <stdlib.h>
        #include <dos.h>
        #include <inet.h>
        static struct tcp t;
        static char b[4000];
        int main(void) {
            int listener = tcp_listen(8000);
            for (int i = 1; ; i++) {
                char name[30], how[30];
                FILE *f, *asked;
                int n, all = 0;
                sprintf(name, "C:\\T\\R%d.TXT", i);
                f = fopen(name, "r");
                if (f == NULL || tcp_accept(listener, &t, -1) != 1) return 0;
                while (all < 3900 && (tcp_wait(&t, all ? 150 : 5000)) && (n = tcp_read(&t, b + all, 3900 - all)) > 0) all += n;
                b[all] = 0;
                asked = fopen("C:\\T\\ASKED.TXT", "a");
                fprintf(asked, "%s\n==\n", b);
                fclose(asked);
                fgets(how, 30, f);
                while ((n = fread(b, 1, 4000, f)) > 0 && tcp_write(&t, b, n) > 0) { }
                fclose(f);
                if (how[1] == 'a') { tcp_flush(&t); tcp_abort(&t); }
                else if (how[1] == 'h') { while (tcp_read(&t, b, 100) > 0) { } tcp_abort(&t); }
                else tcp_close(&t);
            }
        }
        """;

    /// <summary>Each line of ASK.TXT is an address, and perhaps a tab and what a form sends.</summary>
    private const string Client = """
        #include <stdio.h>
        #include <string.h>
        #include <stdlib.h>
        #include <dos.h>
        #include "page.h"
        static struct answer a;
        static char line[2300];
        static int until;
        static int yes;
        int ui_stop(void) { return dos_millis() > until; }
        void ui_wait(const char *what, int bytes, int all) { }
        int ui_ask(const char *title, const char *text, const char *buttons) {
            printf("{%s: %s %s}", title, text, buttons);
            return yes ? 0 : 1;
        }
        int main(int argc, char **argv) {
            FILE *f = fopen("C:\\T\\ASK.TXT", "r");
            yes = argc < 2;
            while (fgets(line, sizeof(line), f)) {
                static char b[301];
                char *form;
                int n, all = 0;
                line[strcspn(line, "\n")] = 0;
                form = strchr(line, '\t');
                if (form) *form++ = 0;
                until = dos_millis() + 9000;
                if (http_open(&a, line, "", form)) {
                    printf("%d <%s> <%s> <%s> %s#%s %d: ", a.code, a.word, a.kind, a.charset, a.url, a.part, a.length);
                    while ((n = http_read(&a, b, 300)) > 0) {
                        if (all < 100) printf("%.*s", n, b);
                        all += n;
                    }
                    printf(" [%d %d]\n", a.taken, a.how);
                    if (all != a.taken) printf("bad count\n");
                } else {
                    printf("no: %s [%d]\n", a.why, a.how);
                }
                http_close();
            }
            return 0;
        }
        """;

    private static readonly Lazy<AssemblyOutput> ClientProgram = new(() => BrowseSystem.Unit(Client, "http.c", "url.c", "entity.c"));

    private static (string Shown, string Asked) Talk(string asks, bool yes, params string[] answers)
    {
        (string shown, string asked, _) = Talk(ClientProgram.Value, asks, yes, [], answers);
        return (shown, asked);
    }

    /// <summary>Runs a client that reads ASK.TXT, while the server gives these answers one after the other.</summary>
    internal static (string Shown, string Asked, TfsVolume Disk) Talk(AssemblyOutput client, string asks, bool yes, (string Path, string Text)[] files, params string[] answers)
    {
        ShellSystem system = ShellSystem.Boot((TfsVolume volume) =>
        {
            AssemblyOutput server = ProgramBuilder.Build([new SourceText("server.c", Server)], Path.Combine(LibraryHost.OsFolder, "lib"));
            Assert.True(server.Success, string.Join('\n', server.Diagnostics));
            SystemBuilder.InstallProgram(volume, @"C:\T\S.EXE", server);
            SystemBuilder.InstallProgram(volume, @"C:\T\C.EXE", client);
            foreach ((string path, string text) in files)
            {
                volume.WriteText(path, text);
            }
            volume.WriteText(@"C:\T\ASK.TXT", asks.ReplaceLineEndings("\n"));
            for (int i = 0; i < answers.Length; i++)
            {
                volume.WriteText($@"C:\T\R{i + 1}.TXT", (answers[i].StartsWith('!') ? "" : "!close\n") + answers[i]);
            }
        });
        system.Session.Type("\\t\\s &\n");
        system.Session.RunFor(5_000_000);
        system.Run($"\\t\\c {(yes ? "" : "no ")}> \\t\\out.txt", 4_000_000_000);
        TfsVolume disk = system.CheckedVolume();
        return (disk.ReadText(@"C:\T\OUT.TXT"), disk.Exists(@"C:\T\ASKED.TXT") ? disk.ReadText(@"C:\T\ASKED.TXT").Replace("\r", "") : "", disk);
    }

    internal static string Answer(string head, string body = "")
    {
        return head.ReplaceLineEndings("\r\n") + "\r\n\r\n" + body;
    }

    private const string Site = "http://127.0.0.1:8000";

    [Fact]
    public void Answers_of_all_ordinary_kinds()
    {
        (string shown, string asked) = Talk($"""
            {Site}/a/b.htm?x=1
            {Site}/end
            {Site}/chunks
            {Site}/later
            {Site}/form{'\t'}a=1&b=two
            {Site}/empty
            """, true,
            Answer("HTTP/1.1 200 OK\nContent-Type: Text/HTML; charset=\"UTF-8\"\nContent-Length: 5", "helloand what does not belong to it"),
            Answer("HTTP/1.0 404 Not Found\nserver: x", "nothing here"),
            Answer("HTTP/1.1 200 OK\nTRANSFER-ENCODING: Chunked\nContent-Length: 3", "5;name=value\r\nhello\r\n00B\r\n, chunked!!\r\n0\r\nTrailer: x\r\n\r\n"),
            Answer("HTTP/1.1 100 Continue") + Answer("HTTP/1.1 103 Early Hints\nLink: x") + Answer("HTTP/1.1 200\nContent-Type: text/plain;x=y; Charset=iso-8859-1 ;z\nContent-Encoding: identity", "ok"),
            Answer("HTTP/1.1 201 Created", "made"),
            Answer("HTTP/1.1 204 No Content\nContent-Length: 10"));
        Assert.Equal($"""
            200 <OK> <text/html> <UTF-8> {Site}/a/b.htm?x=1# 5: hello [5 0]
            404 <Not Found> <> <> {Site}/end# -1: nothing here [12 0]
            200 <OK> <> <> {Site}/chunks# -1: hello, chunked!! [16 0]
            200 <> <text/plain> <iso-8859-1> {Site}/later# -1: ok [2 0]
            201 <Created> <> <> {Site}/form# -1: made [4 0]
            204 <No Content> <> <> {Site}/empty# 0:  [0 0]

            """.ReplaceLineEndings("\n"), shown);
        string[] requests = asked.Split("\n==\n");
        Assert.Equal("""
            GET /a/b.htm?x=1 HTTP/1.1
            Host: 127.0.0.1:8000
            User-Agent: BROWSE/1.0 (TernDOS)
            Accept: text/html, text/plain;q=0.9, */*;q=0.5
            Accept-Encoding: identity
            Connection: close


            """.ReplaceLineEndings("\n"), requests[0]);
        Assert.Equal("""
            POST /form HTTP/1.1
            Host: 127.0.0.1:8000
            User-Agent: BROWSE/1.0 (TernDOS)
            Accept: text/html, text/plain;q=0.9, */*;q=0.5
            Accept-Encoding: identity
            Connection: close
            Content-Type: application/x-www-form-urlencoded
            Content-Length: 9

            a=1&b=two
            """.ReplaceLineEndings("\n"), requests[4]);
    }

    [Fact]
    public void Redirects_are_followed_but_not_everywhere()
    {
        (string shown, string asked) = Talk($"""
            {Site}/one/two
            {Site}/form{'\t'}a=1
            {Site}/form{'\t'}a=2
            {Site}/file
            {Site}/script
            {Site}/nowhere
            {Site}/long
            """, true,
            Answer("HTTP/1.1 301 Moved\nLocation: three#part"),
            Answer("HTTP/1.1 302 Found\nLocation: /four\n folded: line"),
            Answer("HTTP/1.1 200 OK", "four"),
            Answer("HTTP/1.1 303 See Other\nLocation: /done"),
            Answer("HTTP/1.1 200 OK", "done"),
            Answer("HTTP/1.1 307 Again\nLocation: /again"),
            Answer("HTTP/1.1 200 OK", "again"),
            Answer("HTTP/1.1 302 Found\nLocation: file:///C:/COMMAND.EXE"),
            Answer("HTTP/1.1 302 Found\nLocation: javascript:alert(1)"),
            Answer("HTTP/1.1 302 Found", "no address"),
            Answer("HTTP/1.1 302 Found\nLocation: /" + new string('a', 3000)));
        Assert.Equal($"""
            200 <OK> <> <> {Site}/four#part -1: four [4 0]
            200 <OK> <> <> {Site}/done# -1: done [4 0]
            200 <OK> <> <> {Site}/again# -1: again [5 0]
            no: The page leads to a file of this computer. A page of the network may not do that. [0]
            no: The page leads on to javascript:alert(1), and BROWSE cannot go there. [0]
            302 <Found> <> <> {Site}/nowhere# -1: no address [10 0]
            no: The page leads on to an address that is too long. [0]

            """.ReplaceLineEndings("\n"), shown);
        string[] requests = asked.Split("\n==\n");
        Assert.StartsWith("GET /done ", requests[4]);
        Assert.DoesNotContain("a=1", requests[4]);
        Assert.StartsWith("POST /again ", requests[6]);
        Assert.EndsWith("\n\na=2", requests[6]);
    }

    [Fact]
    public void Redirects_have_an_end()
    {
        (string shown, string asked) = Talk($"{Site}/", true, [.. Enumerable.Repeat(Answer("HTTP/1.1 302 Found\nLocation: /round"), 12)]);
        Assert.Equal("no: The page leads from one address to the next without an end. [0]\n", shown);
        Assert.Equal(10, asked.Split("\n==\n").Length - 1);
    }

    [Fact]
    public void Damaged_and_malicious_answers()
    {
        (string shown, _) = Talk($"""
            {Site}/short
            {Site}/broken
            {Site}/chunk
            {Site}/chunk2
            {Site}/chunk3
            {Site}/hello
            {Site}/nothing
            {Site}/zip
            {Site}/negative
            {Site}/huge
            {Site}/control
            {Site}/coding
            {Site}/nul
            """, true,
            Answer("HTTP/1.1 200 OK\nContent-Length: 50", "only this"),
            "!abort\n" + Answer("HTTP/1.1 200 OK\nContent-Length: 50", "only that"),
            Answer("HTTP/1.1 200 OK\nTransfer-Encoding: chunked", "5\r\nhello\r\nxyz\r\nmore"),
            Answer("HTTP/1.1 200 OK\nTransfer-Encoding: chunked", "FFFFFFFFFFFFFFFFFFFF\r\nhello"),
            Answer("HTTP/1.1 200 OK\nTransfer-Encoding: chunked", "5\r\nhelloworld"),
            "Hello, I am no web server\r\n",
            "",
            Answer("HTTP/1.1 200 OK\nContent-Encoding: gzip", "\u001f\u008b"),
            Answer("HTTP/1.1 200 OK\nContent-Length: -5", "minus"),
            Answer("HTTP/1.1 200 OK\nContent-Length: 99999999999999999999", "big"),
            "HTTP/1.1 200 O\u001b[2JK\u0007\r\nContent-Type: text/\u001bhtml\u0000\r\n\r\nx",
            Answer("HTTP/1.1 200 OK\nTransfer-Encoding: gzip, chunked", "0\r\n\r\n"),
            "\0\0\0\0\0\0\0\0");
        Assert.Equal($"""
            200 <OK> <> <> {Site}/short# 50: only this [9 3]
            200 <OK> <> <> {Site}/broken# 50: only that [9 3]
            200 <OK> <> <> {Site}/chunk# -1: hello [5 3]
            200 <OK> <> <> {Site}/chunk2# -1:  [0 3]
            200 <OK> <> <> {Site}/chunk3# -1: hello [5 3]
            no: What 127.0.0.1:8000 answers is not HTTP: it may be another kind of server. [0]
            no: 127.0.0.1:8000 has ended the connection without an answer. [0]
            no: The server has packed the page (gzip) although BROWSE has asked it not to. [0]
            200 <OK> <> <> {Site}/negative# -1: minus [5 0]
            200 <OK> <> <> {Site}/huge# -1: big [3 0]
            200 <O[2JK> <text/html> <> {Site}/control# -1: x [1 0]
            no: The server has packed the page (gzip) although BROWSE has asked it not to. [0]
            no: What 127.0.0.1:8000 answers is not HTTP: it may be another kind of server. [0]

            """.ReplaceLineEndings("\n"), shown);
    }

    [Fact]
    public void Heads_without_an_end_and_servers_that_say_nothing()
    {
        StringBuilder many = new("HTTP/1.1 200 OK\r\n");
        for (int i = 0; i < 4000; i++)
        {
            many.Append("X-Header: and once more\r\n");
        }
        (string shown, _) = Talk($"""
            {Site}/many
            {Site}/line
            {Site}/before
            {Site}/silent
            {Site}/half
            http://127.0.0.1:9/
            https://example.org/
            http://example.org/
            """, true,
            many.ToString(),
            "HTTP/1.1 200 OK\r\nX: " + new string('x', 70_000),
            string.Concat(Enumerable.Repeat(Answer("HTTP/1.1 100 Continue"), 3000)),
            "!hold\n",
            "!hold\n" + Answer("HTTP/1.1 200 OK\nContent-Length: 50", "only this"));
        Assert.Equal($"""
            no: The head of the answer does not end. BROWSE has given up. [0]
            no: The head of the answer does not end. BROWSE has given up. [0]
            no: The head of the answer does not end. BROWSE has given up. [0]
            no:  [9]
            200 <OK> <> <> {Site}/half# 50: only this [9 9]
            no: 127.0.0.1:9 cannot be reached: nobody listens at that port. [0]
            no: This version of BROWSE reads http only, not https. [0]
            no: example.org cannot be reached: no cable leads there, or IPCONFIG /SERIAL is not ON at both ends. [0]

            """.ReplaceLineEndings("\n"), shown);
    }

    /// <summary>What a question shows must be the end of a long name, because that is what counts.</summary>
    [Fact]
    public void Addresses_are_shortened_so_that_nobody_is_fooled()
    {
        string shown = BrowseSystem.Run(BrowseSystem.Unit("""
            #include <stdio.h>
            #include "page.h"
            int main(void) {
                static const char *all[] = { "http://a.org/", "https://a.org:81/x?y", "C:\\T\\X.HTM",
                    "https://www.bank.example.login.account.secure.0123456789.0123456789.evil.example/very/long",
                    "http://a.org/0123456789/0123456789/0123456789/0123456789/0123456789/0123456789/0123456789" };
                char to[81];
                for (int i = 0; i < 5; i++) {
                    printf("%s ", url_place(to, all[i]));
                    printf("%s\n", url_short(to, all[i], 60));
                }
                return 0;
            }
            """, "url.c", "entity.c"));
        Assert.Equal("""
            a.org http://a.org/
            a.org:81 https://a.org:81/x?y
            this computer C:\T\X.HTM
            …in.account.secure.0123456789.0123456789.evil.example https://…ecure.0123456789.0123456789.evil.example/very/long
            a.org http://a.org/0123456789/0123456789/0123456789/0123456789/01…

            """.ReplaceLineEndings("\n"), shown);
    }
}
