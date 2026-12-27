using System.Text;
using TernarySim.Core;

namespace TernarySim.Storage.Tests;

/// <summary>A file of drive H that is replaced: the old one stays until the new one is complete.</summary>
public sealed class HostFolderSaveTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly string _shared;
    private readonly HostFolder _host;

    public HostFolderSaveTests()
    {
        _shared = _temp.File("shared");
        Directory.CreateDirectory(_shared);
        _host = new HostFolder(_shared, new HostLimits { Growth = 5000, Spare = 0 });
    }

    public void Dispose()
    {
        _host.Dispose();
        _temp.Dispose();
    }

    private string Shared(string name)
    {
        return Path.Combine(_shared, name);
    }

    /// <summary>Also while the bridge has the file open.</summary>
    private string Now(string name)
    {
        using FileStream file = new(Shared(name), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using StreamReader reader = new(file, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private int Begin(string name, string text)
    {
        int handle = _host.Open(name, 1, false);
        Assert.True(handle > 0, $"open gave {handle}");
        Assert.Equal(text.Length, _host.Write(handle, TryteText.Encode(text)));
        return handle;
    }

    /// <summary>A text from Windows that is changed on the machine stays a text from Windows.</summary>
    [Theory]
    [InlineData("a\r\nb\r\n", "one\r\ntwo\r\n")]
    [InlineData("a\nb\n", "one\ntwo\n")]
    [InlineData("a\nb\r\n", "one\ntwo\n")]
    [InlineData("no end", "one\ntwo\n")]
    [InlineData("", "one\ntwo\n")]
    public void A_saved_text_keeps_its_kind_of_line_ends(string old, string saved)
    {
        File.WriteAllText(Shared("x.txt"), old);
        Assert.Equal(0, _host.Close(Begin("x.txt", "one\ntwo\n")));
        Assert.Equal(saved, Now("x.txt"));
    }

    [Fact]
    public void An_added_line_ends_like_the_others()
    {
        File.WriteAllText(Shared("x.txt"), "a\r\nb\r\n");
        int handle = _host.Open("x.txt", 2, false);
        Assert.Equal(4, _host.Seek(handle, 4));
        Assert.Equal(2, _host.Write(handle, TryteText.Encode("c\n")));
        Assert.Equal(0, _host.Close(handle));
        Assert.Equal("a\r\nb\r\nc\r\n", Now("x.txt"));
    }

    /// <summary>The line ends that the program does not see take up room, too.</summary>
    [Fact]
    public void Both_characters_of_a_line_end_count_against_the_limit()
    {
        File.WriteAllText(Shared("x.txt"), "a\r\n");
        int handle = _host.Open("x.txt", 1, false);
        Assert.Equal(-6, _host.Write(handle, TryteText.Encode(new string('\n', 3000))));
        _host.Close(handle);
        Assert.Equal("a\r\n", Now("x.txt"));
    }

    private string[] Listed()
    {
        List<string> names = [];
        short[] entry = new short[27];
        for (int i = 0; _host.List("", i, entry) == 1; i++)
        {
            names.Add(TfsEntry.Read(entry).Name);
        }
        return [.. names];
    }

    [Theory]
    [InlineData("x.txt", false)]
    [InlineData("x.dat", true)]
    [InlineData("x.exe", false)]
    public void The_old_file_stays_until_the_new_one_is_closed(string name, bool binary)
    {
        File.WriteAllText(Shared(name), "old!");
        int handle = _host.Open(name, 1, binary);
        Assert.Equal("old!", Now(name));
        Assert.Equal(3, _host.Write(handle, [65, 66, 67]));
        Assert.Equal("old!", Now(name));
        Assert.Equal([name], Listed());
        Assert.Equal(0, _host.Close(handle));
        Assert.Equal(name == "x.exe" ? "A\0B\0C\0" : "ABC", Now(name));
        Assert.Equal([name], Directory.GetFiles(_shared).Select(Path.GetFileName));
    }

    [Fact]
    public void A_file_that_is_begun_and_closed_is_empty()
    {
        File.WriteAllText(Shared("x.txt"), "old");
        Assert.Equal(0, _host.Close(_host.Open("x.txt", 1, false)));
        Assert.Equal("", Now("x.txt"));
    }

    /// <summary>A reset or power-off in the middle of writing.</summary>
    [Fact]
    public void What_was_never_closed_does_not_replace_anything()
    {
        File.WriteAllText(Shared("x.txt"), "old");
        Begin("x.txt", "half");
        Begin("new.txt", "half");
        _host.CloseAll();
        Assert.Equal("old", Now("x.txt"));
        Assert.Equal("half", Now("new.txt"));
        Assert.Equal(2, Directory.GetFiles(_shared).Length);
    }

    [Fact]
    public void Discard_brings_the_old_file_back()
    {
        File.WriteAllText(Shared("x.txt"), "old");
        Assert.Equal(0, _host.Discard(Begin("x.txt", "half"), true));
        Assert.Equal("old", Now("x.txt"));
        Assert.Equal(0, _host.Discard(Begin("a.txt", "half"), true));
        Assert.Equal(["x.txt"], Directory.GetFiles(_shared).Select(Path.GetFileName));
        Assert.Equal(0, _host.Discard(Begin("a.txt", "half"), false));
        Assert.Equal("half", Now("a.txt"));

        int handle = _host.Open("x.txt", 0, false);
        Assert.Equal(HostError.Failed, _host.Discard(handle, true));
        Assert.Equal(HostError.BadHandle, _host.Close(handle));
        Assert.Equal(HostError.BadHandle, _host.Discard(handle, true));
        Assert.Equal("old", Now("x.txt"));
    }

    [Theory]
    [InlineData("x.txt", false)]
    [InlineData("x.dat", true)]
    public void What_did_not_fit_does_not_replace_anything(string name, bool binary)
    {
        File.WriteAllText(Shared(name), "old");
        int handle = _host.Open(name, 1, binary);
        Assert.Equal(1000, _host.Write(handle, new short[1000]));
        Assert.Equal(HostError.DiskFull, _host.Write(handle, new short[6000]));
        Assert.Equal(HostError.DiskFull, _host.Close(handle));
        Assert.Equal("old", Now(name));
        Assert.Single(Directory.GetFiles(_shared));
        // The thrown away file does not count any more.
        handle = _host.Open(name, 1, binary);
        Assert.Equal(4900, _host.Write(handle, new short[4900]));
        Assert.Equal(0, _host.Close(handle));
        Assert.Equal(4900, new FileInfo(Shared(name)).Length);
    }

    /// <summary>A text file is written as a whole, also when only a line was added.</summary>
    [Fact]
    public void A_text_that_is_added_to_stays_whole()
    {
        File.WriteAllText(Shared("log.txt"), "one\n");
        string? before = null;
        _host.BeforeReplacing = () => before = Now("log.txt");
        int handle = _host.Open("log.txt", 2, false);
        _host.Seek(handle, 4);
        _host.Write(handle, TryteText.Encode("two\n"));
        Assert.Equal(0, _host.Close(handle));
        Assert.Equal("one\n", before);
        Assert.Equal("one\ntwo\n", Now("log.txt"));
        Assert.Single(Directory.GetFiles(_shared));
    }

    /// <summary>Windows does not give the name of a file away that another program is reading.</summary>
    [Theory]
    [InlineData("x.txt", false)]
    [InlineData("x.dat", true)]
    public void A_file_that_somebody_looks_at_can_be_replaced(string name, bool binary)
    {
        File.WriteAllText(Shared(name), "a long old text");
        using (FileStream viewer = new(Shared(name), FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            int handle = _host.Open(name, 1, binary);
            _host.Write(handle, [65, 66, 67]);
            Assert.Equal(0, _host.Close(handle));
        }
        Assert.Equal("ABC", Now(name));
        Assert.Single(Directory.GetFiles(_shared));
    }

    [Fact]
    public void The_new_file_is_as_hidden_as_the_old_one()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        File.WriteAllText(Shared("x.txt"), "old");
        File.SetAttributes(Shared("x.txt"), FileAttributes.Hidden | FileAttributes.System);
        Assert.Equal(0, _host.Close(Begin("x.txt", "new")));
        Assert.Equal("new", Now("x.txt"));
        Assert.Equal(FileAttributes.Hidden | FileAttributes.System, File.GetAttributes(Shared("x.txt")) & (FileAttributes.Hidden | FileAttributes.System));
    }

    [Fact]
    public void The_name_keeps_its_spelling()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        File.WriteAllText(Shared("Read Me.TXT"), "old");
        Assert.Equal(0, _host.Close(Begin("read me.txt", "new")));
        Assert.Equal(["Read Me.TXT"], Directory.GetFiles(_shared).Select(Path.GetFileName));
        Assert.Equal(0, _host.Close(Begin("other.txt", "newer")));
        Assert.Equal(0, _host.Replace("other.txt", "READ me.txt"));
        Assert.Equal(["Read Me.TXT"], Directory.GetFiles(_shared).Select(Path.GetFileName));
        Assert.Equal("newer", Now("Read Me.TXT"));
    }

    /// <summary>2026-12-25: such a tryte was cut to a byte or became a question mark, and the program was told that all went well.</summary>
    [Theory]
    [InlineData("a.dat", -1)]
    [InlineData("a.bin", 256)]
    [InlineData("a.wav", 9841)]
    [InlineData("a.txt", -7)]
    public void A_tryte_that_the_file_cannot_hold_is_refused_and_the_old_file_stays(string name, int tryte)
    {
        File.WriteAllText(Shared(name), "old");
        int file = _host.Open(name, 1, !name.EndsWith(".txt", StringComparison.Ordinal));
        Assert.Equal(2, _host.Write(file, [65, 66]));
        Assert.Equal(HostError.Unfit, _host.Write(file, [67, (short)tryte]));
        Assert.Equal(HostError.Unfit, _host.Close(file));
        Assert.Equal("old", File.ReadAllText(Shared(name)));
    }

    /// <summary>The answer to a program that writes one more new file. An entry counts 1024 bytes.</summary>
    private int WriteMore(int size)
    {
        int handle = _host.Open("more.dat", 1, true);
        return handle < 0 ? handle : _host.Write(handle, new short[size]);
    }

    [Fact]
    public void Both_files_count_as_long_as_both_are_there()
    {
        File.WriteAllText(Shared("x.dat"), new string('o', 3000));
        int handle = _host.Open("x.dat", 1, true);
        Assert.Equal(3500, _host.Write(handle, new short[3500]));
        Assert.Equal(HostError.DiskFull, WriteMore(1000));
        _host.CloseAll();
        Assert.Equal(3000, new FileInfo(Shared("x.dat")).Length);
    }

    [Fact]
    public void The_old_file_stops_counting_when_it_is_replaced()
    {
        File.WriteAllText(Shared("x.dat"), new string('o', 3000));
        int handle = _host.Open("x.dat", 1, true);
        Assert.Equal(3500, _host.Write(handle, new short[3500]));
        Assert.Equal(0, _host.Close(handle));
        Assert.Equal(3400, WriteMore(3400));
    }

    [Fact]
    public void A_replacement_that_fails_at_the_end_is_counted_back_once()
    {
        File.WriteAllText(Shared("x.txt"), "old");
        int handle = _host.Open("x.txt", 1, false);
        // The line ends lose a byte each when they are saved.
        Assert.Equal(2000, _host.Write(handle, [.. Enumerable.Range(0, 2000).Select(i => (short)(i % 2 == 0 ? 13 : 10))]));
        _host.BeforeReplacing = () => throw new IOException("refused");
        Assert.Equal(HostError.Failed, _host.Close(handle));
        Assert.Equal("old", Now("x.txt"));
        Assert.Equal(HostError.DiskFull, WriteMore(4000));
    }

    /// <summary>Otherwise a program could fill the disk with files that it write-protects and then discards.</summary>
    [Fact]
    public void A_discarded_file_that_cannot_be_deleted_still_counts()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        int handle = _host.Open("x.dat", 1, true);
        Assert.Equal(2000, _host.Write(handle, new short[2000]));
        Assert.Equal(0, _host.SetAttributes("x.dat", TfsEntry.ReadOnlyAttribute));
        Assert.Equal(HostError.Denied, _host.Discard(handle, true));
        int more = WriteMore(2000);
        File.SetAttributes(Shared("x.dat"), FileAttributes.Normal);
        Assert.Equal(HostError.DiskFull, more);
    }

    /// <summary>Windows takes SUB for sub. The unfinished file must not be found, changed or removed by a program either way.</summary>
    [Theory]
    [InlineData("sub")]
    [InlineData("SUB")]
    public void The_unfinished_file_is_out_of_reach(string folder)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        Directory.CreateDirectory(Shared("sub"));
        File.WriteAllText(Shared("sub/x.txt"), "old");
        int handle = Begin("sub/x.txt", "new");
        short[] entry = new short[27];
        Assert.Equal(1, _host.List(folder, 0, entry));
        Assert.Equal("x.txt", TfsEntry.Read(entry).Name);
        Assert.Equal(0, _host.List(folder, 1, entry));

        string beside = folder + "/" + Directory.GetFiles(Shared("sub")).Select(Path.GetFileName).Single(name => name != "x.txt")!.ToLowerInvariant();
        Assert.Equal(HostError.Denied, _host.SetAttributes(beside, TfsEntry.ReadOnlyAttribute));
        Assert.Equal(HostError.Denied, _host.Delete(beside));
        Assert.Equal(HostError.Denied, _host.Rename(beside, "mine.txt"));
        Assert.Equal(0, _host.Close(handle));
        Assert.Equal("new", Now("sub/x.txt"));
    }

    /// <summary>As on drive C. Windows refuses most of it by itself, other systems do not.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void An_open_file_cannot_be_deleted_or_renamed(int mode)
    {
        Directory.CreateDirectory(Shared("sub"));
        File.WriteAllText(Shared("sub/x.txt"), "old");
        File.WriteAllText(Shared("y.txt"), "other");
        int handle = _host.Open("sub/x.txt", mode, false);
        Assert.Equal(HostError.Denied, _host.Delete("sub/x.txt"));
        Assert.Equal(HostError.Denied, _host.Rename("sub/x.txt", "z.txt"));
        Assert.Equal(HostError.Denied, _host.Rename("sub", "away"));
        Assert.Equal(HostError.Denied, _host.Replace("sub/x.txt", "y.txt"));
        Assert.Equal(HostError.Denied, _host.Replace("y.txt", "sub/x.txt"));
        _host.Discard(handle, true);
        Assert.Equal("old", Now("sub/x.txt"));
        Assert.Equal(0, _host.Rename("sub", "away"));
        Assert.Equal(0, _host.Delete("away/x.txt"));
    }

    [Fact]
    public void An_unfinished_file_that_cannot_be_deleted_still_counts()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        File.WriteAllText(Shared("x.dat"), "old");
        int handle = _host.Open("x.dat", 1, true);
        Assert.Equal(3500, _host.Write(handle, new short[3500]));
        string beside = Directory.GetFiles(_shared).Single(name => !name.EndsWith("x.dat", StringComparison.Ordinal));
        using FileStream scanner = new(beside, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        Assert.Equal(0, _host.Discard(handle, true));
        Assert.True(File.Exists(beside));
        Assert.Equal(HostError.DiskFull, WriteMore(1000));
    }

    [Fact]
    public void Two_programs_cannot_replace_one_file_at_the_same_time()
    {
        File.WriteAllText(Shared("x.txt"), "old");
        int first = Begin("x.txt", "first");
        Assert.Equal(HostError.Failed, _host.Open("x.txt", 1, false));
        Assert.Equal(0, _host.Close(first));
        Assert.Equal("first", Now("x.txt"));
        Assert.Single(Directory.GetFiles(_shared));
    }

    /// <summary>The computer stopped while a file was being replaced. The unfinished second file is of no use to anybody.</summary>
    [Fact]
    public void What_a_crash_left_behind_is_removed()
    {
        Directory.CreateDirectory(Shared("sub"));
        string[] left = [Shared("SAVE0123ABCD.$$$"), Shared(Path.Combine("sub", "SAVE00000000.$$$"))];
        string[] others = [Shared("SAVE0123ABC.$$$"), Shared("SAVE0123ABCDE.$$$"), Shared("SAVE0123ABCX.$$$"), Shared("KEEP0123ABCD.$$$"), Shared("SAVE0123ABCD.TXT")];
        foreach (string path in left.Concat(others))
        {
            File.WriteAllText(path, "x");
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-1));
        }
        File.WriteAllText(Shared("SAVE99999999.$$$"), "of a simulator that runs now");
        using HostFolder host = new(_shared);
        short[] entry = new short[27];
        host.List("", 0, entry);
        host.List("sub", 0, entry);
        Assert.All(left, path => Assert.False(File.Exists(path), path));
        Assert.All(others, path => Assert.True(File.Exists(path), path));
        Assert.True(File.Exists(Shared("SAVE99999999.$$$")));
    }
}
