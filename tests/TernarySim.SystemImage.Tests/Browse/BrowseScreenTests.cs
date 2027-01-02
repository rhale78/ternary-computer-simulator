using TernarySim.Core;
using TernarySim.Storage;
using TernarySim.SystemImage.Tests.Desk;
using TernarySim.SystemImage.Tests.Edit;
using TernarySim.SystemImage.Tests.Shell;
using Xunit.Abstractions;

namespace TernarySim.SystemImage.Tests.Browse;

/// <summary>BROWSE as somebody sees it who sits in front of the screen.</summary>
public sealed class BrowseScreenTests(ITestOutputHelper output)
{
    private const int Tab = 9, Enter = 13, Esc = 27, PageDown = 34, End = 35, Home = 36, Down = 40, Backspace = 8, F1 = 96, F3 = 98, F10 = 105;

    private const string Page = """
        <title>A page</title><h1>Heading</h1><p>Go to <a href="b.htm?x&amp;y">the other</a> page, or <a href="mailto:x">write</a>.
        <form action="http://127.0.0.1:9/find"><input name=q size=10> <input type=checkbox name=c> <select name=s><option>red<option>green<option>blue</select>
        <input type=submit value=Find></form>
        """;

    private static void Click(EditSystem system, int col, int row)
    {
        system.Session.Computer.Mouse.Update(col, row, 0, 0, 1);
        system.Settle();
        system.Session.Computer.Mouse.Update(col, row, 0, 0, 0);
        system.Settle();
    }

    [Fact]
    public void Without_an_address_the_start_page_comes()
    {
        EditSystem browse = BrowseSystem.Start("");
        Assert.Contains("File   Go   View   Help", browse.Rows[0]);
        Assert.Contains(@"C:\HELP\BROWSE.HTM", browse.Rows[1]);
        Assert.Contains(" BROWSE ", browse.Rows[2]);
        Assert.Contains("BROWSE, a browser for TernDOS", browse.Screen);
        Assert.Contains("Nothing has been fetched", browse.Screen);
        Assert.Contains("F1 Help  Tab Links", browse.Rows[24]);
        browse.Press(F1);
        browse.Expect("This version reads http only, not https");
        browse.Press(Esc);
        browse.Expect("a browser for TernDOS");
        browse.Press('X', alt: true);
        browse.Expect(@"C:\>");
        Assert.DoesNotContain("BROWSE", browse.Screen);
    }

    [Fact]
    public void Links_with_keys_and_mouse()
    {
        EditSystem browse = BrowseSystem.Start(@"C:\T\A.HTM", (@"C:\T\A.HTM", Page), (@"C:\T\B.HTM", "<title>Other</title>second page"));
        Assert.Contains(" A page ", browse.Rows[2]);
        Assert.StartsWith(" Heading", browse.Rows[3]);
        Assert.StartsWith(" Go to the other page, or write.", browse.Rows[5]);
        browse.Press(Tab);
        Assert.Contains(@"C:\T\b.htm", browse.Rows[24]);
        browse.Press(Enter);
        Assert.StartsWith(" second page", browse.Rows[3]);
        browse.Press(Backspace);
        Assert.StartsWith(" Heading", browse.Rows[3]);
        browse.Press(39, alt: true);
        Assert.StartsWith(" second page", browse.Rows[3]);
        Click(browse, 1, 1);
        Assert.StartsWith(" Heading", browse.Rows[3]);
        Click(browse, 9, 5);
        Assert.StartsWith(" second page", browse.Rows[3]);
        browse.Press(Backspace);
        Click(browse, 27, 5);
        browse.Expect("BROWSE cannot go to");
        Assert.Contains("mailto:x", browse.Screen);
        browse.Press(Esc);
        Assert.DoesNotContain("cannot go to", browse.Screen);
    }

