using System.Text;
using TernarySim.SystemImage.Tests.Desk;
using TernarySim.SystemImage.Tests.Win;
using Xunit.Abstractions;

namespace TernarySim.SystemImage.Tests.Browse;

/// <summary>
/// Damaged pages by the hundred, with any keys and other sizes of the window in between. The programs may show what they like,
/// but they have to be there still, and the kernel, which looks at the edges of all blocks when a program ends, has nothing to say.
/// The seeds are fixed: a page that does harm does it again.
/// </summary>
public sealed class BrowseRandomPageTests(ITestOutputHelper output)
{
    private const int Pages = 75;

    /// <summary>To search the picture takes long: 75 pages need two minutes. On 2026-12-26 all 75 of each seed were tried, too.</summary>
    private const int WebPages = 25;
    private const int Esc = 27, Enter = 13;

    private static readonly string[] Tags =
    [
        "a", "a", "b", "i", "pre", "br", "hr", "p", "p", "div", "h1", "h3", "ul", "ol", "li", "li", "blockquote", "dl", "dt", "dd", "img", "table", "table",
        "tr", "tr", "td", "td", "th", "caption", "form", "input", "input", "input", "button", "option", "option", "option", "select", "select", "textarea",
        "meta", "base", "frame", "title", "script", "style", "!--", "x-y",
    ];

    private static readonly string[] Attributes =
    [
        "href", "src", "alt", "name", "id", "value", "value", "type", "type", "size", "cols", "colspan", "rowspan", "start", "action", "method", "content",
        "http-equiv", "checked", "selected", "disabled",
    ];

    private static readonly string[] Values =
    [
        "", "0", "1", "2", "16", "99", "-5", "999999999999", "text", "password", "checkbox", "radio", "submit", "reset", "hidden", "post", "refresh",
        "0; url=P1.HTM", "url", "#top", "P2.HTM", "..\\..\\..\\X", "mailto:x", "javascript:x", "http://127.0.0.1:9/x?y#z", "https://", "//", "c:", "%00%1b", "&#27;&#9;&lt;",
    ];

    private static readonly string[] Texts =
    [
        "word ", "two words ", "&amp;", "&#7;", "&#x3042;", "&bogus;", "&", "<", ">", "\"", "'", "\n", "\t", "\u001b[2J", "\u00e9\u2022", "] [ ", "--> ",
    ];

    private static string Page(Random random)
    {
        StringBuilder page = new();
        int pieces = random.Next(5, 120);
        for (int i = 0; i < pieces; i++)
        {
            if (random.Next(3) == 0)
            {
                string text = random.Next(12) == 0 ? new string((char)random.Next('a', 'z'), random.Next(1, 700)) : Texts[random.Next(Texts.Length)];
                page.Append(text);
                continue;
            }
            page.Append(random.Next(4) == 0 ? "</" : "<").Append(Tags[random.Next(Tags.Length)]);
            for (int k = random.Next(4); k > 0; k--)
            {
                string value = random.Next(10) == 0 ? new string('v', random.Next(1, 2500)) : Values[random.Next(Values.Length)];
                string quote = random.Next(3) switch { 0 => "\"", 1 => "'", _ => "" };
                page.Append(' ').Append(Attributes[random.Next(Attributes.Length)]).Append('=').Append(quote).Append(value).Append(random.Next(15) == 0 ? "" : quote);
            }
            page.Append(random.Next(15) == 0 ? "" : ">");
            page.Append(random.Next(2) == 0 ? "some text " : "");
        }
        for (int i = random.Next(4); i > 0; i--)                              // something is missing, or there twice
        {
            int at = random.Next(page.Length);
            int count = random.Next(1, Math.Min(60, page.Length - at) + 1);
            string part = page.ToString(at, count);
            page = random.Next(2) == 0 ? page.Remove(at, count) : page.Insert(random.Next(page.Length), part);
            page.Append('.');
        }
        return page.ToString();
    }

    private static (string Path, string Text)[] Files(int seed)
    {
        Random random = new(seed);
        return [.. Enumerable.Range(0, Pages).Select((int i) => ($@"C:\T\P{i}.HTM", Page(random))), ($@"C:\T\P{Pages}.HTM", "<title>End</title>")];
    }

    private static void Press(HeadlessSession session, int code, char character = '\0', bool shift = false, bool ctrl = false, int wait = 100_000)
    {
        session.Press(code, character, shift, ctrl, false);
        Assert.True(session.RunUntil(s => s.KeysWaiting == 0, 100_000_000), "Nobody takes the keys:\n" + session.Screen);
        session.RunFor(wait);
    }

    /// <summary>WIN keeps some 30 keys for a program that is busy, and forgets more.</summary>
    private static void Write(HeadlessSession session, string text)
    {
        foreach (char[] some in text.Chunk(15))
        {
            session.Type(new string(some));
            Assert.True(session.RunUntil(s => s.KeysWaiting == 0, 100_000_000), "Nobody takes the keys:\n" + session.Screen);
            session.RunFor(700_000);
        }
    }

