using TernarySim.SystemImage.Tests.Shell;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.Formats;
using Xunit;

namespace TernarySim.SystemImage.Tests.Native;

/// <summary>ASM.EXE and CC.EXE from os/bin on a machine that also has C:\LIB, all built once per test run.</summary>
internal static class NativeTools
{
    public const string Asm = @"C:\BIN\ASM.EXE";
    public const string Cc = @"C:\BIN\CC.EXE";

    public static readonly string LibFolder = Path.Combine(LibraryHost.OsFolder, "lib");

    private static readonly Lazy<SourceText> Library = new(() =>
    {
        List<Diagnostic> problems = [];
        return SystemBuilder.BuildLibrary(LibFolder, problems) ?? throw new InvalidOperationException(string.Join('\n', problems));
    });

    private static readonly Lazy<string> Index = new(() => SystemBuilder.IndexLibrary(Library.Value.Text));
    private static readonly Lazy<ExecutableFile> AsmProgram = new(() => Build("asm"));
    private static readonly Lazy<ExecutableFile> CcProgram = new(() => Build("cc"));

    public static string LibraryText => Library.Value.Text;

    /// <summary>The sources of a program in os/bin.</summary>
    public static string[] SourcesOf(string name)
    {
        return [.. Directory.GetFiles(Path.Combine(LibraryHost.OsFolder, "bin", name))
            .Where(file => Path.GetExtension(file) is ".c" or ".asm")
            .Order(StringComparer.Ordinal)];
    }

    public static ExecutableFile Build(string name)
    {
        AssemblyOutput output = SystemBuilder.BuildProgram(SourcesOf(name), LibFolder, complete: true);
        return output.Success ? output.Program! : throw new InvalidOperationException(string.Join('\n', output.Diagnostics));
    }

    /// <summary>A machine with the assembler and the library, and with the compiler when wanted.</summary>
    public static NativeMachine Machine(bool compiler = false)
    {
        NativeMachine machine = new();
        machine.Write(Asm, AsmProgram.Value.ToTrytes());
        if (compiler)
        {
            machine.Write(Cc, CcProgram.Value.ToTrytes());
        }
        foreach (string file in Directory.GetFiles(LibFolder))
        {
            machine.Write(@"C:\LIB\" + Path.GetFileName(file).ToUpperInvariant(), File.ReadAllText(file));
        }
        machine.Write(@"C:\LIB\LIBC.ASM", LibraryText);
        machine.Write(@"C:\LIB\LIBC.IDX", Index.Value);
        foreach ((string path, short[] trytes) in SystemBuilder.LibraryReferences(LibraryHost.OsFolder, TernarySim.Toolchain.SharedLibraryBuilder.BuildAll(LibraryHost.OsFolder)))
        {
            machine.Write(path, trytes);
        }
        return machine;
    }

    /// <summary>Lines of the form "file(number): error: text", as (number, isError, text).</summary>
    public static List<(int Line, bool IsError, string Message)> Messages(string output)
    {
        List<(int, bool, string)> messages = [];
        foreach (string line in output.Split('\n'))
        {
            int open = line.IndexOf('(');
            int close = line.IndexOf("): ", StringComparison.Ordinal);
            if (open > 0 && close > open && int.TryParse(line.AsSpan(open + 1, close - open - 1), out int number))
            {
                string rest = line[(close + 3)..];
                bool isError = rest.StartsWith("error: ", StringComparison.Ordinal);
                Assert.True(isError || rest.StartsWith("warning: ", StringComparison.Ordinal), line);
                messages.Add((number, isError, rest[(rest.IndexOf(' ') + 1)..]));
            }
        }
        return messages;
    }
}
