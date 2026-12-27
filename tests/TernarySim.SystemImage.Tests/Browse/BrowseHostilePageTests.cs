using System.Text;

namespace TernarySim.SystemImage.Tests.Browse;

/// <summary>
/// Pages made to do harm. Whatever they are, the layout ends in good time, stays inside its memory (the kernel looks at the
/// edges of all blocks when a program ends) and gives lines that can be shown.
/// </summary>
/// <remarks>With index checks and strict blocks: whatever is written or read outside of an array or a block stops the program.</remarks>
public sealed class BrowseHostilePageTests
{
    /// <summary>
    /// Fills a page with the first text, repeats the second one until the page has so many letters, and lays it out with two
    /// widths. What it prints are the flags, "bad" with a place when a line is not as it must be, and the seconds.
    /// </summary>
    private const string Judge = """
        #include <stdio.h>
        #include <stdlib.h>
        #include <string.h>
        #include <dos.h>
        #include "page.h"
        static struct page p;
        int ui_stop(void) { return 0; }
        void ui_early(void) { }
        static void judge(int width) {
            int lines = 0;
            for (int i = 0; i < p.count; i++) {
                int letters = 0;
                if (p.lines[i].start < 0 || page_end(&p, i) < p.lines[i].start || page_end(&p, i) > p.used) { printf("bad line %d ", i); return; }
                for (int k = p.lines[i].start; k < page_end(&p, i); k++) {
                    int c = p.text[k];
                    letters += c >= 0;
                    if (c >= 0 && (c < 32 || c >= 127 && c < 160)) { printf("bad letter %d ", c); return; }
                    if (IS_SPOT(c) && SPOT_OF(c) >= p.spot_count) { printf("bad spot "); return; }
                    if (c < 0 && c > -100 && STYLE_OF(c) >= S_STYLES) { printf("bad style "); return; }
                }
                if (letters > width) { printf("bad width %d in %d ", letters, i); return; }
            }
            for (int i = 0; i < p.spot_count; i++) {
                struct spot *s = &p.spots[i];
                if (s->line >= p.count || s->line >= 0 && (s->col < 0 || s->col >= width) || s->at < 0 || s->at >= p.size) { printf("bad place of spot %d ", i); return; }
            }
        }
        static void test(const char *name, const char *first, const char *again, int size) {
            int time = dos_millis();
            int length = strlen(first);
            int step = strlen(again);
            memset(&p, 0, sizeof(p));
            p.source = malloc(size + step + length + 1);
            if (!p.source) { printf("%s: no memory\n", name); return; }
            strcpy(p.source, first);
            while (length < size && step) { memcpy(p.source + length, again, step); length += step; }
            p.size = length;
            printf("%s: ", name);
            page_layout(&p, 77);
            judge(77);
            page_layout(&p, 20);
            judge(20);
            time = dos_millis() - time;
            printf("flags %d%s\n", p.flags, time > 60000 ? " too slow" : "");
            fprintf(stderr, "%s %d ms, %d lines, %d spots\n", name, time, p.count, p.spot_count);
            page_free(&p);
            free(p.source);
        }

        """;