    [Fact]
    public void Fields_are_written_where_they_stand()
    {
        EditSystem browse = BrowseSystem.Start(@"C:\T\A.HTM", (@"C:\T\A.HTM", Page));
        Assert.StartsWith(" [          ] [ ] [red   ▼] [ Find ]", browse.Rows[6]);
        browse.Press(Tab).Press(Tab).Press(Tab);
        browse.Type("hello world");
        Assert.StartsWith(" [llo world ] [ ]", browse.Rows[6]);
        browse.Press(Home).Press(46).Type("J");
        Assert.StartsWith(" [Jello worl] [ ]", browse.Rows[6]);
        browse.Press(Tab).Press(32, ' ');
        Assert.StartsWith(" [Jello worl] [x] [red", browse.Rows[6]);
        browse.Press(Tab).Press(Enter);
        browse.Expect("Choose");
        browse.Press(Down).Press(Down).Press(Enter);
        Assert.StartsWith(" [Jello worl] [x] [blue  ▼] [ Find ]", browse.Rows[6]);
        browse.Press(Tab).Press(Enter);
        browse.Expect("The form goes to another place:");
        Assert.Contains("127.0.0.1:9", browse.Screen);
        browse.Press(Enter);
        browse.Expect("cannot be reached: nobody listens at that port.");
        browse.Press(Enter);
        Assert.StartsWith(" [Jello worl] [x] [blue  ▼] [ Find ]", browse.Rows[6]);
    }

    [Fact]
    public void Moving_and_finding()
    {
        string many = "<pre>" + string.Concat(Enumerable.Range(1, 100).Select((int n) => $"line {n}\n"));
        EditSystem browse = BrowseSystem.Start(@"C:\T\A.HTM", (@"C:\T\A.HTM", many));
        Assert.StartsWith(" line 1 ", browse.Rows[3]);
        Assert.StartsWith(" line 21 ", browse.Rows[23]);
        Assert.EndsWith("  0%", browse.Rows[24].TrimEnd());
        browse.Press(Down);
        Assert.StartsWith(" line 2 ", browse.Rows[3]);
        Assert.StartsWith(" line 22 ", browse.Rows[23]);
        browse.Press(PageDown);
        Assert.StartsWith(" line 22 ", browse.Rows[3]);
        Assert.StartsWith(" line 42 ", browse.Rows[23]);
        browse.Press(End);
        Assert.StartsWith(" line 100 ", browse.Rows[23]);
        Assert.EndsWith("100%", browse.Rows[24].TrimEnd());
        browse.Press(Home).Press('F', ctrl: true).Type("LINE 5\n");
        Assert.StartsWith(" line 5 ", browse.Rows[7]);
        browse.Press(F3);
        Assert.Contains(browse.Rows, (string row) => row.StartsWith(" line 50 ", StringComparison.Ordinal));
        browse.Press(F3, shift: true);
        Assert.Contains(browse.Rows, (string row) => row.StartsWith(" line 5 ", StringComparison.Ordinal));
        browse.Press('F', ctrl: true).Type("nowhere\n");
        Assert.Contains("This text is not on the page.", browse.Rows[24]);
        Click(browse, 79, 23);
        Assert.DoesNotContain("not on the page", browse.Rows[24]);
    }

    [Fact]
    public void Addresses_bookmarks_and_saving()
    {
        EditSystem browse = BrowseSystem.Start(@"C:\T\A.HTM", (@"C:\T\A.HTM", Page), (@"C:\T\B.HTM", "<title>Other</title>second page"));
        browse.Press('D', ctrl: true);
        Assert.Contains(@"The bookmark is in C:\BOOKMARK.HTM.", browse.Rows[24]);
        browse.Press('L', ctrl: true).Type("C:\\T\\B.HTM\n");
        Assert.StartsWith(" second page", browse.Rows[3]);
        browse.Press('B', ctrl: true);
        Assert.Contains("• A page", browse.Screen);
        browse.Press(Backspace).Press('L', ctrl: true).Type("ftp://x/\n");
        browse.Expect("BROWSE cannot go to");
        browse.Press(Esc).Press('S', ctrl: true);
        browse.Expect("Save the page");
        browse.Type("C:\\T\\A.HTM\n");
        browse.Expect("exists already. Replace it?");
        browse.Press('N', 'n');
        browse.Expect("Save the page");
        browse.Type("C:\\T\\C.HTM\n");
        browse.Expect(@"C:\T\C.HTM is written");
        browse.Press('X', alt: true);
        TfsVolume disk = browse.CheckedVolume();
        Assert.Equal("<title>Other</title>second page", disk.ReadText(@"C:\T\C.HTM"));
        Assert.StartsWith("<title>A page", disk.ReadText(@"C:\T\A.HTM"));
    }

