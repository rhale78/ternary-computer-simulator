using TernarySim.Core;
using TernarySim.Storage;

namespace TernarySim.SystemImage.Tests.Kernel;

/// <summary>
/// Real programs change files on a real TernDOS, and the power fails after every single sector that the disk writes. Whatever was
/// on the disk before must still be there, whole, unless its successor is.
/// </summary>
public sealed class PowerCutTests
{
    private const int SectorSize = 729;

    /// <summary>What every test program starts with. A file of version v holds nothing but v, and v also tells how long it is.</summary>
    private const string Common = """
        #define open(p, m) __syscall(SYS_OPEN, p, m, 0, 0)
        #define close(h) __syscall(SYS_CLOSE, h, 0, 0, 0)
        #define read(h, b, n) __syscall(SYS_READ, h, b, n, 0)
        #define write(h, b, n) __syscall(SYS_WRITE, h, b, n, 0)
        #define seek(h, o, f) __syscall(SYS_SEEK, h, o, f, 0)
        #define delete(p) __syscall(SYS_DELETE, p, 0, 0, 0)
        #define rename(a, b) __syscall(SYS_RENAME, a, b, 0, 0)
        #define replace(a, b) __syscall(59, a, b, 0, 0)
        #define mkdir(p) __syscall(SYS_MKDIR, p, 0, 0, 0)
        #define sync() __syscall(SYS_SYNC, 0, 0, 0, 0)
        #define CHECK(what, wanted) { int got = what; if (got != wanted) { say("line", __LINE__); say("got", got); return 1; } }
        char block[3000];
        void fill(int value) { for (int i = 0; i < 3000; i++) block[i] = value; }
        int size_of(int version) { return version * 977 % 6000; }
        /* Writes in pieces of `step`. Returns what close() says, or the error of a write. */
        int save(char *path, int version, int size, int step) {
            int h = open(path, O_CREATE);
            int result = 0;
            if (h < 0) return h;
            fill(version);
            for (int done = 0; done < size && result == 0; done += step) {
                int part = size - done < step ? size - done : step;
                int written = write(h, block, part);
                if (written != part) result = written < 0 ? written : E_DISKFULL;
            }
            int closed = close(h);
            return result ? result : closed;
        }

        """;

    private static short[] Filled(int size, int value)
    {
        return Enumerable.Repeat((short)value, size).ToArray();
    }

    private static int SizeOf(int version)
    {
        return version * 977 % 6000;
    }

    /// <summary>
    /// Runs the program and looks at the disk as it is after each write. Lost clusters are allowed, nothing else is, except
    /// where a test says so.
    /// </summary>
    private static TfsVolume CutEverywhere(int free, Action<TfsVolume> prepare, string body, Action<TfsVolume, string> verify, string[]? allowed = null)
    {
        RecordingDisk? recorder = null;
        TestSystem system = TestSystem.Boot(900, null, volume =>
        {
            prepare(volume);
            volume.WriteFile("FILL", Filled((volume.FreeSectors - free) * SectorSize, 99));
        }, disk => recorder = new RecordingDisk(disk), ("CUT", Common + body));
        system.Run("cut", 0, 2_000_000_000);
        TfsVolume end = system.CheckedVolume();
        short[] fill = end.ReadFile("FILL");
        recorder!.AfterEachWrite((volume, story) =>
        {
            foreach (string problem in volume.Check())
            {
                Assert.True(problem.Contains("lost clusters") || (allowed ?? []).Any(problem.Contains), $"{story}: {problem}");
            }
            Assert.True(volume.ReadFile("FILL").AsSpan().SequenceEqual(fill), $"{story}: FILL has changed");
            verify(volume, story);
        });
        return end;
    }

    private static void IsOneOf(TfsVolume volume, string path, string story, params short[][] contents)
    {
        Assert.True(volume.Exists(path), $"{story}: {path} is gone");
        short[] now = volume.ReadFile(path);
        Assert.True(contents.Any(content => now.AsSpan().SequenceEqual(content)), $"{story}: {path} has {now.Length} trytes, the first is {(now.Length > 0 ? now[0] : 0)}");
    }