    private static readonly (string Name, string First, string Again, int Size)[] Pages =
    [
        ("empty", "", "", 0),
        ("open tag", "<", "", 0),
        ("open tags", "", "<", 50_000),
        ("half a tag", "text<a href=\"x", "", 0),
        ("half an end", "text</", "", 0),
        ("half a comment", "text<!-", "", 0),
        ("comment without end", "text<!--", "x-->"[..2], 50_000),
        ("comments", "", "<!--->", 50_000),
        ("quote without end", "<a href='", "a b=\"", 50_000),
        ("entity", "", "&", 50_000),
        ("numbers", "", "&#99999999999999999999;&#0;&#7;&#x1b;&#-1;&#", 50_000),
        ("control characters", "", "\u0001\u0007\u0008\u001b[2J\u007f\u0085\u009b\r\u0000", 0),
        ("divs", "", "<div>", 100_000),
        ("lists", "", "<ul><li>", 100_000),
        ("lists with text", "", "<ol><li>x", 60_000),
        ("quotes", "", "<blockquote>x", 60_000),
        ("tables", "", "<table>", 100_000),
        ("tables with cells", "", "<table><tr><td>x", 100_000),
        ("cells", "<table><tr>", "<td>x", 60_000),
        ("rows", "<table>", "<tr><td>x<td>y", 60_000),
        ("spans", "<table><tr>", "<td colspan=9999 rowspan=99999999999>x<tr>", 60_000),
        ("long cell", "<table><tr><td>a<td>", "word ", 60_000),
        ("breaks", "", "<br>", 60_000),
        ("lines", "", "<hr>", 100_000),
        ("paragraphs", "", "<p>x", 150_000),
        ("links", "", "<a href=x>y</a> ", 150_000),
        ("anchors", "", "<a href=x>", 100_000),
        ("one word", "", "x", 100_000),
        ("one word in a list", "<ul><li><ul><li><ul><li><ul><li><ul><li>", "x", 50_000),
        ("styles", "", "<b>x</b><i>y</i><h1>", 60_000),
        ("one tag", "<a ", "x=1 ", 100_000),
        ("fields", "<form>", "<input size=99999999><input type=checkbox><select><option>", 60_000),
        ("options", "<select>", "<option>x", 60_000),
        ("buttons", "", "<button>", 60_000),
        ("areas", "", "<textarea cols=-5>", 60_000),
        ("scripts", "", "<script>", 60_000),
        ("titles", "", "<title>", 60_000),
        ("svg", "", "<svg><svg>", 60_000),
        ("pre", "<pre>", "\t", 60_000),
        ("pre lines", "<pre>", "\n", 60_000),
        ("frames", "", "<iframe src=x>", 60_000),
        ("onward", "", "<meta http-equiv=refresh content='1;url=x'>", 60_000),
        ("bases", "", "<base href=x>", 60_000),
        ("pictures", "", "<img alt='a b c'>", 60_000),
        ("wide letters", "", "\u4e2d", 30_000),
        ("ends", "", "</p></ul></table></b></pre></form></select></a>", 60_000),
    ];

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Nothing_makes_it_hang_or_write_where_it_must_not(int part)
    {
        (string Name, string First, string Again, int Size)[] mine = [.. Pages.Where(((string, string, string, int) _, int i) => i % 4 == part)];
        StringBuilder program = new(Judge + "int main(void) {\n");
        foreach ((string name, string first, string again, int size) in mine)
        {
            // a 0 in the middle would end the C string
            program.Append($"    test(\"{name}\", {BrowseSystem.C(first)}, {BrowseSystem.C(again.Replace("\0", ""))}, {(size == 0 && again.Length > 0 ? 5000 : size)});\n");
        }
        program.Append("    return 0;\n}\n");
        string shown = BrowseSystem.RunStrictly(BrowseSystem.CheckedUnit(program.ToString(), "html.c", "entity.c"), 60_000_000_000);
        Assert.DoesNotContain("bad", shown);
        Assert.DoesNotContain("too slow", shown);
        Assert.DoesNotContain("no memory", shown);
        Assert.Equal(mine.Select(((string Name, string, string, int) page) => page.Name), shown.TrimEnd('\n').Split('\n').Select((string line) => line[..line.IndexOf(':')]));
    }

