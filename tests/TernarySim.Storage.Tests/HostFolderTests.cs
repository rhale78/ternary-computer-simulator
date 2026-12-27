using System.Diagnostics;
using System.Text;
using TernarySim.Core;

namespace TernarySim.Storage.Tests;

public sealed class HostFolderTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly string _shared;
    private readonly HostFolder _host;

    public HostFolderTests()
    {
        _shared = _temp.File("shared");
        Directory.CreateDirectory(_shared);
        File.WriteAllText(_temp.File("secret.txt"), "secret");
        _host = new HostFolder(_shared);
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

    private string ReadAll(string path, bool binary = false)
    {
        int handle = _host.Open(path, 0, binary);
        Assert.True(handle > 0, $"open gave {handle}");
        short[] buffer = new short[1000];
        int count = _host.Read(handle, buffer);
        Assert.Equal(0, _host.Read(handle, new short[4]));
        Assert.Equal(0, _host.Close(handle));
        return TryteText.Decode(buffer.AsSpan(0, count));
    }

    [Theory]
    [InlineData("../secret.txt")]
    [InlineData("..\\secret.txt")]
    [InlineData("\\..\\secret.txt")]
    [InlineData("a/../../secret.txt")]
    [InlineData("..")]
    [InlineData(".. /secret.txt")]
    [InlineData("...\\secret.txt")]
    [InlineData("C:\\Windows\\win.ini")]
    [InlineData("C:secret.txt")]
    [InlineData("c:")]
    [InlineData("\\\\localhost\\C$\\Windows\\win.ini")]
    [InlineData("//localhost/C$/Windows/win.ini")]
    [InlineData("\\\\?\\C:\\Windows\\win.ini")]
    [InlineData("\\\\.\\PhysicalDrive0")]
    [InlineData("\\??\\C:\\Windows\\win.ini")]
    [InlineData("ok.txt:stream")]
    [InlineData("ok.txt::$DATA")]
    [InlineData("CON")]
    [InlineData("con.txt")]
    [InlineData("a\\NUL")]
    [InlineData("nul .txt")]
    [InlineData("AUX.tar.gz")]
    [InlineData("PRN")]
    [InlineData("COM1")]
    [InlineData("com0.x")]
    [InlineData("COM\u00B9")]
    [InlineData("LPT9.log")]
    [InlineData("CONIN$")]
    [InlineData("conout$")]
    [InlineData("CLOCK$")]
    [InlineData("ok.txt.")]
    [InlineData("ok.txt ")]
    [InlineData("what?")]
    [InlineData("*")]
    [InlineData("a|b")]
    [InlineData("a\0b")]
    [InlineData("a\nb")]
    public void Paths_cannot_leave_the_folder(string path)
    {
        Directory.CreateDirectory(Shared("a"));
        File.WriteAllText(Shared("ok.txt"), "fine");
        short[] entry = new short[27];
        Assert.Equal(HostError.Denied, _host.Open(path, 0, false));
        Assert.Equal(HostError.Denied, _host.Open(path, 1, true));
        Assert.Equal(HostError.Denied, _host.Open(path, 2, false));
        Assert.Equal(HostError.Denied, _host.Stat(path, entry));
        Assert.Equal(HostError.Denied, _host.List(path, 0, entry));
        Assert.Equal(HostError.Denied, _host.Delete(path));
        Assert.Equal(HostError.Denied, _host.MakeDirectory(path));
        Assert.Equal(HostError.Denied, _host.RemoveDirectory(path));
        Assert.Equal(HostError.Denied, _host.Rename(path, "new"));
        Assert.Equal(HostError.Denied, _host.Rename("ok.txt", path));
        Assert.Equal("fine", File.ReadAllText(Shared("ok.txt")));
        Assert.Equal("secret", File.ReadAllText(_temp.File("secret.txt")));
        Assert.Equal(2, Directory.GetFileSystemEntries(_shared).Length);
    }

    [Fact]
    public void A_leading_slash_means_the_shared_folder()
    {
        File.WriteAllText(Shared("ok.txt"), "fine");
        Directory.CreateDirectory(Shared("a"));
        Assert.Equal("fine", ReadAll("\\ok.txt"));
        Assert.Equal("fine", ReadAll("/a/../ok.txt"));
    }

    [Fact]
    public void Links_are_refused_and_not_listed()
    {
        string outside = _temp.File("outside");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "x.txt"), "outside");
        MakeDirectoryLink(Shared("link"), outside);
        Assert.True(File.Exists(Shared("link/x.txt")), "the link itself must work for this test to mean anything");

        short[] entry = new short[27];
        Assert.Equal(HostError.Denied, _host.Open("link/x.txt", 0, false));
        Assert.Equal(HostError.Denied, _host.Open("link/new.txt", 1, false));
        Assert.Equal(HostError.Denied, _host.Open("LINK/../link/x.txt", 2, true));
        Assert.Equal(HostError.Denied, _host.Stat("link", entry));
        Assert.Equal(HostError.Denied, _host.List("link", 0, entry));
        Assert.Equal(HostError.Denied, _host.Delete("link/x.txt"));
        Assert.Equal(HostError.Denied, _host.RemoveDirectory("link"));
        Assert.Equal(HostError.Denied, _host.MakeDirectory("link/new"));
        Assert.Equal(HostError.Denied, _host.Rename("link/x.txt", "x.txt"));
        Assert.Equal(HostError.Denied, _host.Rename("link", "other"));
        Assert.Equal(0, _host.List("", 0, entry));
        Assert.Single(Directory.GetFileSystemEntries(outside));
        Directory.Delete(Shared("link"));
    }

    /// <summary>A junction on Windows, because symbolic links need a privilege there.</summary>
    internal static void MakeDirectoryLink(string link, string target)
    {
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(link, target);
            return;
        }
        ProcessStartInfo start = new("cmd.exe") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true };
        foreach (string argument in new[] { "/c", "mklink", "/J", link, target })
        {
            start.ArgumentList.Add(argument);
        }
        using Process process = Process.Start(start)!;
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }

    [Fact]
    public void Text_becomes_one_code_point_per_tryte()
    {
        File.WriteAllText(Shared("t.txt"), "h\u00E9\r\n\u2550\n\U0001F600\u3042!", new UTF8Encoding(true));
        Assert.Equal("h\u00E9\n\u2550\n??!", ReadAll("t.txt"));
    }

    [Fact]
    public void Text_is_written_as_utf8_with_plain_line_ends()
    {
        int handle = _host.Open("out.txt", 1, false);
        Assert.Equal(3, _host.Write(handle, TryteText.Encode("h\u00E9\n")));
        Assert.Equal(1, _host.Write(handle, TryteText.Encode("\u2550")));
        Assert.Equal(1, _host.Seek(handle, 1));
        Assert.Equal(1, _host.Write(handle, TryteText.Encode("a")));
        Assert.Equal(0, _host.Close(handle));
        Assert.Equal(Encoding.UTF8.GetBytes("ha\n\u2550"), File.ReadAllBytes(Shared("out.txt")));
        Assert.Equal(HostError.BadHandle, _host.Close(handle));
        Assert.Equal(HostError.BadHandle, _host.Read(handle, new short[1]));
    }

    [Fact]
    public void Reading_a_text_file_through_mode_2_does_not_rewrite_it()
    {
        File.WriteAllText(Shared("crlf.txt"), "a\r\nb");
        int handle = _host.Open("crlf.txt", 2, false);
        Assert.Equal(3, _host.Read(handle, new short[10]));
        Assert.Equal(0, _host.Close(handle));
        Assert.Equal("a\r\nb", File.ReadAllText(Shared("crlf.txt")));
    }

    [Fact]
    public void Disposing_saves_open_text_files()
    {
        using (HostFolder host = new(_shared))
        {
            host.Write(host.Open("late.txt", 1, false), TryteText.Encode("kept"));
        }
        Assert.Equal("kept", File.ReadAllText(Shared("late.txt")));
    }

    [Fact]
    public void Binary_files_are_one_byte_per_tryte()
    {
        int handle = _host.Open("b.bin", 1, true);
        Assert.Equal(4, _host.Write(handle, new short[] { 0, 255, 13, 10 }));
        Assert.Equal(1, _host.Seek(handle, 1));
        short[] back = new short[10];
        Assert.Equal(3, _host.Read(handle, back));
        Assert.Equal(new short[] { 255, 13, 10 }, back[..3]);
        Assert.Equal(4, _host.Seek(handle, 1_000_000));
        Assert.Equal(HostError.Failed, _host.Seek(handle, -1));
        Assert.Equal(0, _host.Close(handle));
        Assert.Equal(new byte[] { 0, 255, 13, 10 }, File.ReadAllBytes(Shared("b.bin")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Programs_keep_every_tryte(bool binary)
    {
        short[] program = [84, 88, -9841, 9841, 13, 10, -1, 0];
        int handle = _host.Open("p.exe", 1, binary);
        Assert.Equal(8, _host.Write(handle, program));
        Assert.Equal(0, _host.Close(handle));
        Assert.Equal(program, TryteFile.Read(Shared("p.exe")));
        short[] entry = new short[27];
        Assert.Equal(0, _host.Stat("p.exe", entry));
        Assert.Equal(8, TfsEntry.Read(entry).Size);

        TryteFile.Write(Shared("Q.EXE"), program);
        handle = _host.Open("q.exe", 0, binary);
        Assert.Equal(2, _host.Seek(handle, 2));
        short[] back = new short[20];
        Assert.Equal(6, _host.Read(handle, back));
        Assert.Equal(program[2..], back[..6]);
        Assert.Equal(8, _host.Seek(handle, 99));
        _host.Close(handle);
    }

    /// <summary>The paint program of WIN keeps three pixels in a tryte. As a text such a file would be lost on the way.</summary>
    [Theory]
    [InlineData("p.pic", true)]
    [InlineData("p.pic", false)]
    [InlineData("p.pak", true)]
    [InlineData("p.pak", false)]
    public void Pictures_and_archives_keep_every_tryte(string name, bool binary)
    {
        short[] picture = [80, 73, 67, 1, 432, 288, -9841, 9841, 13, 10, -1, 0];
        int handle = _host.Open(name, 1, binary);
        Assert.Equal(12, _host.Write(handle, picture));
        Assert.Equal(0, _host.Close(handle));
        Assert.Equal(picture, TryteFile.Read(Shared(name)));
    }

    [Fact]
    public void Tryte_files_must_have_whole_trytes()
    {
        File.WriteAllBytes(Shared("odd"), new byte[3]);
        Assert.Throws<InvalidDataException>(() => TryteFile.Read(Shared("odd")));
    }

    [Fact]
    public void Modes_are_respected()
    {
        Assert.Equal(HostError.NotFound, _host.Open("none", 0, false));
        Assert.Equal(HostError.NotFound, _host.Open("none", 2, true));
        Assert.Equal(HostError.NotFound, _host.Open("none/x", 1, true));
        Assert.Equal(HostError.Failed, _host.Open("none", 5, true));
        Directory.CreateDirectory(Shared("dir"));
        Assert.Equal(HostError.Denied, _host.Open("dir", 0, false));
        File.WriteAllText(Shared("f"), "12345");
        foreach (bool binary in new[] { false, true })
        {
            int handle = _host.Open("f", 0, binary);
            Assert.Equal(HostError.Denied, _host.Write(handle, new short[] { 1 }));
            _host.Close(handle);
        }
        _host.Close(_host.Open("f", 1, true));
        Assert.Equal(0, new FileInfo(Shared("f")).Length);
    }

    [Fact]
    public void Handles_run_out_and_come_back()
    {
        File.WriteAllText(Shared("f"), "x");
        List<int> handles = [];
        int handle = _host.Open("f", 0, true);
        while (handle > 0 && handles.Count < 1000)
        {
            handles.Add(handle);
            handle = _host.Open("f", 0, true);
        }
        Assert.Equal(HostError.Failed, handle);
        Assert.Equal(0, _host.Close(handles[3]));
        Assert.Equal(handles[3], _host.Open("f", 0, true));
        _host.CloseAll();
        Assert.Equal(HostError.BadHandle, _host.Close(handles[0]));
    }

    [Fact]
    public void Stat_and_list_fill_directory_entries()
    {
        File.WriteAllText(Shared("b.txt"), "12345");
        File.SetLastWriteTime(Shared("b.txt"), new DateTime(2026, 1, 2, 3, 4, 5));
        Directory.CreateDirectory(Shared("a"));
        short[] entry = new short[27];
        Assert.Equal(0, _host.Stat("B.TXT", entry));
        TfsEntry file = TfsEntry.Read(entry);
        Assert.Equal(("b.txt", 0, 5, new DateTime(2026, 1, 2, 3, 4, 5)), (file.Name, file.Attributes, file.Size, file.Stamp));
        Assert.Equal(1, _host.List("\\", 0, entry));
        Assert.Equal("a", TfsEntry.Read(entry).Name);
        Assert.True(TfsEntry.Read(entry).IsDirectory);
        Assert.Equal(1, _host.List("", 1, entry));
        Assert.Equal("b.txt", TfsEntry.Read(entry).Name);
        Assert.Equal(0, _host.List("", 2, entry));
        Assert.Equal(0, _host.Stat("", entry));
        Assert.True(TfsEntry.Read(entry).IsDirectory);
        Assert.Equal(HostError.NotFound, _host.Stat("zip", entry));
        Assert.Equal(HostError.NotFound, _host.List("zip", 0, entry));
        Assert.Equal(HostError.Failed, _host.List("b.txt", 0, entry));
        Assert.Equal(HostError.Failed, _host.List("", -1, entry));
    }

    [Fact]
    public void Long_and_unusual_host_names_get_a_short_alias_that_works()
    {
        File.WriteAllText(Shared("a very long file name.txt"), "one");
        File.WriteAllText(Shared("a very long file title.txt"), "two");
        File.WriteAllText(Shared("my notes"), "three");
        List<string> names = [];
        short[] entry = new short[27];
        for (int i = 0; _host.List("", i, entry) == 1; i++)
        {
            names.Add(TfsEntry.Read(entry).Name);
        }
        Assert.Equal(3, names.Count);
        Assert.All(names, name => Assert.True(TfsEntry.IsValidName(name), name));
        Assert.Equal(new[] { "one", "two", "three" }, names.Select(name => ReadAll(name)));
        Assert.EndsWith(".txt", names[0]);
        Assert.Equal(0, _host.Rename(names[2], "notes"));
        Assert.True(File.Exists(Shared("notes")));
    }

    /// <summary>What the host cannot store is refused and changes nothing. Windows can store all of them.</summary>
    [Fact]
    public void Attributes_go_to_the_real_file()
    {
        File.WriteAllText(Shared("f"), "x");
        Directory.CreateDirectory(Shared("d"));
        foreach (int attributes in (int[])[TfsEntry.ReadOnlyAttribute, TfsEntry.HiddenAttribute, TfsEntry.SystemAttribute, 39, 0])
        {
            int before = EntryOf("f").Attributes;
            int result = _host.SetAttributes("f", attributes);
            Assert.True(result == 0 || result == HostError.Denied && !OperatingSystem.IsWindows());
            Assert.Equal(result == 0 ? attributes : before, EntryOf("f").Attributes);
        }
        Assert.Equal(0, _host.SetAttributes("f", -39));
        Assert.Equal(0, EntryOf("f").Attributes);
        Assert.Equal(0, _host.SetAttributes("d", 0));
        Assert.Equal(TfsEntry.DirectoryAttribute, EntryOf("d").Attributes);
        Assert.Equal(HostError.NotFound, _host.SetAttributes("none", 3));
        Assert.Equal(HostError.Denied, _host.SetAttributes("", 3));
        Assert.Equal(HostError.Denied, _host.SetAttributes("../secret.txt", 3));
        Assert.Equal("x", File.ReadAllText(Shared("f")));
    }

    private TfsEntry EntryOf(string path)
    {
        short[] entry = new short[TfsEntry.Length];
        Assert.Equal(0, _host.Stat(path, entry));
        return TfsEntry.Read(entry);
    }

    [Fact]
    public void Replace_puts_one_file_in_the_place_of_another()
    {
        File.WriteAllText(Shared("new"), "new");
        File.WriteAllText(Shared("old"), "old");
        File.WriteAllText(Shared("locked"), "locked");
        Directory.CreateDirectory(Shared("d"));
        File.SetAttributes(Shared("locked"), FileAttributes.ReadOnly);
        Assert.Equal(HostError.Denied, _host.Replace("new", "locked"));
        Assert.Equal(HostError.Denied, _host.Replace("new", "d"));
        Assert.Equal(HostError.Denied, _host.Replace("d", "old"));
        Assert.Equal(HostError.Denied, _host.Replace("new", "../secret.txt"));
        Assert.Equal(HostError.NotFound, _host.Replace("none", "old"));
        int handle = _host.Open("new", 0, false);
        Assert.True(_host.Replace("new", "old") < 0);
        Assert.Equal(0, _host.Close(handle));
        Assert.Equal("old", File.ReadAllText(Shared("old")));
        Assert.Equal(0, _host.Replace("new", "old"));
        Assert.Equal("new", File.ReadAllText(Shared("old")));
        Assert.Equal(0, _host.Replace("old", "d/fresh"));
        Assert.Equal(0, _host.Replace("d/fresh", "d/FRESH"));
        Assert.Equal(["locked"], Directory.GetFiles(_shared).Select(Path.GetFileName));
        Assert.Equal("locked", File.ReadAllText(Shared("locked")));
        File.SetAttributes(Shared("locked"), FileAttributes.Normal);
    }

    [Fact]
    public void Delete_directories_and_rename()
    {
        Assert.Equal(0, _host.MakeDirectory("d"));
        Assert.Equal(HostError.Exists, _host.MakeDirectory("D"));
        Assert.Equal(HostError.NotFound, _host.MakeDirectory("x/y"));
        File.WriteAllText(Shared("d/f"), "x");
        Assert.Equal(HostError.Failed, _host.RemoveDirectory("d"));
        Assert.Equal(HostError.Denied, _host.Delete("d"));
        Assert.Equal(HostError.NotFound, _host.RemoveDirectory("d/f"));
        Assert.Equal(0, _host.Rename("d/f", "g"));
        Assert.Equal(0, _host.Rename("g", "G"));
        Assert.Equal("G", Path.GetFileName(Assert.Single(Directory.GetFiles(_shared))));
        Assert.Equal(HostError.Exists, _host.Rename("g", "d"));
        Assert.Equal(HostError.NotFound, _host.Rename("none", "e"));
        Assert.Equal(0, _host.Rename("d", "e"));
        Assert.Equal(0, _host.Delete("g"));
        Assert.Equal(HostError.NotFound, _host.Delete("g"));
        Assert.Equal(0, _host.RemoveDirectory("e"));
        Assert.Equal(HostError.Denied, _host.RemoveDirectory(""));
        Assert.Equal(HostError.Denied, _host.RemoveDirectory("."));
        Assert.Equal(HostError.Denied, _host.Rename("", "z"));
        Assert.True(Directory.Exists(_shared));
    }

    /// <summary>TernDOS does not tell a from A, and Linux does. The machine finds a file in any spelling on every system.</summary>
    [Fact]
    public void Names_are_found_in_any_spelling()
    {
        Directory.CreateDirectory(Shared("Letters"));
        File.WriteAllText(Shared(Path.Combine("Letters", "Hello.txt")), "hello");
        Assert.Equal("hello", ReadAll(@"LETTERS\HELLO.TXT"));
        int handle = _host.Open(@"letters\hello.TXT", 1, false);
        Assert.Equal(3, _host.Write(handle, [110, 101, 119]));
        Assert.Equal(0, _host.Close(handle));
        Assert.Equal("Hello.txt", Path.GetFileName(Assert.Single(Directory.GetFiles(Shared("Letters")))));
        Assert.Equal("new", File.ReadAllText(Shared(Path.Combine("Letters", "Hello.txt"))));
        Assert.Equal(0, _host.Rename(@"letters\hello.txt", @"LETTERS\Other.txt"));
        Assert.Equal("Other.txt", Path.GetFileName(Assert.Single(Directory.GetFiles(Shared("Letters")))));
    }

    /// <summary>Linux can have two files that differ in case only. A guess could change or delete the wrong one.</summary>
    [Fact]
    public void Of_two_spellings_only_the_exact_one_counts()
    {
        File.WriteAllText(Shared("note.txt"), "small");
        File.WriteAllText(Shared("NOTE.TXT"), "large");
        if (Directory.GetFiles(_shared).Length < 2)
        {
            // This drive takes both for one.
            return;
        }
        Assert.Equal("small", ReadAll("note.txt"));
        Assert.Equal("large", ReadAll("NOTE.TXT"));
        Assert.Equal(HostError.Denied, _host.Open("Note.txt", 0, false));
        Assert.Equal(HostError.Denied, _host.Delete("Note.txt"));
        Assert.Equal(2, Directory.GetFiles(_shared).Length);
    }

    [Fact]
    public void Read_only_files_cannot_be_deleted()
    {
        File.WriteAllText(Shared("r"), "x");
        File.SetAttributes(Shared("r"), FileAttributes.ReadOnly);
        try
        {
            short[] entry = new short[27];
            Assert.Equal(0, _host.Stat("r", entry));
            Assert.True(TfsEntry.Read(entry).IsReadOnly);
            Assert.Equal(HostError.Denied, _host.Delete("r"));
            Assert.Equal(HostError.Denied, _host.Open("r", 1, false));
        }
        finally
        {
            File.SetAttributes(Shared("r"), FileAttributes.Normal);
        }
    }
}