    /// <summary>A file of any version, but all of it.</summary>
    private static void IsWhole(TfsVolume volume, string path, string story)
    {
        short[] now = volume.ReadFile(path);
        int version = now.Length > 0 ? now[0] : 0;
        Assert.True(now.AsSpan().SequenceEqual(Filled(SizeOf(version), version)), $"{story}: {path} has {now.Length} trytes, the first is {version}");
    }

    [Theory]
    [InlineData(0, 10 * 729, 1000)]     // would fit into its old sectors only
    [InlineData(4, 12 * 729, 1458)]     // would fit if it took the old ones as well
    [InlineData(4, 12 * 729, 100)]
    [InlineData(0, 1, 1)]
    public void A_file_that_would_only_fit_over_its_old_self_is_refused_and_the_old_one_stays(int free, int size, int step)
    {
        short[] old = Filled(10 * SectorSize, 1);
        TfsVolume end = CutEverywhere(free, volume => volume.WriteFile("DATA", old), $$"""
            int main(void) {
                struct diskinfo before, after;
                __syscall(SYS_DISKINFO, 'C', &before, 0, 0);
                CHECK(save("C:\\DATA", 2, {{size}}, {{step}}), E_DISKFULL);
                __syscall(SYS_DISKINFO, 'C', &after, 0, 0);
                CHECK(after.free, before.free);
                int h = open("C:\\DATA", O_READ);
                CHECK(read(h, block, 3000), 3000);
                for (int i = 0; i < 3000; i++) CHECK(block[i], 1);
                CHECK(close(h), 0);
                h = open("C:\\DATA", O_CREATE);
                CHECK(write(h, block, 3000) < 3000, 1);
                CHECK(__syscall(SYS_DISCARD, h, 0, 0, 0), 0);
                return 0;
            }
            """, (volume, story) => IsOneOf(volume, "DATA", story, old));
        Assert.Equal(free, end.FreeSectors);
    }

    [Theory]
    [InlineData(10, 7 * 729, 729)]
    [InlineData(10, 7 * 729 + 5, 3000)]
    [InlineData(10, 10 * 729, 77)]
    [InlineData(1, 0, 1)]
    public void Replacing_a_file_shows_the_old_or_the_new_content_and_never_anything_else(int free, int size, int step)
    {
        short[] old = Filled(9 * SectorSize, 1);
        short[] wanted = Filled(size, 2);
        TfsVolume end = CutEverywhere(free, volume => volume.WriteFile("DATA", old), $$"""
            int main(void) {
                CHECK(save("C:\\DATA", 2, {{size}}, {{step}}), 0);
                return 0;
            }
            """, (volume, story) => IsOneOf(volume, "DATA", story, old, wanted));
        Assert.Equal(wanted, end.ReadFile("DATA"));
    }

    /// <summary>The disk copies by itself. The order stays the same: the content, then the directory that leads to it.</summary>
    [Theory]
    [InlineData(10, 9, 7 * 729)]
    [InlineData(40, 9, (30 * 729) + 5)]
    [InlineData(40, 0, (30 * 729) + 5)]
    [InlineData(10, 9, 0)]
    public void A_copy_made_by_the_disk_is_the_old_or_the_new_file_and_never_anything_else(int free, int before, int size)
    {
        short[] old = Filled(before * SectorSize, 1);
        short[] wanted = Filled(size, 2);
        TfsVolume end = CutEverywhere(free, volume =>
        {
            volume.WriteFile("SOURCE", wanted);
            if (before > 0)
            {
                volume.WriteFile("DATA", old);
            }
        }, $$"""
            int main(void) {
                int a = open("C:\\SOURCE", O_READ);
                int b = open("C:\\DATA", O_CREATE);
                CHECK(__syscall(SYS_FILECOPY, a, b, 5 * 729, 0), {{Math.Min(size, 5 * 729)}});
                sync();
                CHECK(__syscall(SYS_FILECOPY, a, b, 1000000, 0), {{Math.Max(0, size - (5 * 729))}});
                CHECK(close(b), 0);
                return 0;
            }
            """, (volume, story) =>
        {
            if (before > 0)
            {
                IsOneOf(volume, "DATA", story, old, wanted);
            }
            else if (volume.Exists("DATA"))
            {
                // A file that is new grows, but everything that its size promises is there.
                Assert.True(volume.ReadFile("DATA").All(tryte => tryte == 2), $"{story}: DATA holds something else");
            }
        }, before > 0 ? null : [@"\DATA: wrong size"]);         // as with write(): its clusters come before its size
        Assert.Equal(wanted, end.ReadFile("DATA"));
    }