    /// <summary>
    /// The name of a picture that is only blanks, with a size and without, with room for its spot and behind 3,000 links, when
    /// there is none. The stack is full of the codes of spots that do not exist. Printed is what stands between A and B: letters,
    /// and # for the code of a spot.
    /// </summary>
    [Fact]
    public void A_picture_with_a_name_of_blanks_adds_nothing_of_its_own()
    {
        string program = Judge + """
            static int soil(int code) {
                char all[4000];
                int sum = 0;
                for (int i = 0; i < 4000; i++) all[i] = code;
                for (int i = 0; i < 4000; i += 400) sum += all[i];
                return sum;
            }
            static void look(int dots, int full, const char *picture) {
                int length = 0;
                int on = 0;
                memset(&p, 0, sizeof(p));
                p.pictures = dots;
                p.source = malloc(60000);
                for (int i = 0; i < (full ? 3000 : 1); i++) length += sprintf(p.source + length, "<a href=x>y</a> ");
                length += sprintf(p.source + length, "<p>A%sB", picture);
                p.size = length;
                soil(-5000);
                page_layout(&p, 77);
                printf("%d %d %s: ", dots, full, picture);
                judge(77);
                for (int k = 0; k < p.used; k++) {
                    int c = p.text[k];
                    if (c == 'A') on = 1;
                    if (on) printf("%c", c >= 0 ? c : IS_SPOT(c) ? '#' : c == NO_SPOT ? '.' : '?');
                }
                printf("\n");
                page_free(&p);
                free(p.source);
            }
            int main(void) {
                static const char *pictures[] = { "<img src=x.gif width=60 height=28 alt='   '>", "<img src=x.gif width=60 height=28 alt=''>", "<img src=x.gif alt='   '>", "<img src=x.gif alt=''>" };
                for (int dots = 0; dots < 3; dots++) for (int full = 0; full < 2; full++) for (int i = 0; i < 4; i++) look(dots, full, pictures[i]);
                return 0;
            }
            """;
        string shown = BrowseSystem.RunStrictly(BrowseSystem.CheckedUnit(program, "html.c", "entity.c"), 30_000_000_000);
        string[] sized = ["<img src=x.gif width=60 height=28 alt='   '>", "<img src=x.gif width=60 height=28 alt=''>"];
        string[] plain = ["<img src=x.gif alt='   '>", "<img src=x.gif alt=''>"];
        List<string> expected = [];
        foreach (int dots in new[] { 0, 1, 2 })
        {
            foreach (int full in new[] { 0, 1 })
            {
                string note = dots == 2 && full == 1 ? "?[The page has more links than this computer can keep.]" : "";       // ? is a style
                expected.Add($"{dots} {full} {sized[0]}: " + (dots == 2 && full == 0 ? "A# # B" : "AB") + note);
                expected.Add($"{dots} {full} {sized[1]}: " + (dots < 2 ? "AB" : full == 0 ? "A#x.gif# B" : "A[x.gif]B") + note);
                expected.Add($"{dots} {full} {plain[0]}: AB{note}");
                expected.Add($"{dots} {full} {plain[1]}: " + (dots < 2 ? "AB" : full == 0 ? "A#[x.gif].B" : "A[x.gif]B") + note);
            }
        }
        Assert.True(string.Join('\n', expected) == shown.TrimEnd('\n'), shown);
    }

