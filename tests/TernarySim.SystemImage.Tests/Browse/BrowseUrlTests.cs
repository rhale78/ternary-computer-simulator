namespace TernarySim.SystemImage.Tests.Browse;

/// <summary>What a link means, and that a page from the network cannot reach the files of this computer.</summary>
public sealed class BrowseUrlTests
{
    private static string[] Resolve(string call, params string[] refs)
    {
        string program = """
            #include <stdio.h>
            #include <string.h>
            #include "page.h"
            static const char *kinds[] = { "bad", "file", "http", "https", "foreign", "forbidden", "long" };
            static void one(int kind, const char *to, const char *part) {
                printf("%s %s%s%s\n", kinds[kind], kind >= URL_FILE && kind <= URL_HTTPS ? to : "", *part ? " #" : "", part);
            }
            int main(void) {
                static char to[URL_MOST]; char part[PART_MOST];

            """ + string.Concat(refs.Select((string text) => $"    *to = 0; one({call.Replace("$", BrowseSystem.C(text))}, to, part);\n")) + "    return 0;\n}\n";
        string[] lines = BrowseSystem.Run(BrowseSystem.Unit(program, "url.c", "entity.c"), (@"C:\T\A.HTM", "x"), (@"C:\T\A#B.HTM", "x")).TrimEnd('\n').Split('\n');
        Assert.Equal(refs.Length, lines.Length);
        return lines;
    }

    private static void Check(string call, params (string Ref, string Expected)[] cases)
    {
        Assert.Equal(cases.Select(((string Ref, string Expected) c) => c.Expected), Resolve(call, [.. cases.Select(((string Ref, string Expected) c) => c.Ref)]).Select((string line) => line.TrimEnd()));
    }

    [Fact]
    public void Links_of_a_page_of_the_network()
    {
        Check("url_resolve(to, part, \"http://a.example/b/c/d?q=1\", $)",
            ("g", "http http://a.example/b/c/g"),
            ("./g/", "http http://a.example/b/c/g/"),
            ("/g", "http http://a.example/g"),
            ("//Other.Example:80/x", "http http://other.example/x"),
            ("//h", "http http://h/"),
            ("?y", "http http://a.example/b/c/d?y"),
            ("g?y/../z", "http http://a.example/b/c/g?y/../z"),
            ("#s", "http http://a.example/b/c/d?q=1 #s"),
            ("g#s%20t", "http http://a.example/b/c/g #s t"),
            ("..", "http http://a.example/b/"),
            ("../..", "http http://a.example/"),
            ("../../../../g", "http http://a.example/g"),
            ("", "http http://a.example/b/c/d?q=1"),
            ("  g h\n ", "http http://a.example/b/c/g%20h"),
            ("https://X.example:443", "https https://x.example/"),
            ("https://x.example:8081/ä?ö=\"", "https https://x.example:8081/%C3%A4?%C3%B6=%22"),
            ("http://good.example@evil.example/", "http http://evil.example/"),
            ("http:\\\\x.example\\a", "http http://x.example/a"),
            ("a\r\nHost: x\r\n\r\n", "http http://a.example/b/c/aHost:%20x"),
            ("a%0d%0ab", "http http://a.example/b/c/a%0d%0ab"),
            ("mailto:a@b.example", "foreign"),
            ("javascript:alert(1)", "foreign"),
            ("data:text/html,x", "foreign"),
            ("ftp://x.example/", "foreign"),
            ("http://", "bad"),
            ("http:x", "bad"),
            ("http://a b/", "bad"),
            ("http://a:0/", "bad"),
            ("http://a:70000/", "bad"),
            ("http://a:99999999999999999999/", "bad"),
            ("http://[::1]/", "bad"),
            ("http://\u00fcber.example/", "bad"),
            ("/" + new string('x', 2100), "long"),
            ("http://" + new string('x', 300) + "/", "bad"));
    }

    [Theory]
    [InlineData("http")]
    [InlineData("https")]
    public void Nothing_in_a_page_of_the_network_leads_to_a_file(string scheme)
    {
        string[] bad = [@"C:\AUTOEXEC.BAT", "c:/autoexec.bat", "file:///C:/AUTOEXEC.BAT", "FILE:C:\\X.TXT", " file:x", "H:x.txt", "c:", "h:/", "\tC:\\X"];
        Assert.All(Resolve($"url_resolve(to, part, \"{scheme}://a.example/b\", $)", bad), (string line) => Assert.Equal("forbidden", line.TrimEnd()));
        Check($"url_resolve(to, part, \"{scheme}://a.example/b\", $)",
            (@"\\C:\X", scheme + $" {scheme}://c/X"),
            (@"\AUTOEXEC.BAT", scheme + $" {scheme}://a.example/AUTOEXEC.BAT"),
            ("/C:/X", scheme + $" {scheme}://a.example/C:/X"));
    }

    [Fact]
    public void Links_of_a_page_on_the_disk()
    {
        Check("url_resolve(to, part, \"C:\\\\WEB\\\\SUB\\\\P.HTM\", $)",
            ("Q.HTM", @"file C:\WEB\SUB\Q.HTM"),
            ("../Q.HTM#a", @"file C:\WEB\Q.HTM #a"),
            ("/Q%41.HTM?x=1", @"file C:\QA.HTM"),
            ("h:\\x.txt", @"file H:\x.txt"),
            ("file:///C:/A.TXT", @"file C:\A.TXT"),
            ("http://a.example", "http http://a.example/"),
            ("#x", @"file C:\WEB\SUB\P.HTM #x"),
            ("CON", "bad"),
            ("/com1.txt", "bad"),
            ("NUL", "bad"),
            ("X:\\A", "bad"),
            ("a*b", "bad"),
            (new string('x', 200), "long"));
    }

    [Fact]
    public void What_a_user_types()
    {
        Check("url_typed(to, part, $)",
            ("example.org", "http http://example.org/"),
            (" anna:8080/x y ", "http http://anna:8080/x%20y"),
            ("10.18.0.1", "http http://10.18.0.1/"),
            ("HTTPS://Example.org/A#b", "https https://example.org/A #b"),
            (@"C:\T\A.HTM", @"file C:\T\A.HTM"),
            (@"\t\a.htm#p", @"file C:\t\a.htm #p"),
            (@"C:\T\A#B.HTM", @"file C:\T\A#B.HTM"),
            (@"..\X.TXT", @"file C:\X.TXT"),
            ("localhost", "http http://localhost/"),
            ("example.org/a\\b", "http http://example.org/a/b"),
            ("gopher://x", "foreign"),
            ("CON", "bad"),
            ("", "bad"),
            ("   ", "bad"));
    }
}