    /// <summary>The trit that makes a character blink on one side makes it lean on the other.</summary>
    [Fact]
    public void Emphasis_leans()
    {
        EditSystem browse = BrowseSystem.Start(@"C:\T\A.HTM", (@"C:\T\A.HTM", "<title>x</title>so <em>very</em> flat"));
        Assert.StartsWith(" so very flat", browse.Rows[3]);
        int[] leans = Enumerable.Range(1, 12).Select(col => TernarySim.Core.T3.GetTrit(browse.Session.Computer.Memory.ReadTryte(TernarySim.Machine.MemorySystem.VramCentre + HeadlessSession.TextPages + (2 * ((3 * 80) + col)) + 1), 7)).ToArray();
        // The blank behind the word still belongs to it.
        Assert.Equal([0, 0, 0, -1, -1, -1, -1, -1, 0, 0, 0, 0], leans);
    }

    [Fact]
    public void The_menu_and_the_HTML()
    {
        EditSystem browse = BrowseSystem.Start(@"C:\T\A.HTM", (@"C:\T\A.HTM", "<title>\u001b[2J\u0007x</title>\u001b[2Jbell\u0007<b>bold</b>"));
        Assert.Contains(" [2Jx ", browse.Rows[2]);
        Assert.StartsWith(" [2Jbellbold", browse.Rows[3]);
        browse.Press('V', alt: true);
        browse.Expect("Looks for a text on this page");
        browse.Press('H', 'h');
        Assert.Contains("HTML of the page", browse.Rows[2]);
        Assert.Contains("<b>bold</b>", browse.Rows[3]);
        browse.Press('U', ctrl: true);
        Assert.StartsWith(" [2Jbellbold", browse.Rows[3]);
        browse.Press(F10).Press(Enter);
        browse.Expect("Goes to an address of the network");
        browse.Press(Esc).Press('H', alt: true).Press('A', 'a');
        browse.Expect("Nothing else: no cookies");
    }

    /// <summary>The whole system: HTTPD shows a directory, and BROWSE reads it in the same machine.</summary>
    [Fact]
    public void Pages_of_HTTPD()
    {
        ShellSystem system = ShellSystem.Boot((TfsVolume volume) =>
        {
            volume.WriteText(@"C:\W\INDEX.HTM", "<title>Start</title><p>Gr\u00fc\u00dfe <a href=sub>sub</a>");
            volume.WriteText(@"C:\W\SUB\INDEX.HTM", "<p>below <a href=../notes.txt>notes</a> <a href=none.htm>none</a>");
            volume.WriteText(@"C:\W\NOTES.TXT", "a  b\n\u20ac 5 <b>");
        });
        system.Session.Type("httpd c:\\w &\n");
        system.Session.RunFor(20_000_000);
        system.Session.Type("browse 127.0.0.1\n");
        system.Expect("Gr\u00fc\u00dfe sub");
        system.Expect("F10 Menu");
        system.Session.Type("\t\n");
        system.Expect("below notes none");
        Assert.Contains("http://127.0.0.1/sub/", system.Screen);         // a redirect has added the slash
        system.Session.Type("\t\n");
        system.Expect(" a  b ");
        system.Expect("\u20ac 5 <b>");                                   // the row below, drawn a moment later
        system.Session.Press(Backspace);
        system.Expect("below notes none");
        system.Session.Type("\t\n");
        system.Expect("The server says: 404 Not Found");
    }

