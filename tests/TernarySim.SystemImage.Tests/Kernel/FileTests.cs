using TernarySim.Storage;

namespace TernarySim.SystemImage.Tests.Kernel;

public sealed class FileTests
{
    /// <summary>Short names for the calls, put in front of the test programs.</summary>
    private const string Calls = """
        #define open(p, m) __syscall(SYS_OPEN, p, m, 0, 0)
        #define close(h) __syscall(SYS_CLOSE, h, 0, 0, 0)
        #define read(h, b, n) __syscall(SYS_READ, h, b, n, 0)
        #define write(h, b, n) __syscall(SYS_WRITE, h, b, n, 0)
        #define seek(h, o, f) __syscall(SYS_SEEK, h, o, f, 0)
        #define CHECK(what, wanted) { int got = what; if (got != wanted) { say("line", __LINE__); say("got", got); return 1; } }

        """;

    private static string Program(string body)
    {
        return Calls + body;
    }

    [Fact]
    public void Create_append_seek_and_read_back()
    {
        TestSystem system = TestSystem.Boot(("FILES", Program("""
            char buf[3000];
            int main(void) {
                int h = open("C:\\NOTES.TXT", O_CREATE);
                if (h < 0) return 1;
                CHECK(write(h, "hello world", 11), 11);
                CHECK(close(h), 0);
                h = open("notes.txt", O_APPEND);
                CHECK(write(h, " again", 6), 6);
                close(h);
                h = open("\\Notes.txt", O_RDWR);
                CHECK(read(h, buf, 100), 17);
                CHECK(read(h, buf, 100), 0);
                CHECK(seek(h, 6, SEEK_SET), 6);
                CHECK(write(h, "WORLD", 5), 5);
                CHECK(seek(h, -3, SEEK_CUR), 8);
                CHECK(read(h, buf, 3), 3);
                CHECK(buf[0], 'R');
                CHECK(seek(h, 0, SEEK_END), 17);
                CHECK(seek(h, -1, SEEK_SET), E_INVALID);
                CHECK(seek(h, 1000, SEEK_SET), 1000);
                CHECK(write(h, "end", 3), 3);
                CHECK(seek(h, 0, SEEK_END), 1003);
                close(h);
                CHECK(read(h, buf, 1), E_BADHANDLE);
                CHECK(open("C:\\NOTHERE", O_READ), E_NOTFOUND);
                for (int i = 0; i < 3000; i++) buf[i] = i % 700 - 300;
                h = open("C:\\BIG.BIN", O_CREATE);
                for (int k = 0; k < 10; k++) CHECK(write(h, buf, 2999), 2999);
                close(h);
                h = open("C:\\BIG.BIN", O_READ);
                CHECK(write(h, buf, 1), E_DENIED);
                for (int j = 0; j < 10; j++) {
                    for (int i = 0; i < 3000; i++) buf[i] = 0;
                    CHECK(read(h, buf, 2999), 2999);
                    for (int i = 0; i < 2999; i++) if (buf[i] != i % 700 - 300) return 3;
                }
                CHECK(read(h, buf, 5), 0);
                close(h);
                return 0;
            }
            """)));
        system.Run("files");
        TfsVolume volume = system.CheckedVolume();
        short[] notes = volume.ReadFile(@"C:\NOTES.TXT");
        Assert.Equal(1003, notes.Length);
        Assert.Equal("hello WORLD again", TryteText.Decode(notes.AsSpan(0, 17)));
        Assert.All(notes[17..1000], tryte => Assert.Equal(0, tryte));
        Assert.Equal("end", TryteText.Decode(notes.AsSpan(1000)));
        Assert.Equal(29990, volume.ReadFile(@"C:\BIG.BIN").Length);
    }

