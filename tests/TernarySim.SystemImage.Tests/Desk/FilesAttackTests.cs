using TernarySim.Core;
using TernarySim.Machine;
using TernarySim.Storage;
using TernarySim.SystemImage.Tests.Kernel;
using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Desk;

/// <summary>FILES with programs that hold files open, broken programs, tiny windows and hasty fingers.</summary>
public sealed class FilesAttackTests
{
    private const int F1 = DeskSystem.F1;

    private const string Holder = """
        #include <dos.h>
        #include <stdio.h>
        int main(void) { dos_open("C:\\T\\SOURCE.TXT", O_READ); puts("held"); fflush(stdout); for (;;) dos_sleep(1000); }
        """;

    private static DeskSystem Files(params (string Path, string Text)[] files)
    {
        DeskSystem desk = DeskSystem.Start("desk files c:\\t", files);
        desk.Expect("F9 Drive");
        return desk;
    }

    private static void Shrink(DeskSystem desk, int cols, int rows)
    {
        desk.AltF(8);
        for (int i = 0; i < cols; i++)
        {
            desk.Key(DeskSystem.Left, ctrl: true);
        }
        for (int i = 0; i < rows; i++)
        {
            desk.Key(DeskSystem.Up, ctrl: true);
        }
        desk.Key(DeskSystem.Enter);
        desk.Settle();
    }

    [Fact]
    public void BrokenProgram_IsReportedAndLeavesNoEmptyWindow()
    {
        DeskSystem desk = Files((@"C:\T\BAD.EXE", "this is no program"));
        desk.Type("b\n");
        desk.Expect("Not a program");
        desk.Settle(500);
        Assert.Contains("Not a program", desk.Screen);
        Assert.DoesNotContain(" 2", desk.Rows[0][22..60]);
        desk.Key(DeskSystem.Enter);
        desk.Key(DeskSystem.Escape);
        desk.Leave();
    }

    [Fact]
    public void HastyEnter_OpensATextOnce()
    {
        DeskSystem desk = Files((@"C:\T\ONE.TXT", "only once\n"));
        desk.Type("o");
        for (int i = 0; i < 6; i++)
        {
            desk.Session.Type("\n");
        }
        desk.Expect("only once");
        desk.Settle(2000);
        Assert.Contains("2 EDIT", desk.Rows[0]);
        Assert.DoesNotContain("3 ", desk.Rows[0][22..60]);
    }

    [Fact]
    public void Move_ThatFails_LeavesTheTargetAlone()
    {
        DeskSystem desk = DeskSystem.Start("desk c:\\t\\hold", (@"C:\T\HOLD.EXE", Holder), (@"C:\T\SOURCE.TXT", "source"), (@"C:\T\TARGET.TXT", "precious"));
        desk.Expect("held");
        desk.Menu('t');
        desk.Type("files c:\\t\n");
        desk.Expect("F1 Keys");
        desk.Type("s");
        desk.Key(F1 + 5);
        desk.Type("TARGET.TXT\n");
        desk.Expect("Replace it?");
        desk.Type("r");
        desk.Expect("Access denied");
        desk.Key(DeskSystem.Enter);
        TfsVolume volume = desk.Shell.CheckedVolume();
        Assert.Equal("precious", volume.ReadText(@"C:\T\TARGET.TXT"));
        Assert.Equal("source", volume.ReadText(@"C:\T\SOURCE.TXT"));
        Assert.Equal(4, volume.List(@"C:\T").Count());          // HOLD.EXE, HOLD.SYM, SOURCE, TARGET, and nothing left over
    }

    [Fact]
    public void Move_ReplacesAfterAQuestion()
    {
        DeskSystem desk = Files((@"C:\T\SOURCE.TXT", "source"), (@"C:\T\TARGET.TXT", "old"));
        desk.Type("s");
        desk.Key(F1 + 5);
        desk.Type("TARGET.TXT\n");
        desk.Expect("Replace it?");
        desk.Type("r");
        desk.Gone("SOURCE.TXT");
        TfsVolume volume = desk.Shell.CheckedVolume();
        Assert.Equal("source", volume.ReadText(@"C:\T\TARGET.TXT"));
        Assert.Single(volume.List(@"C:\T"));
    }

