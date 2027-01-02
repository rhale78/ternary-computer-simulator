using TernarySim.Storage;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;

namespace TernarySim.SystemImage.Tests.Kernel;

/// <summary>Builds from a small os folder of its own, so that work on the real programs cannot break these tests.</summary>
public sealed class SystemBuilderTests : IDisposable
{
    private readonly string _os = Directory.CreateTempSubdirectory("ternos").FullName;

    public SystemBuilderTests()
    {
        foreach (string part in new[] { "bios", "boot", "kernel", "lib" })
        {
            Directory.CreateDirectory(Path.Combine(_os, part));
            foreach (string file in Directory.GetFiles(Path.Combine(TestSystem.OsFolder, part)))
            {
                File.Copy(file, Path.Combine(_os, part, Path.GetFileName(file)));
            }
        }
        Write("command/main.c", """
            #include <stdio.h>
            int main(void) { char line[80]; puts("small shell"); for (;;) if (!fgets(line, 80, stdin)) return 0; }
            """);
        Write("bin/greet/main.c", "#include <stdio.h>\n#include \"words.h\"\nint main(void) { printf(\"%s\\n\", words()); return 0; }");
        Write("bin/greet/words.c", "#include \"words.h\"\nchar *words(void) { return \"good day\"; }");
        Write("bin/greet/words.h", "char *words(void);");
        Write("samples/tiny.asm", "_start: MOV A, 1\n MOV B, 3\n INT 33\n");
        Write("disk/docs/Readme.txt", "Read me: grüße\r\nline 2\r\n");
    }

    public void Dispose()
    {
        Directory.Delete(_os, recursive: true);
    }

    [Fact]
    public void Everything_lands_where_the_specification_says_and_the_disk_boots()
    {
        SystemBuildResult result = SystemBuilder.Build(_os);
        Assert.True(result.Success, result.ErrorText);
        Assert.True(result.Bootable);
        TfsVolume volume = TfsVolume.Open(result.Disk);
        Assert.Empty(volume.Check());
        foreach (string path in new[]
        {
            @"C:\COMMAND.EXE", @"C:\BIN\GREET.EXE", @"C:\SAMPLES\TINY.EXE", @"C:\SAMPLES\TINY.SYM",
            @"C:\SAMPLES\TINY.ASM", @"C:\LIB\SYS.H", @"C:\LIB\CRT0.ASM", @"C:\LIB\LIBC.ASM", @"C:\docs\Readme.txt",
        })
        {
            Assert.True(volume.Exists(path), path);
        }
        Assert.Equal("Read me: grüße\nline 2\n", volume.ReadText(@"C:\DOCS\README.TXT"));
        Assert.NotNull(result.KernelSymbols.Find("proctab"));
        // The symbols of the programs of the system would take up a third of the disk, so they stay on the host.
        Assert.False(volume.Exists(@"C:\BIN\GREET.SYM"));
        Assert.False(volume.Exists(@"C:\COMMAND.SYM"));
        Assert.Equal([@"C:\COMMAND.EXE", @"C:\BIN\GREET.EXE"], result.Programs.Select(program => program.Path));
        ProgramNames greet = result.Programs[1];
        Assert.Contains(" bin/greet/words.c", greet.Symbols.ToText());
        string folder = Path.Combine(_os, "out");
        SymbolFolder.Write(folder, result.Programs);
        short[] content = volume.ReadFile(@"C:\BIN\GREET.EXE");
        Assert.Equal(greet.Symbols.ToText(), SymbolFolder.Find(folder, content));
        content[^1]++;
        Assert.Null(SymbolFolder.Find(folder, content));
        Assert.DoesNotContain(_os, result.KernelSymbols.ToText(), StringComparison.OrdinalIgnoreCase);

        HeadlessSession session = new(result.Rom, result.Disk);
        Assert.True(session.RunUntilScreenContains("small shell"), session.Screen);
    }

