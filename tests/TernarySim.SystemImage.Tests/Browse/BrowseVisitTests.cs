using TernarySim.Storage;
using TernarySim.Toolchain.Asm;

namespace TernarySim.SystemImage.Tests.Browse;

/// <summary>visit.c: links, forms, back and forward, bookmarks and saving, with a user who is a list of commands.</summary>
public sealed class BrowseVisitTests
{
    /// <summary>go url, spot n, back, on, again, type n text, choose n option, save name, target n name, mark, marks, source,
    /// find text. "yes 010" says what the next questions are answered with: the number of the button.</summary>
    private const string Client = """
        #include <stdio.h>
        #include <string.h>
        #include <stdlib.h>
        #include <dos.h>
        #include "page.h"
        static char line[2300];
        static char answers[40];
        static char name[100];
        static int option;
        int ui_stop(void) { return 0; }
        void ui_early(void) {
            if (chosen >= page.spot_count) printf("chosen %d of %d while there are few lines\n", chosen, page.spot_count);
        }
        void ui_wait(const char *what, int bytes, int all) { }
        int ui_ask(const char *title, const char *text, const char *buttons) {
            int answer = answers[0] ? answers[0] - '0' : 0;
            if (answers[0]) memmove(answers, answers + 1, strlen(answers));
            printf("{%s: ", title);
            for (; *text; text++) printf("%c", *text == '\n' ? '/' : *text);
            printf(" %s %d}\n", buttons, answer);
            return answer;
        }
        int ui_name(char *path, const char *title) {
            printf("{%s as %s}\n", title, path);
            if (name[0] == 0) return 0;
            if (name[0] != '=') strcpy(path, name); else { char own[100]; strcpy(own, path); sprintf(path, "C:\\T\\%s", own); }
            return 1;
        }
        int ui_choose(int spot) { spot_choose(&page, spot, option); return 1; }
        static void show(int result) {
            printf("%d %s#%s [%s] top %d%s%s%s\n", result, now.url, now.part, page.title, top, say[0] ? " (" : "", say, say[0] ? ")" : "");
            for (int i = 0; i < page.count && i < 12; i++) {
                int width = 0;
                int spot = 0;
                printf("|");
                for (int k = page.lines[i].start; k < page_end(&page, i); k++) {
                    int c = page.text[k];
                    if (IS_SPOT(c)) { spot = SPOT_OF(c); width = page.spots[spot].width; if (width == 0) printf("%d:", spot); }
                    else if (c >= 0 && width) { printf("%c", spot_letter(&page, spot, page.spots[spot].width - width, 0)); width--; }
                    else if (c >= 0) printf("%c", c);
                }
                printf("\n");
            }
        }
        int main(int argc, char **argv) {
            static char bytes[2];
            struct meminfo m;
            int before, col = -1;
            FILE *f = fopen("C:\\T\\ASK.TXT", "r");
            dos_meminfo(&m);
            before = m.free;
            page_width = 60;
            while (fgets(line, sizeof(line), f)) {
                char *what = strchr(line, ' ');
                int n = 0, result = 1;
                line[strcspn(line, "\n")] = 0;
                if (what) { *what++ = 0; n = atoi(what); } else what = "";
                printf("> %s %s\n", line, what);
                if (!strcmp(line, "yes")) { strcpy(answers, what); continue; }
                else if (!strcmp(line, "go")) result = visit_typed(what);
                else if (!strcmp(line, "spot")) result = visit_spot(n);
                else if (!strcmp(line, "back")) result = visit_back(-1);
                else if (!strcmp(line, "on")) result = visit_back(1);
                else if (!strcmp(line, "again")) result = visit_again();
                else if (!strcmp(line, "type")) { spot_set(&page, n, strchr(what, ' ') + 1); continue; }
                else if (!strcmp(line, "choose")) { option = atoi(strchr(what, ' ')); visit_spot(n); continue; }
                else if (!strcmp(line, "save")) { strcpy(name, what); result = visit_save_page(); printf("%d %s\n", result, say); continue; }
                else if (!strcmp(line, "target")) { strcpy(name, strchr(what, ' ') + 1); result = visit_save_target(n); printf("%d %s\n", result, say); continue; }
                else if (!strcmp(line, "mark")) { result = visit_mark(); printf("%d %s\n", result, say); continue; }
                else if (!strcmp(line, "marks")) result = visit_marks();
                else if (!strcmp(line, "source")) visit_source();
                else if (!strcmp(line, "dots")) { page.pictures = PICTURES_DOTS; continue; }
                else if (!strcmp(line, "url")) { strcpy(now.url, what); continue; }
                else if (!strcmp(line, "pictures")) { say[0] = 0; result = visit_pictures(n); printf("%d %s\n", result, say); continue; }
                else if (!strcmp(line, "picture")) { say[0] = 0; result = visit_spot(n); printf("%d %s\n", result, say); continue; }
                else if (!strcmp(line, "top")) { top = n; continue; }
                else if (!strcmp(line, "width")) { visit_layout(n); printf("chosen %d\n", chosen); continue; }
                else if (!strcmp(line, "early")) { page_early = n; continue; }
                else if (!strcmp(line, "keys")) { chosen = n; continue; }
                show(result);
            }
            fclose(f);
            visit_end();
            dos_meminfo(&m);
            /* malloc() keeps a block or two for later */
            if (before - m.free > 6000) printf("lost %d\n", before - m.free);
            return 0;
        }
        """;

