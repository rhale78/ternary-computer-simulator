using TernarySim.SystemImage.Tests.Desk;

namespace TernarySim.SystemImage.Tests.Edit;

/// <summary>EDIT in a window of DESK that is smaller than its dialogs: whatever has the keys can be seen, and used.</summary>
public sealed class SmallWindowTests
{
    private const int F1 = DeskSystem.F1;
    private const int Tab = 9;
    private const int PageDown = 34;

    /// <summary>A window of 40 columns and 12 rows inside its frame, with EDIT in it.</summary>
    private static DeskSystem InWindow(string file, string text = "")
    {
        DeskSystem desk = DeskSystem.Start("desk", (@"C:\T\" + file, text), (@"C:\T\OTHER.TXT", "the other file\n"));
        Resize(desk, 40, 12);
        desk.Type("cd \\t\ncls\n");
        desk.Type($"edit {file}\n");
        desk.Expect("File");
        desk.Settle(1000);
        return desk;
    }

    private static void Resize(DeskSystem desk, int cols, int rows)
    {
        (int left, int top, int right, int bottom) = Frame(desk);
        desk.Drag(right, bottom, left + cols + 1, top + rows + 1);
        desk.Settle(500);
        (left, top, right, bottom) = Frame(desk);
        Assert.Equal((cols, rows), (right - left - 1, bottom - top - 1));
    }

    /// <summary>The frame of the only window: its lower corners stand alone in their rows.</summary>
    private static (int Left, int Top, int Right, int Bottom) Frame(DeskSystem desk)
    {
        string[] rows = desk.Rows;
        int bottom = Array.FindLastIndex(rows, r => r.Contains('┘', StringComparison.Ordinal));
        int left = rows[bottom].IndexOf('└');
        int top = bottom;
        while (rows[top - 1].Length > left && rows[top - 1][left] == '│')
        {
            top--;
        }
        return (left, top - 1, rows[bottom].LastIndexOf('┘'), bottom);
    }

    /// <summary>What the window shows, row by row.</summary>
    private static string[] Inside(DeskSystem desk)
    {
        (int left, int top, int right, int bottom) = Frame(desk);
        return [.. desk.Rows[(top + 1)..bottom].Select(r => r.PadRight(80)[(left + 1)..right])];
    }

    private static void InFrame(DeskSystem desk)
    {
        string[] rows = Inside(desk);
        string top = rows.First(r => r.Contains('┌', StringComparison.Ordinal));
        string bottom = rows.Last(r => r.Contains('└', StringComparison.Ordinal));
        Assert.True(top.IndexOf('┌') < top.IndexOf('┐'), desk.Screen);
        Assert.True(bottom.IndexOf('└') < bottom.IndexOf('┘'), desk.Screen);
        Assert.Equal(top.IndexOf('┌'), bottom.IndexOf('└'));
        Assert.Equal(top.IndexOf('┐'), bottom.IndexOf('┘'));
    }

    [Fact]
    public void Open_EveryPartCanBeReached()
    {
        DeskSystem desk = InWindow("A.TXT", "first\n");
        desk.Key('O', ctrl: true);
        InFrame(desk);
        Assert.Contains("File name: *.*", desk.Screen);
        desk.Key(Tab);
        InFrame(desk);
        Assert.Contains("A.TXT", desk.Screen);
        desk.Key(DeskSystem.Down);
        desk.Key(DeskSystem.Down);
        Assert.Contains("»OTHER.TXT", desk.Screen);
        desk.Key(Tab);
        desk.Key(DeskSystem.Down);
        InFrame(desk);
        Assert.Contains("»..", desk.Screen);
        desk.Key(Tab);
        InFrame(desk);
        Assert.Contains("< OK >", desk.Screen);
        desk.Key(Tab);
        Assert.Contains("< Cancel >", desk.Screen);
        desk.Key(Tab);
        desk.Type("other.txt\n");
        desk.Expect("the other file");
    }

    [Fact]
    public void Change_WorksWithTheMouse()
    {
        DeskSystem desk = InWindow("A.TXT", "one two one\n");
        desk.Key('S', alt: true);
        desk.Type("c");
        InFrame(desk);
        desk.Type("one");
        desk.Key(Tab);
        desk.Type("1");
        for (int i = 0; i < 4; i++)
        {
            desk.Key(Tab);
        }
        Assert.Contains("< Change all >", desk.Screen);
        (int col, int row) = desk.Find("< Change all >");
        desk.Click(col + 4, row);
        desk.Expect("1 two 1");
        desk.Expect("2 chang");                                    // the status line has little room, too
    }

    [Fact]
    public void Message_IsWrappedAndNothingIsLost()
    {
        DeskSystem desk = InWindow("A.TXT", "text\n");
        desk.Key(F1 + 4);
        InFrame(desk);
        string text = string.Join(' ', Inside(desk).Select(r => r.Trim(' ', '│')));
        Assert.Contains("EDIT can run C (.C), BASIC (.BAS), Tercet (.TCT), assembly (.ASM) and batch files (.BAT). This file is something else.",
            text, StringComparison.Ordinal);
        Assert.Contains("< OK >", desk.Screen);
        desk.Key(DeskSystem.Enter);
        Assert.DoesNotContain("something else", desk.Screen);
    }

    /// <summary>A text with more lines than the window has shows its beginning first, and the keys move it.</summary>
    [Fact]
    public void LongMessage_CanBeMoved()
    {
        DeskSystem desk = InWindow("A.C", "size\n");
        desk.Key(F1, ctrl: true);
        desk.Expect("BINARY.H");
        desk.Settle(500);                                          // the message is painted from its button first, then from its text
        InFrame(desk);
        Assert.DoesNotContain("< OK >", desk.Screen);
        desk.Key(PageDown);
        desk.Key(PageDown);
        desk.Key(PageDown);
        InFrame(desk);
        Assert.Contains("< OK >", desk.Screen);
        desk.Key(DeskSystem.Enter);
        Assert.DoesNotContain("< OK >", desk.Screen);
    }

    [Fact]
    public void Help_IsWrapped()
    {
        DeskSystem desk = InWindow("A.TXT", "text\n");
        desk.Key(F1);
        InFrame(desk);
        string text = string.Join(' ', Inside(desk).Select(r => r.Trim(' ', '│')));
        Assert.Contains("Press Tab to go from one topic to the next, Enter to open it, and Esc to return to your text.", text, StringComparison.Ordinal);
        desk.Key(Tab);
        desk.Key(DeskSystem.Enter);
        desk.Expect("Moving");
        InFrame(desk);
        desk.Key(DeskSystem.Escape);
        Assert.DoesNotContain("Moving", desk.Screen);
    }

    /// <summary>Smaller than EDIT itself needs. The dialog follows the part of the window that is there.</summary>
    [Fact]
    public void TinyWindow_TheDialogIsStillThere()
    {
        DeskSystem desk = InWindow("A.TXT", string.Concat(Enumerable.Range(1, 30).Select(i => $"line {i}\n")));
        Resize(desk, 20, 6);
        desk.Key('G', ctrl: true);
        Assert.Contains("Line:", desk.Screen);
        desk.Type("20");
        desk.Key(Tab);
        Assert.Contains("< OK >", desk.Screen);
        desk.Key(DeskSystem.Enter);
        desk.Expect("line 18");                                    // the cursor is below, in the part that the window does not have
        Assert.DoesNotContain("< OK >", desk.Screen);
    }
}