    [Fact]
    public void One_broken_program_is_reported_and_the_rest_is_built()
    {
        Write("bin/broken/main.c", "int main(void) { return oops; }");
        SystemBuildResult result = SystemBuilder.Build(_os);
        Assert.False(result.Success);
        Assert.True(result.Bootable, result.ErrorText);
        Assert.Equal([@"C:\BIN\BROKEN.EXE"], result.FailedPrograms);
        Assert.Contains("oops", result.ErrorText);
        TfsVolume volume = TfsVolume.Open(result.Disk);
        Assert.True(volume.Exists(@"C:\BIN\GREET.EXE"));
        Assert.False(volume.Exists(@"C:\BIN\BROKEN.EXE"));
    }

    [Fact]
    public void A_file_that_does_not_fit_on_the_disk_is_an_error_like_any_other()
    {
        Write("disk/a name that is much too long.txt", "x");
        Write("samples/seventeen_letters.c", "int main(void) { return 0; }");
        Write("samples/good.c", "int main(void) { return 0; }");
        SystemBuildResult result = SystemBuilder.Build(_os);
        Assert.False(result.Success);
        Assert.True(result.Bootable, result.ErrorText);
        Assert.Contains("a name that is much too long.txt", result.ErrorText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("seventeen_letters", result.ErrorText, StringComparison.OrdinalIgnoreCase);
        Assert.Equal([@"C:\SAMPLES\SEVENTEEN_LETTERS.EXE"], result.FailedPrograms);
        Assert.True(TfsVolume.Open(result.Disk).Exists(@"C:\SAMPLES\GOOD.EXE"));
    }

    /// <summary>SUMS.TCT with use "SUMS.C": the functions are no program of their own.</summary>
    [Fact]
    public void The_C_and_assembly_files_of_a_Tercet_sample_are_only_copied()
    {
        Write("samples/sums.tct", "use \"SUMS.C\"\nsay f(1)\n");
        Write("samples/sums.c", "int f(int a) { return a; }");
        Write("samples/sums.asm", "; int g(int a);\ng: RET\n");
        Write("samples/good.c", "int main(void) { return 0; }");
        SystemBuildResult result = SystemBuilder.Build(_os);
        Assert.True(result.Success, result.ErrorText);
        TfsVolume volume = TfsVolume.Open(result.Disk);
        Assert.True(volume.Exists(@"C:\SAMPLES\SUMS.C"));
        Assert.True(volume.Exists(@"C:\SAMPLES\SUMS.ASM"));
        Assert.False(volume.Exists(@"C:\SAMPLES\SUMS.EXE"));
        Assert.True(volume.Exists(@"C:\SAMPLES\GOOD.EXE"));
    }

    [Fact]
    public void Binary_files_keep_their_bytes()
    {
        byte[] bytes = [0, 255, 13, 10, 128, 7];
        Write("disk/pictures/x.bmp", string.Empty);
        File.WriteAllBytes(Path.Combine(_os, "disk", "pictures", "x.bmp"), bytes);
        SystemBuildResult result = SystemBuilder.Build(_os);
        Assert.True(result.Success, result.ErrorText);
        Assert.Equal(bytes.Select(b => (short)b), TfsVolume.Open(result.Disk).ReadFile(@"C:\PICTURES\X.BMP"));
    }

    [Fact]
    public void A_missing_folder_is_reported_and_not_thrown()
    {
        Directory.Delete(Path.Combine(_os, "bios"), recursive: true);
        SystemBuildResult result = SystemBuilder.Build(_os);
        Assert.False(result.Success);
        Assert.False(result.Bootable);
        Assert.Contains("bios", result.ErrorText);
    }

    [Fact]
    public void The_compiled_library_can_be_assembled_with_the_start_code()
    {
        List<Diagnostic> problems = [];
        string lib = Path.Combine(_os, "lib");
        SourceText? library = SystemBuilder.BuildLibrary(lib, problems);
        Assert.True(library is not null, string.Join('\n', problems));
        AssemblyOutput output = Assembler.Assemble(
            [new SourceText("crt0.asm", File.ReadAllText(Path.Combine(lib, "crt0.asm"))), library, new SourceText("p.asm", ".func main\nmain: MOV A, 0\n RET\n.endfunc\n")],
            new AssemblerOptions());
        Assert.True(output.Success, string.Join('\n', output.Diagnostics));
    }

    private void Write(string path, string text)
    {
        string file = Path.Combine(_os, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }
}
