using TernarySim.Machine;
using TernarySim.Storage;

namespace TernarySim.SystemImage.Tests.Kernel;

/// <summary>System call 108: the disk controller copies from one open file to another, and no tryte comes into memory.</summary>
public sealed class FileCopyTests
{
    private const string Calls = """
        #define open(p, m) __syscall(SYS_OPEN, p, m, 0, 0)
        #define close(h) __syscall(SYS_CLOSE, h, 0, 0, 0)
        #define read(h, b, n) __syscall(SYS_READ, h, b, n, 0)
        #define write(h, b, n) __syscall(SYS_WRITE, h, b, n, 0)
        #define seek(h, o, f) __syscall(SYS_SEEK, h, o, f, 0)
        #define copy(from, to, n) __syscall(SYS_FILECOPY, from, to, n, 0)
        #define CHECK(what, wanted) { int got = what; if (got != wanted) { say("line", __LINE__); say("got", got); return 1; } }
        char block[3000];

        """;

    private static short[] Numbered(int size, int start = 0)
    {
        return Enumerable.Range(start, size).Select(i => (short)(i % 9_001)).ToArray();
    }

    [Theory]
    [InlineData(0, 100_000)]
    [InlineData(1, 100_000)]
    [InlineData(728, 100_000)]
    [InlineData(729, 100_000)]
    [InlineData(730, 730)]
    [InlineData(5 * 729, 2 * 729)]
    [InlineData((100 * 729) + 17, 1_000_000)]
    [InlineData((60 * 729) + 17, 31 * 729)]
    public void A_file_arrives_whole(int size, int step)
    {
        TestSystem system = TestSystem.Boot(19683, null, volume => volume.WriteFile("BIG", Numbered(size)), null, ("COPY", Calls + $$"""
            int main(void) {
                int a = open("C:\\BIG", O_READ);
                int b = open("C:\\NEW", O_CREATE);
                int all = 0;
                int n;
                while ((n = copy(a, b, {{step}})) > 0) {
                    if (n != {{step}} && all + n != {{size}}) return 2;
                    all += n;
                }
                CHECK(n, 0);
                CHECK(all, {{size}});
                CHECK(seek(b, 0, SEEK_CUR), {{size}});
                CHECK(read(a, block, 10), 0);
                CHECK(close(a), 0);
                CHECK(close(b), 0);
                return 0;
            }
            """));
        system.Run("copy");
        Assert.Equal(Numbered(size), system.CheckedVolume().ReadFile("NEW"));
    }

    /// <summary>What the cache holds of the source goes to the disk first. What it holds of the target is worth nothing afterwards.</summary>
    [Fact]
    public void The_cache_and_the_disk_agree()
    {
        TestSystem system = TestSystem.Boot(19683, null, volume =>
        {
            volume.WriteFile("OLD", Numbered(4 * 729, 100));
            volume.WriteFile("TO", Numbered(4 * 729, 5000));
        }, null, ("COPY", Calls + """
            int main(void) {
                int a = open("C:\\OLD", O_RDWR);
                int b = open("C:\\TO", O_RDWR);
                for (int i = 0; i < 4; i++) {                       /* small pieces go through the cache */
                    CHECK(seek(b, i * 729 + 3, SEEK_SET), i * 729 + 3);
                    CHECK(read(b, block, 5), 5);
                    CHECK(seek(b, -5, SEEK_CUR), i * 729 + 3);
                    CHECK(write(b, block, 5), 5);
                    CHECK(seek(a, i * 729 + 3, SEEK_SET), i * 729 + 3);
                    block[0] = 7000 + i;
                    CHECK(write(a, block, 1), 1);
                }
                CHECK(seek(a, 729, SEEK_SET), 729);
                CHECK(seek(b, 1458, SEEK_SET), 1458);
                CHECK(copy(a, b, 729), 729);
                CHECK(seek(b, 1458 + 3, SEEK_SET), 1461);
                CHECK(read(b, block, 2), 2);
                CHECK(block[0], 7001);
                CHECK(block[1], 100 + 729 + 4);
                return 0;
            }
            """));
        system.Run("copy");
        TfsVolume volume = system.CheckedVolume();
        short[] expected = Numbered(4 * 729, 5000);
        Numbered(729, 829).CopyTo(expected, 1458);
        expected[1461] = 7001;
        Assert.Equal(expected, volume.ReadFile("TO"));
        Assert.Equal(7003, volume.ReadFile("OLD")[(3 * 729) + 3]);
    }

