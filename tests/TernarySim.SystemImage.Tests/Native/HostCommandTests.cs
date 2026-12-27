using System.Diagnostics;
using TernarySim.Cli;
using TernarySim.Storage;
using TernarySim.Toolchain.Formats;
using Xunit;

namespace TernarySim.SystemImage.Tests.Native;

/// <summary><c>tern asm</c> and <c>tern cc</c>: nothing is written before the whole program is translated.</summary>
public sealed class HostCommandTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("ternarysim-host-").FullName;

    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    [Theory]
    [InlineData("p.asm", "_start: JMP.I far\n.space 10000\nfar: NOP\n")]
    [InlineData("p.c", "int main(void) { return nothing; }\n")]
    [InlineData("p.c", "int main(void) { return nothing; }\n", "-S")]
    public void A_build_that_fails_keeps_the_program_from_before(string source, string text, params string[] options)
    {
        string path = Path.Combine(_folder, source);
        string program = Path.Combine(_folder, "p.exe");
        string symbols = Path.Combine(_folder, "p.sym");
        File.WriteAllText(path, text);
        File.WriteAllText(program, "old");
        File.WriteAllText(symbols, "old symbols");
        string[] arguments = [path, "-o", program, "--lib", NativeTools.LibFolder, .. options];
        StringWriter errors = new StringWriter();
        int code = source == "p.c" ? ProgramCommands.Compile(arguments, TextWriter.Null, errors) : ProgramCommands.Assemble(arguments, TextWriter.Null, errors);
        Assert.Equal(1, code);
        Assert.Contains("error", errors.ToString());
        Assert.Equal("old", File.ReadAllText(program));
        Assert.Equal("old symbols", File.ReadAllText(symbols));
        Assert.Equal(3, Directory.GetFiles(_folder).Length);
    }

    /// <summary>The symbols of the programs of the system are in a folder beside the image, not on drive C.</summary>
    [Fact]
    public void Dis_finds_the_names_of_a_program_of_the_system()
    {
        string source = Path.Combine(_folder, "p.asm");
        string program = Path.Combine(_folder, "p.exe");
        File.WriteAllText(source, "_start: NOP\nplace: NOP\n");
        Assert.Equal(0, ProgramCommands.Assemble([source, "--lib", NativeTools.LibFolder], TextWriter.Null, TextWriter.Null));
        SymbolFile symbols = SymbolFile.Parse(File.ReadAllText(Path.Combine(_folder, "p.sym")));
        File.Delete(Path.Combine(_folder, "p.sym"));

        string without = Disassemble(program);
        Assert.DoesNotContain("place:", without);
        Assert.Contains("There are no names: p.sym is not beside it", without);

        SymbolFolder.Write(_folder, [new ProgramNames(@"C:\BIN\OTHER.EXE", SymbolFolder.MarkOf(TryteFile.Read(program)), symbols)]);
        string with = Disassemble(program);
        Assert.Contains("place:", with);
        Assert.DoesNotContain("no names", with);
    }

    /// <summary>CC on the machine takes /B; here -B does the same, because some shells turn /B into a path.</summary>
    [Theory]
    [InlineData("/B")]
    [InlineData("-B")]
    [InlineData("-b", "-O0")]
    public void Cc_checks_indexes_when_asked(params string[] options)
    {
        string path = Path.Combine(_folder, "p.c");
        string program = Path.Combine(_folder, "p.exe");
        File.WriteAllText(path, "int a[5]; int main(int n, char **v) { return UNCHECKED(a[n]) + a[n]; }\n");
        StringWriter output = new StringWriter();
        Assert.Equal(0, ProgramCommands.Compile([.. options, path, "--lib", NativeTools.LibFolder], output, TextWriter.Null));
        Assert.Contains("index checks are switched off in 1 place.", output.ToString());
        Assert.True(ExecutableFile.Parse(TryteFile.Read(program)).IsChecked);
        output = new StringWriter();
        Assert.Equal(0, ProgramCommands.Compile([.. options, "-S", path, "--lib", NativeTools.LibFolder], output, TextWriter.Null));
        Assert.Contains("__bounds_", output.ToString());

        Assert.Equal(0, ProgramCommands.Compile([path, "--lib", NativeTools.LibFolder], output, TextWriter.Null));
        Assert.False(ExecutableFile.Parse(TryteFile.Read(program)).IsChecked);
    }

    private static string Disassemble(string program)
    {
        StringWriter output = new StringWriter();
        Assert.Equal(0, ProgramCommands.Disassemble([program], output, TextWriter.Null));
        return output.ToString();
    }

    /// <summary>1,500 loops in one function take minutes. Nobody should have to wait for that without knowing.</summary>
    [Theory]
    [InlineData]
    [InlineData("-S")]
    public void Compiling_ends_when_its_time_is_over(params string[] options)
    {
        string path = Path.Combine(_folder, "p.c");
        string loops = string.Concat(Enumerable.Repeat("for (i = 0; i < n; i++) { g(i); }\n", 1500));
        File.WriteAllText(path, "int g(int x) { return x; } int main(int n) { int i;\n" + loops + "return 0; }\n");
        StringWriter errors = new StringWriter();
        Stopwatch watch = Stopwatch.StartNew();
        int code = ProgramCommands.Compile([path, "--time", "1", "--lib", NativeTools.LibFolder, .. options], TextWriter.Null, errors);
        Assert.Equal(1, code);
        Assert.Contains("longer than 1 second", errors.ToString());
        Assert.Contains("--time", errors.ToString());
        Assert.True(watch.Elapsed.TotalSeconds < 20, $"{watch.Elapsed.TotalSeconds:0} s");
        Assert.Single(Directory.GetFiles(_folder));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("x")]
    [InlineData("-1")]
    public void The_time_is_a_number_of_seconds(string time)
    {
        UsageException error = Assert.Throws<UsageException>(() => ProgramCommands.Compile(["p.c", "--time", time], TextWriter.Null, TextWriter.Null));
        Assert.Contains("--time", error.Message);
    }
}
