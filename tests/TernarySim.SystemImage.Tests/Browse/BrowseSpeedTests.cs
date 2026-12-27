using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Xunit.Abstractions;

namespace TernarySim.SystemImage.Tests.Browse;

/// <summary>How long an ordinary page takes at 5 MHz.</summary>
public sealed class BrowseSpeedTests(ITestOutputHelper output)
{
    /// <summary>Headings, paragraphs with links and entities, lists and a table: 20 KB.</summary>
    public static string OrdinaryPage()
    {
        StringBuilder html = new("<!DOCTYPE html>\n<html lang=\"en\">\n<head>\n<meta charset=\"utf-8\">\n<title>An ordinary page</title>\n<style>\nbody { margin: 2em; font-family: serif }\n</style>\n</head>\n<body>\n<h1>An ordinary page</h1>\n");
        for (int part = 1; html.Length < 20_000; part++)
        {
            html.Append(CultureInfo.InvariantCulture, $"<h2 id=\"part{part}\">Part {part}</h2>\n");
            for (int i = 0; i < 3; i++)
            {
                html.Append(CultureInfo.InvariantCulture, $"<p class=\"text\">The quick brown fox &mdash; it is number {i} &mdash; jumps over the <a href=\"/animals/dog{part}.html\" title=\"dog\">lazy dog</a> and runs into the <em>dark</em> forest, where <b>nobody</b> has seen it since. Some say that it lives there with <a href=\"other{i}.html\">other foxes</a>, but who can tell?</p>\n");
            }
            html.Append("<ul>\n<li><a href=\"#part1\">Back to the first part</a></li>\n<li>An item without a link</li>\n</ul>\n<table class=\"numbers\">\n<tr><th>Name</th><th>Price</th><th>Left</th></tr>\n<tr><td>Apple</td><td>1.20</td><td>12</td></tr>\n<tr><td>Pear</td><td>0.90</td><td>7</td></tr>\n</table>\n");
        }
        return html.Append("</body>\n</html>\n").ToString();
    }

    [Fact]
    public void A_page_of_20_KB_is_laid_out_quickly()
    {
        string program = """
            #include <stdio.h>
            #include <stdlib.h>
            #include <string.h>
            #include <dos.h>
            #include "page.h"
            static struct page p;
            int ui_stop(void) { return 0; }
            static int first;
            void ui_early(void) { first = dos_millis(); }
            int main(void) {
                FILE *f = fopen("C:\\T\\P.HTM", "r");
                int time;
                p.source = malloc(30000);
                p.size = fread(p.source, 1, 30000, f);
                time = dos_millis();
                p.size = to_letters(p.source, p.size, "", 1);
                printf("letters %d ms\n", dos_millis() - time);
                time = dos_millis();
                p.early = 21;
                page_layout(&p, 77);
                printf("first %d ms\n", first - time);
                printf("layout %d ms, %d lines, %d spots\n", dos_millis() - time, p.count, p.spot_count);
                time = dos_millis();
                printf("part %d ", page_part(&p, "part9"));
                printf("in %d ms\n", dos_millis() - time);
                return 0;
            }
            """;
        string shown = BrowseSystem.Run(BrowseSystem.Unit(program, "html.c", "entity.c"), (@"C:\T\P.HTM", OrdinaryPage()));
        output.WriteLine(shown);
        Assert.InRange(int.Parse(Regex.Match(shown, @"first (\d+) ms").Groups[1].Value, CultureInfo.InvariantCulture), 1, 200);
        Assert.InRange(int.Parse(Regex.Match(shown, @"layout (\d+) ms").Groups[1].Value, CultureInfo.InvariantCulture), 1, 1600);
    }
}