    /// <summary>The system writes its cache to the disk every few seconds, also when a program is only half done.</summary>
    [Fact]
    public void A_program_that_takes_its_time_does_not_cost_the_old_file()
    {
        short[] old = Filled(9 * SectorSize, 1);
        CutEverywhere(20, volume => volume.WriteFile("DATA", old), """
            int main(void) {
                int h = open("C:\\DATA", O_CREATE);
                fill(2);
                CHECK(write(h, block, 2000), 2000);
                sync();
                CHECK(write(h, block, 2000), 2000);
                sync();
                CHECK(close(h), 0);
                return 0;
            }
            """, (volume, story) => IsOneOf(volume, "DATA", story, old, Filled(4000, 2)));
    }

    [Fact]
    public void Who_makes_room_and_writes_the_rest_gets_the_whole_file()
    {
        short[] old = Filled(5 * SectorSize, 1);
        CutEverywhere(4, volume =>
        {
            volume.WriteFile("DATA", old);
            volume.WriteFile("WASTE", Filled(9 * SectorSize, 7));
        }, """
            int main(void) {
                int h = open("C:\\DATA", O_CREATE);
                fill(2);
                CHECK(write(h, block, 2916), 2916);
                CHECK(write(h, block, 1000), E_DISKFULL);
                CHECK(delete("C:\\WASTE"), 0);
                CHECK(write(h, block, 1000), 1000);
                CHECK(close(h), 0);
                return 0;
            }
            """, (volume, story) => IsOneOf(volume, "DATA", story, old, Filled(3916, 2)));
    }

    /// <summary>The sectors of a deleted file must not go to another one while the disk still has the name.</summary>
    [Fact]
    public void A_deleted_file_is_there_as_a_whole_or_not_at_all()
    {
        CutEverywhere(1, volume =>
        {
            volume.WriteFile("A", Filled(SizeOf(5), 5));
            volume.WriteFile("B", Filled(SizeOf(4), 4));
        }, """
            int main(void) {
                CHECK(delete("C:\\A"), 0);
                CHECK(save("C:\\C", 3, size_of(3), 1458), 0);
                CHECK(delete("C:\\B"), 0);
                CHECK(save("C:\\A", 2, size_of(2), 200), 0);
                return 0;
            }
            """, (volume, story) =>
        {
            foreach (string name in (string[])["A", "B", "C"])
            {
                // A new file grows; until it is complete it may be shorter.
                if (volume.Exists(name) && volume.ReadFile(name) is { Length: > 0 } data)
                {
                    Assert.True(data.All(tryte => tryte == data[0]), $"{story}: {name} is a mixture");
                    Assert.True(data[0] < 4 || data.Length == SizeOf(data[0]), $"{story}: {name} has {data.Length} trytes");
                }
            }
        });
    }