    private static DeskSystem Replace(ShellSystem shell, string target, int key = F1 + 5)
    {
        DeskSystem desk = DeskSystem.Start(shell, "desk files c:\\t");
        desk.Expect("F9 Drive");
        desk.Type("s");
        desk.Key(key);
        desk.Type(target + "\n");
        desk.Expect("Replace it?");
        desk.Type("r");
        desk.Settle(1000);
        return desk;
    }

    /// <summary>
    /// The power fails after any of the sectors that the move writes. The two names are in different sectors of a long folder, in
    /// either order, or in two folders. TARGET.TXT is always there, as the old file or as the new one, and no text is lost.
    /// </summary>
    [Theory]
    [InlineData(@"C:\T\TARGET.TXT", true)]
    [InlineData(@"C:\T\TARGET.TXT", false)]
    [InlineData(@"C:\U\TARGET.TXT", true)]
    public void Move_ThatReplaces_SurvivesAPowerCutAtAnyMoment(string target, bool sourceFirst)
    {
        string source = new string('s', 2000);
        string old = new string('o', 3000);
        RecordingDisk? recorder = null;
        ShellSystem shell = ShellSystem.Boot(volume =>
        {
            volume.MakeDirectory(@"C:\U");
            volume.WriteText(sourceFirst ? @"C:\T\SOURCE.TXT" : target, sourceFirst ? source : old);
            for (int i = 0; i < 60; i++)
            {
                volume.WriteText($@"C:\{(i < 30 ? 'T' : 'U')}\F{i}", "f");
            }
            volume.WriteText(sourceFirst ? target : @"C:\T\SOURCE.TXT", sourceFirst ? old : source);
        }, disk => recorder = new RecordingDisk(disk));
        DeskSystem desk = Replace(shell, target);
        TfsVolume end = desk.Shell.CheckedVolume();
        Assert.Equal(source, end.ReadText(target));
        Assert.False(end.Exists(@"C:\T\SOURCE.TXT"));
        Assert.Equal(60 + 1, end.List(@"C:\T").Count() + end.List(@"C:\U").Count());
        recorder!.AfterEachWrite((volume, story) =>
        {
            Assert.True(volume.Exists(target), $"{story}: the target is gone; there is {string.Join(' ', volume.List(@"C:\T").Concat(volume.List(@"C:\U")).Select((TfsEntry e) => e.Name).Where(name => name[0] != 'F' || name.Contains('$')))}");
            string now = volume.ReadText(target);
            Assert.True(now == source || now == old && volume.ReadText(@"C:\T\SOURCE.TXT") == source, $"{story}: {now.Length} trytes");
        });
    }

    /// <summary>That name was used for the old file while it was set aside. It may be there from then, or be anybody's.</summary>
    [Fact]
    public void Move_ThatReplaces_LeavesAFileWithTheNameOfTheOldHelperAlone()
    {
        DeskSystem desk = Replace(ShellSystem.Boot((@"C:\T\SOURCE.TXT", "source"), (@"C:\T\TARGET.TXT", "old"), (@"C:\T\FILES$$$.OLD", "mine")), "TARGET.TXT");
        TfsVolume volume = desk.Shell.CheckedVolume();
        Assert.Equal("source", volume.ReadText(@"C:\T\TARGET.TXT"));
        Assert.Equal("mine", volume.ReadText(@"C:\T\FILES$$$.OLD"));
        Assert.Equal(2, volume.List(@"C:\T").Count());
    }

