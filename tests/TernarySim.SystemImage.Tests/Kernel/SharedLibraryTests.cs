using TernarySim.Machine;
using TernarySim.Storage;
using TernarySim.SystemImage.Tests.Shell;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.Formats;
using Xunit.Abstractions;

namespace TernarySim.SystemImage.Tests.Kernel;

/// <summary>Programs that use STDC from C:\STORE: docs/spec/14-shared-libraries.md.</summary>
public sealed class SharedLibraryTests(ITestOutputHelper output)
{
    private static SharedLibrarySet Set => SharedLibraryBuilder.BuildAll(LibraryHost.OsFolder);

    private static string Store => PathOf(Set.Libraries.Single(library => library.File.Name == "STDC").File);

    private static string PathOf(LibraryFile file)
    {
        return $@"C:\STORE\{file.Name}\{file.Version}\{file.Checksum}.LIB";
    }

    private static short[] Build(string text, bool shared = true, IReadOnlyList<SharedLibrary>? libraries = null)
    {
        AssemblyOutput built = ProgramBuilder.Build([new SourceText("test.c", text)], Path.Combine(LibraryHost.OsFolder, "lib"), shared: shared ? libraries ?? Set.Libraries : null);
        Assert.True(built.Success, string.Join('\n', built.Diagnostics));
        return built.Program!.ToTrytes();
    }

    private static ShellSystem Boot(params (string Name, short[] Trytes)[] programs)
    {
        return ShellSystem.Boot(volume =>
        {
            foreach ((string name, short[] trytes) in programs)
            {
                volume.WriteFile($@"C:\T\{name}.EXE", trytes);
            }
        });
    }

    private const string Hello = """
        #include <stdio.h>
        #include <stdlib.h>
        #include <string.h>
        int compare(const void *a, const void *b) { return *(int *)a - *(int *)b; }
        void bye(void) { printf("bye\n"); }
        int main(int argc, char **argv) {
            int numbers[5] = { 5, -3, 81, 0, 9 };
            char *text = malloc(100);
            atexit(bye);
            strcpy(text, "sorted:");
            qsort(numbers, 5, sizeof(int), compare);
            for (int i = 0; i < 5; i++) sprintf(text + strlen(text), " %d", numbers[i]);
            puts(text);
            fprintf(stdout, "%s %d\n", argc > 1 ? argv[1] : "nothing", argc);
            FILE *f = fopen("c:\\t\\note.txt", "w");
            fputs("kept\n", f);
            fclose(f);
            return 7;
        }
        """;

    [Fact]
    public void A_program_runs_with_the_library_from_the_store()
    {
        ShellSystem shell = Boot(("HELLO", Build(Hello)));
        Assert.Equal("sorted: -3 0 5 9 81\none 2\nbye", shell.Run(@"c:\t\hello one").Trim());
        Assert.Equal("kept", shell.Run(@"type c:\t\note.txt").Trim());
        Assert.Equal("sorted: -3 0 5 9 81\nnothing 1\nbye", shell.Run(@"c:\t\hello").Trim());
        shell.CheckedVolume();
    }

    /// <summary>Each has its own errno, its own buffers and its own atexit(), although the code is the same.</summary>
    [Fact]
    public void Two_programs_at_once_do_not_meet_in_the_library()
    {
        string Counter(char mark) => $$"""
            #include <stdio.h>
            #include <dos.h>
            #include <errno.h>
            #include <sys.h>
            int main() {
                errno = '{{mark}}';
                for (int i = 0; i < 60; i++) {
                    printf("{{mark}}%d", i % 10);
                    fflush(stdout);
                    __syscall(SYS_YIELD, 0, 0, 0, 0);
                    if (errno != '{{mark}}') { printf("MIXED"); return 1; }
                }
                return 0;
            }
            """;
        ShellSystem shell = Boot(("A", Build(Counter('a'))), ("B", Build(Counter('b'))));
        shell.Session.Type("c:\\t\\a &\n");
        string both = shell.Run(@"c:\t\b");
        shell.Session.RunFor(20_000_000);
        string screen = string.Concat(shell.Screen.Where(char.IsLetterOrDigit));
        output.WriteLine(shell.Screen);
        Assert.DoesNotContain("MIXED", shell.Screen + both, StringComparison.Ordinal);
        Assert.Contains("a9", screen + both, StringComparison.Ordinal);
        Assert.Contains("b9", screen + both, StringComparison.Ordinal);
    }