    [Fact]
    public void Esc_stops_a_server_that_goes_on_for_ever()
    {
        const string Server = """
            #include <stdio.h>
            #include <dos.h>
            #include <inet.h>
            static struct tcp t;
            int main(void) {
                static char b[1000];
                int listener = tcp_listen(80);
                while (tcp_accept(listener, &t, -1) == 1) {
                    tcp_read(&t, b, 1000);
                    if (b[5] == 's') { while (tcp_read(&t, b, 1000) > 0) { } }
                    tcp_puts(&t, "HTTP/1.1 200 OK\r\nContent-Type: text/html\r\n\r\n<p>first words");
                    while (tcp_puts(&t, "\n") > 0) tcp_wait(&t, 50);
                    tcp_abort(&t);
                }
                return 0;
            }
            """;
        ShellSystem system = ShellSystem.Boot((@"C:\T\S.EXE", Server));
        system.Session.Type("\\t\\s &\n");
        system.Session.RunFor(20_000_000);
        system.Session.Type("browse 127.0.0.1/drip\n");
        system.Expect("Loading from 127.0.0.1. Esc stops it");
        system.Session.RunFor(20_000_000);
        system.Session.Press(Esc);
        system.Expect("You have stopped it here: the rest is missing.", 5_000_000);
        Assert.Contains("first words", system.Screen);
        system.Session.Press('L', ctrl: true);
        system.Session.Type("127.0.0.1/silent\n");
        system.Expect("Waiting for the answer. Esc stops it");
        system.Session.RunFor(10_000_000);
        system.Session.Press(Esc);
        system.Expect("Stopped.", 5_000_000);
        Assert.Contains("first words", system.Screen);
    }

    [Fact]
    public void Scrolling_is_quick()
    {
        EditSystem browse = BrowseSystem.Start(@"C:\T\A.HTM", (@"C:\T\A.HTM", BrowseSpeedTests.OrdinaryPage()));
        Assert.Contains("An ordinary page", browse.Rows[2]);
        long longest = 0;
        for (int i = 0; i < 10; i++)
        {
            string percent = browse.Rows[24];
            long before = browse.Session.Computer.Cpu.Cycles;
            browse.Session.Press(PageDown);
            while (browse.Rows[24] == percent || !browse.Rows[24].TrimEnd().EndsWith('%'))
            {
                browse.Session.RunFor(5000);
            }
            longest = Math.Max(longest, (browse.Session.Computer.Cpu.Cycles - before) / 5000);
            browse.Settle();
        }
        output.WriteLine($"{longest} ms for a screen");
        Assert.InRange(longest, 1, 100);
    }

    // --- windows of DESK ---

    private static void Resize(DeskSystem desk, int cols, int rows)
    {
        (int left, int top, int right, int bottom) = Frame(desk);
        desk.Drag(right, bottom, left + cols + 1, top + rows + 1);
        desk.Settle(1500);
        (left, top, right, bottom) = Frame(desk);
        Assert.Equal((cols, rows), (right - left - 1, bottom - top - 1));
    }

    /// <summary>The frame of the only window: its lower corners stand alone in their rows.</summary>
    internal static (int Left, int Top, int Right, int Bottom) Frame(DeskSystem desk)
    {
        string[] rows = desk.Rows;
        int bottom = Array.FindLastIndex(rows, (string r) => r.Contains('┘', StringComparison.Ordinal));
        int left = rows[bottom].IndexOf('└');
        int top = bottom;
        while (rows[top - 1].Length > left && rows[top - 1][left] == '│')
        {
            top--;
        }
        return (left, top - 1, rows[bottom].LastIndexOf('┘'), bottom);
    }

