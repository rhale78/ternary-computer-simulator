using System.Text;

namespace TernarySim.SystemImage.Tests.Browse;

/// <summary>A page becomes lines: html.c and entity.c without a screen and without a network.</summary>
public sealed class BrowsePageTests
{
    /// <summary>Prints the lines. A spot is shown as {number:text}, a style as &lt;number&gt;, and then all spots.</summary>
    private const string Show = """
        #include <stdio.h>
        #include <stdlib.h>
        #include <string.h>
        #include <dos.h>
        #include "page.h"
        static struct page p;
        int ui_stop(void) { return 0; }
        void ui_early(void) { }
        static void load(const char *charset) {
            FILE *f = fopen("C:\\T\\P.HTM", "r");
            memset(&p, 0, sizeof(p));
            p.source = malloc(200000);
            p.size = fread(p.source, 1, 200000, f);
            fclose(f);
            p.size = to_letters(p.source, p.size, charset, 1);
        }
        static void lines(int styles) {
            for (int i = 0; i < p.count; i++) {
                int spot = -1, place = 0;
                for (int k = p.lines[i].start; k < page_end(&p, i); k++) {
                    int c = p.text[k];
                    if (c >= 0) { putchar(spot >= 0 && p.spots[spot].kind >= SPOT_FIELD ? spot_letter(&p, spot, place, 0) : c); place++; continue; }
                    if (c <= NO_SPOT) {
                        if (spot >= 0) putchar('}');
                        spot = IS_SPOT(c) ? SPOT_OF(c) : -1;
                        place = 0;
                        if (spot >= 0) printf("{%d:", spot);
                    } else if (styles) printf("<%d>", STYLE_OF(c));
                }
                if (spot >= 0) putchar('}');
                putchar('\n');
            }
        }

        """;

    private static string Text(byte[] bytes) => string.Concat(bytes.Select((byte b) => (char)b));

    private static string Page(string html, int width = 40, bool styles = false, string more = "", string charset = "")
    {
        string program = Show + $$"""
            int main(void) {
                load("{{charset}}");
                page_layout(&p, {{width}});
                lines({{(styles ? 1 : 0)}});
                {{more}}
                return 0;
            }
            """;
        return BrowseSystem.Run(BrowseSystem.Unit(program, "html.c", "entity.c"), 8_000_000_000, (@"C:\T\P.HTM", Text(Encoding.UTF8.GetBytes(html.ReplaceLineEndings("\n")))));
    }

    [Fact]
    public void Words_flow_into_lines_and_blocks_stand_apart()
    {
        Assert.Equal("""
            Title of it

            The quick brown fox jumps over the lazy
            dog and runs away.

            Second one.
            next line

            After a list:

              • one
              • two words that are too long for a
                single line
                  • inner
              • three

             1. first
             2. second

            ────────────────────────────────────────
            end

            """.ReplaceLineEndings("\n"), Page("""
            <!DOCTYPE html><html><head><title> The
             title </title><style>p { color: red }</style><script>if (a < b) document.write("<p>no</p>");</script></head>
            <body><h1>Title   of
            it</h1><p>The quick <!-- not this > --> brown fox jumps over the lazy dog and runs away.<p>Second one.<br>next line</p>
            After a list:<ul><li>one<li>two words that are too long for a single line<ul><li>inner</ul><li>three</ul>
            <ol><li>first</li><li>second</li></ol><hr>end</body></html>
            """));
    }

    [Fact]
    public void The_title_and_the_links()
    {
        Assert.Equal("""
            Go {0:there now} or {1:far away, which is a}
            {1:long link}, {2:[a cat]} or {3:[dog.gif]}, not
            here.
            The title: there.htm -1, 0 16, 1 11
            kinds 0 0 0 0

            """.ReplaceLineEndings("\n"), Page("""
            <title>The&nbsp;title</title>Go <a href=there.htm>there now</a> or <A CLASS="x" HREF = 'far&amp;away'>far away, which is a long link</A>,
            <a href="x"><img src=cat.png alt="a cat"></a> or <a href=y><img src="pic/dog.gif"></a>, not <a name=here>here</a>.<a href=z></a><img alt="" src=no.gif>
            """, 38, more: """
                {
                    char to[100];
                    int none = tag_value(&p, p.spots[0].at, "hre", to, 100);
                    tag_value(&p, p.spots[0].at, "href", to, 100);
                    printf("%s: %s %d, %d %d, %d %d\n", p.title, to, none, p.spots[1].line, p.spots[1].col, p.spots[2].line, p.spots[2].col);
                    printf("kinds %d %d %d %d\n", p.spots[0].kind, p.spots[1].kind, p.spots[2].kind, p.spots[3].kind);
                }
                """));
    }

