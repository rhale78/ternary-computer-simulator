using TernarySim.Core;
using TernarySim.Storage;

namespace TernarySim.SystemImage.Tests.Kernel;

/// <summary>A disk that begins to fail while the system runs. Programs must hear about it.</summary>
public sealed class BrokenDiskTests
{
    private sealed class FailingDisk(MemoryDisk good) : ISectorStore
    {
        public bool ReadsFail { get; set; }

        public bool WritesFail { get; set; }

        public int SectorCount => good.SectorCount;

        public void ReadSector(int sector, Span<short> buffer)
        {
            if (ReadsFail)
            {
                throw new IOException("read error");
            }
            good.ReadSector(sector, buffer);
        }

        public void WriteSector(int sector, ReadOnlySpan<short> buffer)
        {
            if (WritesFail)
            {
                throw new IOException("write error");
            }
            good.WriteSector(sector, buffer);
        }
    }

    private const string Program = """
        char block[1500];
        int main(int argc, char **argv) {
            int h = __syscall(SYS_OPEN, "C:\\DATA", O_CREATE, 0, 0);
            __syscall(SYS_WRITE, h, block, 1458, 0);
            __syscall(SYS_CLOSE, h, 0, 0, 0);
            __syscall(SYS_SYNC, 0, 0, 0, 0);
            h = __syscall(SYS_OPEN, "C:\\DATA", O_RDWR, 0, 0);
            print("now\n");
            __syscall(SYS_READKEY, 1, 0, 0, 0);
            say("read", __syscall(SYS_READ, h, block, 1458, 0));
            say("part", __syscall(SYS_READ, h, block, 10, 0));
            say("write", __syscall(SYS_WRITE, h, block, 1458, 0));
            say("sync", __syscall(SYS_SYNC, 0, 0, 0, 0));
            return 0;
        }
        """;

    [Theory]
    [InlineData(true, false, "read=-1\npart=-1\nwrite=1458\nsync=0")]
    [InlineData(false, true, "read=1458\npart=0\nwrite=-1\nsync=-1")]
    public void Errors_of_the_disk_reach_the_program_and_the_system_goes_on(bool reads, bool writes, string expected)
    {
        TestSystem system = TestSystem.Boot(("PROBE", Program));
        FailingDisk disk = new(system.Disk);
        system.Session.Computer.Disk.Insert(disk);
        system.Session.Type("probe\n");
        system.Expect("now");
        system.Session.RunFor(10_000_000);
        disk.ReadsFail = reads;
        disk.WritesFail = writes;
        system.Session.Type("k");
        system.Expect("exit=0");
        Assert.True(system.Screen.Contains(expected, StringComparison.Ordinal), system.Screen);
        disk.ReadsFail = false;
        disk.WritesFail = false;
        system.Session.Type("nothing\n");
        system.Expect("spawn failed=-2");       // the shell still answers, and the directory can be read again
    }

    /// <summary>The disk copies by itself. The program hears of the error, and a file that was to be replaced stays.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void An_error_ends_a_copy_on_the_disk(bool reads, bool writes)
    {
        short[] old = Enumerable.Repeat((short)3, 2000).ToArray();
        TestSystem system = TestSystem.Boot(5000, null, volume =>
        {
            volume.WriteFile("DATA", new short[7290]);
            volume.WriteFile("OLD", old);
        }, null, ("PROBE", """
            int main(void) {
                int a = __syscall(SYS_OPEN, "C:\\DATA", O_READ, 0, 0);
                int b = __syscall(SYS_OPEN, "C:\\OLD", O_CREATE, 0, 0);
                say("good", __syscall(SYS_FILECOPY, a, b, 729, 0));
                print("now\n");
                __syscall(SYS_READKEY, 1, 0, 0, 0);
                say("bad", __syscall(SYS_FILECOPY, a, b, 7290, 0));
                __syscall(SYS_READKEY, 1, 0, 0, 0);
                say("close", __syscall(SYS_CLOSE, b, 0, 0, 0));
                return 0;
            }
            """));
        FailingDisk disk = new(system.Disk);
        system.Session.Computer.Disk.Insert(disk);
        system.Session.Type("probe\n");
        system.Expect("now");
        system.Session.RunFor(10_000_000);
        disk.ReadsFail = reads;
        disk.WritesFail = writes;
        system.Session.Type("k");
        system.Expect("bad=-1");
        disk.ReadsFail = false;
        disk.WritesFail = false;
        system.Session.Type("k");
        system.Expect("close=-1");
        system.Expect("exit=0");
        Assert.Equal(old, system.CheckedVolume().ReadFile("OLD"));
    }
}