    private const string Site = "http://127.0.0.1:8000";

    private static readonly Lazy<AssemblyOutput> Program = new(() => BrowseSystem.Unit(Client, "visit.c", "http.c", "url.c", "entity.c", "html.c"));

    private static (string Shown, string[] Asked, TfsVolume Disk) Do(string commands, (string Path, string Text)[] files, params string[] answers)
    {
        (string shown, string asked, TfsVolume disk) = BrowseHttpTests.Talk(Program.Value, commands, true, files, answers.Length > 0 ? answers : [Page("")]);
        return (shown.Replace("\n|", "\n  |"), [.. asked.Split("\n==\n").SkipLast(1)], disk);
    }

    private static string Page(string html)
    {
        return BrowseHttpTests.Answer("HTTP/1.1 200 OK\nContent-Type: text/html", html);
    }

    private static string Lines(string text)
    {
        return text.ReplaceLineEndings("\n");
    }

    [Fact]
    public void Pictures_ask_only_whom_they_may_ask()
    {
        string page = Page($"<img src=one.gif width=60 height=28><img src=http://127.0.0.2:8000/two.gif alt=two><img src='C:\\T\\X.BMP' alt=mine><img src=spy.gif width=1 height=1><img src={Site}/one.gif alt=again>");
        string none = BrowseHttpTests.Answer("HTTP/1.1 404 Not Found\nContent-Type: text/html", "no");
        (string shown, string[] asked, _) = Do($"""
            dots
            go 127.0.0.1:8000/a
            pictures 1
            pictures 1
            picture 2
            picture 0
            go https://127.0.0.1:8000/a
            """, [], page, BrowseHttpTests.Answer("HTTP/1.1 302 Found\nLocation: http://127.0.0.2:8000/x.gif", ""), none);
        Assert.Equal(["GET /a HTTP/1.1", "GET /one.gif HTTP/1.1", "GET /one.gif HTTP/1.1"], asked.Select(a => a.Split('\n')[0].Trim()));
        Assert.DoesNotContain("spy", shown);
        Assert.Contains("> pictures 1\n0 http://127.0.0.1:8000/one.gif cannot be shown: It leads on to another place: ", shown);
        Assert.Contains("> picture 2\n{", shown);
        Assert.Contains("> picture 0\n0 http://127.0.0.1:8000/one.gif cannot be shown: the server says 404 Not Found", shown);
        Assert.Contains("The page does not come: This version of BROWSE reads http only, not https.", shown);
    }

    [Fact]
    public void Back_and_forward_and_places_on_a_page()
    {
        (string shown, string[] asked, _) = Do($"""
            go 127.0.0.1:8000/a
            spot 1
            top 0
            spot 0
            back
            back
            back
            on
            on
            again
            """, [],
            Page("<title>A</title><a href=b>b</a><br><a href='#here'>down</a><br>x<br>y<br><h2 id=here>Here"),
            Page("<title>B</title>second"),
            Page("<title>B</title>once more"));
        Assert.Equal(Lines($"""
            > go 127.0.0.1:8000/a
            1 {Site}/a# [A] top 0
              |0:b
              |1:down
              |x
              |y
              |
              |Here
            > spot 1
            1 {Site}/a#here [A] top 5
              |0:b
              |1:down
              |x
              |y
              |
              |Here
            > top 0
            > spot 0
            1 {Site}/b# [B] top 0
              |second
            > back 
            1 {Site}/a#here [A] top 0
              |0:b
              |1:down
              |x
              |y
              |
              |Here
            > back 
            1 {Site}/a# [A] top 0
              |0:b
              |1:down
              |x
              |y
              |
              |Here
            > back 
            0 {Site}/a# [A] top 0
              |0:b
              |1:down
              |x
              |y
              |
              |Here
            > on 
            1 {Site}/a#here [A] top 0
              |0:b
              |1:down
              |x
              |y
              |
              |Here
            > on 
            1 {Site}/b# [B] top 0
              |second
            > again 
            1 {Site}/b# [B] top 0
              |once more

            """), shown);
        Assert.Equal(3, asked.Length);           // going back asks nobody
    }