    /// <summary>The first tryte is the base word, the worst place to change: after that no other program would find its variables.</summary>
    [Theory]
    [InlineData("*(char *)p = 0;")]
    [InlineData("__syscall(SYS_READ, 0, p, 1, 0) < 0 ? abort_now() : 0;")]
    public void Nobody_changes_the_code_of_a_library(string attack)
    {
        short[] bad = Build($$"""
            #include <stdio.h>
            #include <stdlib.h>
            #include <sys.h>
            int abort_now(void) { printf("refused\n"); exit(3); return 0; }
            int main() { int p = (int)printf; printf("reading %s\n", *(int *)p ? "works" : "gives 0"); {{attack}} printf("CHANGED\n"); return 0; }
            """);
        ShellSystem shell = Boot(("BAD", bad), ("HELLO", Build(Hello)));
        string answer = shell.Run(@"c:\t\bad");
        Assert.Contains("reading works", answer, StringComparison.Ordinal);
        Assert.DoesNotContain("CHANGED", answer, StringComparison.Ordinal);
        Assert.Matches("refused|was stopped", answer);
        Assert.Contains("sorted: -3 0 5 9 81", shell.Run(@"c:\t\hello"), StringComparison.Ordinal);
    }

    /// <summary>
    /// Another program that does not use the library knows its address. The library may be gone before a long system call ends, so the kernel must
    /// not read there for it: then it would read what somebody else has put into that memory.
    /// </summary>
    [Fact]
    public void The_kernel_reads_only_from_libraries_of_the_program()
    {
        const string Spy = """
            #include <stdio.h>
            #include <stdlib.h>
            #include <sys.h>
            int main(int argc, char **argv) {
                int place = atoi(argv[1]);
                int answer = __syscall(SYS_WRITE, 1, place, 3, 0);
                printf("look %d, call %s\n", *(int *)place != 0, answer < 0 ? "refused" : "done");
                return 0;
            }
            """;
        const string Teller = "#include <stdio.h>\nint main() { printf(\"%d\\n\", (int)printf); return __syscall(15, 1, printf, 0, 0) < 0; }";
        ShellSystem shell = Boot(("SPY", Build(Spy, false)), ("USER", Build(Spy)), ("TELLER", Build(Teller)));
        string place = shell.Run(@"c:\t\teller").Trim();
        Assert.Contains("look 1, call refused", shell.Run(@"c:\t\spy " + place), StringComparison.Ordinal);
        Assert.Contains("look 1, call done", shell.Run(@"c:\t\user " + place), StringComparison.Ordinal);
    }

    [Fact]
    public void Without_its_library_a_program_does_not_start()
    {
        ShellSystem shell = Boot(("HELLO", Build(Hello)));
        shell.Run("del " + Store);
        Assert.Contains("shared library is missing", shell.Run(@"c:\t\hello"), StringComparison.Ordinal);
        Assert.Contains("TernDOS", shell.Run("ver"), StringComparison.Ordinal);
    }

    /// <summary>Same name, same version, other contents: that is the accident from which "DLL hell" got its name.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Another_library_under_the_same_name_is_refused(bool isWhole)
    {
        LibraryFile real = Set.Libraries.Single(library => library.File.Name == "STDC").File;
        short[] other = [.. real.Shared];
        other[1000]++;
        LibraryFile changed = new()
        {
            Name = real.Name, Version = real.Version, Shared = other, Values = real.Values, ZeroSize = real.ZeroSize,
            Relocations = real.Relocations, SharedAddresses = real.SharedAddresses, OwnAddresses = real.OwnAddresses, Libraries = real.Libraries,
        };
        short[] file = changed.ToTrytes();
        if (!isWhole)
        {
            // A damaged file that still claims to be the real one.
            real.ToTrytes().AsSpan(0, LibraryFile.HeaderSize).CopyTo(file);
        }
        ShellSystem shell = ShellSystem.Boot(volume =>
        {
            volume.WriteFile(Store, file);
            volume.WriteFile(@"C:\T\HELLO.EXE", Build(Hello));
        });
        Assert.Contains("shared library is missing", shell.Run(@"c:\t\hello"), StringComparison.Ordinal);
    }

