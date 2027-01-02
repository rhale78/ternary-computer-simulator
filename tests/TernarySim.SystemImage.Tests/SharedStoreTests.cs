using TernarySim.Core;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.Formats;
using TernarySim.SystemImage.Tests.Shell;
using Xunit.Abstractions;

namespace TernarySim.SystemImage.Tests;

/// <summary>The shared libraries of os/store: docs/spec/14-shared-libraries.md.</summary>
public sealed class SharedStoreTests(ITestOutputHelper output)
{
    private static SharedLibrarySet Set => SharedLibraryBuilder.BuildAll(LibraryHost.OsFolder);

    [Fact]
    public void The_store_builds()
    {
        SharedLibrarySet set = Set;
        Assert.True(set.Diagnostics.Count == 0, string.Join('\n', set.Diagnostics.Take(40)));
        foreach (SharedLibrary library in set.Libraries)
        {
            LibraryFile file = library.File;
            output.WriteLine($"{file.Name} {file.Version}: {file.Shared.Length} shared, {file.VariablesSize} for each program ({file.Values.Length} with a value), {library.Reference.Names.Count} names");
        }
        Assert.Contains(set.Libraries, library => library.File.Name == "STDC");
    }

    /// <summary>A complete program works the tables out, and the shared library has them from LibraryTables.cs. They have to be the same.</summary>
    [Fact]
    public void The_tables_are_those_that_programs_work_out()
    {
        IReadOnlyList<(string Name, int[] Values)> tables = LibraryTables.Tables();
        string shows = string.Concat(tables.Select(table => $"show({table.Name}, {table.Values.Length}); "));
        string program = $"#include <stdio.h>\n#include \"internal.h\"\nvoid show(const char *p, int n) {{ int sum = 0; while (n--) sum = sum * 31 + *p++; printf(\"%d\\n\", sum); }}\n"
            + $"int main() {{ __bits_ready(); __sha_tables(); {shows}return 0; }}";
        ShellSystem shell = ShellSystem.Boot((@"C:\T\SHOW.EXE", program));
        IEnumerable<int> expected = tables.Select(table => table.Values.Aggregate(0, (int sum, int value) => T3.Wrap18(((long)sum * 31) + value)));
        Assert.Equal(string.Join('\n', expected), shell.Run(@"\t\show").Trim());
    }

    [Fact]
    public void Hello_is_small_with_the_shared_library()
    {
        SharedLibrarySet set = Set;
        SourceText hello = new("hello.c", "#include <stdio.h>\nint main() { printf(\"hello %d\\n\", 42); return 0; }\n");
        string lib = Path.Combine(LibraryHost.OsFolder, "lib");
        AssemblyOutput complete = ProgramBuilder.Build([hello], lib);
        AssemblyOutput shared = ProgramBuilder.Build([hello], lib, shared: set.Libraries);
        Assert.True(shared.Success, string.Join('\n', shared.Diagnostics));
        output.WriteLine($"complete {complete.Program!.ToTrytes().Length}, shared {shared.Program!.ToTrytes().Length}");
        Assert.Equal(["STDC"], shared.Program.Libraries.Select(use => use.Name));
        Assert.True(shared.Program.ToTrytes().Length < 200);
    }
}