    /// <summary>The two directories are in different sectors, and either of them may be written first.</summary>
    [Fact]
    public void A_file_that_moves_to_another_directory_is_never_gone()
    {
        CutEverywhere(20, volume =>
        {
            volume.WriteFile("A/X", Filled(2000, 1));
            volume.WriteFile("B/Y", Filled(3000, 2));
        }, """
            int main(void) {
                CHECK(rename("C:\\A\\X", "C:\\B\\X"), 0);
                CHECK(rename("C:\\B\\Y", "C:\\A\\Y"), 0);
                return 0;
            }
            """, (volume, story) =>
        {
            IsOneOf(volume, volume.Exists("A/X") ? "A/X" : "B/X", story, Filled(2000, 1));
            IsOneOf(volume, volume.Exists("B/Y") ? "B/Y" : "A/Y", story, Filled(3000, 2));
        }, ["cross linked"]);
    }

    /// <summary>One file takes the place of another: in one sector of a directory, in two of them, and from another directory.</summary>
    [Fact]
    public void A_file_that_takes_the_place_of_another_leaves_the_old_one_or_the_new_one_under_the_name()
    {
        TfsVolume end = CutEverywhere(0, volume =>
        {
            volume.WriteFile("A/NEAR", Filled(2000, 1));
            volume.WriteFile("A/X", Filled(3000, 2));
            volume.WriteFile("A/FAR", Filled(1000, 3));
            for (int i = 0; i < 30; i++)
            {
                volume.WriteFile("A/F" + i, []);
            }
            volume.WriteFile("A/Y", Filled(4000, 4));
            volume.WriteFile("A/LAST", Filled(1500, 5));
            volume.WriteFile("B/Z", Filled(2500, 6));
        }, """
            int main(void) {
                struct diskinfo info;
                CHECK(replace("C:\\A\\NEAR", "C:\\A\\X"), 0);
                CHECK(replace("C:\\A\\FAR", "C:\\A\\Y"), 0);
                CHECK(sync(), 0);
                CHECK(replace("C:\\A\\LAST", "C:\\A\\X"), 0);
                CHECK(replace("C:\\A\\Y", "C:\\B\\Z"), 0);
                __syscall(SYS_DISKINFO, 'C', &info, 0, 0);
                CHECK(info.free, 5 + 6 + 3 + 4);
                CHECK(save("C:\\NEW", 9, 9 * 729, 729), 0);
                return 0;
            }
            """, (volume, story) =>
        {
            IsOneOf(volume, "A/X", story, Filled(3000, 2), Filled(2000, 1), Filled(1500, 5));
            IsOneOf(volume, "B/Z", story, Filled(2500, 6), Filled(1000, 3));
            if (volume.Exists("A/Y"))
            {
                IsOneOf(volume, "A/Y", story, Filled(4000, 4), Filled(1000, 3));
            }
            else
            {
                IsOneOf(volume, "B/Z", story, Filled(1000, 3));
            }
        }, ["cross linked", @"\NEW: wrong size", @"\NEW: runs into free cluster"]);
        Assert.Equal(Filled(1500, 5), end.ReadFile("A/X"));
        Assert.Equal(Filled(1000, 3), end.ReadFile("B/Z"));
        Assert.Equal(31, end.List("A").Count());
    }

    /// <summary>A new directory, and one that grows, get a sector that held something else before.</summary>
    [Fact]
    public void Directories_never_show_what_was_in_their_sectors_before()
    {
        CutEverywhere(3, volume => volume.WriteFile("WASTE", Filled(80 * SectorSize, 7)), """
            char name[20] = "C:\\D\\F00";
            int main(void) {
                CHECK(delete("C:\\WASTE"), 0);
                CHECK(mkdir("C:\\D"), 0);
                for (int i = 0; i < 60; i++) {
                    name[6] = '0' + i / 10;
                    name[7] = '0' + i % 10;
                    CHECK(save(name, 1, 1, 1), 0);
                    if (i % 9 == 0) sync();
                }
                return 0;
            }
            """, (volume, story) =>
        {
            if (volume.Exists("D"))
            {
                Assert.All(volume.List("D"), entry => Assert.True(entry.Name.StartsWith('F') && entry.Size is 0 or 1, $"{story}: {entry.Name}"));
            }
        });
    }