    [Fact]
    public void Directories_rename_delete_and_attributes()
    {
        TestSystem system = TestSystem.Boot(("DIRS", Program("""
            struct dirent e;
            char cwd[200];
            int make(char *name) { int h = open(name, O_CREATE); if (h < 0) return h; write(h, "x", 1); return close(h); }
            int main(void) {
                CHECK(__syscall(SYS_MKDIR, "C:\\ONE", 0, 0, 0), 0);
                CHECK(__syscall(SYS_MKDIR, "C:\\one", 0, 0, 0), E_EXISTS);
                CHECK(__syscall(SYS_MKDIR, "C:\\ONE\\TWO", 0, 0, 0), 0);
                CHECK(__syscall(SYS_MKDIR, "C:\\NO\\TWO", 0, 0, 0), E_NOTFOUND);
                CHECK(__syscall(SYS_CHDIR, "one/two", 0, 0, 0), 0);
                __syscall(SYS_GETCWD, cwd, 0, 0, 0);
                print(cwd); print("\n");
                CHECK(make("deep.txt"), 0);
                CHECK(make("..\\up.txt"), 0);
                CHECK(make("this_name_is_too_long"), E_NOTFOUND);
                CHECK(make("bad*name"), E_INVALID);
                CHECK(open("C:\\ONE", O_READ), E_ISDIR);
                CHECK(__syscall(SYS_RMDIR, "C:\\ONE\\TWO", 0, 0, 0), E_DENIED);
                CHECK(__syscall(SYS_CHDIR, "..\\..", 0, 0, 0), 0);
                CHECK(__syscall(SYS_RMDIR, "C:\\ONE\\TWO", 0, 0, 0), E_NOTEMPTY);
                CHECK(__syscall(SYS_RMDIR, "C:\\ONE\\UP.TXT", 0, 0, 0), E_NOTDIR);
                CHECK(__syscall(SYS_DELETE, "C:\\ONE\\TWO", 0, 0, 0), E_ISDIR);
                CHECK(__syscall(SYS_RENAME, "C:\\ONE\\TWO\\DEEP.TXT", "C:\\Moved.txt", 0, 0), 0);
                CHECK(__syscall(SYS_RENAME, "C:\\ONE", "C:\\ONE\\TWO\\INSIDE", 0, 0), E_DENIED);
                CHECK(__syscall(SYS_RENAME, "C:\\ONE\\UP.TXT", "C:\\MOVED.TXT", 0, 0), E_EXISTS);
                CHECK(__syscall(SYS_RMDIR, "C:\\ONE\\TWO", 0, 0, 0), 0);
                CHECK(__syscall(SYS_STAT, "C:\\MOVED.TXT", &e, 0, 0), 0);
                CHECK(e.size, 1);
                CHECK(e.name[1], 'o');
                CHECK(__syscall(SYS_SETATTR, "C:\\MOVED.TXT", ATTR_READONLY + ATTR_HIDDEN, 0, 0), 0);
                CHECK(__syscall(SYS_DELETE, "C:\\MOVED.TXT", 0, 0, 0), E_DENIED);
                CHECK(open("C:\\MOVED.TXT", O_RDWR), E_DENIED);
                CHECK(__syscall(SYS_STAT, "C:\\MOVED.TXT", &e, 0, 0), 0);
                CHECK(e.attr, 12);
                CHECK(__syscall(SYS_SETATTR, "C:\\MOVED.TXT", 0, 0, 0), 0);
                int h = open("C:\\MOVED.TXT", O_READ);
                CHECK(__syscall(SYS_DELETE, "C:\\MOVED.TXT", 0, 0, 0), E_DENIED);
                close(h);
                CHECK(__syscall(SYS_DELETE, "C:\\MOVED.TXT", 0, 0, 0), 0);
                CHECK(__syscall(SYS_DELETE, "C:\\MOVED.TXT", 0, 0, 0), E_NOTFOUND);
                CHECK(__syscall(SYS_STAT, "\\", &e, 0, 0), 0);
                CHECK(e.attr, 1);
                return 0;
            }
            """)));
        system.Run("dirs");
        Assert.Contains(@"C:\one\two", system.Screen, StringComparison.OrdinalIgnoreCase);
        TfsVolume volume = system.CheckedVolume();
        Assert.Equal(["up.txt"], volume.List(@"C:\ONE").Select(entry => entry.Name));
    }

    [Fact]
    public void A_directory_grows_past_one_sector_and_lists_every_name_once()
    {
        TestSystem system = TestSystem.Boot(("MANYF", Program("""
            char name[20];
            struct dirent e;
            int main(void) {
                __syscall(SYS_MKDIR, "C:\\D", 0, 0, 0);
                __syscall(SYS_CHDIR, "C:\\D", 0, 0, 0);
                name[0] = 'F'; name[3] = 0;
                for (int i = 0; i < 90; i++) {
                    name[1] = '0' + i / 10; name[2] = '0' + i % 10;
                    int h = open(name, O_CREATE);
                    if (h < 0) return h;
                    close(h);
                }
                for (int i = 0; i < 90; i += 3) {
                    name[1] = '0' + i / 10; name[2] = '0' + i % 10;
                    CHECK(__syscall(SYS_DELETE, name, 0, 0, 0), 0);
                }
                int n = 0;
                int sum = 0;
                while (__syscall(SYS_READDIR, ".", n, &e, 0) == 1) {
                    sum += (e.name[1] - '0') * 10 + e.name[2] - '0';
                    n++;
                }
                CHECK(n, 60);
                CHECK(sum, 2700);
                CHECK(__syscall(SYS_READDIR, ".", 7, &e, 0), 1);
                CHECK(e.name[2], '1');
                return 0;
            }
            """)));
        system.Run("manyf");
        Assert.Equal(60, system.CheckedVolume().List(@"C:\D").Count);
    }

