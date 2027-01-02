using System.Text;
using TernarySim.Core;
using TernarySim.Isa;
using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.Formats;

namespace TernarySim.Toolchain.Tests.C;

/// <summary>Programs that use shared libraries, built from small libraries made for these tests and loaded the way the kernel does it.</summary>
public sealed class SharedProgramTests : IDisposable
{
    private readonly string _os = Directory.CreateTempSubdirectory("ternshared").FullName;

    public SharedProgramTests()
    {
        Write("lib/crt0.asm", " .func _start\n_start: PUSH B\n PUSH A\n CALL __begin\n .endfunc\n .func fast\nfast: LD A, [SP+2]\n MUL A, A, 10\n RET\n .endfunc\n");
        Write("lib/begin.c", "#ifdef __SHARED__\nint __begin(int argc, char **argv, int (*main)()) { __syscall(1, (*main)(argc, argv)); return 0; }\n#else\nint main();\nint __begin(int argc, char **argv) { __syscall(1, main(argc, argv)); return 0; }\n#endif\n");
        Write("lib/out.h", "#ifndef OUT_H\n#define OUT_H\nextern int printed; extern const char digits[]; extern char *last;\nvoid putc(int c);\nvoid puts(const char *s);\nvoid putn(int n);\nint fast(int n);\nint each(int n, int (*f)(int));\n#endif\n");
        Write("lib/out.c", """
            #include <out.h>
            int printed = 100;
            const char digits[] = "0123456789";
            static const char *const words[] = { "zero", "one" };
            char *last = "none";
            static int depth;
            void putc(int c) { printed++; __out(99, c); }
            void puts(const char *s) { last = (char *)s; while (*s) { putc(*s++); } }
            void putn(int n) { if (n < 2) { puts(words[n]); return; } depth++; if (n > 9) { putn(n / 10); } putc(digits[n % 10]); depth--; }
            int each(int n, int (*f)(int)) { int sum = 0; while (n) { sum += (*f)(n--); } return sum; }
            """);
        Write("lib/more.h", "void twice(const char *s);\nint count_more(void);\n");
        Write("lib/more.c", "#include <out.h>\n#include <more.h>\nstatic int more = 5;\nstatic char **seen = &last;\nvoid twice(const char *s) { more++; puts(s); puts(*seen); }\nint count_more(void) { return more * 1000 + printed; }\n");
        Write("lib/alone.c", "#include <out.h>\nint alone(int n) { puts(\"alone\"); return n + 1; }\n");
        Write("store/start.asm", "        .func _start\n_start: MOV C, main\n PUSH C\n PUSH B\n PUSH A\n CALL __begin\n .endfunc\n");
        Write("store/out.txt", "; for tests\nname OUT\nversion 1.2.0\nfile crt0.asm\nfile begin.c\nfile out.c\n");
        Write("store/more.txt", "name MORE\nversion 3.0.1\nuses OUT\nfile more.c\n");
    }

    public void Dispose()
    {
        Directory.Delete(_os, true);
    }

