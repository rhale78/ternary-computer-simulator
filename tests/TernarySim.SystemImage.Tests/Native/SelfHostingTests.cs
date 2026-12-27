using TernarySim.SystemImage.Tests.Shell;
using Xunit;

namespace TernarySim.SystemImage.Tests.Native;

/// <summary>The tools translate their own sources, and what comes out works like the original.</summary>
public class SelfHostingTests
{
    /// <summary>Puts the sources of a program into C:\NAME and compiles them there.</summary>
    private static string Rebuild(NativeMachine machine, string name)
    {
        string folder = $@"C:\{name.ToUpperInvariant()}\";
        List<string> sources = [];
        foreach (string file in Directory.GetFiles(Path.Combine(LibraryHost.OsFolder, "bin", name), "*.?").Order(StringComparer.Ordinal))
        {
            string path = folder + Path.GetFileName(file).ToUpperInvariant();
            machine.Write(path, File.ReadAllText(file));
            if (path.EndsWith(".C", StringComparison.Ordinal))
            {
                sources.Add(path);
            }
        }
        string result = $@"C:\NEW\{name.ToUpperInvariant()}.EXE";
        NativeRun run = machine.Run(NativeTools.Cc, [.. sources, "-o", result]);
        Assert.True(run.ExitCode == 0, run.Output);
        Assert.Empty(NativeTools.Messages(run.Output));
        return result;
    }

    [Fact]
    public void The_assembler_built_by_the_compiler_writes_the_same_program()
    {
        NativeMachine machine = NativeTools.Machine(true);
        string assembler = Rebuild(machine, "asm");
        machine.Write("P.C", File.ReadAllText(Path.Combine(LibraryHost.OsFolder, "bin", "find", "find.c")));
        Assert.Equal(0, machine.Run(NativeTools.Cc, "P.C", "-S").ExitCode);
        Assert.Equal(0, machine.Run(NativeTools.Asm, "P.ASM", "-o", "OLD.EXE").ExitCode);
        Assert.Equal(0, machine.Run(assembler, "P.ASM", "-o", "NEW.EXE").ExitCode);
        Assert.Equal(machine.Read("OLD.EXE"), machine.Read("NEW.EXE"));
        Assert.Equal(machine.ReadText("OLD.SYM"), machine.ReadText("NEW.SYM"));
    }

    [Fact]
    public void The_compiler_built_by_itself_writes_the_same_assembly()
    {
        NativeMachine machine = NativeTools.Machine(true);
        string compiler = Rebuild(machine, "cc");
        foreach (string file in (string[])["VALUE", "PREP", "DECLARE"])
        {
            Assert.Equal(0, machine.Run(NativeTools.Cc, $@"C:\CC\{file}.C", "-S", "-o", "OLD.ASM").ExitCode);
            Assert.Equal(0, machine.Run(compiler, $@"C:\CC\{file}.C", "-S", "-o", "NEW.ASM").ExitCode);
            Assert.Equal(machine.ReadText("OLD.ASM"), machine.ReadText("NEW.ASM"));
        }
    }
}