    [Fact]
    public void Forms_send_what_was_typed()
    {
        const string Form = """
            <form action=/find><input name=q value=old size=8><input type=hidden name=h value="1&amp;2">
            <input type=checkbox name=c checked><input type=checkbox name=d><input type=radio name=r value=1 checked>
            <input type=radio name=r value=2><select name=s><option>one<option value=zwei>two</select>
            <input name=off value=x disabled><input type=submit name=go value=Go><input type=submit value=Other></form>
            """;
        (string shown, string[] asked, _) = Do($"""
            go {Site}/form?old=1
            type 0 a b&c=ü€
            spot 3
            spot 5
            choose 6 1
            spot 8
            back
            spot 9
            go {Site}/post
            type 0 secret
            yes 1
            spot 1
            yes 0
            spot 1
            yes 1
            again
            """, [],
            Page(Form), Page("found"), Page("found"),
            Page("<form method=POST><input type=password name=p><button name=b value=x>Send it</button></form>"), Page("thanks"));
        Assert.StartsWith("GET /find?q=a+b%26c%3D%C3%BC%E2%82%AC&h=1%262&c=on&d=on&r=2&s=zwei&go=Go HTTP/1.1\n", asked[1]);
        Assert.StartsWith("GET /find?q=old&h=1%262&c=on&r=1&s=one HTTP/1.1\n", asked[2]);
        Assert.StartsWith("POST /post HTTP/1.1\n", asked[4]);
        Assert.EndsWith("\n\np=secret&b=x", asked[4]);
        Assert.Equal(5, asked.Length);
        Assert.Contains("|0:[a b&c=ü€", shown.Replace("|[", "|0:["));
        Assert.Contains("{Not encrypted: The form goes to/127.0.0.1:8000/It has a password in it and is not encrypted:/everybody on the way can read it./Send it? &Send|&Do not send 1}", shown);
        Assert.Contains("{Send again: This page is the answer to a form./Send the form once more? &Send|&Cancel 1}", shown);
        Assert.DoesNotContain("lost", shown);
    }

    /// <summary>The first lines of a long page are shown while the others are laid out: there are few links then.</summary>
    [Fact]
    public void The_chosen_link_is_there_after_a_new_layout()
    {
        string page = "<p>" + string.Concat(Enumerable.Range(0, 200).Select((int i) => $"<a href=x{i}>link{i}</a> "));
        (string shown, _, _) = Do("""
            early 32
            go C:\T\P.HTM
            keys 190
            width 30
            go C:\T\P.HTM
            keys 190
            width 40
            """, [(@"C:\T\P.HTM", page)]);       // 60 letters wide it has fewer than 32 lines, so nothing was drawn early yet
        Assert.DoesNotContain("while there are few lines", shown);
        Assert.Equal(2, shown.Split("\nchosen 190\n").Length - 1);
    }

    private const string Secret = "<form method=POST><input type=password name=p><button name=b value=x>Send it</button></form>";
    private const string Elsewhere = "http://localhost:8000";      // the same server under another name is another place

    private static string Moved(int code, string to)
    {
        return BrowseHttpTests.Answer($"HTTP/1.1 {code} Moved\nLocation: {to}\nContent-Length: 0");
    }

    /// <summary>After 302 the page is the answer to a GET. What the form has sent is not kept, and goes to nobody again.</summary>
    [Fact]
    public void A_form_that_was_led_on_to_a_page_is_not_sent_again()
    {
        (string shown, string[] asked, _) = Do($"""
            go {Site}/post
            type 0 secret
            spot 1
            again
            """, [], Page(Secret), Moved(302, Elsewhere + "/done"), Page("done"), Page("done again"));
        Assert.Equal(["GET /post", "POST /post", "GET /done", "GET /done"], asked.Select((string a) => a.Split(" HTTP/")[0]));
        Assert.EndsWith("p=secret&b=x", asked[1]);
        Assert.Single(asked, (string a) => a.Contains("secret"));
        Assert.DoesNotContain("Send again", shown);
        Assert.Contains("|done again", shown);
    }