    [Fact]
    public void What_it_cannot_do_it_leaves_to_reading_and_writing()
    {
        TestSystem system = TestSystem.Boot(19683, null, volume => volume.WriteFile("BIG", Numbered(3000)), null, ("COPY", Calls + """
            int main(void) {
                int ends[2];
                int a = open("C:\\BIG", O_READ);
                int b = open("C:\\NEW", O_CREATE);
                CHECK(__syscall(SYS_PIPE, ends, 0, 0, 0), 0);
                CHECK(copy(a, ends[1], 729), 0);
                CHECK(copy(ends[0], b, 729), 0);
                CHECK(copy(a, 1, 729), 0);
                CHECK(copy(0, b, 729), 0);
                CHECK(copy(a, open("NUL", O_RDWR), 729), 0);
                CHECK(copy(a, 25, 729), E_BADHANDLE);
                CHECK(copy(25, b, 729), E_BADHANDLE);
                CHECK(copy(a, b, -1), E_INVALID);
                CHECK(copy(a, b, 0), 0);
                CHECK(copy(b, a, 729), E_DENIED);
                CHECK(copy(a, open("C:\\BIG", O_RDWR), 729), 0);    /* a file onto itself */
                CHECK(seek(a, 1, SEEK_SET), 1);
                CHECK(copy(a, b, 729), 0);                          /* not at the beginning of a sector */
                CHECK(seek(a, 729, SEEK_SET), 729);
                CHECK(write(b, block, 5), 5);
                CHECK(copy(a, b, 729), 0);
                CHECK(seek(b, 1458, SEEK_SET), 1458);               /* a gap */
                CHECK(copy(a, b, 729), 0);
                CHECK(seek(b, 0, SEEK_SET), 0);
                CHECK(copy(a, b, 3000), 2271);
                CHECK(seek(a, 0, SEEK_SET), 0);
                CHECK(seek(b, 0, SEEK_SET), 0);
                CHECK(copy(a, b, 100), 0);                          /* the rest of the sector must stay */
                CHECK(copy(a, b, 1000), 729);
                CHECK(close(b), 0);
                return 0;
            }
            """));
        system.Run("copy");
        Assert.Equal([.. Numbered(729), .. Numbered(3000 - 1458, 1458)], system.CheckedVolume().ReadFile("NEW"));
    }

    [Fact]
    public void Appending_works_when_the_end_is_the_end_of_a_sector()
    {
        TestSystem system = TestSystem.Boot(19683, null, volume =>
        {
            volume.WriteFile("A", Numbered(2000));
            volume.WriteFile("B", Numbered(1458, 4000));
        }, null, ("COPY", Calls + """
            int main(void) {
                int a = open("C:\\A", O_READ);
                int b = open("C:\\B", O_APPEND);
                CHECK(copy(a, b, 100000), 2000);
                CHECK(copy(a, b, 100000), 0);
                CHECK(seek(a, 0, SEEK_SET), 0);
                CHECK(copy(a, b, 100000), 0);
                return 0;
            }
            """));
        system.Run("copy");
        Assert.Equal([.. Numbered(1458, 4000), .. Numbered(2000)], system.CheckedVolume().ReadFile("B"));
    }