    /// <summary>
    /// Trytes below 0 are codes in a line. A page that has some, at every place that comes on the screen, must look as if they
    /// were not there. -101 is the code of the first spot, which exists; -5000 of one that does not.
    /// </summary>
    [Fact]
    public void A_page_cannot_write_codes_into_its_lines()
    {
        string page = "<title>t~t</title><p>w~ord ~x <b>~b</b><pre>p~q ~r</pre><a href='l~l'>k~k</a> &#-5000;&#-101;&#99999999;"
            + "<img src=x.gif alt='a~b~'><img src='n~n.gif'><img src=y.gif width=60 height=28 alt='~c~d'>"
            + "<table><tr><td>c~d<td>~e</table><ul><li>~i</ul><ol start='~3'><li>o</ol><iframe name='f~f' src='g~g'></iframe>"
            + "<form><input value='v~v'><input type=submit value='s~s'><input type=submit value='~'><button>~u</button><textarea>a~a</textarea><select><option>o~o</select></form>"
            + "<meta http-equiv=refresh content='1;url=z~z'>";
        string program = Judge + $$"""
            static const char html[] = {{BrowseSystem.C(page)}};
            static char *kept[2];
            static int lengths[2];
            static void lay(int code, int dots, int which) {
                char *to;
                int length = 0;
                memset(&p, 0, sizeof(p));
                p.pictures = dots;
                p.source = malloc(sizeof(html));
                for (const char *t = html; *t; t++) {
                    if (*t != '~') p.source[length++] = *t; else if (code) p.source[length++] = code;
                }
                p.source[length] = 0;
                p.size = length;
                page_layout(&p, 40);
                judge(40);
                to = kept[which] = malloc(p.used + 41 * p.spot_count + 100);
                length = 0;
                for (int k = 0; k < p.used; k++) if (p.text[k] != ' ') to[length++] = p.text[k];       /* a column may become wider */
                for (int i = 0; i < p.spot_count; i++) {
                    if (p.spots[i].width > 0) for (int k = 0; k < p.spots[i].width && k < 40; k++) {
                        int c = spot_letter(&p, i, k, 0);
                        if (c < ' ') printf("bad letter %d in field %d ", c, i);
                        to[length++] = c == '?' ? ' ' : c;     /* a field shows that something is there */
                    }
                }
                strcpy(to + length, p.title);
                length += strlen(p.title);
                lengths[which] = length;
                for (const char *t = p.title; *t; t++) if (*t < ' ') printf("bad title ");
                page_free(&p);
                free(p.source);
            }
            int main(void) {
                static const int codes[] = { -1, -99, -100, -101, -5000, -9841 };
                for (int dots = 0; dots < 3; dots++) {
                    lay(0, dots, 0);
                    for (int i = 0; i < 6; i++) {
                        int same = 0;
                        printf("%d %d: ", dots, codes[i]);
                        lay(codes[i], dots, 1);
                        while (same < lengths[0] && same < lengths[1] && kept[0][same] == kept[1][same]) same++;
                        if (same < lengths[0] || lengths[0] != lengths[1]) {
                            printf("other from %d on, %d and %d long: ", same, lengths[0], lengths[1]);
                            for (int k = same < 20 ? 0 : same - 20; k < same + 20 && k < lengths[1]; k++) printf(kept[1][k] < ' ' ? "{%d}" : "%c", kept[1][k]);
                        }
                        printf("\n");
                        free(kept[1]);
                    }
                    free(kept[0]);
                }
                return 0;
            }
            """;
        string shown = BrowseSystem.RunStrictly(BrowseSystem.CheckedUnit(program, "html.c", "entity.c"), 30_000_000_000);
        Assert.True(string.Join('\n', from dots in new[] { 0, 1, 2 } from code in new[] { -1, -99, -100, -101, -5000, -9841 } select $"{dots} {code}: ") == shown.TrimEnd('\n'), shown);
    }

    /// <summary>Letters by chance, made of what pages are made of. The numbers are always the same.</summary>
    [Fact]
    public void Torn_pages_do_no_harm()
    {
        string[] pieces = ["<", ">", "</", "\"", "'", "=", " ", "\n", "&", ";", "#", "table", "tr", "td", "<td>", "<tr>", "<table>", "</table>", "<a href=", "</a>", "<li>", "<ul>", "</ul>", "<pre>", "</pre>", "<select>", "<option>", "</select>", "<input ", "type=radio", "size=30", "colspan=3", "rowspan=2", "<!--", "-->", "<script", "</script>", "<textarea", "</textarea>", "word", "x", "&amp;", "&#128;", "<h1>", "<button>", "<form>", "</form>", "\u001b", "\u4e2d", "<br>", "<hr", "<img alt=", "<title>", "</title>"];
        string program = Judge + "static const char *pieces[] = { " + string.Join(", ", pieces.Select(BrowseSystem.C)) + " };\n" + $$"""
            static char text[4100];
            int main(void) {
                srand(20261226);
                for (int round = 0; round < 60; round++) {
                    char name[20];
                    int length = 0;
                    while (length < 4000) {
                        const char *piece = pieces[abs(rand()) % {{pieces.Length}}];
                        strcpy(text + length, piece);
                        length += strlen(piece);
                    }
                    sprintf(name, "%d", round);
                    test(name, text, "", 0);
                }
                return 0;
            }
            """;
        string shown = BrowseSystem.RunStrictly(BrowseSystem.CheckedUnit(program, "html.c", "entity.c"), 30_000_000_000);
        Assert.Equal(60, shown.TrimEnd('\n').Split('\n').Length);
        Assert.DoesNotContain("bad", shown);
        Assert.DoesNotContain("too slow", shown);
    }
}
