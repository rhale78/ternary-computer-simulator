using TernarySim.Storage;

namespace TernarySim.SystemImage.Tests.Desk;

/// <summary>The file manager, on a whole screen and in a window of DESK. Every test ends with a check of the disk.</summary>
public sealed class FilesTests
{
    private const int F1 = DeskSystem.F1;

    private static readonly (string Path, string Text)[] SomeFiles =
    [
        (@"C:\T\A.TXT", "first file\n"),
        (@"C:\T\B.C", "int main(void)\n{\n    return 7;\n}\n"),
        (@"C:\T\GO.BAT", "@echo it runs\n"),
    ];

    private static DeskSystem InDesk()
    {
        DeskSystem desk = DeskSystem.Start("desk files c:\\t", SomeFiles);
        desk.Expect("GO.BAT");
        return desk;
    }

    private static TfsVolume Leave(DeskSystem desk)
    {
        desk.Key(DeskSystem.Escape);
        desk.Leave();
        return desk.Shell.CheckedVolume();
    }

    [Fact]
    public void List_ShowsFoldersFirstWithSizeAndDate()
    {
        DeskSystem desk = InDesk();
        Assert.Contains(@"C:\T", desk.Screen, StringComparison.OrdinalIgnoreCase);
        Assert.True(desk.Find("..").Row < desk.Find("A.TXT").Row);
        Assert.Matches(@"A\.TXT +11 +20\d\d-\d\d-\d\d  \d\d:\d\d", desk.Screen);
        Leave(desk);
    }

    [Fact]
    public void Copy_Rename_Move_Delete_NewFolder()
    {
        DeskSystem desk = InDesk();
        desk.Type("a");
        desk.Key(F1 + 4);                              // F5 copy
        desk.Expect("Copy A.TXT to");
        desk.Type("\\COPY.TXT\n");
        desk.Expect("COPY.TXT");
        desk.Key(F1 + 6);                              // F7 new folder
        desk.Type("SUB\n");
        desk.Expect("SUB  ");
        desk.Type("c");
        desk.Key(F1 + 5);                              // F6 move
        desk.Type("\\SUB\n");
        desk.Gone("COPY.TXT");
        desk.Type("b");
        desk.Key(F1 + 1);                              // F2 new name
        desk.Key(8);
        desk.Type("H\n");
        desk.Expect("B.H");
        desk.Type("a");
        desk.Key(F1 + 7);                              // F8 delete
        desk.Expect("Delete A.TXT?");
        desk.Type("k");
        Assert.Contains("A.TXT", desk.Screen);
        desk.Key(F1 + 7);
        desk.Type("d");
        desk.Gone("A.TXT");
        TfsVolume volume = Leave(desk);
        Assert.Equal("first file\n", volume.ReadText(@"C:\T\SUB\COPY.TXT"));
        Assert.True(volume.Exists(@"C:\T\B.H"));
        Assert.False(volume.Exists(@"C:\T\B.C"));
        Assert.False(volume.Exists(@"C:\T\A.TXT"));
    }

    [Fact]
    public void Folders_AreCopiedAndDeletedWithTheirContents_ButNotIntoThemselves()
    {
        DeskSystem desk = DeskSystem.Start("desk files c:\\t", (@"C:\T\X.TXT", "x\n"));
        desk.Expect("X.TXT");
        desk.Key(8);                                   // Backspace: one folder up, the bar stands on T
        desk.Expect("README.TXT");
        desk.Key(F1 + 4);
        desk.Type("T\\INSIDE\n");
        desk.Expect("cannot go into itself");
        desk.Key(DeskSystem.Enter);
        desk.Key(F1 + 4);
        desk.Type("T2\n");
        desk.Expect("T2 ");
        desk.Key(F1 + 7);
        desk.Expect("everything in it?");
        desk.Type("d");
        desk.Settle(500);
        TfsVolume volume = Leave(desk);
        Assert.Equal("x\n", volume.ReadText(@"C:\T2\X.TXT"));
        Assert.False(volume.Exists(@"C:\T"));
    }

    [Fact]
    public void Copy_AsksBeforeItReplaces()
    {
        DeskSystem desk = InDesk();
        desk.Type("a");
        desk.Key(F1 + 4);
        desk.Type("\\B.C\n");
        desk.Expect("Replace it?");
        desk.Key(DeskSystem.Enter);
        TfsVolume volume = Leave(desk);
        Assert.StartsWith("int main", volume.ReadText(@"C:\T\B.C"));
    }

    [Fact]
    public void Open_TextGoesToEditAndBatchRuns_EachInAWindowOfItsOwn()
    {
        DeskSystem desk = InDesk();
        desk.Type("b\n");
        desk.Expect("return 7;");
        Assert.Contains("2 EDIT", desk.Rows[0]);
        desk.Key('X', alt: true);
        desk.Gone("return 7;");
        Assert.DoesNotContain("2 ", desk.Rows[0][20..60]);
        desk.Type("g\n");
        desk.Expect("it runs");
        desk.Expect("Enter closes");
        desk.Key(DeskSystem.Enter);
        desk.Gone("it runs");
        Leave(desk);
    }

    [Fact]
    public void WholeScreen_ProgramsTakeTurnsWithFiles()
    {
        Shell.ShellSystem shell = Shell.ShellSystem.Boot(SomeFiles);
        shell.Session.Type("files c:\\t\n");
        shell.Expect("F9 Drive");
        shell.Session.Type("g\n");
        shell.Expect("Press a key");
        Assert.Contains("it runs", shell.Screen);
        shell.Session.Type(" ");
        shell.Expect("F9 Drive");
        shell.Session.Type("b\n");
        shell.Expect("return 7;");
        shell.Session.Press('X', alt: true);
        shell.Expect("F9 Drive");
        shell.Session.Press(27);
        shell.Expect(@"C:\>");
        Assert.DoesNotContain("F9 Drive", shell.Screen);
        shell.CheckedVolume();
    }

    [Fact]
    public void View_ScrollsThroughAText()
    {
        string text = string.Concat(Enumerable.Range(1, 100).Select(i => $"line {i}\n"));
        DeskSystem desk = DeskSystem.Start("desk files c:\\t", (@"C:\T\LONG.TXT", text));
        desk.Expect("LONG.TXT");
        desk.Type("l");
        desk.Key(F1 + 2);
        desk.Expect("line 10");
        desk.Key(35);
        desk.Expect("line 100");
        desk.Key(DeskSystem.Escape);
        desk.Expect("F9 Drive");
        Leave(desk);
    }

    [Fact]
    public void Mouse_ChoosesAndOpens()
    {
        DeskSystem desk = InDesk();
        (int col, int row) = desk.Find("GO.BAT");
        desk.Click(col, row);
        desk.Mouse(col, row, 1);
        desk.Mouse(col, row);
        desk.Mouse(col, row, 1);
        desk.Mouse(col, row);
        desk.Expect("it runs");
        Leave2(desk);
    }

    private static void Leave2(DeskSystem desk)
    {
        desk.Expect("Enter closes");
        desk.Key(DeskSystem.Enter);
        desk.Gone("it runs");
        Leave(desk);
    }
}
