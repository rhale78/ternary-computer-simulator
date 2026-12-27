using TernarySim.Storage;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>Drive H:, a real folder, through the commands of the shell.</summary>
public sealed class SharedFolderTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("ternarysim-shell-").FullName;

    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    [Fact]
    public void FilesGoBothWays_AndTheOrdinaryCommandsWork()
    {
        File.WriteAllText(Path.Combine(_folder, "one.txt"), "first\nsecond\n");
        File.WriteAllText(Path.Combine(_folder, "two.txt"), "zwei\n");
        using HostFolder host = new(_folder);
        ShellSystem system = ShellSystem.Boot(host, (@"C:\T\A.TXT", "alpha\nbeta\n"));
        Assert.Equal("", system.Run("h:"));
        string list = system.Run("dir");
        Assert.Contains("a folder on the computer", list);
        Assert.Matches(@"one\.txt +13 ", list);
        Assert.Contains("2 file(s)", list);
        Assert.Equal("first\nsecond", system.Run("type one.txt"));
        Assert.EndsWith("1 file copied", system.Run(@"copy c:\t\a.txt"));
        Assert.Equal("alpha\nbeta\n", File.ReadAllText(Path.Combine(_folder, "A.TXT")).Replace("\r\n", "\n"));
        Assert.EndsWith("2 files copied", system.Run(@"copy *o*.txt c:\t"));
        Assert.EndsWith("1 file copied", system.Run(@"copy c:\bin\mem.exe"));
        Assert.Contains("Memory for programs", system.Run(@"h:\mem"));
        Assert.Equal("", system.Run(@"md x\y"));
        Assert.Equal("", system.Run("sort one.txt /r > x\\y\\s.txt"));
        Assert.Equal("second\nfirst", system.Run(@"type x\y\s.txt"));
        Assert.Equal("", system.Run("ren two.txt drei.txt"));
        Assert.Equal("", system.Run("del a.txt mem.*"));
        Assert.Contains("not empty", system.Run("rd x"));
        Assert.Contains("whole disk", system.Run(@"rd h:\ /s /q"));
        Assert.Equal("", system.Run("rd x /s /q"));
        Assert.Contains("onto itself", system.Run(@"copy one.txt h:\ONE.TXT"));
        Assert.Equal(["drei.txt", "one.txt"], Directory.GetFileSystemEntries(_folder).Select(p => Path.GetFileName(p)).Order());
        Assert.Equal("", system.Run(@"cd c:\t"));
        Assert.Equal("A.TXT\none.txt\ntwo.txt", system.Run("dir /b"));
        Assert.Contains("not a valid name", system.Run("copy one.txt \"h:a<b\""));
        system.CheckedVolume();
    }

    /// <summary>A .DAT file is bytes on drive H:. Until 2026-12-25 every other value was cut to a byte, and COPY said that all went well.</summary>
    [Fact]
    public void Copy_says_so_when_the_file_cannot_hold_the_values()
    {
        File.WriteAllText(Path.Combine(_folder, "N.DAT"), "old");
        using HostFolder host = new(_folder);
        ShellSystem system = ShellSystem.Boot(host);
        string output = system.Run(@"copy c:\bin\mem.exe h:\n.dat /y");
        Assert.Contains("cannot hold this content", output);
        Assert.DoesNotContain("1 file copied", output);
        Assert.Equal("old", File.ReadAllText(Path.Combine(_folder, "N.DAT")));
    }
}