    /// <summary>The clusters of the source and the free ones lie in many small pieces.</summary>
    [Fact]
    public void Files_in_pieces_arrive_whole()
    {
        TestSystem system = TestSystem.Boot(900, null, volume =>
        {
            int half = (volume.FreeSectors - 40) / 2;
            for (int i = 0; i < half; i++)
            {
                volume.WriteFile("P/" + i, Numbered(729, i));
            }
            volume.WriteFile("FILL", new short[(volume.FreeSectors - 4) * 729]);
            for (int i = 0; i < half; i += 2)
            {
                volume.Delete("P/" + i);
            }
            volume.WriteFile("BIG", Numbered(((half / 4) - 3) * 729));
        }, null, ("COPY", Calls + """
            int main(void) {
                int a = open("C:\\BIG", O_READ);
                int b = open("C:\\NEW", O_CREATE);
                int size = seek(a, 0, SEEK_END);
                CHECK(seek(a, 0, SEEK_SET), 0);
                CHECK(copy(a, b, 10000000), size);
                CHECK(close(b), 0);
                return 0;
            }
            """));
        system.Run("copy", 0, 1_000_000_000);
        TfsVolume now = system.CheckedVolume();
        Assert.Equal(now.ReadFile("BIG"), now.ReadFile("NEW"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_full_disk_is_told_and_the_old_file_stays(bool isReplaced)
    {
        TestSystem system = TestSystem.Boot(900, null, volume =>
        {
            volume.WriteFile("BIG", Numbered(20 * 729));
            volume.WriteFile("FILL", new short[(volume.FreeSectors - 16) * 729]);
            if (isReplaced)
            {
                volume.WriteFile("NEW", Numbered(4 * 729, 77));
            }
        }, null, ("COPY", Calls + $$"""
            int main(void) {
                struct diskinfo info;
                int a = open("C:\\BIG", O_READ);
                int b = open("C:\\NEW", O_CREATE);
                __syscall(SYS_DISKINFO, 'C', &info, 0, 0);
                CHECK(copy(a, b, 1000000), info.free * 729);
                CHECK(copy(a, b, 1000000), E_DISKFULL);
                CHECK({{(isReplaced ? "close(b), E_DISKFULL" : "__syscall(SYS_DISCARD, b, 0, 0, 0), 0")}});
                return 0;
            }
            """));
        system.Run("copy");
        TfsVolume volume = system.CheckedVolume();
        Assert.Equal(isReplaced, volume.Exists("NEW"));
        if (isReplaced)
        {
            Assert.Equal(Numbered(4 * 729, 77), volume.ReadFile("NEW"));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Two_programs_copy_at_the_same_time(int pieces)
    {
        TestSystem system = TestSystem.Boot(19683, null, volume =>
        {
            volume.WriteFile("A", Numbered(900 * 729));
            volume.WriteFile("B", Numbered((900 * 729) + 5, 3000));
        }, null, ("COPY", Calls + $$"""
            int main(int argc, char **argv) {
                int a = open(argv[1], O_READ);
                int b = open(argv[2], O_CREATE);
                int n;
                while ((n = copy(a, b, 1400 * 729 / {{pieces}})) > 0) { }
                CHECK(n, 0);
                CHECK(close(b), 0);
                return 0;
            }
            """));
        system.Session.Type("copy C:\\A C:\\A2 &\n");
        system.Run("copy C:\\B C:\\B2");
        TfsVolume volume = system.CheckedVolume();
        Assert.Equal(volume.ReadFile("A"), volume.ReadFile("A2"));
        Assert.Equal(volume.ReadFile("B"), volume.ReadFile("B2"));
    }

    /// <summary>The program sits in one long call. Ctrl+C ends it after the piece that is under way.</summary>
    [Fact]
    public void Ctrl_C_ends_a_long_copy_and_the_old_file_stays()
    {
        TestSystem system = TestSystem.Boot(19683, null, volume =>
        {
            volume.WriteFile("BIG", Numbered(6_000 * 729));
            volume.WriteFile("NEW", Numbered(2000));
        }, null, ("COPY", Calls + """
            int main(void) {
                int a = open("C:\\BIG", O_READ);
                int b = open("C:\\NEW", O_CREATE);
                print("now\n");
                copy(a, b, 100000000);
                print("too late\n");
                return 0;
            }
            """));
        system.Session.Type("copy\n");
        system.Expect("now");
        system.Session.RunFor(500_000);
        Assert.Equal(3, system.Session.Computer.Disk.Command);
        system.Session.Press('C', ctrl: true);
        long begin = system.Session.Computer.Cpu.Cycles;
        system.Expect("exit=");
        Assert.InRange(system.Session.Computer.Cpu.Cycles - begin, 0, 400_000);
        Assert.DoesNotContain("too late", system.Screen);
        Assert.Equal(Numbered(2000), system.CheckedVolume().ReadFile("NEW"));
    }

    /// <summary>Another program counts while the disk works. Nine tenths of its speed are left, and nobody waits long for the file system.</summary>
    [Fact]
    public void Others_keep_nine_tenths_of_their_speed()
    {
        long Count(bool isCopying)
        {
            TestSystem system = TestSystem.Boot(19683, null, volume => volume.WriteFile("BIG", Numbered(6_000 * 729)), null, ("COPY", Calls + """
                int main(void) {
                    int a = open("C:\\BIG", O_READ);
                    int b = open("C:\\NEW", O_CREATE);
                    copy(a, b, 100000000);
                    return 0;
                }
                """), ("COUNT", Calls + """
                int main(void) {
                    int rounds = 0;
                    int end = __syscall(SYS_MILLIS, 0, 0, 0, 0) + 400;
                    while (__syscall(SYS_MILLIS, 0, 0, 0, 0) < end) for (int i = 0; i < 100; i++) rounds++;
                    say("rounds", rounds);
                    return 0;
                }
                """));
            if (isCopying)
            {
                system.Session.Type("copy &\n");
                system.Session.RunFor(500_000);
            }
            system.Session.Type("count\n");
            system.Expect("exit=0");
            long written = system.Session.Computer.Disk.SectorsWritten;
            system.Session.RunFor(100_000);
            Assert.Equal(isCopying, system.Session.Computer.Disk.SectorsWritten > written + 27);
            return long.Parse(system.Screen.Split("rounds=")[1].Split('\n')[0]);
        }
        long alone = Count(false);
        long beside = Count(true);
        Assert.True(beside * 10 >= alone * 9, $"{beside} of {alone} rounds, {100 * beside / alone} %");
    }
}
