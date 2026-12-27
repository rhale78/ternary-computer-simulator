using TernarySim.Core;

namespace TernarySim.Storage.Tests;

/// <summary>Where the shared folder ends, for unusual folders and for names that the system reads in its own way.</summary>
public sealed class HostFolderBorderTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly string _shared;
    private readonly HostFolder _host;

    public HostFolderBorderTests()
    {
        _shared = _temp.File("shared");
        _host = new HostFolder(_shared);
    }

    public void Dispose()
    {
        _host.Dispose();
        _temp.Dispose();
    }

    private string Shared(string name)
    {
        return Path.Combine(_shared, name.Replace('\\', Path.DirectorySeparatorChar));
    }

    /// <summary>Every way to reach a file is refused, and the file that the path could be mistaken for stays as it is.</summary>
    private void AssertRefused(string path, string other)
    {
        string before = File.ReadAllText(other);
        for (int mode = 0; mode <= 2; mode++)
        {
            Assert.Equal(HostError.Denied, _host.Open(path, mode, true));
        }
        Assert.Equal(HostError.Denied, _host.Stat(path, new short[TfsEntry.Length]));
        Assert.Equal(HostError.Denied, _host.Delete(path));
        Assert.Equal(HostError.Denied, _host.Rename(path, "new"));
        Assert.Equal(before, File.ReadAllText(other));
    }

    /// <summary>A drive root keeps its separator when other folders lose theirs.</summary>
    [Theory]
    [InlineData("H:/", "H:/", true)]
    [InlineData("H:/", "H:/x.txt", true)]
    [InlineData("H:/", "H:/a/x.txt", true)]
    [InlineData("H:/", "C:/x.txt", false)]
    [InlineData("/", "/x.txt", true)]
    [InlineData("//?/H:/", "//?/H:/x.txt", true)]
    [InlineData("H:/share", "H:/share", true)]
    [InlineData("H:/share", "H:/share/x.txt", true)]
    [InlineData("H:/share", "H:/shared/x.txt", false)]
    [InlineData("H:/share", "H:/x.txt", false)]
    [InlineData("H:/share", "H:/", false)]
    [InlineData("//server/share", "//server/share/x.txt", true)]
    [InlineData("//server/share", "//server/share2/x.txt", false)]
    public void Only_what_lies_below_the_folder_is_inside(string root, string path, bool inside)
    {
        static string Native(string path)
        {
            return path.Replace('/', Path.DirectorySeparatorChar);
        }

        Assert.Equal(inside, HostFolder.IsInside(Native(root), Native(path)));
    }

    /// <summary>Other systems, and \\?\ paths, can make names that end in a space. Windows drops it and so finds another file.</summary>
    [Theory]
    [InlineData("data ", "data")]
    [InlineData("data.txt  ", "data.txt")]
    [InlineData("data. .", "data")]
    public void A_name_that_windows_shortens_does_not_reach_the_shorter_one(string odd, string plain)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        string exact = @"\\?\" + Shared(odd);
        File.WriteAllText(exact, "odd");
        File.WriteAllText(Shared(plain), "plain");
        try
        {
            AssertRefused(HostFolder.AliasOf(odd), Shared(plain));
            Assert.Equal("odd", File.ReadAllText(exact));
        }
        finally
        {
            File.Delete(exact);
        }
    }

    /// <summary>
    /// Many Windows drives give long names a second, short one like REPORT~1.TXT. It goes to another file when the first is
    /// deleted, and a program that makes a file of that name would overwrite the long one.
    /// </summary>
    [Fact]
    public void The_short_names_of_windows_are_not_used()
    {
        File.WriteAllText(Shared("report of the year.txt"), "long");
        string first = Path.GetFullPath(Shared("REPORT~1.TXT"));
        if (Path.GetFileName(first) != "report of the year.txt")
        {
            // This drive has no short names.
            return;
        }
        AssertRefused("REPORT~1.TXT", Shared("report of the year.txt"));
        AssertRefused("report~1.txt", Shared("report of the year.txt"));

        Directory.CreateDirectory(Shared("directory of files"));
        File.WriteAllText(Shared("directory of files/x"), "deep");
        AssertRefused("DIRECT~1/x", Shared("directory of files/x"));
        Assert.Equal(HostError.Denied, _host.Open("DIRECT~1/new", 1, false));
        Assert.Equal(HostError.Denied, _host.List("DIRECT~1", 0, new short[TfsEntry.Length]));
        Assert.Single(Directory.GetFiles(Shared("directory of files")));
    }

    /// <summary>
    /// Between the check of a path and the opening, somebody on the PC can put a link in the place of a folder. These paths have
    /// one from the start, which is what the opening then sees.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void A_file_behind_a_link_that_came_after_the_check_is_not_opened(int mode)
    {
        string outside = _temp.File("outside");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "x.txt"), "outside");
        HostFolderTests.MakeDirectoryLink(Shared("link"), outside);
        try
        {
            Assert.Throws<UnauthorizedAccessException>(() => HostFolder.OpenBelow(_shared, Shared(@"link\x.txt"), mode));
            // Free again, and still what it was.
            Assert.Equal("outside", File.ReadAllText(Path.Combine(outside, "x.txt")));
            File.Delete(Path.Combine(outside, "x.txt"));
        }
        finally
        {
            Directory.Delete(Shared("link"));
        }
    }

    /// <summary>The same for everything that goes by the name: the folder becomes a link after the check, before the work.</summary>
    [Theory]
    [InlineData("delete")]
    [InlineData("rename from")]
    [InlineData("rename to")]
    [InlineData("replace from")]
    [InlineData("replace to")]
    [InlineData("attributes")]
    [InlineData("create")]
    [InlineData("make directory")]
    [InlineData("remove directory")]
    public void A_folder_that_becomes_a_link_after_the_check_leads_nowhere(string order)
    {
        string outside = _temp.File("outside");
        Directory.CreateDirectory(Path.Combine(outside, "empty"));
        Directory.CreateDirectory(Shared(@"deep\folder\empty"));
        File.WriteAllText(Path.Combine(outside, "x.txt"), "outside");
        File.WriteAllText(Shared(@"deep\folder\x.txt"), "inside");
        File.WriteAllText(Shared("own.txt"), "own");
        _host.AfterCheck = () =>
        {
            _host.AfterCheck = null;
            MoveAway(Shared(@"deep\folder"), Shared("away"));
            HostFolderTests.MakeDirectoryLink(Shared(@"deep\folder"), outside);
        };
        int result = Do(order);
        Assert.Null(_host.AfterCheck);
        try
        {
            Assert.Equal(HostError.Denied, result);
            Assert.Equal("outside", File.ReadAllText(Path.Combine(outside, "x.txt")));
            Assert.Equal(FileAttributes.Normal, File.GetAttributes(Path.Combine(outside, "x.txt")) & ~FileAttributes.Archive | FileAttributes.Normal);
            Assert.Equal(["empty", "x.txt"], Directory.GetFileSystemEntries(outside).Select(Path.GetFileName).Order());
            Assert.Equal("own", File.ReadAllText(Shared("own.txt")));
        }
        finally
        {
            Directory.Delete(Shared(@"deep\folder"));
        }
    }

    /// <summary>Listing a folder removes what a crash left there, and that must not reach outside either.</summary>
    [Fact]
    public void Listing_a_folder_that_becomes_a_link_deletes_nothing_outside()
    {
        string outside = _temp.File("outside");
        Directory.CreateDirectory(outside);
        Directory.CreateDirectory(Shared("folder"));
        string foreign = Path.Combine(outside, "SAVE0123ABCD.$$$");
        File.WriteAllText(foreign, "outside");
        File.SetLastWriteTimeUtc(foreign, DateTime.UtcNow.AddDays(-1));
        _host.AfterCheck = () =>
        {
            _host.AfterCheck = null;
            MoveAway(Shared("folder"), Shared("away"));
            HostFolderTests.MakeDirectoryLink(Shared("folder"), outside);
        };
        int result = _host.List("folder", 0, new short[27]);
        try
        {
            Assert.Null(_host.AfterCheck);
            Assert.True(File.Exists(foreign));
            Assert.Equal(HostError.Denied, result);
        }
        finally
        {
            Directory.Delete(Shared("folder"));
        }
    }

    /// <summary>During the work nobody can move the folders on the way, not even one further up. Only Windows holds a folder that is open.</summary>
    [Theory]
    [InlineData("deep")]
    [InlineData(@"deep\folder")]
    public void The_folders_on_the_way_are_held_during_the_work(string moved)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        Directory.CreateDirectory(Shared(@"deep\folder"));
        File.WriteAllText(Shared(@"deep\folder\x.txt"), "inside");
        string? refusal = null;
        _host.WhileHeld = () => refusal = Record.Exception(() => Directory.Move(Shared(moved), Shared("away")))?.GetType().Name;
        Assert.Equal(0, _host.Delete(@"deep\folder\x.txt"));
        Assert.Equal("IOException", refusal);
        Assert.False(Directory.Exists(Shared("away")));
        _host.WhileHeld = null;
        MoveAway(Shared(moved), Shared("away"));
    }

    /// <summary>A virus scanner may look into a new folder for a moment, and nobody can move it meanwhile.</summary>
    private static void MoveAway(string folder, string target)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                Directory.Move(folder, target);
                return;
            }
            catch (IOException) when (attempt < 200)
            {
                Thread.Sleep(10);
            }
        }
    }

    private int Do(string order)
    {
        return order switch
        {
            "delete" => _host.Delete(@"deep\folder\x.txt"),
            "rename from" => _host.Rename(@"deep\folder\x.txt", "y.txt"),
            "rename to" => _host.Rename("own.txt", @"deep\folder\y.txt"),
            "replace from" => _host.Replace(@"deep\folder\x.txt", "own.txt"),
            "replace to" => _host.Replace("own.txt", @"deep\folder\x.txt"),
            "attributes" => _host.SetAttributes(@"deep\folder\x.txt", 3),
            "create" => _host.Open(@"deep\folder\new.txt", 1, true),
            "make directory" => _host.MakeDirectory(@"deep\folder\new"),
            _ => _host.RemoveDirectory(@"deep\folder\empty"),
        };
    }

    /// <summary>The person at the PC may share what they like: a link, a whole drive, a folder in another spelling.</summary>
    [Fact]
    public void Files_below_an_unusual_shared_folder_can_be_opened()
    {
        string link = _temp.File("link");
        HostFolderTests.MakeDirectoryLink(link, _shared);
        try
        {
            Directory.CreateDirectory(Shared("sub"));
            List<string> roots = [_shared, link, Path.GetPathRoot(_shared)!];
            if (OperatingSystem.IsWindows())
            {
                roots.AddRange([_shared.ToUpperInvariant(), @"\\?\" + _shared]);
            }
            foreach (string root in roots)
            {
                string file = Path.Combine(root == Path.GetPathRoot(_shared) ? _shared : root, "sub", "x.txt");
                using (FileStream made = HostFolder.OpenBelow(root, file, 1))
                {
                    made.WriteByte(1);
                }
                using (FileStream emptied = HostFolder.OpenBelow(root, file, 1))
                {
                    Assert.Equal(0, emptied.Length);
                    emptied.WriteByte(1);
                }
                using (FileStream read = HostFolder.OpenBelow(root, file, 0))
                {
                    Assert.Equal(1, read.Length);
                }
                File.Delete(file);
            }
        }
        finally
        {
            Directory.Delete(link);
        }
    }
}