    /// <summary>Addresses are longer than such a window is wide, and links are many.</summary>
    [Theory]
    [InlineData(40, 12)]
    [InlineData(20, 6)]
    public void A_narrow_window_and_long_addresses(int cols, int rows)
    {
        string folder = @"C:\T\" + new string('D', 12) + "\\" + new string('E', 12) + "\\" + new string('F', 12) + "\\" + new string('G', 12);
        string links = string.Concat(Enumerable.Range(0, 60).Select((int i) => $"<p>line {i} <a href={new string('h', 90)}{i}.htm>link {i}</a>"));
        DeskSystem desk = DeskSystem.Start("desk", (folder + @"\A.HTM", "<title>" + new string('t', 90) + "</title><a href=B.HTM>on</a>"), (folder + @"\B.HTM", links));
        Resize(desk, cols, rows);
        desk.Type("cls\n");
        desk.Type($"browse {folder}\\A.HTM\n");
        desk.Settle(3000);
        for (int i = 0; i < 4; i++)
        {
            desk.Key(9);
            desk.Key(13);                                                    // to B
            desk.Expect("link 0");
            desk.Key(9);
            desk.Key(35);
            desk.Expect(rows < 12 ? "link 56" : "link 59");                  // like EDIT it draws at least 12 rows; the window cuts them
            desk.Key(Backspace);
            desk.Settle(500);
        }
        Resize(desk, cols + 25, rows + 3);
        desk.Key(9);
        desk.Key(13);
        desk.Expect("link 0");
        desk.Key(9);
        desk.Settle(500);
        Resize(desk, cols, rows);                                            // while a link is chosen
        desk.Expect("link 0");
        desk.Key('X', alt: true);
        desk.Settle(1500);
        desk.Type("cls\necho alive\n");
        desk.Expect("alive");
        Assert.DoesNotContain("BROWSE", desk.Shell.Session.Log, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>show.c alone, with a malloc() that looks whether somebody has written behind a block.</summary>
    [Fact]
    public void The_address_fits_into_its_memory_at_every_width()
    {
        const string Program = """
            #include <stdio.h>
            #include <stdlib.h>
            #include <string.h>
            #include "ui.h"
            #define BEHIND 200
            static int too_far;
            static void *guarded(int size) {
                char *m = malloc(size + 2 + BEHIND);
                *(int *)m = size;
                memset(m + 2 + size, 77, BEHIND);
                return m + 2;
            }
            static void release(void *block) {
                char *m = (char *)block - 2;
                int size = *(int *)m;
                for (int i = 0; i < BEHIND; i++) too_far += m[2 + size + i] != 77;
                free(m);
            }
            #define malloc guarded
            #define free release
            #include "show.c"
            #undef malloc
            #undef free
            struct page page;
            struct answer now;
            static struct spot spots[1];
            int top, chosen, field_at, field_first;
            char say[SAY_MOST];
            int attr[C_COUNT];
            int visit_can(int step) { return 0; }
            int visit_shows_source(void) { return 0; }
            int visit_target(int spot, char *url, char *part) { strcpy(url, now.url); return URL_HTTPS; }
            int chosen_kind(void) { return SPOT_LINK; }
            int is_field(int spot) { return 0; }
            void menu_bar(int open) { }
            int page_end(struct page *p, int line) { return 0; }
            int spot_letter(struct page *p, int spot, int place, int from) { return ' '; }
            int page_spot(const struct page *p, int code) { return -1; }
            int spot_long(struct page *p, int spot) { return 0; }
            int main(void) {
                static char result[4000];
                con_open();
                strcpy(now.url, "https://a-long-name.of-a-computer.in-some.example/");
                while (strlen(now.url) < 400) strcat(now.url, "and-on");
                page.spots = spots;
                page.spot_count = 1;
                for (int cols = 1; cols <= 200; cols++) {
                    int row_of_80 = cols > 80;
                    con.cols = cols;
                    con.rows = 25;
                    if (row_of_80) con.page = (int)malloc(80 * 26 * 2 + 400);
                    too_far = 0;
                    show_all();
                    if (too_far) sprintf(result + strlen(result), "%d ", cols);
                    if (row_of_80) { free((void *)con.page); }
                    dos_coninfo(&con);
                }
                con_close();
                printf("too far at: %s.\n", result);
                return 0;
            }
            """;
        Assert.EndsWith("too far at: .\n", BrowseSystem.Run(BrowseSystem.Unit(Program, "url.c")));
    }
}