    [Fact]
    public void Styles_for_headings_bold_and_fixed()
    {
        Assert.Equal("""
            <1>Big

            <2>Smaller

            a <5>b c <0>d <6>e <3>f <0>g

            """.ReplaceLineEndings("\n"), Page("<h1>Big</h1><h3>Smaller</h3>a <b>b c</b> d <i>e</i> <code>f</code> g", styles: true));
    }

    [Fact]
    public void Preformatted_text_keeps_its_blanks()
    {
        Assert.Equal("""
            before

            a  b
              c     d

            e
            a line that is much
            longer than the page
            is

            after

            """.ReplaceLineEndings("\n"), Page("before<pre>\na  b\n  c\td\n\ne\na line that is much longer than the page is</pre>after", 20));
    }

    [Fact]
    public void Characters_of_all_kinds()
    {
        Assert.Equal("""
            a<b & c © ä € – “x” &unknown; & Q&A AT&T 1¢ é→ß ? x y
            """.ReplaceLineEndings("\n") + "\n", Page("a&lt;b &amp; c &copy; &auml; &euro; &#8211; &#x201c;x&#148; &unknown; & Q&A AT&T 1&cent é→ß \U0001F600 x\u200B\u202E&nbsp;y\u0001\u007f\u009b", 60));
    }

    [Theory]
    [InlineData("", "caf\u00c3\u00a9", "café")]                 // UTF-8 that nobody has announced
    [InlineData("", "caf\u00e9 \u0093x\u0094", "café “x”")]      // it cannot be UTF-8
    [InlineData("iso-8859-1", "caf\u00c3\u00a9", "cafÃ©")]
    [InlineData("utf-8", "caf\u00e9!", "caf?!")]
    [InlineData("", "<meta charset=\"windows-1252\">caf\u00c3\u00a9", "cafÃ©")]
    [InlineData("", "<meta http-equiv=x content='text/html; charset=utf-8'>caf\u00c3\u00a9", "café")]
    [InlineData("", "\u00ef\u00bb\u00bfcaf\u00c3\u00a9", "café")]
    [InlineData("utf-16le", "c\0a\0f\0\u00e9\0", "café")]
    [InlineData("nonsense", "caf\u00e9", "café")]
    public void The_code_of_the_characters(string charset, string bytes, string shown)
    {
        string program = Show + $$"""
            int main(void) { load("{{charset}}"); page_layout(&p, 40); lines(0); return 0; }
            """;
        Assert.Equal(shown + "\n", BrowseSystem.Run(BrowseSystem.Unit(program, "html.c", "entity.c"), (@"C:\T\P.HTM", bytes)));
    }

    [Fact]
    public void Simple_tables_have_columns()
    {
        Assert.Equal("""
            Stock

            Fruit          Price  Remark
            Apple          1.20   from a garden
                                  near the
                                  village
            Pear           0.90   sweet
            Both together  2.10
            Total          2.10   none

            after

            """.ReplaceLineEndings("\n"), Page("""
            Stock<table border=1><thead><tr><th>Fruit<th>Price<th>Remark</thead><tbody>
            <tr><td>Apple</td><td>1.20</td><td>from a garden near the village</td></tr>
            <tr><td>Pear<td>0.90<td>sweet<tr><td>Both together<td>2.10</tr>
            <tr><td>Total<td>2.10<td>none</table>after
            """, 35));
    }

    [Fact]
    public void Tables_that_only_arrange_a_page_flow()
    {
        Assert.Equal("""
            {0:News}  {1:Past}
            1.  {2:A story}
            Foot

            """.ReplaceLineEndings("\n"), Page("""
            <table><tr><td><table><tr><td><a href=n>News</a><td><a href=p>Past</a></table></td></tr>
            <tr><td><table><tr><td>1.</td><td><a href=s>A story</a></table></td></tr></table>Foot
            """));
    }

    [Fact]
    public void Cells_over_several_columns_and_rows()
    {
        Assert.Equal("""
            wide one         c
            a       b1       c1
                    b2       c2
            longer  longish  c3

            """.ReplaceLineEndings("\n"), Page("""
            <table><tr><td colspan=2>wide one<td>c<tr><td rowspan=2>a<td>b1<td>c1<tr><td>b2<td>c2<tr><td>longer<td>longish<td>c3</table>
            """));
    }