    /// <summary>A file that comes back is there with all of its content, or not there yet.</summary>
    [Fact]
    public void A_file_is_undeleted_whole_or_not_at_all()
    {
        short[] old = Filled(3000, 1);
        TfsVolume end = CutEverywhere(0, volume => volume.WriteFile("DATA", old), """
            int main(void) {
                struct dirent e;
                CHECK(__syscall(SYS_DELETE, "DATA", 0, 0, 0), 0);
                __syscall(SYS_SYNC, 0, 0, 0, 0);
                int n = __syscall(SYS_DELETED, "C:\\", 0, &e, 0);
                CHECK(e.reserved[0], 1);
                CHECK(__syscall(SYS_UNDELETE, "DATA", n, 0, 0), 0);
                return 0;
            }
            """, (volume, story) =>
        {
            if (volume.List("").Any(e => e.Name == "DATA"))
            {
                Assert.True(volume.ReadFile("DATA").AsSpan().SequenceEqual(old), story);
            }
        });
        Assert.Equal(old, end.ReadFile("DATA"));
    }

    /// <summary>
    /// The other way to change a file: over what is there. Each sector is the old or the new one, and a full disk is no reason to refuse.
    /// </summary>
    [Fact]
    public void Writing_in_place_needs_no_room_and_keeps_the_rest()
    {
        TfsVolume end = CutEverywhere(0, volume => volume.WriteFile("DATA", Filled(6000, 1)), """
            int main(void) {
                int h = open("C:\\DATA", O_RDWR);
                fill(2);
                CHECK(seek(h, 1000, SEEK_SET), 1000);
                CHECK(write(h, block, 3000), 3000);
                CHECK(seek(h, 6000, SEEK_SET), 6000);
                CHECK(write(h, block, 3000), 561);
                CHECK(write(h, block, 3000), E_DISKFULL);
                CHECK(close(h), 0);
                return 0;
            }
            """, (volume, story) =>
        {
            short[] now = volume.ReadFile("DATA");
            Assert.True(now.Length is 6000 or 6561, $"{story}: {now.Length} trytes");
            for (int i = 0; i < now.Length; i++)
            {
                bool changed = i is >= 1000 and < 4000 or >= 6000;
                Assert.True(now[i] == 1 && i < 6000 || changed && now[i] == 2, $"{story}: {now[i]} at {i}");
            }
        });
        Assert.Equal(6561, end.ReadFile("DATA").Length);
    }

    [Fact]
    public void A_program_that_is_killed_while_it_replaces_a_file_leaves_the_old_one()
    {
        short[] old = Filled(9 * SectorSize, 1);
        TfsVolume end = CutEverywhere(20, volume =>
        {
            volume.WriteFile("DATA", old);
            volume.WriteFile("MORE", old);
        }, """
            int main(int argc, char **argv) {
                if (argc > 1) {
                    fill(2);
                    int h = open(argv[1], O_CREATE);
                    write(h, block, 3000);
                    if (argv[1][3] == 'M') block[0] = 1 / (block[1] - 2);
                    for (;;) __syscall(SYS_SLEEP, 1000, 0, 0, 0);
                }
                char *a[3] = { "CUT", "C:\\DATA", NULL };
                int pid = __syscall(SYS_SPAWN, "C:\\CUT.EXE", a, 1, NULL);
                __syscall(SYS_SLEEP, 500, 0, 0, 0);
                CHECK(__syscall(SYS_KILL, pid, 0, 0, 0), 0);
                __syscall(SYS_WAIT, pid, 0, 0, 0);
                a[1] = "C:\\MORE";
                pid = __syscall(SYS_SPAWN, "C:\\CUT.EXE", a, 1, NULL);
                CHECK(__syscall(SYS_WAIT, pid, 0, 0, 0), E_FAILED);
                return 0;
            }
            """, (volume, story) =>
        {
            IsOneOf(volume, "DATA", story, old);
            IsOneOf(volume, "MORE", story, old);
        });
        Assert.Equal(20, end.FreeSectors);
    }

