using TernarySim.Storage;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>UNDELETE: a deleted file keeps its name and its chain, negated, until something else needs the room.</summary>
public sealed class UndeleteTests
{
    private const string Long = "The quick brown fox jumps over the lazy dog. ";

    /// <summary>The file does not lie in one piece, so guessing its sectors, as DOS did, would give the wrong text.</summary>
    [Fact]
    public void A_deleted_file_in_pieces_comes_back_as_it_was()
    {
        string first = string.Concat(Enumerable.Repeat(Long, 40));
        ShellSystem system = ShellSystem.Boot((@"C:\T\ONE.TXT", first), (@"C:\T\WALL.TXT", first));
        Assert.Equal("", system.Run(@"cd \t"));
        system.Run("copy one.txt + wall.txt");
        string whole = Text(system, @"C:\T\ONE.TXT");
        Assert.True(whole.Length > first.Length);
        TfsEntry before = Entry(system, "ONE.TXT")!;
        system.Run("del one.txt");
        Assert.Null(Entry(system, "ONE.TXT"));
        string list = system.Run("undelete /l");
        Assert.Matches(@"ONE\.TXT +3600 ", list);
        Assert.Null(Entry(system, "ONE.TXT"));
        Assert.Contains("1 file is back", system.Run("undelete one.txt"));
        Assert.Equal(whole, Text(system, @"C:\T\ONE.TXT"));
        Assert.Equal(before, Entry(system, "ONE.TXT"));
        Assert.Contains("No problems found", system.Run("chkdsk"));
        Assert.Contains("no deleted file", system.Run("undelete"));
    }

    [Fact]
    public void It_asks_for_each_file_and_brings_back_what_the_user_wants()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\A.TXT", "a"), (@"C:\T\B.TXT", "b"), (@"C:\T\C.C", "c"), (@"C:\T\E.TXT", ""));
        system.Run(@"del \t\*.* /q");
        system.Session.Type("cls\nundelete \\t\\*.txt\n");
        system.Expect("A.TXT");
        system.Expect("(Y/N)?");
        system.Session.Type("n");
        system.Expect("B.TXT");
        system.Session.Type("y");
        system.Expect("E.TXT");
        system.Session.Type("y");
        system.Expect("2 files are back");
        Assert.DoesNotContain("C.C", system.Screen);
        Assert.Equal("b", system.Run(@"type \t\b.txt"));
        Assert.Null(Entry(system, "A.TXT"));
        Assert.Equal(0, Entry(system, "E.TXT")!.Size);
        Assert.Contains("2 files are back", system.Run(@"undelete \t /a"));
        Assert.Equal("a", Text(system, @"C:\T\A.TXT"));
    }

    [Fact]
    public void A_name_that_is_taken_is_not_overwritten()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\WALL", "x"));
        system.Run(@"cd \t");
        system.Run("echo old > a.txt");
        system.Run("echo wall > w.txt");
        system.Run("del a.txt");
        system.Run("echo wall > v.txt");        // takes the place of A.TXT in the directory
        system.Run("del w.txt");
        system.Run("md w.txt");                 // and this the place of W.TXT
        system.Run("del v.txt");
        system.Run("echo x > z.txt");
        system.Run("echo new > y.txt");
        system.Run("del y.txt");
        system.Run("ren z.txt y.txt");
        Assert.Contains("Y.TXT exists", system.Run("undelete /a"), StringComparison.OrdinalIgnoreCase);
        Assert.Equal("x ", Text(system, @"C:\T\y.txt").Trim('\n'));
        system.Run("ren y.txt z.txt");
        Assert.Contains("1 file is back", system.Run("undelete /a"));
        Assert.Equal("new", system.Run("type y.txt").Trim());
    }

    [Fact]
    public void Deleted_files_are_kept_while_there_is_other_room()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\A.TXT", "keep me"));
        system.Run(@"del \t\a.txt");
        system.Run(@"copy \bin\*.exe \samples");
        Assert.Contains("1 file is back", system.Run(@"undelete \t\a.txt"));
        Assert.Equal("keep me", system.Run(@"type \t\a.txt"));
    }

    [Theory]
    [InlineData("undelete h:\\x.txt", "drive C only")]
    [InlineData("undelete \\nowhere\\x.txt", "Directory not found")]
    [InlineData("undelete /z", "does not know the switch /z")]
    [InlineData("undelete /?", "UNDELETE")]
    public void It_says_what_it_cannot_do(string command, string answer)
    {
        Assert.Contains(answer, ShellSystem.Boot().Run(command), StringComparison.OrdinalIgnoreCase);
    }

    private static TfsVolume Volume(ShellSystem system)
    {
        system.Session.RunFor(20_000_000);
        TfsVolume volume = TfsVolume.Open(system.Disk);
        Assert.Empty(volume.Check());
        return volume;
    }

    private static TfsEntry? Entry(ShellSystem system, string name)
    {
        return Volume(system).List(@"C:\T").SingleOrDefault(e => e.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    private static string Text(ShellSystem system, string path)
    {
        return new string([.. Volume(system).ReadFile(path).Select(t => (char)t)]);
    }
}