    /// <summary>To the same drive a move needs no room; from H to a full drive C it does not work, and nothing has changed.</summary>
    [Fact]
    public void Replacing_OnAFullDisk()
    {
        ShellSystem Full()
        {
            return ShellSystem.Boot(volume =>
            {
                volume.WriteText(@"C:\T\SOURCE.TXT", new string('s', 9 * 729));
                volume.WriteText(@"C:\T\TARGET.TXT", "old");
                volume.WriteText(@"C:\FILL", new string('f', 729 * (volume.FreeSectors - 3)));
            });
        }
        TfsVolume moved = Replace(Full(), "TARGET.TXT").Shell.CheckedVolume();
        Assert.Equal(new string('s', 9 * 729), moved.ReadText(@"C:\T\TARGET.TXT"));
        DeskSystem desk = Replace(Full(), "TARGET.TXT", F1 + 4);
        Assert.Contains("disk is full", desk.Screen);
        TfsVolume copied = desk.Shell.CheckedVolume();
        Assert.Equal("old", copied.ReadText(@"C:\T\TARGET.TXT"));
        Assert.Equal(2, copied.List(@"C:\T").Count());
    }

    /// <summary>Drive C cannot be read in the middle of the source.</summary>
    private sealed class BadSectors(MemoryDisk disk) : ISectorStore
    {
        public int From { get; set; } = int.MaxValue;

        public int SectorCount => disk.SectorCount;

        public void ReadSector(int sector, Span<short> destination)
        {
            if (sector >= From && sector < From + 5)
            {
                throw new IOException("read error");
            }
            disk.ReadSector(sector, destination);
        }

        public void WriteSector(int sector, ReadOnlySpan<short> source)
        {
            disk.WriteSector(sector, source);
        }
    }

    /// <summary>From drive to drive a move is a copy. When the source cannot be read to its end, the old file stays, on drive H as well.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Replacing_OnDriveH_WithASource(bool readable)
    {
        string shared = Directory.CreateTempSubdirectory("ternarysim-files-").FullName;
        try
        {
            using HostFolder host = new HostFolder(shared);
            string target = Path.Combine(shared, "TARGET.TXT");
            string text = new string('s', 30 * 729);
            File.WriteAllText(target, "old");
            ShellSystem shell = ShellSystem.Boot(host, (@"C:\T\SOURCE.TXT", text));
            int start = TfsVolume.Open(shell.Disk).List(@"C:\T").Single().Start;
            // 2026-12-26: the shells of the other screens may still be loading, and a change of the disk drops a transfer that is under way.
            Assert.True(shell.Session.RunUntil(s => s.Computer.Disk.Status != DiskController.Busy));
            shell.Session.Computer.Disk.Insert(new BadSectors(shell.Disk) { From = readable ? int.MaxValue : start + 25 });
            DeskSystem desk = Replace(shell, @"H:\TARGET.TXT");
            Assert.Equal(!readable, desk.Screen.Contains("Problem"));
            Assert.Equal(readable ? text : "old", File.ReadAllText(target));
            Assert.Single(Directory.GetFiles(shared));
            Assert.Equal(!readable, desk.Shell.CheckedVolume().Exists(@"C:\T\SOURCE.TXT"));
        }
        finally
        {
            Directory.Delete(shared, true);
        }
    }

    [Fact]
    public void Move_ThatReplaces_InsideOfDriveH()
    {
        string shared = Directory.CreateTempSubdirectory("ternarysim-files-").FullName;
        try
        {
            using HostFolder host = new HostFolder(shared);
            File.WriteAllText(Path.Combine(shared, "SOURCE.TXT"), "source");
            File.WriteAllText(Path.Combine(shared, "TARGET.TXT"), "old");
            DeskSystem desk = DeskSystem.Start(ShellSystem.Boot(host), "desk files h:\\");
            desk.Expect("SOURCE.TXT");
            desk.Type("s");
            desk.Key(F1 + 5);
            desk.Type("TARGET.TXT\n");
            desk.Expect("Replace it?");
            desk.Type("r");
            desk.Gone("SOURCE.TXT");
            Assert.Equal("source", File.ReadAllText(Path.Combine(shared, "TARGET.TXT")));
            Assert.Single(Directory.GetFiles(shared));
        }
        finally
        {
            Directory.Delete(shared, true);
        }
    }