    /// <summary>A newer one beside it changes nothing for a program that was built with the old one.</summary>
    [Fact]
    public void Two_versions_stand_side_by_side()
    {
        SharedLibrary old = Set.Libraries.Single(library => library.File.Name == "STDC");
        LibraryFile real = old.File;
        short[] shared = [.. real.Shared];
        int at = FindText(shared, "No error");
        shared[at] = (short)'X';
        LibraryFile newer = new()
        {
            Name = "STDC", Version = "1.0.1", Shared = shared, Values = real.Values, ZeroSize = real.ZeroSize,
            Relocations = real.Relocations, SharedAddresses = real.SharedAddresses, OwnAddresses = real.OwnAddresses, Libraries = real.Libraries,
        };
        SharedLibrary second = new(newer, old.Reference with { Version = "1.0.1", Checksum = newer.Checksum, Digest = newer.Digest }, old.Symbols);
        const string Text = "#include <stdio.h>\n#include <string.h>\n#include <sys.h>\nint main() { puts(strerror(0)); __syscall(SYS_SLEEP, 300, 0, 0, 0); puts(strerror(0)); return 0; }";
        ShellSystem shell = ShellSystem.Boot(volume =>
        {
            volume.WriteFile(PathOf(newer), newer.ToTrytes());
            volume.WriteFile(@"C:\T\OLD.EXE", Build(Text));
            volume.WriteFile(@"C:\T\NEW.EXE", Build(Text, true, [second]));
        });
        Assert.Equal("No error\nNo error", shell.Run(@"c:\t\old").Trim());
        Assert.Equal("Xo error\nXo error", shell.Run(@"c:\t\new").Trim());
        string both = shell.Run(@"c:\t\old | c:\t\new");
        Assert.Contains("Xo error\nXo error", both, StringComparison.Ordinal);
    }

    private static int FindText(short[] trytes, string text)
    {
        for (int i = 0; ; i++)
        {
            if (text.Select((c, k) => trytes[i + k] == c).All(same => same))
            {
                return i;
            }
        }
    }

    /// <summary>The library stays for the next program, and its memory comes back when somebody needs it.</summary>
    [Fact]
    public void Memory_runs_short_and_the_library_goes()
    {
        const string Greedy = """
            #include <stdio.h>
            #include <sys.h>
            int main() {
                struct meminfo before, after;
                __syscall(SYS_MEMINFO, &before, 0, 0, 0);
                int blocks = 0;
                while (__syscall(SYS_ALLOC, 729 * 9 - 8, 0, 0, 0)) blocks++;
                while (__syscall(SYS_ALLOC, 700, 0, 0, 0)) { }
                __syscall(SYS_MEMINFO, &after, 0, 0, 0);
                printf("%s %s\n", blocks > 20 ? "many" : "few", after.free < before.free ? "less" : "same");
                return 0;
            }
            """;
        ShellSystem shell = Boot(("HELLO", Build(Hello)), ("GREEDY", Build(Greedy, false)), ("SHARED", Build(Greedy)));
        shell.Run(@"c:\t\hello");
        Assert.Contains("many less", shell.Run(@"c:\t\greedy"), StringComparison.Ordinal);
        Assert.Contains("sorted: -3 0 5 9 81", shell.Run(@"c:\t\hello"), StringComparison.Ordinal);
        // Its own library must not be taken away under its feet.
        Assert.Contains("many less", shell.Run(@"c:\t\shared"), StringComparison.Ordinal);
        Assert.Contains("sorted: -3 0 5 9 81", shell.Run(@"c:\t\hello"), StringComparison.Ordinal);
    }