    [Fact]
    public void A_full_disk_is_reported_and_recovers()
    {
        TestSystem system = TestSystem.Boot(420, null, ("FULL", Program("""
            char block[5000];
            int main(void) {
                struct diskinfo d;
                __syscall(SYS_DISKINFO, 'C', &d, 0, 0);
                int before = d.free;
                int h = open("C:\\FILL", O_CREATE);
                int total = 0;
                int n;
                while ((n = write(h, block, 5000)) > 0) total += n;
                CHECK(n, E_DISKFULL);
                CHECK(total, before * 729);
                CHECK(__syscall(SYS_MKDIR, "C:\\X", 0, 0, 0), E_DISKFULL);
                close(h);
                CHECK(__syscall(SYS_DELETE, "C:\\FILL", 0, 0, 0), 0);
                __syscall(SYS_DISKINFO, 0, &d, 0, 0);
                CHECK(d.free, before);
                CHECK(d.total, 420);
                CHECK(__syscall(SYS_MKDIR, "C:\\X", 0, 0, 0), 0);
                return 0;
            }
            """)));
        system.Run("full");
        Assert.True(system.CheckedVolume().Exists(@"C:\X"));
    }

    [Fact]
    public void Three_programs_hammer_the_disk_and_it_stays_consistent()
    {
        TestSystem system = TestSystem.Boot(("HAMMER", Program("""
            char data[2000];
            char name[12];
            int main(int argc, char **argv) {
                if (argc == 1) {
                    char *a[3];
                    int pid[3];
                    char *names[3] = { "A", "B", "C" };
                    a[0] = "HAMMER"; a[2] = NULL;
                    for (int i = 0; i < 3; i++) { a[1] = names[i]; pid[i] = __syscall(SYS_SPAWN, "C:\\HAMMER.EXE", a, 0, NULL); }
                    int code = 0;
                    for (int i = 0; i < 3; i++) code += __syscall(SYS_WAIT, pid[i], 0, 0, 0);
                    return code;
                }
                int id = argv[1][0];
                name[0] = id;
                __syscall(SYS_MKDIR, name, 0, 0, 0);
                CHECK(__syscall(SYS_CHDIR, name, 0, 0, 0), 0);
                for (int round = 0; round < 25; round++) {
                    name[0] = 'F'; name[1] = '0' + round % 7; name[2] = 0;
                    int size = 150 + round * 73;
                    for (int i = 0; i < size; i++) data[i] = id + round;
                    int h = open(name, round % 2 ? O_CREATE : O_APPEND);
                    if (h < 0) return 1;
                    if (write(h, data, size) != size) return 1;
                    close(h);
                    h = open(name, O_READ);
                    seek(h, -size, SEEK_END);
                    if (read(h, data, 2000) != size) return 1;
                    for (int i = 0; i < size; i++) if (data[i] != id + round) return 1;
                    close(h);
                    if (round % 5 == 4) __syscall(SYS_DELETE, "F2", 0, 0, 0);
                    if (round % 6 == 5) __syscall(SYS_RENAME, "F1", "G1", 0, 0);
                    if (round % 6 == 0) __syscall(SYS_DELETE, "G1", 0, 0, 0);
                    if (round == 12) __syscall(SYS_SYNC, 0, 0, 0, 0);
                }
                return 0;
            }
            """)));
        system.Run("hammer", 0, 600_000_000);
        TfsVolume volume = system.CheckedVolume();
        Assert.NotEmpty(volume.List(@"C:\A"));
        Assert.NotEmpty(volume.List(@"C:\C"));
    }