    /// <summary>307 and 308 send the form on. The user agrees before, and again before each repetition.</summary>
    [Theory]
    [InlineData(307)]
    [InlineData(308)]
    public void A_form_that_was_sent_on_is_asked_about_each_time(int code)
    {
        (string shown, string[] asked, _) = Do($"""
            go {Site}/post
            type 0 secret
            yes 01
            spot 1
            spot 1
            yes 01
            again
            go {Site}/next
            again
            """, [], Page(Secret), Moved(code, Elsewhere + "/keep"), Moved(code, Elsewhere + "/keep"), Page("thanks"), Page("next"), Page("next again"));
        Assert.Contains("{Another place: The server wants the form to be sent to somebody else:/localhost:8000/Send it there? &Send|&Do not send 1}", shown);
        Assert.Equal(["GET /post", "POST /post", "POST /post", "POST /keep", "GET /next", "GET /next"], asked.Select((string a) => a.Split(" HTTP/")[0]));
        string repeated = shown[shown.IndexOf("> again", StringComparison.Ordinal)..];
        Assert.StartsWith("> again \n{Send again: This page is the answer to a form./Send the form once more? &Send|&Cancel 0}\n"
            + "{Another place: The form goes to another place:/localhost:8000/It has a password in it and is not encrypted:/", repeated);
    }

    /// <summary>A form that is sent again is led on to another place this time. From then on that is the place.</summary>
    [Fact]
    public void What_is_kept_follows_the_last_answer()
    {
        (string shown, string[] asked, _) = Do($"""
            go {Site}/post
            type 0 secret
            spot 1
            again
            go {Site}/next
            back
            again
            """, [], Page(Secret), Page("thanks"), Moved(303, Elsewhere + "/done"), Page("done"), Page("next"), Page("done again"));
        Assert.Equal(["GET /post", "POST /post", "POST /post", "GET /done", "GET /next", "GET /done"], asked.Select((string a) => a.Split(" HTTP/")[0]));
        Assert.Contains($"> back \n1 {Elsewhere}/done# [] top 0\n", shown);
    }

    /// <summary>What a page of the network must not do, and what the user has to see before.</summary>
    [Fact]
    public void Pages_of_strangers_are_held_back()
    {
        (string shown, string[] asked, TfsVolume disk) = Do($"""
            go {Site}/
            spot 0
            spot 1
            spot 2
            spot 3
            spot 4
            spot 5
            yes 1
            spot 7
            spot 8
            """, [(@"C:\T\SECRET.TXT", "secret")],
            Page("""
                <base href="file:///C:/T/"><a href="file:///C:/T/SECRET.TXT">1</a><a href="c:\t\secret.txt">2</a><a href="javascript:alert(1)">3</a>
                <a href="mailto:x@example.org">4</a><a href="\\c:\t\secret.txt">5</a>
                <form action="file:///C:/T/X.BAT" method=post><input type=submit></form>
                <form action="http://elsewhere.example/x" method=post><input name=a><input type=submit></form>
                <meta http-equiv=refresh content="0; url=file:///C:/COMMAND.EXE">
                """));
        string[] questions = [.. shown.Split('\n').Where((string line) => line.StartsWith('{'))];
        Assert.Equal(
        [
            "{Not allowed: This leads to a file of this computer./A page of the network may not do that. &OK 0}",
            "{Not allowed: This leads to a file of this computer./A page of the network may not do that. &OK 0}",
            "{Problem: BROWSE cannot go to/javascript:alert(1)/It knows http and files. &OK 0}",
            "{Problem: BROWSE cannot go to/mailto:x@example.org/It knows http and files. &OK 0}",
            "{The page does not come: c cannot be reached: no cable leads there, or IPCONFIG /SERIAL is not ON at both ends. &OK 0}",
            "{Not allowed: This leads to a file of this computer./A page of the network may not do that. &OK 0}",
            "{Another place: The form goes to another place:/elsewhere.example/Send it? &Send|&Do not send 1}",
            "{Not allowed: This leads to a file of this computer./A page of the network may not do that. &OK 0}",
        ], questions);
        Assert.Single(asked);
        Assert.False(disk.Exists(@"C:\T\X.BAT"));
    }

