using TernarySim.Core;
using TernarySim.Storage;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>PACK. The reader in this file was written from docs/os/pack-format.md and not from the program.</summary>
public sealed class PackTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("ternarysim-pack-").FullName;

    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    private static short[] Text(string text)
    {
        return [.. text.Select(c => (short)c)];
    }

    /// <summary>Files of every kind: text, code, chance, one letter many times, and the lengths at which something changes.</summary>
    private static Dictionary<string, short[]> Kinds()
    {
        Random random = new(243);
        short[] code = File.ReadAllText(Path.Combine(LibraryHost.OsFolder, "lib", "conio.c")).Select((c, i) => (short)(i % 3 == 0 ? (c * 77) - 5000 : c - 60)).ToArray();
        short[] poor = [.. Enumerable.Range(0, 5000).Select(_ => (short)(random.Next(3) - 1))];
        return new Dictionary<string, short[]>
        {
            ["TEXT.TXT"] = Text(File.ReadAllText(Path.Combine(LibraryHost.OsFolder, "lib", "string.c"))),
            ["CODE.BIN"] = code,
            ["CHANCE.BIN"] = [.. Enumerable.Range(0, 3000).Select(_ => (short)random.Next(-9841, 9842))],
            ["POOR.BIN"] = poor,
            ["SAME.BIN"] = [.. Enumerable.Repeat((short)-9841, 39366)],
            ["LONG.BIN"] = [.. Enumerable.Range(0, 39367).Select(i => (short)(i % 731 == 0 ? i / 731 : i % 19 * 500))],
            ["ONE.BIN"] = [9841],
            ["TWO.TXT"] = Text("ab"),
            ["EMPTY.TXT"] = [],
        };
    }

    private static ShellSystem Boot(IEnumerable<KeyValuePair<string, short[]>> files)
    {
        return ShellSystem.Boot(volume =>
        {
            foreach ((string name, short[] content) in files)
            {
                volume.WriteFile(@"C:\T\" + name, content);
            }
        });
    }

    // ---- a second reader ----

    private static int Word(short[] from, int at) => from[at] + (19683 * from[at + 1]);

    private static int Sum(ReadOnlySpan<short> data)
    {
        const int R = 165_697_834;
        int sum = 1;
        foreach (short t in data)
        {
            sum = Plain(sum, t * 19683);
            for (int i = 0; i < 9; i++)
            {
                int high = T3.GetTrit(sum, 17);
                sum = Plain((sum - (high * 129_140_163)) * 3, high * R);
            }
        }
        return sum;
    }

    /// <summary>Adds without carry.</summary>
    private static int Plain(int a, int b)
    {
        int result = 0;
        for (int i = 17; i >= 0; i--)
        {
            int t = T3.GetTrit(a, i) + T3.GetTrit(b, i);
            result = (result * 3) + (t > 1 ? t - 3 : t < -1 ? t + 3 : t);
        }
        return result;
    }

    private sealed class Trits(short[] data, int from, int length)
    {
        private int _at;

        public bool AtEnd => (_at + 8) / 9 == length;

        public int Take(int count)
        {
            int value = 0;
            while (count-- > 0)
            {
                Assert.True(_at < length * 9);
                value = (value * 3) + T3.GetTrit(data[from + (_at / 9)], 8 - (_at % 9));
                _at++;
            }
            return value;
        }
    }

    private static Dictionary<(int Length, int Code), int> Tree(Trits trits, int symbols)
    {
        List<int> lengths = [];
        while (lengths.Count < symbols)
        {
            int length = trits.Take(2) + 4;
            lengths.AddRange(length > 0 ? [length] : Enumerable.Repeat(0, trits.Take(3) + 14));
        }
        Assert.Equal(symbols, lengths.Count);
        Dictionary<(int, int), int> codes = [];
        int code = 0;
        for (int length = 1; length <= 8; length++)
        {
            code *= 3;
            for (int i = 0; i < symbols; i++)
            {
                if (lengths[i] == length)
                {
                    codes[(length, code++)] = i;
                }
            }
        }
        return codes;
    }

    private static int Next(Trits trits, Dictionary<(int, int), int> tree)
    {
        int code = 0;
        for (int length = 1; length <= 8; length++)
        {
            code = (code * 3) + trits.Take(1) + 1;
            if (tree.TryGetValue((length, code), out int symbol))
            {
                return symbol;
            }
        }
        throw new InvalidDataException("no such code");
    }

    private static int Number(Trits trits, int symbol)
    {
        if (symbol < 2)
        {
            return symbol + 1;
        }
        int k = ((symbol - 2) / 6) + 1;
        int s = (int)Math.Pow(3, k - 1);
        return (3 * s) + ((symbol - 2) % 6 * s) + trits.Take(k - 1) + ((s - 1) / 2);
    }

    private static List<short> Unpack(short[] data, int from, int packed, int length)
    {
        Trits trits = new(data, from, packed);
        Dictionary<(int, int), int> main = Tree(trits, 356);
        Dictionary<(int, int), int> low = Tree(trits, 243);
        Dictionary<(int, int), int> far = Tree(trits, 50);
        List<short> result = [];
        while (result.Count < length)
        {
            int symbol = Next(trits, main);
            if (symbol < 243)
            {
                result.Add((short)(symbol - 121));
            }
            else if (symbol < 324)
            {
                result.Add((short)(((symbol - 283) * 243) + Next(trits, low) - 121));
            }
            else
            {
                int count = Number(trits, symbol - 324) + 2;
                int distance = Number(trits, Next(trits, far));
                while (count-- > 0)
                {
                    result.Add(result[^distance]);
                }
            }
        }
        Assert.Equal(length, result.Count);
        Assert.True(trits.AtEnd);
        return result;
    }

    private static Dictionary<string, short[]> Read(short[] archive)
    {
        Dictionary<string, short[]> files = [];
        Assert.Equal([84, 80, 1], archive[..3]);
        int at = 3;
        int count = 0;
        for (; archive[at] != 'E'; count++)
        {
            int length = archive[at + 1];
            string name = string.Concat(archive.Skip(at + 2).Take(length).Select(c => (char)c));
            Assert.Equal(Sum(archive.AsSpan(at, length + 7)), Word(archive, at + length + 7));
            bool isFile = archive[at] == 'F';
            at += length + 9;
            if (!isFile)
            {
                files[name + "\\"] = [];
                continue;
            }
            List<short> content = [];
            for (; archive[at] != 'C'; at += 5 + Word(archive, at + 3))
            {
                int packed = Word(archive, at + 3);
                content.AddRange(archive[at] == 'S' ? archive.Skip(at + 5).Take(packed) : Unpack(archive, at + 5, packed, Word(archive, at + 1)));
            }
            files[name] = [.. content];
            Assert.Equal(Sum(files[name]), Word(archive, at + 1));
            at += 3;
        }
        Assert.Equal(count, Word(archive, at + 1));
        Assert.Equal(Sum(archive.AsSpan(at, 3)), Word(archive, at + 3));
        Assert.Equal(archive.Length, at + 5);
        return files;
    }

    // ---- a writer that does not care ----

    private static void AddWord(List<short> to, int value)
    {
        to.Add((short)T3.Lo(value));
        to.Add((short)T3.Hi(value));
    }

    private static short[] Archive(params (string Name, short[] Content)[] files)
    {
        List<short> all = [84, 80, 1];
        foreach ((string name, short[] content) in files)
        {
            List<short> head = [(short)'F', (short)name.Length, .. Text(name), 0];
            AddWord(head, 20261225);
            AddWord(head, 120000);
            all.AddRange(head);
            AddWord(all, Sum([.. head]));
            all.Add((short)'S');
            AddWord(all, content.Length);
            AddWord(all, content.Length);
            all.AddRange(content);
            all.Add((short)'C');
            AddWord(all, Sum(content));
        }
        List<short> end = [(short)'E'];
        AddWord(end, files.Length);
        all.AddRange(end);
        AddWord(all, Sum([.. end]));
        return [.. all];
    }

    [Fact]
    public void What_goes_in_comes_out_and_a_second_reader_agrees()
    {
        Dictionary<string, short[]> kinds = Kinds();
        ShellSystem system = Boot(kinds);
        system.Run(@"cd \t");
        string added = system.Run(@"pack a \all *.*", 4_000_000_000);
        Assert.Contains("in all", added);
        Assert.EndsWith("9 files, all good", system.Run(@"pack t \all", 2_000_000_000));
        system.Run(@"pack x \all \out > \log.txt", 2_000_000_000);
        Assert.Contains("9 files", system.Run(@"pack l \all"));
        TfsVolume volume = system.CheckedVolume();
        short[] archive = volume.ReadFile(@"C:\ALL.PAK");
        Dictionary<string, short[]> read = Read(archive);
        Assert.Equal(kinds.Keys.Order(), read.Keys.Order());
        Assert.All(kinds, k =>
        {
            Assert.Equal(k.Value, read[k.Key]);
            Assert.Equal(k.Value, volume.ReadFile(@"C:\OUT\" + k.Key));
        });
        Assert.True(archive.Length < kinds.Values.Sum(v => v.Length) / 3, $"{archive.Length} trytes");
        Assert.DoesNotContain(volume.List(@"C:\"), e => e.Name.Contains('$'));
    }

    [Fact]
    public void Folders_replacing_and_the_other_drive()
    {
        using HostFolder host = new(_folder);
        ShellSystem system = ShellSystem.Boot(host, (@"C:\T\W\A.TXT", "first"), (@"C:\T\W\SUB\B.TXT", "bbb"), (@"C:\T\C.TXT", "ccc"));
        system.Run(@"md \t\w\empty");
        system.Run(@"cd \t");
        system.Run("attrib +h c.txt");
        system.Run("pack a h:\\s w c.txt");
        system.Run("echo second> w\\a.txt");
        system.Run("pack a h:\\s c:\\t\\w");
        Assert.EndsWith("3 files", system.Run("pack l h:\\s"));
        system.Run(@"pack x h:\s h:\back");
        system.Run(@"pack x h:\s \back");
        Assert.Contains("is there already. /Y replaces it", system.Run(@"pack x h:\s \back"));
        system.Run("echo third> \\back\\w\\a.txt");
        Assert.DoesNotContain("already", system.Run(@"pack x h:\s \back /y"));
        // The archive itself stays out, also when it lies in the folder that is packed.
        system.Run("move h:\\s.pak .");
        system.Run("pack a s . ");
        TfsVolume volume = system.CheckedVolume();
        Assert.Equal("second\n", volume.ReadText(@"C:\BACK\W\A.TXT"));
        Assert.Equal("bbb", volume.ReadText(@"C:\BACK\W\SUB\B.TXT"));
        Assert.Empty(volume.List(@"C:\BACK\W\EMPTY"));
        Assert.Equal(TfsEntry.HiddenAttribute, volume.List(@"C:\BACK").Single(e => e.Name == "C.TXT").Attributes);
        Assert.Equal("second\n", File.ReadAllText(Spelled.Below(_folder, "back", "W", "A.TXT")).Replace("\r\n", "\n"));
        Assert.Equal([@"C.TXT", @"W\", @"W\A.TXT", @"W\EMPTY\", @"W\SUB\", @"W\SUB\B.TXT"], Read(volume.ReadFile(@"C:\T\S.PAK")).Keys.Select(k => k.ToUpperInvariant()).Order(StringComparer.Ordinal));
        Assert.DoesNotContain(Directory.GetFiles(_folder, "*", SearchOption.AllDirectories), f => f.Contains('$'));
    }

    [Theory]
    [InlineData(@"..\EVIL.TXT")]
    [InlineData(@"C:\EVIL.TXT")]
    [InlineData(@"C:EVIL.TXT")]
    [InlineData(@"\EVIL.TXT")]
    [InlineData(@"A\..\..\EVIL.TXT")]
    [InlineData("A/../../EVIL.TXT")]
    [InlineData(@"A\\EVIL.TXT")]
    [InlineData(@".\EVIL.TXT")]
    [InlineData(@"H:\EVIL.TXT")]
    [InlineData(@"A\..")]
    [InlineData("NUL")]
    [InlineData("COM1")]
    [InlineData(@"SUB\com1")]
    [InlineData(@"com1\X")]
    [InlineData(@"CON.\X")]
    public void Names_that_lead_out_are_refused(string name)
    {
        ShellSystem system = Boot([new("X.PAK", Archive((name, Text("evil")), ("GOOD.TXT", Text("good"))))]);
        system.Run(@"cd \t");
        string text = system.Run(@"pack x x in");
        Assert.False(system.Session.Computer.Serial.Cable.TryTakeSent(out _));          // COM1 is the serial line
        TfsVolume volume = system.CheckedVolume();
        Assert.Equal("good", volume.ReadText(@"C:\T\IN\GOOD.TXT"));
        Assert.DoesNotContain(volume.List(@"C:\T").Concat(volume.List(@"C:\")), e => e.Name.StartsWith("EVIL", StringComparison.OrdinalIgnoreCase));
        if (name != @"CON.\X")
        {
            Assert.Contains("refused", text);
        }
    }

    [Fact]
    public void A_damaged_archive_never_gives_a_wrong_file()
    {
        Dictionary<string, short[]> files = new() { ["A.TXT"] = Text(string.Concat(Enumerable.Range(0, 400).Select(i => $"line {i * i}\n"))), ["B.TXT"] = Text("second file\n") };
        ShellSystem maker = Boot(files);
        maker.Run(@"cd \t");
        maker.Run("pack a good a.txt b.txt");
        short[] good = maker.CheckedVolume().ReadFile(@"C:\T\GOOD.PAK");
        Random random = new(9);
        Dictionary<string, short[]> bad = [];
        for (int i = 0; i < 40; i++)
        {
            short[] copy = [.. good];
            if (i % 8 == 7)
            {
                copy = copy[..random.Next(1, copy.Length)];
            }
            else
            {
                int at = i < 5 ? 3 + (i * 4) : random.Next(copy.Length);
                copy[at] = (short)(i % 2 == 0 ? random.Next(-9841, 9842) : copy[at] > 9000 ? copy[at] - 1 : copy[at] + 1);
                if (copy[at] == good[at])
                {
                    copy[at]++;
                }
            }
            bad[$"B{i}.PAK"] = copy;
        }
        bad["RUN.BAT"] = Text("@echo off\nfor /l %%i in (0,1,39) do call one.bat %%i\n");
        bad["ONE.BAT"] = Text("@echo off\necho old> d\\o%1\\a.txt\npack t b%1\nif not errorlevel 1 echo missed %1\npack x b%1 d\\o%1 /y\n");
        ShellSystem system = Boot(bad);
        system.Run(@"cd \t");
        system.Run("for /l %i in (0,1,39) do md d\\o%i");
        system.Run("run > log.txt 2>&1", 8_000_000_000);
        TfsVolume volume = system.CheckedVolume();
        string log = volume.ReadText(@"C:\T\LOG.TXT");
        Assert.DoesNotContain("missed", log);
        Assert.DoesNotContain("stopped", log);
        for (int i = 0; i < 40; i++)
        {
            foreach (TfsEntry entry in volume.List($@"C:\T\D\O{i}").Where(e => !e.IsDirectory))
            {
                short[] content = volume.ReadFile($@"C:\T\D\O{i}\{entry.Name}");
                Assert.True(files.Values.Any(f => f.AsSpan().SequenceEqual(content)) || content.AsSpan().SequenceEqual(Text("old\n")), $"{i}: {entry.Name} {content.Length}");
            }
        }
    }

    [Fact]
    public void Without_room_the_old_archive_and_the_old_files_stay()
    {
        Random random = new(4);
        short[] noise = [.. Enumerable.Range(0, 7000).Select(_ => (short)random.Next(-9841, 9842))];
        Dictionary<string, short[]> files = new() { ["S.PAK"] = Archive(("OLD.TXT", Text("old")), ("BIG.BIN", noise)), ["BIG.BIN"] = noise, ["OUT\\BIG.BIN"] = Text("before") };
        ShellSystem system = ShellSystem.Boot(volume =>
        {
            volume.MakeDirectory(@"C:\T\OUT");
            foreach ((string name, short[] content) in files)
            {
                volume.WriteFile(@"C:\T\" + name, content);
            }
            volume.WriteFile(@"C:\FILL", new short[(volume.FreeSectors - 5) * 729]);
        });
        system.Run(@"cd \t");
        string text = system.Run("pack a s big.bin");
        Assert.Contains("disk is full", text);
        Assert.Contains("is as it was before", text);
        text = system.Run("pack x s out /y");
        Assert.Contains("disk is full", text);
        Assert.DoesNotContain("damaged", text);
        TfsVolume disk = system.CheckedVolume();
        Assert.Equal(files["S.PAK"], disk.ReadFile(@"C:\T\S.PAK"));
        Assert.Equal("before", disk.ReadText(@"C:\T\OUT\BIG.BIN"));
        Assert.Equal("old", disk.ReadText(@"C:\T\OUT\OLD.TXT"));
        Assert.DoesNotContain(disk.List(@"C:\T"), e => e.Name.Contains('$'));
    }

    [Fact]
    public void Wrong_commands_and_wrong_files()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\A.TXT", "a"), (@"C:\T\NO.PAK", "no archive at all"));
        system.Run(@"cd \t");
        foreach (string command in (string[])["pack", "pack a x", "pack q x y", "pack l", "pack x a b c", "pack \"\" x"])
        {
            Assert.Contains("PACK A archive files", system.Run(command));
        }
        Assert.Contains("is no archive", system.Run("pack t no"));
        Assert.Contains("File not found", system.Run("pack l nothing"));
        Assert.Contains("nothing to pack", system.Run("pack a new *.zzz"));
        string text = system.Run("pack a no a.txt");
        Assert.Contains("is as it was before", text);
        TfsVolume volume = system.CheckedVolume();
        Assert.Equal("no archive at all", volume.ReadText(@"C:\T\NO.PAK"));
        Assert.Equal(["A.TXT", "NO.PAK"], volume.List(@"C:\T").Select(e => e.Name).Order());
    }
}