    [Fact]
    public void Programs_that_read_at_the_same_time_wait_for_each_other_at_the_locks()
    {
        TestSystem system = TestSystem.Boot(("READER", Program("""
            char data[8000];
            int main(int argc, char **argv) {
                if (argc == 1) {
                    int h = open("C:\\LONG", O_CREATE);
                    for (int i = 0; i < 20; i++) write(h, data, 8000);
                    close(h);
                    char *a[3];
                    int pid[4];
                    a[0] = "READER"; a[1] = "child"; a[2] = NULL;
                    for (int i = 0; i < 4; i++) pid[i] = __syscall(SYS_SPAWN, "C:\\READER.EXE", a, 0, NULL);
                    int code = 0;
                    for (int i = 0; i < 4; i++) code += __syscall(SYS_WAIT, pid[i], 0, 0, 0);
                    return code;
                }
                for (int k = 0; k < 10; k++) {
                    int h = open("C:\\LONG", O_READ);
                    int total = 0;
                    int n;
                    while ((n = read(h, data, 1458)) > 0) total += n;
                    close(h);
                    CHECK(total, 160000);
                }
                return 0;
            }
            """)));
        system.Run("reader", 0, 600_000_000);
        int locks = system.KernelAddress("locktab");
        int contended = system.Word(locks + 22) + system.Word(locks + 27 + 22);
        Assert.True(contended > 0, "Nobody ever had to wait.");
        Assert.Equal(0, system.Word(locks + 18));           // and nobody is still waiting
        Assert.Equal(0, system.Session.Computer.Memory.ReadTryte(locks + 26));
    }