    [Fact]
    public void Saving_and_bookmarks()
    {
        (string shown, string[] asked, TfsVolume disk) = Do($"""
            go {Site}/dir/A%20long-name.with.dots.php?x=1
            save =
            save 
            target 0 =
            target 1 =
            target 2 =
            target 3 =
            mark
            mark
            marks
            mark
            go {Site}/file.zip
            yes 1
            go {Site}/file.zip
            """, [],
            Page("<title>T &lt;&amp;\"</title><a href=../data.bin?y>1</a><a href=/text.txt>2</a><a href=/gone>3</a><a href=/con.htm>4</a>caf\u00c3\u00a9"),
            BrowseHttpTests.Answer("HTTP/1.1 200 OK\nContent-Type: application/x-data\nContent-Length: 4", "\u0000\u0001\u00ff\u00c3"),
            BrowseHttpTests.Answer("HTTP/1.1 200 OK\nContent-Type: text/plain; charset=utf-8", "\u00c3\u00a9t\u00c3\u00a9\n"),
            BrowseHttpTests.Answer("HTTP/1.1 404 Not Found\nContent-Type: text/plain", "no"),
            BrowseHttpTests.Answer("HTTP/1.1 200 OK\nContent-Length: 10\nContent-Type: application/x-data", "short"),
            BrowseHttpTests.Answer("HTTP/1.1 200 OK\nContent-Type: application/zip\nContent-Length: 3", "PK\u0003"),
            BrowseHttpTests.Answer("HTTP/1.1 200 OK\nContent-Type: application/zip", "PK\u0003"));
        Assert.Contains("{Save the page as A20LONG-NAM.HTM}\n1 C:\\T\\A20LONG-NAM.HTM is written: ", shown);
        Assert.Contains("{Save the page as A20LONG-NAM.HTM}\n0 \n", shown);
        Assert.StartsWith($"<base href=\"{Site}/dir/A%20long-name.with.dots.php?x=1\">\n<title>T", disk.ReadText(@"C:\T\A20LONG-NAM.HTM"));
        Assert.EndsWith("café", disk.ReadText(@"C:\T\A20LONG-NAM.HTM"));
        Assert.Contains("{Save what the link leads to as DATA.BIN}\n1 C:\\T\\DATA.BIN is written: 4 characters.\n", shown);
        Assert.Equal("\u0000\u0001\u00ff\u00c3", disk.ReadText(@"C:\T\DATA.BIN"));
        Assert.Equal("été\n", disk.ReadText(@"C:\T\TEXT.TXT"));
        Assert.Contains("{Save what the link leads to as GONE}\n{The file does not come: The server says: 404 Not Found/Nothing is written. &OK 0}", shown);
        Assert.False(disk.Exists(@"C:\T\GONE"));
        Assert.Contains("{Save what the link leads to as PAGE.HTM}\n{Problem: C:\\T\\PAGE.HTM/is not written: the connection has broken off. &OK 0}", shown);
        Assert.False(disk.Exists(@"C:\T\PAGE.HTM"));
        Assert.Contains("1 The bookmark is in C:\\BOOKMARK.HTM.\n> mark \n1 This bookmark is there already.\n", shown);
        Assert.EndsWith($"<ul>\n<li><a href=\"{Site}/dir/A%20long-name.with.dots.php?x=1\">T &lt;&amp;&quot;</a>\n", disk.ReadText(@"C:\BOOKMARK.HTM"));
        Assert.Contains("  |  • 0:T <&\"\n", shown);
        Assert.Contains("{Not a page: What 127.0.0.1:8000 has sent is no page./It is application/zip with 3 bytes./Save it in a file? &Save|&Cancel 0}\n{Save as FILE.ZIP}\n", shown);
        Assert.Equal("PK\u0003", disk.ReadText(@"C:\T\FILE.ZIP"));
        Assert.Equal(7, asked.Length);
        Assert.DoesNotContain("lost", shown);
    }

