using System.Text.RegularExpressions;
using TernarySim.Core;
using TernarySim.Storage;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>ATTRIB, CAL, DU, GREP, HEAD, MOVE, TAIL, TEE, TOUCH, WC, WHICH and XCOPY.</summary>
public sealed class SmallToolTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("ternarysim-tools-").FullName;

    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    private static string Lines(int from, int to)
    {
        return string.Concat(Enumerable.Range(from, to - from + 1).Select(i => $"line {i}\n"));
    }

    [Fact]
    public void Head_and_tail_show_the_ends_of_files_and_pipes()
    {
        string longLine = new('x', 3000);
        ShellSystem system = ShellSystem.Boot((@"C:\T\A.TXT", Lines(1, 30)), (@"C:\T\B.TXT", "one\ntwo"), (@"C:\T\E.TXT", ""), (@"C:\T\L.TXT", longLine + "\nend\n"));
        system.Run(@"cd \t");
        Assert.Equal(Lines(1, 10).TrimEnd(), system.Run("head a.txt"));
        Assert.Equal(Lines(21, 30).TrimEnd(), system.Run("tail a.txt"));
        Assert.Equal("line 1\nline 2", system.Run("type a.txt | head /2"));
        Assert.Equal("line 29\nline 30", system.Run("type a.txt | tail /2"));
        Assert.Equal("line 28\nline 29\nline 30", system.Run("tail /+28 a.txt"));
        Assert.Equal("", system.Run("head a.txt /0"));
        Assert.Equal("", system.Run("tail a.txt /0"));
        Assert.Equal("one\ntwo", system.Run("tail b.txt /5"));
        Assert.Equal("", system.Run("tail e.txt"));
        Assert.Equal("---------- A.TXT\nline 1\n---------- B.TXT\none", system.Run("head a.txt b.txt /1"));
        Assert.Equal("---------- A.TXT\nline 30\n---------- B.TXT\ntwo\n---------- E.TXT\n---------- L.TXT\nend", system.Run("tail *.txt /1"));
        Assert.Equal("nothing.txt: File not found", system.Run("head nothing.txt"));
        Assert.Equal("1", system.Run("echo %errorlevel%"));
        Assert.Contains("does not know the switch /X. Try HELP TAIL", system.Run("tail a.txt /x"));
        system.Run("head l.txt /1 > o.txt");
        Assert.Equal(longLine + "\n", system.CheckedVolume().ReadText(@"C:\T\O.TXT"));
    }

    /// <summary>HEAD ends long before TYPE has written everything. Nobody may wait for ever.</summary>
    [Fact]
    public void Head_in_a_full_pipe_ends_the_whole_line()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\BIG.TXT", Lines(1, 5000)));
        Assert.Equal("line 1\nline 2", system.Run(@"type \t\big.txt | head /2"));
        Assert.Equal("line 1", system.Run(@"sort < \t\big.txt | tee \o.txt | head /1"));
        Assert.Equal("ok", system.Run("echo ok"));
        Assert.Equal(5000, system.CheckedVolume().ReadText(@"C:\O.TXT").Count(c => c == '\n'));
    }

    [Fact]
    public void Wc_counts()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\A.TXT", "one two\n three\t four\n"), (@"C:\T\B.TXT", "no end"), (@"C:\T\E.TXT", ""), (@"C:\T\SUB\C.TXT", "x\n"));
        system.Run(@"cd \t");
        string[] rows = system.Run("wc *.txt").Split('\n');
        Assert.Matches(@"^ *2 +4 +21  A\.TXT$", rows[1]);
        Assert.Matches(@"^ *1 +2 +6  B\.TXT$", rows[2]);
        Assert.Matches(@"^ *0 +0 +0  E\.TXT$", rows[3]);
        Assert.Matches(@"^ *3 +6 +27  in all$", rows[4]);
        Assert.Equal(5, rows.Length);
        Assert.Contains(@"SUB\C.TXT", system.Run("wc *.txt /r"));
        Assert.Matches(@"\n +2 +4 +21 *$", system.Run("type a.txt | wc"));
        Assert.Contains("NO.TXT: File not found", system.Run("wc NO.TXT"));
    }

    [Theory]
    [InlineData("b.t", "bat bit but")]
    [InlineData("^b", "bat bit but")]
    [InlineData("t$", "bat bit but aaat cart")]
    [InlineData("^$", "")]
    [InlineData("a*t", "bat bit but aaat cart")]
    [InlineData("^a+t", "aaat")]
    [InlineData("^ba?t", "bat")]
    [InlineData("b[ai]t", "bat bit")]
    [InlineData("^b[^ai]t", "but")]
    [InlineData("[a-c]a.t", "aaat cart")]
    [InlineData("bit|cart", "bit cart")]
    [InlineData("^x|\\$|\\|", "a|b 5$ x]y")]
    [InlineData("[]$]", "5$ x]y")]
    [InlineData("a*a*a*a*a*a*a*b", "bat bit but a|b")]
    [InlineData("x.*y$", "x]y")]
    [InlineData("^c.*r?t", "cart")]
    public void Grep_knows_patterns(string pattern, string wanted)
    {
        string text = "bat\nbit\nbut\naaat\ncart\na|b\n5$\nx]y\n";
        ShellSystem system = ShellSystem.Boot((@"C:\T\W.TXT", text));
        Assert.Equal(wanted.Replace(' ', '\n'), system.Run($"grep \"{pattern}\" \\t\\w.txt"));
    }

    [Fact]
    public void Grep_agrees_with_a_known_engine()
    {
        Random random = new(27);
        string[] parts = ["a", "b", ".", "[ab]", "[^a]", "a*", "b+", "c?", ".*", "[b-c]+", "|", "c"];
        List<string> patterns = [];
        while (patterns.Count < 40)
        {
            string pattern = string.Concat(Enumerable.Range(0, random.Next(1, 7)).Select(_ => parts[random.Next(parts.Length)]));
            patterns.Add((random.Next(3) == 0 ? "^" : "") + pattern + (random.Next(3) == 0 ? "$" : ""));
        }
        string[] lines = [.. Enumerable.Range(0, 60).Select(_ => string.Concat(Enumerable.Range(0, random.Next(0, 8)).Select(_ => "abcd"[random.Next(4)])))];
        string batch = "@echo off\n" + string.Concat(patterns.Select(p => $"grep \"{p}\" w.txt /c >> o.txt\n"));
        ShellSystem system = ShellSystem.Boot((@"C:\T\W.TXT", string.Join('\n', lines) + "\n"), (@"C:\T\RUN.BAT", batch));
        system.Run(@"cd \t");
        system.Run("run", 4_000_000_000);
        string[] counts = system.CheckedVolume().ReadText(@"C:\T\O.TXT").TrimEnd().Split('\n');
        string wanted = string.Join('\n', patterns.Select(p => $"{p} {lines.Count(l => Regex.IsMatch(l, p))}"));
        Assert.Equal(wanted, string.Join('\n', patterns.Zip(counts, (p, c) => $"{p} {c}")));
    }

    [Fact]
    public void Grep_has_switches_folders_and_exit_codes()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\A.TXT", "Alpha\nbeta\nGAMMA"), (@"C:\T\SUB\B.TXT", "alphabet\n"), (@"C:\T\SUB\Z.TXT", "zzz\n"), (@"C:\T\D.BIN", "\u0001\u0002alpha\n"));
        system.Run(@"cd \t");
        Assert.Equal("[1]Alpha\n[3]GAMMA", system.Run("grep \"^[AG]\" a.txt /n"));
        Assert.Equal("Alpha", system.Run("type a.txt | grep ^alpha$ /i"));
        Assert.Equal("beta", system.Run("grep [A-Z] a.txt /v"));
        Assert.Equal("0", system.Run("echo %errorlevel%"));
        Assert.Equal("", system.Run("grep nothing a.txt"));
        Assert.Equal("1", system.Run("echo %errorlevel%"));
        Assert.Contains("[a-z] is not complete", system.Run("grep [abc a.txt"));
        Assert.Equal("2", system.Run("echo %errorlevel%"));
        Assert.Contains("nothing before them", system.Run("grep *a a.txt"));
        Assert.Contains("nothing before them", system.Run("grep \"a|*b\" a.txt"));
        Assert.Contains("nothing to stand for", system.Run("grep a\\ a.txt"));
        Assert.Contains("needs a pattern", system.Run("grep"));
        Assert.Equal("---------- A.TXT\nAlpha\n---------- D.BIN\n(found in line 1, but this is no text)\n---------- SUB\\B.TXT\nalphabet",
            system.Run("grep alpha /i /r"));
        Assert.Equal("---------- A.TXT: 1\n---------- D.BIN: 1\n---------- SUB\\B.TXT: 1", system.Run("grep alpha /i /r /c"));
    }

    [Fact]
    public void Attrib_sets_what_is_asked_for_and_leaves_the_rest()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\A.TXT", "a"), (@"C:\T\SUB\B.TXT", "b"));
        system.Run(@"cd \t");
        Assert.Equal("---  A.TXT", system.Run("attrib"));
        Assert.Equal("", system.Run("attrib +r +h a.txt"));
        Assert.Equal("RH-  a.txt", system.Run("attrib a.txt"));
        Assert.Contains("denied", system.Run("del a.txt"));
        Assert.Equal("", system.Run("attrib -r +s a.txt"));
        Assert.Equal("-HS  A.TXT\n---  SUB\\B.TXT", system.Run("attrib *.txt /r"));
        Assert.Equal("", system.Run("attrib +r /r *.txt"));
        Assert.Equal("R--  sub\\b.txt", system.Run("attrib sub\\b.txt"));
        Assert.Equal("", system.Run("attrib +h sub"));
        Assert.Equal("-H-  sub", system.Run("attrib sub"));
        Assert.Equal("b", system.Run("type sub\\b.txt"));
        Assert.Contains("needs the name", system.Run("attrib +r"));
        Assert.Contains("not found", system.Run("attrib +r no.txt"));
        system.CheckedVolume();
    }

    [Fact]
    public void Move_on_one_drive()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\A.TXT", "a"), (@"C:\T\B.TXT", "b"), (@"C:\T\C.C", "c"), (@"C:\T\SUB\B.TXT", "old"), (@"C:\T\SUB\DEEP\D.TXT", "d"));
        system.Run(@"cd \t");
        Assert.EndsWith("1 moved", system.Run("move a.txt new.txt"));
        Assert.EndsWith("1 moved", system.Run("move new.txt sub"));
        Assert.EndsWith("1 moved", system.Run("move sub\\new.txt NEW.TXT"));
        Assert.EndsWith("1 moved", system.Run("move NEW.TXT new.txt"));
        Assert.Contains("is there already", system.Run("move new.txt ."));
        Assert.Contains("cannot go into itself", system.Run("move sub sub\\deep"));
        Assert.Contains("cannot go into itself", system.Run("move sub sub\\deep\\more"));
        Assert.Contains("Already exists", system.Run("move b.txt sub\\deep") + system.Run("md sub\\deep\\sub") + system.Run("move sub\\deep\\sub ."));
        Assert.Equal("b", system.Run("type sub\\deep\\b.txt"));
        Assert.Contains("needs a file", system.Run("move b.txt"));
        Assert.Contains("Several files need a folder", system.Run("move *.* nowhere"));
        Assert.Contains("File not found", system.Run("move none.txt sub"));
        Assert.Contains("Directory", system.Run("move new.txt no\\where.txt") + system.Run("move *.txt no"));
        Assert.EndsWith("2 moved", system.Run("move *.* sub"));
        Assert.Equal("B.TXT\nC.C\nDEEP\nnew.txt", string.Join('\n', system.Run("dir /b sub").Split('\n').Order(StringComparer.OrdinalIgnoreCase)));
        // There is a B.TXT in SUB already.
        system.Session.Type("cls\nmove sub\\deep\\b.txt sub\n");
        system.Expect("Replace it (Y/N)?");
        system.Session.Type("n\n");
        system.Expect("0 moved");
        Assert.Equal("old", system.Run("type sub\\b.txt"));
        Assert.Contains("/Y replaces it", system.Run("move sub\\deep\\b.txt sub < nul"));
        Assert.EndsWith("1 moved", system.Run("move sub\\deep\\b.txt sub /y"));
        Assert.Equal("b", system.Run("type sub\\b.txt"));
        Assert.EndsWith("1 moved", system.Run("move sub \\other"));
        TfsVolume volume = system.CheckedVolume();
        Assert.Equal("d", volume.ReadText(@"C:\OTHER\DEEP\D.TXT"));
        Assert.False(volume.Exists(@"C:\T\SUB"));
    }

    [Fact]
    public void Move_between_the_drives_deletes_only_what_has_arrived()
    {
        File.WriteAllText(Path.Combine(_folder, "note.txt"), "from outside\n");
        File.WriteAllText(Path.Combine(_folder, "OLD.TXT"), "old");
        using HostFolder host = new(_folder);
        ShellSystem system = ShellSystem.Boot(host, (@"C:\T\A.TXT", "alpha\n"), (@"C:\T\TREE\B.TXT", "b"), (@"C:\T\TREE\IN\C.TXT", "c"),
            (@"C:\T\X.DAT", "\u0001\u0101"), (@"C:\T\Y.DAT", "bytes"), (@"C:\T\BAD\Z.TXT", "z"), (@"C:\T\BAD\Z.DAT", "\u0101"), (@"C:\T\RO.TXT", "r"));
        system.Run(@"cd \t");
        Assert.EndsWith("1 moved", system.Run("move h:\\note.txt ."));
        Assert.EndsWith("1 moved", system.Run("move a.txt h:\\old.txt /y"));
        Assert.EndsWith("1 moved", system.Run("move y.dat h:"));
        Assert.EndsWith("1 moved", system.Run("move tree h:"));
        Assert.Contains("cannot hold this content", system.Run("move x.dat h:"));
        string bad = system.Run("move bad h:");
        Assert.Contains("cannot hold this content", bad);
        Assert.Contains("is still complete", bad);
        Assert.Contains("0 moved", bad);
        Assert.Contains("denied", system.Run("attrib +r ro.txt") + system.Run("move ro.txt h:"));
        TfsVolume volume = system.CheckedVolume();
        Assert.Equal("from outside\n", volume.ReadText(@"C:\T\NOTE.TXT"));
        Assert.Equal(["BAD", "note.txt", "RO.TXT", "X.DAT"], volume.List(@"C:\T").Select(e => e.Name).Order(StringComparer.OrdinalIgnoreCase));
        Assert.Equal(2, volume.List(@"C:\T\BAD").Count());
        Assert.Equal("alpha\n", File.ReadAllText(Path.Combine(_folder, "OLD.TXT")).Replace("\r\n", "\n"));
        Assert.Equal("c", File.ReadAllText(Path.Combine(_folder, "tree", "IN", "C.TXT")));
        Assert.False(File.Exists(Path.Combine(_folder, "x.dat")));
        Assert.DoesNotContain(Directory.GetFiles(_folder, "*", SearchOption.AllDirectories), f => f.Contains('$'));
    }

    [Fact]
    public void Move_to_a_full_disk_keeps_both_files()
    {
        File.WriteAllText(Path.Combine(_folder, "big.txt"), new string('b', 7290));
        using HostFolder host = new(_folder);
        ShellSystem probe = ShellSystem.Boot((@"C:\T\OLD.TXT", "old"));
        int free = TfsVolume.Open(probe.Disk).FreeSectors;
        ShellSystem system = ShellSystem.Boot(host, (@"C:\T\OLD.TXT", "old"), (@"C:\FILL", new string('f', (free - 4) * 729)));
        Assert.Contains("disk is full", system.Run(@"move h:\big.txt c:\t\old.txt /y"));
        TfsVolume volume = system.CheckedVolume();
        Assert.Equal("old", volume.ReadText(@"C:\T\OLD.TXT"));
        Assert.Equal(["OLD.TXT"], volume.List(@"C:\T").Select(e => e.Name));
        Assert.Equal(7290, new FileInfo(Path.Combine(_folder, "big.txt")).Length);
    }

    [Fact]
    public void Xcopy_copies_trees()
    {
        using HostFolder host = new(_folder);
        ShellSystem system = ShellSystem.Boot(host, (@"C:\T\A.TXT", "a"), (@"C:\T\B.C", "b"), (@"C:\T\SUB\C.TXT", "c"), (@"C:\T\SUB\DEEP\D.C", "d"), (@"C:\T\Q.DAT", "\u0101"));
        system.Run(@"md \t\empty");
        system.Run(@"cd \");
        Assert.EndsWith("3 files copied", system.Run(@"xcopy t \new\place"));
        Assert.EndsWith("2 files copied", system.Run(@"xcopy \t\*.c \cs /s"));
        Assert.EndsWith("5 files copied", system.Run(@"xcopy t \all /e"));
        string back = system.Run(@"xcopy t h:\back /s");
        Assert.Contains("cannot hold this content", back);   // Q.DAT
        Assert.EndsWith("4 files copied", back);
        Assert.EndsWith("0 files copied", system.Run(@"xcopy t \all /s /d"));
        Assert.Contains("cannot hold this content", system.Run(@"xcopy t\*.dat h:\back /v"));
        Assert.Contains("into itself", system.Run(@"xcopy t \t\sub\copy /s"));
        Assert.Contains("into itself", system.Run(@"xcopy t \t"));
        Assert.Contains("File not found", system.Run(@"xcopy t\*.zzz \x"));
        Assert.Contains("Directory not found", system.Run(@"xcopy nowhere\*.* \x"));
        Assert.Contains("is a file", system.Run(@"xcopy t \t\a.txt"));
        Assert.Contains("needs a folder", system.Run("xcopy"));
        TfsVolume volume = system.CheckedVolume();
        Assert.False(volume.Exists(@"C:\X"));
        Assert.Equal(["A.TXT", "B.C", "Q.DAT"], volume.List(@"C:\NEW\PLACE").Select(e => e.Name).Order());
        Assert.False(volume.Exists(@"C:\CS\A.TXT"));
        Assert.Equal("d", volume.ReadText(@"C:\CS\SUB\DEEP\D.C"));
        Assert.True(volume.Exists(@"C:\ALL\EMPTY"));
        Assert.Equal("c", File.ReadAllText(Path.Combine(_folder, "back", "SUB", "C.TXT")));
        Assert.False(Directory.Exists(Path.Combine(_folder, "back", "empty")));
    }

    [Fact]
    public void Xcopy_stops_when_the_disk_is_full()
    {
        (string, string)[] files = [.. Enumerable.Range(1, 9).Select(i => ($@"C:\T\F{i}", new string('x', 1458)))];
        int free = TfsVolume.Open(ShellSystem.Boot(files).Disk).FreeSectors;
        ShellSystem system = ShellSystem.Boot([.. files, (@"C:\FILL", new string('f', (free - 7) * 729))]);
        string text = system.Run(@"xcopy \t \new");
        Assert.Contains("disk is full", text);
        Assert.Single(Regex.Matches(text, "full"));
        Assert.All(system.CheckedVolume().List(@"C:\NEW"), e => Assert.Equal(1458, e.Size));
    }

    [Fact]
    public void Du_adds_up_folders()
    {
        File.WriteAllText(Path.Combine(_folder, "h.txt"), "12345");
        using HostFolder host = new(_folder);
        ShellSystem system = ShellSystem.Boot(host, (@"C:\T\A", new string('a', 730)), (@"C:\T\S\B", "bb"), (@"C:\T\S\D\C", "ccc"));
        string[] rows = [.. system.Run(@"du \T").Split('\n').Select(r => Regex.Replace(r.Trim(), " +", " "))];
        Assert.Equal(["trytes sectors files folder", @"5 2 2 C:\T\S", @"735 4 3 C:\T"], rows);
        Assert.Contains(@"C:\T\S\D", system.Run(@"du \T /r"));
        Assert.Matches(@"\n +5 +1  H:\\$", system.Run("du h:\\"));
        Assert.Contains("Directory not found: nowhere", system.Run("du nowhere"));
    }

    [Fact]
    public void Tee_writes_files_and_passes_on()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\A.TXT", Lines(1, 1000)), (@"C:\T\B.TXT", "first\n"));
        system.Run(@"cd \t");
        Assert.Equal("1000", system.Run("type a.txt | tee x.txt y.txt | find /c \"line\""));
        Assert.Equal("more", system.Run("echo more| tee b.txt /a"));
        Assert.Contains("needs the name", system.Run("echo x | tee"));
        Assert.Contains("nodir\\x: ", system.Run("echo x | tee nodir\\x"));
        TfsVolume volume = system.CheckedVolume();
        Assert.Equal(Lines(1, 1000), volume.ReadText(@"C:\T\X.TXT"));
        Assert.Equal(Lines(1, 1000), volume.ReadText(@"C:\T\Y.TXT"));
        Assert.Equal("first\nmore\n", volume.ReadText(@"C:\T\B.TXT"));
    }

    [Fact]
    public void Tee_without_room_keeps_the_old_file_and_the_output()
    {
        (string, string)[] files = [(@"C:\T\A.TXT", Lines(1, 1000)), (@"C:\T\OLD.TXT", "old")];
        int free = TfsVolume.Open(ShellSystem.Boot(files).Disk).FreeSectors;
        ShellSystem system = ShellSystem.Boot([.. files, (@"C:\FILL", new string('f', (free - 4) * 729))]);
        string text = system.Run(@"type \t\a.txt | tee \t\old.txt | find /c ""line""");
        Assert.Contains("disk is full", text);
        Assert.Contains("1000", text);
        Assert.Equal("old", system.CheckedVolume().ReadText(@"C:\T\OLD.TXT"));
    }

    [Fact]
    public void Touch_makes_old_files_new()
    {
        DateTime old = new(2020, 2, 3, 4, 5, 6);
        ShellSystem system = ShellSystem.Boot(volume =>
        {
            volume.MakeDirectory(@"C:\T");
            volume.WriteText(@"C:\T\A.TXT", "content", old);
            volume.WriteText(@"C:\T\E.TXT", "", old);
            volume.WriteText(@"C:\T\NOT.BAK", "", old);
        });
        system.Run(@"touch \t\*.txt");
        Assert.All(system.CheckedVolume().List(@"C:\T"), e => Assert.Equal(e.Name == "NOT.BAK", e.Stamp == old));
    }

    [Fact]
    public void Touch_changes_the_date_and_nothing_else()
    {
        File.WriteAllText(Path.Combine(_folder, "h.txt"), "1\r\n2\n");
        using HostFolder host = new(_folder);
        ShellSystem system = ShellSystem.Boot(host, (@"C:\T\A.TXT", "content"), (@"C:\T\E.TXT", ""));
        system.Run(@"cd \t");
        system.Run("touch *.txt new.txt h:\\new.txt");
        Assert.Contains("stays as it is", system.Run("touch h:\\h.txt"));
        system.Run("touch no.txt /c");
        Assert.Contains("That is a directory", system.Run("touch \\t"));
        Assert.Contains("File not found", system.Run("touch *.zzz"));
        TfsVolume volume = system.CheckedVolume();
        Assert.Equal(["A.TXT", "E.TXT", "new.txt"], volume.List(@"C:\T").Select(e => e.Name).Order(StringComparer.OrdinalIgnoreCase));
        Assert.Equal("content", volume.ReadText(@"C:\T\A.TXT"));
        Assert.Equal("1\r\n2\n", File.ReadAllText(Path.Combine(_folder, "h.txt")));
        Assert.True(File.Exists(Path.Combine(_folder, "new.txt")));
    }

    [Fact]
    public void Cal_agrees_with_the_real_calendar()
    {
        ShellSystem system = ShellSystem.Boot();
        foreach ((int month, int year) in ((int, int)[])[(2, 2024), (2, 1900), (12, 1999), (10, 1583), (8, 9999), (3, 2026)])
        {
            DateTime first = new(year, month, 1);
            int place = ((int)first.DayOfWeek + 6) % 7;
            string days = string.Concat(Enumerable.Repeat("   ", place)) + string.Concat(Enumerable.Range(1, DateTime.DaysInMonth(year, month)).Select(d => $"{d,2} "));
            string wanted = string.Join('\n', days.Chunk(21).Select(w => new string(w).TrimEnd()));
            string text = system.Run($"cal {month} {year}");
            Assert.Contains($"{first:MMMM yyyy}", text);
            Assert.Equal(wanted, string.Join('\n', text.Split('\n').Skip(2).Select(l => l.TrimEnd())).TrimEnd('\n'));
        }
        Assert.Contains("Su Mo Tu We Th Fr Sa\n 1  2  3  4  5  6  7", system.Run("cal feb 2026 /s"));
        Assert.Contains("Mo Tu We Th Fr Sa Su", system.Run("cal"));
        system.Run(@"cal 2026 > \t\y.txt");
        string[] all = system.CheckedVolume().ReadText(@"C:\T\Y.TXT").Split('\n');
        Assert.All(all, l => Assert.True(l.Length < 80));
        Assert.Equal(12, Regex.Matches(string.Join('\n', all), "Mo Tu").Count);
        Assert.Contains("no month", system.Run("cal 13"));
        Assert.Contains("13 is no month", system.Run("cal 13 2026"));
        Assert.Contains("no month", system.Run("cal hello"));
        Assert.Contains("takes a month and a year", system.Run("cal 1 2 3"));
    }

    [Fact]
    public void Which_says_what_runs()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\CALC.BAT", "@echo mine\n"));
        Assert.Equal("DIR is a command of the shell", system.Run("which dir"));
        Assert.Equal(@"C:\BIN\CALC.EXE", system.Run("which calc"));
        system.Run(@"cd \t");
        Assert.Equal(@"C:\T\CALC.BAT", system.Run("which calc"));
        Assert.Equal("C:\\T\\CALC.BAT\nC:\\BIN\\CALC.EXE", system.Run("which calc /a"));
        Assert.Contains("NOPE is not found", system.Run("which nope"));
        Assert.Equal("1", system.Run("echo %errorlevel%"));
    }

    [Fact]
    public void Which_knows_all_commands_of_the_shell()
    {
        static IEnumerable<string> Names(string file, string pattern)
        {
            return Regex.Matches(File.ReadAllText(Path.Combine(LibraryHost.OsFolder, file)), pattern).Select(m => m.Groups[1].Value).Order();
        }
        string list = Regex.Match(File.ReadAllText(Path.Combine(LibraryHost.OsFolder, "bin", "which", "which.c")), @"inside\[\] = \{(.*?)\}", RegexOptions.Singleline).Value;
        Assert.Equal(Names(Path.Combine("command", "run.c"), "\\{ \"([A-Z]+)\", do_"), Regex.Matches(list, "\"([A-Z]+)\"").Select(m => m.Groups[1].Value).Order());
    }

    /// <summary>Only the first 16 characters of a pattern were kept, and "ABCDEFGHIJKLMN*." matched them both.</summary>
    [Fact]
    public void A_long_wildcard_does_not_delete_what_it_does_not_match()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\ABCDEFGHIJKLMNO", "a"), (@"C:\T\ABCDEFGHIJKLMN.C", "b"));
        Assert.Contains("File not found", system.Run(@"del \t\ABCDEFGHIJKLMN**.BAK"));
        Assert.Equal(2, system.CheckedVolume().List(@"C:\T").Count());
    }

    /// <summary>The name was cut without a word, and .SYM was then written behind the end of its buffer.</summary>
    [Fact]
    public void Asm_refuses_a_target_whose_name_is_too_long()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\A.ASM", "_start: MOV A, 0\n        HLT\n"));
        foreach (int length in (int[])[157, 158, 161])
        {
            string name = @"\t\".PadRight(length, 'n');
            Assert.Contains("name is too long", system.Run($@"asm \t\a.asm -o {name}"));
        }
        Assert.DoesNotContain("too long", system.Run(@"asm \t\a.asm -o \t\b"));
        Assert.True(system.CheckedVolume().Exists(@"C:\T\B.SYM"));
    }
}