    private void Write(string name, string text)
    {
        string path = Path.Combine(_os, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private IReadOnlyList<SharedLibrary> Libraries()
    {
        SharedLibrarySet set = SharedLibraryBuilder.BuildAll(_os);
        Assert.True(set.Diagnostics.Count == 0, string.Join('\n', set.Diagnostics));
        return set.Libraries;
    }

    private AssemblyOutput Build(string text, IReadOnlyList<SharedLibrary>? libraries = null)
    {
        return ProgramBuilder.Build([new SourceText("main.c", text)], Path.Combine(_os, "lib"), shared: libraries ?? Libraries());
    }

    /// <summary>Loads every program into its own place, and the libraries once. Each step of the run belongs to one of the programs.</summary>
    private static string Run(IReadOnlyList<SharedLibrary> libraries, params AssemblyOutput[] programs)
    {
        MiniCpu cpu = new();
        Dictionary<string, int> sharedAt = [];
        int free = 20_000;
        void Put(int at, ReadOnlySpan<short> trytes)
        {
            for (int i = 0; i < trytes.Length; i++)
            {
                cpu.WriteTryte(at + i, trytes[i]);
            }
        }
        int Word(int at) => T3.Join(cpu.ReadTryte(at), cpu.ReadTryte(at + 1));
        void PutWord(int at, int value)
        {
            cpu.WriteTryte(at, (short)T3.Lo(value));
            cpu.WriteTryte(at + 1, (short)T3.Hi(value));
        }
        void Add(int at, int[] places, int distance, int from = 0, int to = int.MaxValue)
        {
            foreach (int place in places.Where(place => place >= from && place < to))
            {
                PutWord(at + place - from, T3.Wrap18((long)Word(at + place - from) + distance));
            }
        }
        foreach (SharedLibrary library in libraries)
        {
            LibraryFile file = LibraryFile.Parse(library.File.ToTrytes());
            sharedAt[file.Name] = free;
            Put(free, file.Shared);
            Add(free, file.Relocations, free);
            foreach (LibraryUse use in file.Libraries)
            {
                Add(free, use.Calls, sharedAt[use.Name] - free, 0, file.Shared.Length);
                Add(free, use.Addresses, sharedAt[use.Name], 0, file.Shared.Length);
            }
            free += file.Shared.Length + 100;
        }
        StringBuilder output = new();
        cpu.PortWrite = (_, value) => output.Append((char)value);
        cpu.Interrupt = (machine, _) => machine.Stop(machine[Reg.B]);
        foreach (AssemblyOutput built in programs)
        {
            Assert.True(built.Success, string.Join('\n', built.Diagnostics));
            ExecutableFile program = ExecutableFile.Parse(built.Program!.ToTrytes());
            int at = free;
            Put(at, program.RelocateTo(at));
            int own = at + program.Image.Length + program.BssSize;
            Dictionary<string, int> ownAt = [];
            foreach (LibraryUse use in program.Libraries)
            {
                ownAt[use.Name] = own;
                own += use.VariablesSize;
            }
            foreach (LibraryUse use in program.Libraries)
            {
                LibraryFile file = libraries.Single(library => library.File.Name == use.Name).File;
                Assert.Equal((file.Version, file.Checksum, file.VariablesSize), (use.Version, use.Checksum, use.VariablesSize));
                int variables = ownAt[use.Name];
                Put(variables, file.Values);
                Add(variables, file.SharedAddresses, sharedAt[use.Name]);
                Add(variables, file.OwnAddresses, variables);
                foreach (LibraryUse other in file.Libraries)
                {
                    Add(variables, other.Addresses, sharedAt[other.Name], file.Shared.Length);
                    Add(variables, other.Variables, ownAt[other.Name], file.Shared.Length);
                }
                Add(at, use.Calls, sharedAt[use.Name] - at);
                Add(at, use.Addresses, sharedAt[use.Name]);
                Add(at, use.Variables, variables);
                PutWord(sharedAt[use.Name], variables);
            }
            free = own + program.StackSize;
            cpu[Reg.SP] = free;
            cpu.Pc = at + program.EntryOffset;
            int exit = cpu.Run();
            output.Append('=').Append(exit).Append(' ');
        }
        return output.ToString();
    }

    [Fact]
    public void A_program_uses_functions_variables_and_constants_of_a_library()
    {
        IReadOnlyList<SharedLibrary> libraries = Libraries();
        AssemblyOutput built = Build("""
            #include <out.h>
            static int square(int n) { return n * n; }
            int main() { puts("hi "); putn(1); putn(307); putc(digits[4]); putn(each(3, square)); putn(printed); last = "x"; return fast(4) + (last[0] == 'x'); }
            """, libraries);
        Assert.Equal("hi one3074one4one14=41 ", Run(libraries, built));
        LibraryUse use = Assert.Single(built.Program!.Libraries);
        Assert.Equal(("OUT", "1.2.0"), (use.Name, use.Version));
        Assert.Null(built.Symbols!.Find("putn"));
    }

    [Fact]
    public void Every_program_has_variables_of_its_own()
    {
        IReadOnlyList<SharedLibrary> libraries = Libraries();
        AssemblyOutput first = Build("#include <out.h>\nint main() { puts(\"abc\"); return printed; }", libraries);
        AssemblyOutput second = Build("#include <out.h>\nint main() { puts(\"d\"); return printed; }", libraries);
        Assert.Equal("abc=103 d=101 ", Run(libraries, first, second));
    }

    /// <summary>
    /// LD E, [variable] and MOV X, variable become two instructions; the register that gets the result carries the base word. Anything else has to be
    /// written by hand.
    /// </summary>
    [Fact]
    public void Assembly_in_a_library_may_load_a_variable()
    {
        Write("lib/only.asm", " .func count_it\ncount_it: PUSH FP\n MOV FP, printed   ; where\n LD A, [FP]\n POP FP\n LD E, [last+0]\n LDT E, [E]\n ADD A, E\n MOV C, count_it ; code\n RET\n .endfunc\n");
        Write("store/out.txt", File.ReadAllText(Path.Combine(_os, "store/out.txt")) + "file only.asm\n");
        IReadOnlyList<SharedLibrary> libraries = Libraries();
        Assert.Equal("ab=199 ", Run(libraries, Build("#include <out.h>\nint count_it(void); int main() { puts(\"ab\"); return count_it(); }", libraries)));
        Write("lib/only.asm", " .func count_it\ncount_it: ST [printed], A\n RET\n .endfunc\n");
        SharedLibrarySet set = SharedLibraryBuilder.BuildAll(_os);
        Assert.Contains("count_it", Assert.Single(set.Diagnostics).ToString(), StringComparison.Ordinal);
    }

    /// <summary>The program has to list OUT too, first, because MORE needs its variables.</summary>
    [Fact]
    public void A_library_may_use_another_one()
    {
        IReadOnlyList<SharedLibrary> libraries = Libraries();
        AssemblyOutput built = Build("#include <more.h>\nint main() { twice(\"ab\"); return count_more(); }", libraries);
        Assert.Equal("abab=6104 ", Run(libraries, built));
        Assert.Equal(["OUT", "MORE"], built.Program!.Libraries.Select(use => use.Name));
    }

    [Fact]
    public void What_no_library_has_comes_into_the_program()
    {
        IReadOnlyList<SharedLibrary> libraries = Libraries();
        AssemblyOutput built = Build("#include <out.h>\nint alone(int n); int main() { return alone(4); }", libraries);
        Assert.Equal("alone=5 ", Run(libraries, built));
        Assert.NotNull(built.Symbols!.Find("alone"));
    }

    /// <summary>One file says const and then does not: then it is a variable.</summary>
    [Fact]
    public void A_variable_that_was_called_const_before_is_still_a_variable()
    {
        Write("lib/alone.c", "extern const int level; int level = 1;\nint alone(int n) { level = level + n; return level; }\n");
        Write("store/out.txt", File.ReadAllText(Path.Combine(_os, "store/out.txt")) + "file alone.c\n");
        IReadOnlyList<SharedLibrary> libraries = Libraries();
        Assert.Equal(LibraryPart.Own, libraries[0].Reference.Names["level"].Part);
        Assert.Equal("=9 ", Run(libraries, Build("int alone(int n); int main() { alone(3); return alone(5); }", libraries)));
    }

    /// <summary>In LD A, [A] of compiled code the second A is a register.</summary>
    [Fact]
    public void Variables_with_the_names_of_registers()
    {
        Write("lib/alone.c", "int A = 5; int X = 7;\nint alone(int *n) { A += *n; return A + X; }\n");
        Write("store/out.txt", File.ReadAllText(Path.Combine(_os, "store/out.txt")) + "file alone.c\n");
        IReadOnlyList<SharedLibrary> libraries = Libraries();
        Assert.Equal("=15 ", Run(libraries, Build("int alone(int *n); int main() { int three = 3; return alone(&three); }", libraries)));
    }

    /// <summary>The first instruction of a function belongs to the function and not to the line before it.</summary>
    [Fact]
    public void Every_instruction_has_the_line_of_its_function()
    {
        Write("lib/alone.c", "int kept = 5;\nint first(void) { return 1; }\nint getx(void) { return kept; }\n");
        Write("store/out.txt", File.ReadAllText(Path.Combine(_os, "store/out.txt")) + "file alone.c\n");
        SharedLibrary library = Libraries()[0];
        Assert.Equal(("lib/alone.c", 3), library.Symbols.LineAt(library.Symbols.Find("getx")!.Value));
    }

    /// <summary>The library would go on using its own puts, and the program would wonder. In a complete program it does replace the function.</summary>
    [Fact]
    public void Replacing_a_function_of_a_library_is_refused()
    {
        AssemblyOutput built = Build("#include <out.h>\nvoid puts(const char *s) { putc('*'); }\nint main() { puts(\"a\"); return 0; }");
        Assert.False(built.Success);
        string error = Assert.Single(built.Diagnostics, item => item.IsError).ToString();
        Assert.Contains("puts", error, StringComparison.Ordinal);
        Assert.Contains("OUT", error, StringComparison.Ordinal);
    }

    /// <summary>In another library than the first, the C library, it is only the same name by chance. Each goes on with its own.</summary>
    [Fact]
    public void The_same_name_as_in_another_library_is_no_mistake()
    {
        IReadOnlyList<SharedLibrary> libraries = Libraries();
        AssemblyOutput built = Build("#include <out.h>\nint count_more(void); void twice(const char *s) { puts(\"own\"); }\nint main() { twice(\"ab\"); return count_more(); }", libraries);
        Assert.Equal("own=5103 ", Run(libraries, built));
    }

    [Fact]
    public void The_same_sources_give_the_same_library_and_other_sources_another()
    {
        int checksum = Libraries()[0].File.Checksum;
        // In another folder, because the builder remembers what it has built from this one.
        string elsewhere = Directory.CreateTempSubdirectory("ternshared").FullName;
        try
        {
            foreach (string file in Directory.GetFiles(_os, "*", SearchOption.AllDirectories))
            {
                string copy = Path.Combine(elsewhere, Path.GetRelativePath(_os, file));
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                File.Copy(file, copy);
            }
            Assert.Equal(Libraries().Select(one => string.Join(' ', one.File.ToTrytes())), SharedLibraryBuilder.BuildAll(elsewhere).Libraries.Select(one => string.Join(' ', one.File.ToTrytes())));
        }
        finally
        {
            Directory.Delete(elsewhere, true);
        }
        Write("lib/out.c", File.ReadAllText(Path.Combine(_os, "lib/out.c")).Replace("printed = 100", "printed = 200", StringComparison.Ordinal));
        Assert.NotEqual(checksum, Libraries()[0].File.Checksum);
    }

    /// <summary>Whoever takes the function would get the one or the other, and each has variables of its own.</summary>
    [Fact]
    public void A_file_belongs_to_one_library()
    {
        Write("store/more.txt", "name MORE\nversion 3.0.1\nuses OUT\nfile more.c\nfile out.c\n");
        SharedLibrarySet set = SharedLibraryBuilder.BuildAll(_os);
        Assert.Contains(set.Diagnostics, item => item.IsError && item.ToString().Contains("out.c is in MORE already", StringComparison.Ordinal));
    }

    /// <summary>The first library is the C library: programs cannot replace what is in it, and the tools look for it in the first place.</summary>
    [Fact]
    public void Only_one_library_stands_on_its_own()
    {
        Write("lib/lonely.c", "int lonely(void) { return 1; }\n");
        Write("store/audio.txt", "name AUDIO\nversion 1.0.0\nfile lonely.c\n");
        SharedLibrarySet set = SharedLibraryBuilder.BuildAll(_os);
        Assert.Contains(set.Diagnostics, item => item.IsError && item.ToString().Contains("uses", StringComparison.Ordinal));
    }

    [Fact]
    public void There_are_at_most_nine_libraries()
    {
        for (int i = 0; i < 8; i++)
        {
            Write($"lib/extra{i}.c", $"int extra{i}(void) {{ return {i}; }}\n");
            Write($"store/extra{i}.txt", $"name EXTRA{i}\nversion 1.0.0\nuses OUT\nfile extra{i}.c\n");
        }
        SharedLibrarySet set = SharedLibraryBuilder.BuildAll(_os);
        Assert.Contains(set.Diagnostics, item => item.IsError && item.ToString().Contains("nine", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("name OUT\nfile out.c\n", "version")]
    [InlineData("name OUT\nversion 1.2.0\nfile nothing.c\n", "nothing.c")]
    [InlineData("name OUT\nversion 1.2.0\nuses GUI\nfile out.c\n", "GUI")]
    [InlineData("name OUT\nversion 1.2.0\nfoo bar\n", "foo")]
    [InlineData("name OUT\nversion 1.2.0\nfile alone.c\n", "puts")]
    [InlineData("name OUT\nversion 1.2.0\nfile sub/out.c\n", "sub/out.c")]
    [InlineData("name OUT\nversion 1.2.0\nfile ../store/start.asm\n", "../store")]
    [InlineData("name OUT\nversion 1.02.0\nfile out.c\n", "1.02.0")]
    public void A_mistake_in_the_plan_is_an_error(string plan, string expected)
    {
        Write("store/out.txt", plan);
        File.Delete(Path.Combine(_os, "store/more.txt"));
        SharedLibrarySet set = SharedLibraryBuilder.BuildAll(_os);
        Assert.Contains(set.Diagnostics, item => item.IsError && item.ToString().Contains(expected, StringComparison.Ordinal));
        Assert.Empty(set.Libraries);
    }
}