    [Fact]
    public void Drive_H_is_a_folder_on_the_real_computer()
    {
        string folder = Directory.CreateTempSubdirectory("terndos").FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "in.txt"), "grüße");
            Directory.CreateDirectory(Path.Combine(folder, "sub"));
            TestSystem system = TestSystem.Boot(19683, new HostFolder(folder), ("HOST", Program("""
                char buf[100];
                struct dirent e;
                int main(void) {
                    int h = open("H:\\in.txt", O_READ);
                    if (h < 0) return h;
                    CHECK(read(h, buf, 100), 5);
                    close(h);
                    CHECK(buf[2], 252);
                    CHECK(__syscall(SYS_CHDIR, "H:\\SUB", 0, 0, 0), 0);
                    h = open("out.txt", O_CREATE);
                    CHECK(write(h, buf, 5), 5);
                    close(h);
                    h = open("out.txt", O_APPEND);
                    CHECK(write(h, "!", 1), 1);
                    CHECK(seek(h, 0, SEEK_END), 6);
                    close(h);
                    CHECK(__syscall(SYS_CHDIR, "H:\\", 0, 0, 0), 0);
                    int n = 0;
                    while (__syscall(SYS_READDIR, "H:\\", n, &e, 0) == 1) n++;
                    CHECK(n, 2);
                    CHECK(__syscall(SYS_STAT, "H:\\", &e, 0, 0), 0);
                    CHECK(e.attr, 1);
                    CHECK(__syscall(SYS_RENAME, "in.txt", "renamed.txt", 0, 0), 0);
                    CHECK(__syscall(SYS_RENAME, "renamed.txt", "C:\\x.txt", 0, 0), E_INVALID);
                    CHECK(__syscall(SYS_RENAME, "renamed.txt", "sub\\out.txt", 0, 0), E_EXISTS);
                    CHECK(__syscall(59, "sub\\out.txt", "renamed.txt", 0, 0), 0);
                    CHECK(__syscall(59, "sub\\out.txt", "renamed.txt", 0, 0), E_NOTFOUND);
                    CHECK(open("H:\\nothing", O_READ), E_NOTFOUND);
                    CHECK(__syscall(SYS_SETATTR, "H:\\nothing", ATTR_READONLY, 0, 0), E_NOTFOUND);
                    CHECK(__syscall(SYS_SETATTR, "H:\\", ATTR_READONLY, 0, 0), E_DENIED);
                    CHECK(__syscall(SYS_SETATTR, "H:\\renamed.txt", ATTR_READONLY, 0, 0), 0);
                    CHECK(__syscall(SYS_STAT, "H:\\renamed.txt", &e, 0, 0), 0);
                    CHECK(e.attr, ATTR_READONLY);
                    CHECK(__syscall(SYS_DELETE, "H:\\renamed.txt", 0, 0, 0), E_DENIED);
                    CHECK(__syscall(SYS_SETATTR, "H:\\renamed.txt", 0, 0, 0), 0);
                    return 0;
                }
                """)));
            system.Run("host");
            Assert.Equal("grüße!", File.ReadAllText(Path.Combine(folder, "renamed.txt")));
            Assert.Empty(Directory.GetFiles(Path.Combine(folder, "sub")));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void A_program_can_be_copied_to_drive_H_and_started_there()
    {
        string folder = Directory.CreateTempSubdirectory("terndos").FullName;
        try
        {
            TestSystem system = TestSystem.Boot(19683, new HostFolder(folder), ("AWAY", Program("""
                char buf[1000];
                int main(int argc, char **argv) {
                    if (argc > 1) { print("running from H\n"); return 9; }
                    int from = open("C:\\AWAY.EXE", O_READ);
                    int to = open("H:\\AWAY.EXE", O_CREATE);
                    int n;
                    while ((n = read(from, buf, 1000)) > 0) CHECK(write(to, buf, n), n);
                    close(from);
                    close(to);
                    char *a[3];
                    a[0] = "AWAY"; a[1] = "x"; a[2] = NULL;
                    int pid = __syscall(SYS_SPAWN, "H:\\AWAY.EXE", a, 0, NULL);
                    if (pid < 0) return pid;
                    return __syscall(SYS_WAIT, pid, 0, 0, 0);
                }
                """)));
            system.Run("away", 9);
            Assert.Contains("running from H", system.Screen);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Files_survive_a_restart()
    {
        TestSystem system = TestSystem.Boot(("KEEP", Program("""
            int main(int argc, char **argv) {
                if (argc > 1) return open("C:\\KEPT", O_READ) >= 0 ? 7 : 8;
                int h = open("C:\\KEPT", O_CREATE);
                write(h, "still here", 10);
                close(h);
                return __syscall(SYS_REBOOT, 2, 0, 0, 0);
            }
            """)));
        system.Session.Type("keep\n");
        Assert.True(system.Session.RunUntil(s => s.Restarts == 1, 50_000_000), system.Screen);
        Assert.True(system.Session.RunUntil(s => !s.Screen.Contains("keep"), 5_000_000));
        system.Expect("ready0>");
        system.Run("keep again", 7);
    }

    /// <summary>
    /// The disk has room for one file of three sectors. NEW therefore gets the sectors of OLD, and is deleted as well: the
    /// chain of OLD is there and has the right length, but it is not the chain of OLD any more.
    /// </summary>
    [Fact]
    public void A_deleted_file_whose_sectors_were_used_again_does_not_come_back()
    {
        TestSystem system = TestSystem.Boot(900, null, volume =>
        {
            volume.WriteFile("SLOT", []);
            volume.WriteFile("OLD", Enumerable.Repeat((short)1, 2000).ToArray());
            volume.WriteFile("FILL", new short[volume.FreeSectors * 729]);
        }, null, ("GONE", Program("""
            #define deleted(n, e) __syscall(SYS_DELETED, "C:\\", n, e, 0)
            #define undelete(p, n) __syscall(SYS_UNDELETE, p, n, 0, 0)
            char buf[2000];
            int main(void) {
                struct dirent e;
                CHECK(__syscall(SYS_DELETE, "OLD", 0, 0, 0), 0);
                CHECK(__syscall(SYS_DELETE, "SLOT", 0, 0, 0), 0);
                int slot = deleted(0, &e);
                CHECK(e.name[0], 'S');
                CHECK(e.reserved[0], 1);
                int old = deleted(slot, &e);
                CHECK(e.name[0], 'O');
                CHECK(e.size, 2000);
                CHECK(e.reserved[0], 1);
                CHECK(deleted(old, &e), 0);
                for (int i = 0; i < 2000; i++) buf[i] = 2;
                int h = open("NEW", O_CREATE);
                CHECK(write(h, buf, 2000), 2000);
                CHECK(close(h), 0);
                CHECK(deleted(0, &e), old);
                CHECK(e.reserved[0], 0);
                CHECK(__syscall(SYS_DELETE, "NEW", 0, 0, 0), 0);
                CHECK(deleted(0, &e), slot);
                CHECK(e.name[0], 'N');
                CHECK(e.reserved[0], 1);
                CHECK(deleted(slot, &e), old);
                CHECK(e.reserved[0], 0);
                CHECK(undelete("OLD", old), E_FAILED);
                CHECK(undelete("FILL", slot), E_EXISTS);
                CHECK(undelete("A*", slot), E_INVALID);
                CHECK(undelete("NO\\NEW", slot), E_NOTFOUND);
                CHECK(undelete("NEW", 9999), E_NOTFOUND);
                CHECK(undelete("NEW", -5), E_NOTFOUND);
                CHECK(undelete("OTHER", slot), 0);
                CHECK(undelete("NEW", slot), E_NOTFOUND);
                CHECK(deleted(0, (struct dirent *)5), E_INVALID);
                h = open("OTHER", O_READ);
                buf[1999] = 0;
                CHECK(read(h, buf, 2000), 2000);
                CHECK(buf[1999], 2);
                CHECK(write(open("MORE", O_CREATE), buf, 1), E_DISKFULL);
                return 0;
            }
            """)));
        system.Run("gone");
        Assert.Equal(0, system.CheckedVolume().FreeSectors);
    }
}