    [Fact]
    public void Fields_of_a_form()
    {
        Assert.Equal("""
            Name {0:[anna      ]} {1:[\u2022\u2022  ]}
            {2:[x]} yes {3:[ ]} no {4:(\u2022)} a {5:( )} b
            {6:[two       \u25BC]} {7:[ Send it ]} {8:[ Go! ]}

            {10:[typed here          ]}
            kinds 6 7 8 8 9 9 10 4 4 11 6
            forms 1 1 1 1 1 1 1 1 1 1 0
            1 0 1
            [anna][no][2][three][v]
            [new][ab][no][] 0 1 0 1
            [anna] 1 0

            """.ReplaceLineEndings("\n").Replace("\\u2022", "\u2022").Replace("\\u25BC", "\u25BC"), Page("""
            <form action=x>Name <input name=n value=anna size=10> <input type=password size=4 value=no><br>
            <input type=checkbox checked> yes <input type=CheckBox> no <input type=radio name=r checked> a <input type=radio name=r> b<br>
            <select name=s><option>one<option selected value=2>two<option value=three>and three</select> <input type=submit value="Send it"> <button><b>Go!</b></button>
            <input type=hidden name=h value=v></form><br><textarea cols=20>
            typed <b> here</textarea>
            """.Replace(" <b> here", " here"), 60, more: """
                {
                    static char a[500], b[500];
                    printf("kinds");
                    for (int i = 0; i < p.spot_count; i++) printf(" %d", p.spots[i].kind);
                    printf("\nforms");
                    for (int i = 0; i < p.spot_count; i++) printf(" %d", p.spots[i].form >= 0);
                    printf("\n%d %d %d\n", p.spots[2].on, p.spots[3].on, p.spots[6].on);
                    spot_value(&p, 0, a, 500); printf("[%s]", a);
                    spot_value(&p, 1, a, 500); printf("[%s]", a);
                    spot_value(&p, 6, a, 500); printf("[%s]", a);
                    choice_option(&p, 6, 2, a, 500, b, 500); printf("[%s]", b);
                    spot_value(&p, 9, a, 500); printf("[%s]\n", a);
                    spot_set(&p, 0, "new");
                    spot_choose(&p, 2, 0);
                    spot_choose(&p, 5, 1);
                    page_layout(&p, 30);                       /* what was typed stays */
                    spot_value(&p, 0, a, 500); printf("[%s]", a);
                    strcpy(a, "x"); spot_set(&p, 10, "ab"); spot_value(&p, 10, a, 500); printf("[%s]", a);
                    spot_value(&p, 1, a, 500); printf("[%s]", a);
                    printf("[%s] %d %d %d %d\n", choice_option(&p, 6, 3, a, 500, b, 500) ? a : "", p.spots[2].on, p.spots[5].on, p.spots[4].on, p.spots[6].on);
                    page_reset(&p, p.spots[0].form);
                    spot_value(&p, 0, a, 500); printf("[%s] %d %d\n", a, p.spots[2].on, p.spots[5].on);
                }
                """));
    }

    [Fact]
    public void Places_in_the_page_and_words()
    {
        Assert.Equal("""
            one Two

            three

            four two
            part 2 -1 4; find 0 4, 4 5, 0 4, -1; back 4 5
            at 2

            """.ReplaceLineEndings("\n"), Page("one <b>T</b>wo<p id='A b'>three<p><a name=\"x\">four</a> two", 60, more: """
                {
                    int col = -1, line;
                    printf("part %d %d %d; find", page_part(&p, "A b"), page_part(&p, "nothing"), page_part(&p, "x"));
                    line = page_find(&p, "tWO", 0, 1, &col); printf(" %d %d,", line, col);
                    line = page_find(&p, "two", line, 1, &col); printf(" %d %d,", line, col);
                    line = page_find(&p, "two", line, 1, &col); printf(" %d %d,", line, col);
                    printf(" %d;", page_find(&p, "zwei", 0, 1, &col));
                    line = page_find(&p, "two", 0, -1, &col); printf(" back %d %d\n", line, col);
                    printf("at %d\n", page_line_at(&p, p.lines[2].at + 1));
                }
                """));
    }

    [Fact]
    public void Plain_text_is_shown_as_it_is()
    {
        string program = Show + "int main(void) { load(\"\"); p.plain = 1; page_layout(&p, 40); lines(0); return 0; }";
        Assert.Equal("a <b>\n\n  &amp; c\n", BrowseSystem.Run(BrowseSystem.Unit(program, "html.c", "entity.c"), (@"C:\T\P.HTM", "a <b>\r\n\n  &amp; c")));
    }

    [Fact]
    public void Frames_and_a_page_that_leads_on_are_links()
    {
        Assert.Equal("""
            {0:This page wants to lead on to n.htm}

            {1:[Frame: a.htm]}
            {2:[Frame: menu]}
            text

            """.ReplaceLineEndings("\n"), Page("""
            <meta http-equiv=Refresh content="0; URL='n.htm'"><frameset><frame src=a.htm><frame name=menu src=b.htm></frameset><noframes>text</noframes>
            """));
    }
}