    [Fact]
    public void CopyTo_TakesANameAndAWholePathBehindTheFolderThatIsThere()
    {
        DeskSystem desk = Files((@"C:\T\A.TXT", "a"));
        desk.Type("a");
        desk.Key(F1 + 4);
        desk.Type("B.TXT\n");
        desk.Expect("B.TXT");
        desk.Key(F1 + 4);
        desk.Type("C:\\C.TXT\n");
        desk.Settle();
        TfsVolume volume = desk.Shell.CheckedVolume();
        Assert.True(volume.Exists(@"C:\T\B.TXT"));
        Assert.True(volume.Exists(@"C:\C.TXT"));
    }

    [Fact]
    public void ReadAgain_KeepsTheChosenNameWhenOthersHaveCome()
    {
        DeskSystem desk = Files((@"C:\T\M.TXT", "m\n"));
        desk.Type("m");
        desk.Menu('r');
        desk.Type("echo x > c:\\t\\a.txt\n");
        desk.Settle(1000);
        desk.Key('R', ctrl: true);
        desk.Expect("a.txt");
        desk.Key(F1 + 7);
        desk.Expect("Delete M.TXT?");
    }

    [Fact]
    public void SmallestWindow_StillShowsTheListAndItsQuestions()
    {
        DeskSystem desk = Files((@"C:\T\A.TXT", "a"), (@"C:\T\B.TXT", "b"));
        Shrink(desk, 12, 7);
        desk.Mouse(8, 5, 0, 3);
        desk.Mouse(8, 5, 0, -3);
        desk.Mouse(79, 20);
        desk.Type("a");
        Assert.Contains("A.TXT", desk.Screen);
        desk.Type("b");
        Assert.Contains("B.TXT", desk.Screen);
        desk.Key(F1 + 7);
        Assert.Contains("Delete B.TXT?", desk.Screen);
        Assert.Contains("Delete", desk.Rows[desk.Find("Delete B.TXT?").Row + 1]);
        Assert.Contains("Keep", desk.Screen);
        desk.Type("d");
        desk.Settle();
        TfsVolume volume = desk.Shell.CheckedVolume();
        Assert.False(volume.Exists(@"C:\T\B.TXT"));
        Assert.True(volume.Exists(@"C:\T\A.TXT"));
        desk.Key(F1 + 6);
        desk.Type("NEW");
        Assert.Contains("NEW", desk.Screen);
        desk.Key(DeskSystem.Escape);
    }

    [Fact]
    public void ClickOnAWordInTheLastRow_DoesWhatItSays()
    {
        DeskSystem desk = Files((@"C:\T\SUB\IN.TXT", "a"));
        Shrink(desk, 5, 0);
        desk.Type("s");
        (int col, int row) = desk.Find("Enter Open");
        desk.Click(col + 7, row);
        desk.Expect("IN.TXT");
        (col, row) = desk.Find("F1 Keys");
        desk.Click(col + 4, row);
        desk.Expect("one folder up");
        desk.Key(DeskSystem.Escape);
        (col, row) = desk.Find("Esc End");
        desk.Click(col + 5, row);
        desk.Gone("IN.TXT");
    }

    [Fact]
    public void LongPath_InANarrowWindow_ShowsItsEnd()
    {
        DeskSystem desk = DeskSystem.Start("desk files c:\\t\\ALONGFOLDERNAME1\\ALONGFOLDERNAME2", (@"C:\T\ALONGFOLDERNAME1\ALONGFOLDERNAME2\X.TXT", "x"));
        desk.Expect("F9 Drive");
        Shrink(desk, 9, 0);
        Assert.Contains("ALONGFOLDERNAME2", desk.Rows[3]);
    }
}