    [Fact]
    public void Files_of_this_computer_and_things_that_are_no_pages()
    {
        (string shown, _, _) = Do($"""
            go c:\t\a.htm
            spot 0
            back
            source
            source
            spot 1
            go c:\t\none.htm
            go c:\t
            go c:\bin\mem.exe
            go {Site}/gone
            go {Site}/none
            go {Site}/unknown
            go {Site}/binary
            """, [(@"C:\T\A.HTM", "<title>A</title><a href='b%20.txt'>b</a> <a href=#x>x</a>\ncaf\u00c3\u00a9 \u20ac"), (@"C:\T\B.TXT", "caf\u00c3\u00a9 <b>")],
            BrowseHttpTests.Answer("HTTP/1.1 404 Not Found\nContent-Type: text/html", "<h1>Gone"),
            BrowseHttpTests.Answer("HTTP/1.1 500 Broken"),
            BrowseHttpTests.Answer("HTTP/1.1 200 OK", "\n<p>a<p>b"),
            BrowseHttpTests.Answer("HTTP/1.1 200 OK", "a\u0000b"));
        Assert.StartsWith(Lines("""
            > go c:\t\a.htm
            1 C:\t\a.htm# [A] top 0
              |0:b 1:x cafÃ© €
            > spot 0
            """), shown);
        Assert.Contains("> source \n1 C:\\t\\a.htm# [] top 0\n  |<title>A</title><a href='b%20.txt'>b</a> <a href=#x>x</a>\n  |cafÃ© €\n> source \n1 C:\\t\\a.htm# [A] top 0\n  |0:b", shown);
        Assert.Contains("(The page has no place with the name x.)", shown);
        Assert.Contains("{Problem: C:\\t\\none.htm/cannot be shown: ", shown);
        Assert.Contains("{Problem: This is a directory and not a page. &OK 0}", shown);
        Assert.Contains("{Problem: This file is not a page and not a text. &OK 0}", shown);
        Assert.Contains($"1 {Site}/gone# [] top 0 (The server says: 404 Not Found)\n  |Gone\n", shown);
        Assert.Contains($"1 {Site}/none# [] top 0 (The server says: 500 Broken)\n>", shown);
        Assert.Contains($"1 {Site}/unknown# [] top 0\n  |a\n  |\n  |b\n>", shown);
        Assert.Contains("{Problem: The server does not say what this is, and it is no page and no text. &OK 0}", shown);
        Assert.DoesNotContain("lost", shown);
    }

    [Fact]
    public void A_page_without_an_end_is_cut_and_says_so()
    {
        string many = string.Concat(Enumerable.Repeat("<p>and so on ", 25_000));
        (string shown, _, _) = Do($"""
            go {Site}/long
            back
            go {Site}/short
            back
            """, [], Page(many), Page("short"), Page("now short"));
        Assert.Contains($"1 {Site}/long# [] top 0\n  |and so on\n", shown);
        Assert.Contains("|short\n", shown);
        Assert.Contains("|now short\n", shown);  // too large to be kept
        Assert.DoesNotContain("lost", shown);
    }

    [Fact]
    public void Nothing_is_lost_when_it_goes_on_for_long()
    {
        string round = """
            go c:\t\a.htm
            type 0 abc
            spot 1
            choose 2 1
            spot 3
            save C:\T\SAVED.HTM
            source
            again
            spot 4
            back
            go c:\t\none.htm
            marks
            mark

            """;
        (string shown, _, _) = Do(string.Concat(Enumerable.Repeat(round, 36)), [(@"C:\T\A.HTM", "<title>A</title><form><input name=a><input type=checkbox><select><option>1<option>2</select><input type=reset></form><a href=a.htm>a</a><table><tr><td>1<td>2</table>")]);
        Assert.Contains("[Bookmarks]", shown);
        Assert.DoesNotContain("lost", shown);
    }

    /// <summary>In a narrow window the cell has more lines than there is room for, and its link is not there: all spots behind it
    /// have other numbers then.</summary>
    [Fact]
    public void The_chosen_field_stays_chosen_when_the_numbers_change()
    {
        string cell = string.Concat(Enumerable.Repeat("aaaa ", 500).Concat(Enumerable.Repeat("b<br>", 800)));
        string html = $"<table><tr><td>{cell}<a href=x.htm>lost</a><td>c</table><input name=first><a href=y.htm>second</a>";
        (string shown, _, _) = Do("go C:\\T\\P.HTM\nwidth 100\nkeys 1\nwidth 10\nwidth 100\nkeys 0\nwidth 10\n", [(@"C:\T\P.HTM", html)]);
        string[] chosen = [.. shown.Split('\n').Where((string line) => line.StartsWith("chosen", StringComparison.Ordinal))];
        Assert.Equal(["chosen -1", "chosen 0", "chosen 1", "chosen -1"], chosen);
    }
}
