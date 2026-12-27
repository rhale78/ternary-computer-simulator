using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using TernarySim.SystemImage.Tests.Native;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Formats;

namespace TernarySim.SystemImage.Tests.Tercet;

/// <summary>A program from one of the .txt files beside this one, and what it has to print.</summary>
public sealed record TercetCase(string Name, string Source, string Expected)
{
    public override string ToString()
    {
        return Name;
    }
}

/// <summary>TCT.EXE with TERCET, CC and ASM on the fast test machine. Built once per test run.</summary>
internal static class TercetTools
{
    public const string Tct = @"C:\BIN\TCT.EXE";

    private static readonly Lazy<ExecutableFile> Program = new(() => NativeTools.Build("tct"));
    private static readonly Lazy<ExecutableFile> Translator = new(() => NativeTools.Build("tercet"));

    public static NativeMachine Machine()
    {
        NativeMachine machine = NativeTools.Machine(compiler: true);
        machine.Write(Tct, Program.Value.ToTrytes());
        machine.Write(@"C:\BIN\TERCET.EXE", Translator.Value.ToTrytes());
        return machine;
    }

    private static readonly Lazy<(string Heap, string Library, string Index)> Restless = new(() =>
    {
        string heap = File.ReadAllText(Path.Combine(NativeTools.LibFolder, "tercet_heap.c")).ReplaceLineEndings("\n");
        heap = Change(heap, "int t_new(int size, int scan, int line)\n{\n    int kind;\n    int p;\n", "$&    t_collect();\n");
        heap = Change(heap, "                    \\*\\(char \\*\\)cell = 0;\n", "                    for (int i = 3; i < size; i++) {\n                        ((char *)cell)[i] = 4444;\n                    }\n$&", pattern: true);
        DirectoryInfo folder = Directory.CreateTempSubdirectory("tercet");
        try
        {
            foreach (string file in Directory.GetFiles(NativeTools.LibFolder))
            {
                File.Copy(file, Path.Combine(folder.FullName, Path.GetFileName(file)));
            }
            File.WriteAllText(Path.Combine(folder.FullName, "tercet_heap.c"), heap);
            List<Diagnostic> problems = [];
            SourceText library = SystemBuilder.BuildLibrary(folder.FullName, problems) ?? throw new InvalidOperationException(string.Join('\n', problems));
            return (heap, library.Text, SystemBuilder.IndexLibrary(library.Text));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    });

    private static string Change(string text, string what, string to, bool pattern = false)
    {
        string changed = Regex.Replace(text, pattern ? what : Regex.Escape(what), to);
        return changed != text ? changed : throw new InvalidOperationException("tercet_heap.c does not have this any more: " + what);
    }

    /// <summary>The same machine with a collector that runs at every allocation and spoils what it takes back.</summary>
    public static NativeMachine RestlessMachine()
    {
        NativeMachine machine = Machine();
        machine.Write(@"C:\LIB\TERCET_HEAP.C", Restless.Value.Heap);
        machine.Write(@"C:\LIB\LIBC.ASM", Restless.Value.Library);
        machine.Write(@"C:\LIB\LIBC.IDX", Restless.Value.Index);
        return machine;
    }

    /// <summary>Reads name.txt: "#### name" begins a program, "----" its output.</summary>
    public static List<TercetCase> Cases(string file, [CallerFilePath] string here = "")
    {
        string text = File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, file + ".txt")).ReplaceLineEndings("\n");
        List<TercetCase> cases = [];
        foreach (string part in text.Split("\n#### ").Skip(1))
        {
            int line = part.IndexOf('\n');
            int middle = part.IndexOf("\n----\n", StringComparison.Ordinal);
            cases.Add(new TercetCase(part[..line].Trim(), part[(line + 1)..(middle + 1)], part[(middle + 6)..].TrimEnd('\n')));
        }
        return cases;
    }

    /// <summary>The program is A.TCT; a line "~~~~ NAME.TCT" begins a file beside it.</summary>
    public static void WriteSources(NativeMachine machine, string source)
    {
        string[] parts = source.Split("\n~~~~ ");
        machine.Write(@"C:\T\A.TCT", parts[0]);
        foreach (string part in parts.Skip(1))
        {
            int line = part.IndexOf('\n');
            machine.Write(@"C:\T\" + part[..line], part[(line + 1)..]);
        }
    }

    /// <summary>What the compiler says, and when that was no error, what the program prints.</summary>
    public static string Run(string source, long maxCycles = 3_000_000_000, bool restless = false)
    {
        NativeMachine machine = restless ? RestlessMachine() : Machine();
        machine.MaxCycles = maxCycles;
        WriteSources(machine, source);
        NativeRun run = machine.Run(Tct, "A.TCT");
        if (run.ExitCode == 0)
        {
            string warnings = string.Concat(run.Output.Split('\n').Where(line => line.Contains(": warning: ")).Select(line => line + "\n"));
            run = machine.Run(@"C:\T\A.EXE");
            return (warnings + run.Output + (run.ExitCode != 0 ? $"[exit {run.ExitCode}]" : "")).TrimEnd('\n');
        }
        return run.Output.TrimEnd('\n');
    }
}