    /// <summary>
    /// One program asks again and again for more memory than there is, so the kernel gives back every library that nobody uses. Another one is being
    /// loaded meanwhile, and its library must not go in the moment between its arrival and the start of the program. That moment is long when
    /// closing the file has to wait for the disk, so a third program keeps the disk busy. 2027-01-01: the mistake was there and these 40 rounds did
    /// not meet it. They did, at once, with a sleep_ticks(3) behind file_close() in get(); do that again after a change there.
    /// </summary>
    [Fact]
    public void A_library_stays_while_the_program_that_wants_it_is_loaded()
    {
        const string Hungry = """
            #include <sys.h>
            int main() {
                __syscall(SYS_ALLOC, 1000000, 0, 0, 0);
                for (;;) {
                    __syscall(SYS_ALLOC, 4700000, 0, 0, 0);
                    __syscall(SYS_YIELD, 0, 0, 0, 0);
                }
                return 0;
            }
            """;
        const string Busy = """
            #include <sys.h>
            char block[20000];
            int main() {
                for (;;) {
                    int f = __syscall(SYS_OPEN, "C:\\T\\BUSY.TMP", O_CREATE, 0, 0);
                    __syscall(SYS_WRITE, f, block, 20000, 0);
                    __syscall(SYS_CLOSE, f, 0, 0, 0);
                    __syscall(SYS_SYNC, 0, 0, 0, 0);
                }
                return 0;
            }
            """;
        ShellSystem shell = Boot(("HELLO", Build(Hello)), ("HUNGRY", Build(Hungry, false)), ("BUSY", Build(Busy, false)));
        shell.Session.Type("c:\\t\\hungry &\n");
        shell.Session.RunFor(3_000_000);
        shell.Session.Type("c:\\t\\busy &\n");
        shell.Session.RunFor(3_000_000);
        int arrived = 0;
        shell.Session.Computer.System.ProgramEvent += notice => arrived += notice is { Kind: ProgramEventKind.Loaded, Pid: < 0 } ? 1 : 0;
        for (int i = 0; i < 40; i++)
        {
            // Time for the hungry one, or the library would still be there from the last round.
            shell.Session.RunFor(700_000 + (i * 9_973));
            Assert.Equal("sorted: -3 0 5 9 81\nnothing 1\nbye", shell.Run(@"c:\t\hello").Trim());
        }
        output.WriteLine($"{arrived} times from the disk");
        Assert.True(arrived > 20, $"The library came only {arrived} times from the disk.");
    }

    /// <summary>A thread wants its stack while an unused library still holds memory that is needed.</summary>
    [Fact]
    public void The_stack_of_a_thread_gets_the_memory_of_an_unused_library()
    {
        const string Stack = """
            #include <stdio.h>
            #include <sys.h>
            #include <thread.h>
            int work(void *n) { return 1; }
            int main() {
                struct meminfo m;
                int id;
                /* Everything but the library, which goes only when nothing else is left. */
                do {
                    __syscall(SYS_MEMINFO, &m, 0, 0, 0);
                } while (m.largest > 3000 && __syscall(SYS_ALLOC, m.largest, 0, 0, 0));
                while (__syscall(SYS_MEMINFO, &m, 0, 0, 0), m.largest >= 700 && __syscall(SYS_ALLOC, 700, 0, 0, 0)) { }
                id = thread_start(work, NULL);
                printf("thread %s\n", id > 0 ? "runs" : "has no stack");
                return 0;
            }
            """;
        ShellSystem shell = Boot(("HELLO", Build(Hello)), ("STACK", Build(Stack, false)));
        shell.Run(@"c:\t\hello");
        Assert.Contains("thread runs", shell.Run(@"c:\t\stack"), StringComparison.Ordinal);
    }

    /// <summary>Numbers in the head that lie must not make the kernel write anywhere else.</summary>
    [Theory]
    [InlineData(22, 30)]
    [InlineData(22, -1)]
    [InlineData(23, -5)]
    [InlineData(23, 3)]
    public void A_program_with_a_wrong_list_is_refused(int place, int value)
    {
        short[] program = Build(Hello);
        program[place] = (short)value;
        ShellSystem shell = Boot(("BAD", program), ("HELLO", Build(Hello)));
        Assert.Contains("Not a program", shell.Run(@"c:\t\bad"), StringComparison.Ordinal);
        Assert.Contains("sorted: -3 0 5 9 81", shell.Run(@"c:\t\hello"), StringComparison.Ordinal);
    }

    [Fact]
    public void Times()
    {
        ShellSystem shell = Boot(("SHARED", Build("int main() { return 0; }")), ("WHOLE", Build("int main() { return 0; }", false)));
        long Measure(string command)
        {
            long before = shell.Session.Computer.Cpu.Cycles;
            shell.Run(command);
            return shell.Session.Computer.Cpu.Cycles - before;
        }
        foreach (string command in (string[])["c:\\t\\whole", "c:\\t\\whole", "c:\\t\\shared", "c:\\t\\shared", "c:\\t\\shared"])
        {
            output.WriteLine($"{command}: {Measure(command):N0} cycles");
        }
    }
}