    public static TheoryData<int> Seeds => [.. Enumerable.Range(1, 10)];

    /// <summary>
    /// Random work on a nearly full disk. The files with a number are replaced again and again but never deleted, so each of them
    /// must be there after every cut, in some version, whole.
    /// </summary>
    [Theory]
    [MemberData(nameof(Seeds))]
    public void Random_work_leaves_only_whole_files(int seed)
    {
        CutEverywhere(25, volume =>
        {
            for (int i = 0; i < 6; i++)
            {
                volume.WriteFile("N" + i, Filled(SizeOf(i + 1), i + 1));
            }
            volume.WriteFile("D/M", Filled(SizeOf(9), 9));
            volume.MakeDirectory("E");
        }, $$"""
            int state = {{seed * 7919}};
            int next(int n) { state = (state * 31 + 1237) % 99991; return state % n; }
            int main(void) {
                char name[8] = "C:\\N0";
                int in_d = 1;
                int version = 10;
                for (int round = 0; round < 60; round++) {
                    int what = next(10);
                    if (what < 6) {
                        name[4] = '0' + next(6);
                        int result = save(name, version, size_of(version), 1 + next(2999));
                        if (result != 0 && result != E_DISKFULL) return 2;
                        version++;
                    }
                    else if (what == 6) { save("C:\\T", 300, 1 + next(3000), 1 + next(900)); }
                    else if (what == 7) { delete("C:\\T"); }
                    else if (what == 8) {
                        CHECK(rename(in_d ? "C:\\D\\M" : "C:\\E\\M", in_d ? "C:\\E\\M" : "C:\\D\\M"), 0);
                        in_d = !in_d;
                    }
                    else if (next(2)) sync();
                    else __syscall(SYS_SLEEP, next(900), 0, 0, 0);
                }
                return 0;
            }
            """, (volume, story) =>
        {
            for (int i = 0; i < 6; i++)
            {
                Assert.True(volume.Exists("N" + i), $"{story}: N{i} is gone");
                IsWhole(volume, "N" + i, story);
            }
            IsOneOf(volume, volume.Exists("D/M") ? "D/M" : "E/M", story, Filled(SizeOf(9), 9));
            Assert.True(!volume.Exists("T") || volume.ReadFile("T").All(tryte => tryte == 300), $"{story}: T is a mixture");
        }, ["cross linked", @"\T: wrong size", @"\T: runs into free cluster"]);         // T grows: its clusters come before its size
    }

    /// <summary>
    /// A file grows, its clusters are in different sectors of the table, and only one of the two was written. The next one who
    /// takes the free cluster must not share it with that file.
    /// </summary>
    [Fact]
    public void A_chain_that_runs_into_a_free_cluster_is_ended_there_at_the_start()
    {
        TestSystem system = TestSystem.Boot(900, null, volume => volume.WriteFile("LOG", Filled(SectorSize, 1)), disk =>
        {
            int last = TfsVolume.Open(disk).List("").Single(entry => entry.Name == "LOG").Start;
            short[] table = new short[SectorSize];
            disk.ReadSector(1 + (2 * last / SectorSize), table);
            table[2 * last % SectorSize] = (short)(last + 1);
            disk.WriteSector(1 + (2 * last / SectorSize), table);
            Assert.Contains("runs into free cluster", TfsVolume.Open(disk).Check().Single());
            return disk;
        }, ("CUT", Common + """
            int main(void) {
                CHECK(save("C:\\OTHER", 5, 3 * 729, 729), 0);
                int h = open("C:\\LOG", O_APPEND);
                fill(2);
                CHECK(write(h, block, 1000), 1000);
                CHECK(close(h), 0);
                return 0;
            }
            """));
        system.Run("cut");
        TfsVolume end = system.CheckedVolume();
        Assert.Equal([.. Filled(SectorSize, 1), .. Filled(1000, 2)], end.ReadFile("LOG"));
        Assert.Equal(Filled(3 * SectorSize, 5), end.ReadFile("OTHER"));
    }
}