    /// <summary>A key as somebody may press it who does not look. Nothing that ends the program, and no file is written.</summary>
    private static void AnyKey(HeadlessSession session, Random random)
    {
        switch (random.Next(14))
        {
            case 0 or 1 or 2 or 3:
                Press(session, 9, '\t');
                break;
            case 4:
                Press(session, 9, '\t', shift: true);
                break;
            case 5 or 6:
                Press(session, Enter, '\r', wait: 1_000_000);
                break;
            case 7:
                Press(session, 32, ' ');
                break;
            case 8:
                Write(session, new string((char)random.Next('a', 'z'), random.Next(1, 30)));
                break;
            case 9:
                int[] codes = [33, 34, 35, 36, 37, 38, 39, 40, 46];
                Press(session, codes[random.Next(codes.Length)]);
                break;
            case 10:
                Press(session, 8, '\b');
                break;
            case 11:
                Press(session, 'U', '\u0015', ctrl: true, wait: 1_000_000);
                break;
            case 12:
                Press(session, 'F', '\u0006', ctrl: true, wait: 1_000_000);
                session.Type("e\n");
                break;
            default:
                Press(session, 'L', '\u000c', ctrl: true, wait: 1_000_000);
                Write(session, random.Next(2) == 0 ? "gopher:" + new string('g', 300) + "\n" : new string('g', 300));
                break;
        }
    }

    /// <summary>The next page has to come, whatever the program was doing: at the latest at the third time, because a program that is
    /// still loading a page throws away the keys that were meant for the one before.</summary>
    private static void Open(HeadlessSession session, int page, Func<bool> isThere)
    {
        for (int time = 0; time < 3; time++)
        {
            for (int i = 0; i < 4; i++)                                      // questions, dialogs, the address
            {
                Press(session, Esc, '\u001b', wait: 1_500_000);
            }
            Press(session, 'L', '\u000c', ctrl: true, wait: 1_500_000);
            session.Type($"C:\\T\\P{page}.HTM\n");
            for (int i = 0; i < 20; i++)
            {
                session.RunFor(1_500_000);
                if (isThere())
                {
                    return;
                }
            }
        }
        Assert.Fail($"Page {page} does not come. Log: {session.Log}\n{session.Screen}");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Browse_survives(int seed)
    {
        Random random = new(seed);
        DeskSystem desk = DeskSystem.Start("desk", Files(seed));
        desk.Type("cls\nbrowse\n");
        desk.Expect("a browser for TernDOS");
        for (int i = 0; i < Pages; i++)
        {
            Open(desk.Session, i, () => desk.Screen.Contains($@"\P{i}.", StringComparison.Ordinal));
            for (int k = random.Next(3, 12); k > 0; k--)
            {
                if (random.Next(6) == 0)
                {
                    (int left, int top, int right, int bottom) = BrowseScreenTests.Frame(desk);
                    desk.Drag(right, bottom, random.Next(left + 16, 79), random.Next(top + 6, 23));
                }
                AnyKey(desk.Session, random);
            }
            Assert.True(!desk.Session.Log.Contains("BROWSE", StringComparison.OrdinalIgnoreCase), $"Page {i} of {seed}: {desk.Session.Log}");
        }
        for (int i = 0; i < 4; i++)
        {
            Press(desk.Session, Esc, '\u001b', wait: 300_000);
        }
        desk.Key('X', alt: true);
        desk.Settle(1500);
        desk.Type("cls\necho alive\n");
        desk.Expect("alive");
        output.WriteLine($"{Pages} pages");
        Assert.DoesNotContain("BROWSE", desk.Session.Log, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The lower right corner of WEB, whose window is above all others and begins at 48, 48.</summary>
    private static (int Right, int Bottom) Corner(WinSystem win)
    {
        sbyte[] picture = win.Screen.Picture();
        int right = 60;
        int bottom = 60;
        while (right < WinScreen.Width - 1 && picture[(48 * WinScreen.Width) + right + 1] == picture[(48 * WinScreen.Width) + 60])
        {
            right++;
        }
        while (bottom < WinScreen.Height - 1 && picture[((bottom + 1) * WinScreen.Width) + 48] == picture[(60 * WinScreen.Width) + 48])
        {
            bottom++;
        }
        return (right - 1, bottom - 1);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Web_survives(int seed)
    {
        Random random = new(seed);
        int changes = 0;
        WinSystem win = WinSystem.Start(@"win c:\bin\web.exe", Files(seed));
        win.ExpectCells("This page is a file of your own computer.");
        for (int i = 0; i < WebPages; i++)
        {
            Open(win.Session, i, () => win.Screen.FindCells($@"\P{i}.").Any(((int X, int Y) p) => p.Y < 108));   // in the address, not in a field
            if (random.Next(2) == 0)                                         // with something chosen, and before a question can lie on the corner
            {
                for (int k = random.Next(5); k > 0; k--)
                {
                    Press(win.Session, 9, '\t');
                }
                (int right, int bottom) = Corner(win);
                win.Drag(right, bottom, random.Next(260, 640), random.Next(200, 470));
                changes++;
            }
            for (int k = random.Next(3, 12); k > 0; k--)
            {
                AnyKey(win.Session, random);
            }
            Assert.True(!win.Session.Log.Contains("WEB", StringComparison.OrdinalIgnoreCase), $"Page {i} of {seed}: {win.Session.Log}");
        }
        for (int i = 0; i < 4; i++)
        {
            Press(win.Session, Esc, '\u001b', wait: 300_000);
        }
        Open(win.Session, Pages, () => win.Sees("End - Web"));                                          // a title that fits into the smallest window
        win.Key('X', alt: true);
        win.Gone("End - Web");
        output.WriteLine($"{WebPages} pages, {changes} other sizes");
        Assert.DoesNotContain("WEB", win.Session.Log, StringComparison.OrdinalIgnoreCase);
    }
}
