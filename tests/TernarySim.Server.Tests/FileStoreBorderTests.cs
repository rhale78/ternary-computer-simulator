using System.Diagnostics;
using System.Text;
using TernarySim.Server.Debug;
using TernarySim.Server.Web;

namespace TernarySim.Server.Tests;

/// <summary>The browser's view of drive H: when the folder changes under its hands, and when the computer refuses.</summary>
public sealed class FileStoreBorderTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("tern-files").FullName;
    private readonly SharedFolder _share;
    private readonly FileStore _files;

    public FileStoreBorderTests()
    {
        _share = new SharedFolder(Path.Combine(_temp, "shared"));
        // Drive C and the machine are not asked for anything on drive H.
        _files = new FileStore(_share, null!, null!);
    }

    public void Dispose()
    {
        Directory.Delete(_temp, true);
    }

    /// <summary>Between the check of the path and the work, a folder on the way is moved away and a link takes its place.</summary>
    [Theory]
    [InlineData("read")]
    [InlineData("write")]
    [InlineData("write new")]
    [InlineData("delete")]
    [InlineData("delete folder")]
    [InlineData("make folder")]
    public async Task A_folder_that_becomes_a_link_leads_nowhere(string order)
    {
        string outside = Path.Combine(_temp, "outside");
        string folder = Path.Combine(_share.Root, "folder");
        foreach (string place in (string[])[outside, folder])
        {
            Directory.CreateDirectory(Path.Combine(place, "empty"));
            File.WriteAllText(Path.Combine(place, "x.txt"), Path.GetFileName(place));
        }
        bool swapped = false;
        _share.AfterCheck = () =>
        {
            _share.AfterCheck = null;
            MoveAway(folder, Path.Combine(_share.Root, "away"));
            MakeLink(folder, outside);
            swapped = true;
        };
        try
        {
            ApiException refused = await Assert.ThrowsAsync<ApiException>(() => Do(order));
            Assert.True(swapped);
            Assert.Equal(409, refused.Status);
            Assert.Equal("outside", File.ReadAllText(Path.Combine(outside, "x.txt")));
            Assert.Equal(["empty", "x.txt"], Directory.GetFileSystemEntries(outside).Select(Path.GetFileName).Order());
        }
        finally
        {
            Directory.Delete(folder);
        }
    }

    /// <summary>A write-protected file or one that another program holds is no fault of the server.</summary>
    [Fact]
    public async Task What_the_computer_refuses_is_said()
    {
        string file = Path.Combine(_share.Root, "x.txt");
        File.WriteAllText(file, "old");
        File.SetAttributes(file, FileAttributes.ReadOnly);
        Assert.Equal(409, (await Assert.ThrowsAsync<ApiException>(() => _files.Write(@"H:\x.txt", [1]))).Status);
        Assert.Equal(409, (await Assert.ThrowsAsync<ApiException>(() => _files.Delete(@"H:\x.txt"))).Status);
        File.SetAttributes(file, FileAttributes.Normal);
        using (FileStream held = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Equal(409, Assert.Throws<ApiException>(() => _files.Read(@"H:\x.txt")).Status);
            Assert.Equal(409, (await Assert.ThrowsAsync<ApiException>(() => _files.Write(@"H:\x.txt", [1]))).Status);
        }
        Assert.Equal("old", File.ReadAllText(file));
    }

    /// <summary>An upload never empties the file that it replaces: until the new one is complete, the old one is there.</summary>
    [Fact]
    public async Task The_old_file_stays_until_the_new_one_is_complete()
    {
        string file = Path.Combine(_share.Root, "x.txt");
        File.WriteAllText(file, "old");
        string? before = null;
        string[] names = [];
        _share.BeforeReplacing = () =>
        {
            using FileStream now = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using StreamReader reader = new StreamReader(now);
            before = reader.ReadToEnd();
            names = Directory.GetFiles(_share.Root);
        };
        await _files.Write(@"H:\x.txt", Encoding.UTF8.GetBytes("new"));
        Assert.Equal("old", before);
        Assert.Equal(2, names.Length);
        Assert.Equal("new", File.ReadAllText(file));
        Assert.Single(Directory.GetFiles(_share.Root));
    }

    [Fact]
    public async Task Everything_else_works_as_before()
    {
        await _files.MakeFolder(@"H:\a");
        await _files.Write(@"H:\a\x.txt", Encoding.UTF8.GetBytes("a long text"));
        await _files.Write(@"H:\a\x.txt", Encoding.UTF8.GetBytes("short"));
        Assert.Equal("short", Encoding.UTF8.GetString(_files.Read(@"H:\a\x.txt")));
        Assert.Equal(409, (await Assert.ThrowsAsync<ApiException>(() => _files.Delete(@"H:\a"))).Status);
        await _files.Delete(@"H:\a\x.txt");
        await _files.Delete(@"H:\a");
        Assert.Empty(Directory.GetFileSystemEntries(_share.Root));
    }

    private Task Do(string order)
    {
        return order switch
        {
            "read" => Task.Run(() => _files.Read(@"H:\folder\x.txt")),
            "write" => _files.Write(@"H:\folder\x.txt", [65]),
            "write new" => _files.Write(@"H:\folder\new.txt", [65]),
            "delete" => _files.Delete(@"H:\folder\x.txt"),
            "delete folder" => _files.Delete(@"H:\folder\empty"),
            _ => _files.MakeFolder(@"H:\folder\new"),
        };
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

    /// <summary>A junction, because symbolic links need a privilege on Windows.</summary>
    private static void MakeLink(string link, string target)
    {
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(link, target);
            return;
        }
        ProcessStartInfo start = new ProcessStartInfo("cmd.exe") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true };
        foreach (string argument in (string[])["/c", "mklink", "/J", link, target])
        {
            start.ArgumentList.Add(argument);
        }
        using Process process = Process.Start(start)!;
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }
}
