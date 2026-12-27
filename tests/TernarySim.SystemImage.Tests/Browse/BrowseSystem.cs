using TernarySim.Storage;
using TernarySim.SystemImage.Tests.Edit;
using TernarySim.SystemImage.Tests.Shell;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;

namespace TernarySim.SystemImage.Tests.Browse;

/// <summary>BROWSE.EXE alone on a disk, and small programs made of parts of it.</summary>
internal static class BrowseSystem
{
    private static readonly string Folder = Path.Combine(LibraryHost.OsFolder, "bin", "browse");
    private static readonly string LibFolder = Path.Combine(LibraryHost.OsFolder, "lib");

    private static readonly Lazy<AssemblyOutput> Browser = new(() => Checked(SystemBuilder.BuildProgram([.. Directory.GetFiles(Folder, "*.c").Order(StringComparer.Ordinal)], LibFolder)));

    public static AssemblyOutput Program => Browser.Value;

    private static AssemblyOutput Checked(AssemblyOutput output)
    {
        Assert.True(output.Success, string.Join('\n', output.Diagnostics));
        return output;
    }

    /// <summary>Starts BROWSE; the files are written first, and the help pages are there.</summary>
    public static EditSystem Start(string arguments, params (string Path, string Text)[] files)
    {
        EditSystem system = EditSystem.Boot((TfsVolume volume) =>
        {
            Install(volume);
            foreach ((string path, string text) in files)
            {
                volume.WriteText(path, text.ReplaceLineEndings("\n"));
            }
        });
        system.Session.Type($"BROWSE {arguments}\n");
        system.Expect("F10 Menu");
        system.Settle();
        return system;
    }

    /// <summary>The program and its pages.</summary>
    public static void Install(TfsVolume volume)
    {
        SystemBuilder.InstallProgram(volume, @"C:\BIN\BROWSE.EXE", Program);
        foreach (string name in new[] { "BROWSE.HTM", "BROWSE.TXT" })
        {
            volume.WriteText($@"C:\HELP\{name}", File.ReadAllText(Path.Combine(LibraryHost.OsFolder, "disk", "HELP", name)).ReplaceLineEndings("\n"));
        }
    }

    /// <summary>A test program with some of the files of BROWSE.</summary>
    public static AssemblyOutput Unit(string source, params string[] files)
    {
        return Unit(source, false, files);
    }

    /// <summary>With index checks and the checked heap, as BROWSE itself is built.</summary>
    public static AssemblyOutput CheckedUnit(string source, params string[] files)
    {
        return Unit(source, true, files);
    }

    private static AssemblyOutput Unit(string source, bool checks, string[] files)
    {
        List<SourceText> sources = [new SourceText(Path.Combine(Folder, "unit_test.c"), source.ReplaceLineEndings("\n"))];
        foreach (string file in files)
        {
            string path = Path.Combine(Folder, file);
            sources.Add(new SourceText(path, File.ReadAllText(path)));
        }
        IncludeLoader beside = (string name, string? includedFrom) =>
        {
            string file = Path.Combine(Folder, name);
            return File.Exists(file) ? new SourceText(file, File.ReadAllText(file)) : null;
        };
        return Checked(ProgramBuilder.Build(sources, LibFolder, new AssemblerOptions { Include = beside }, checks: checks ? _ => true : null));
    }

    /// <summary>Runs it and returns what it has printed.</summary>
    public static string Run(AssemblyOutput program, params (string Path, string Text)[] files)
    {
        return Run(program, 2_000_000_000, files);
    }

    public static string Run(AssemblyOutput program, long maxCycles, params (string Path, string Text)[] files)
    {
        return Run(program, maxCycles, false, files);
    }

    /// <summary>With every block of malloc at the end of its pages. Only for a program with checks.</summary>
    public static string RunStrictly(AssemblyOutput program, long maxCycles)
    {
        return Run(program, maxCycles, true, []);
    }

    private static string Run(AssemblyOutput program, long maxCycles, bool isStrict, (string Path, string Text)[] files)
    {
        EditSystem system = EditSystem.Boot((TfsVolume volume) =>
        {
            SystemBuilder.InstallProgram(volume, @"C:\T\UNIT.EXE", program);
            foreach ((string path, string text) in files)
            {
                volume.WriteText(path, text);
            }
        });
        system.Session.Type((isStrict ? "SET HEAP=STRICT\n" : "") + "C:\\T\\UNIT > C:\\T\\OUT.TXT\nECHO finished\n");
        bool ended = system.Session.RunUntil((HeadlessSession s) => s.KeysWaiting == 0 && s.Screen.Contains("\nfinished"), maxCycles);
        Assert.True(ended, system.Session.Log + system.Screen);
        return system.CheckedVolume().ReadText(@"C:\T\OUT.TXT");
    }

    /// <summary>A text as a C string.</summary>
    public static string C(string text)
    {
        return "\"" + string.Concat(text.Select((char c) => c switch
        {
            '"' => "\\\"",
            '\\' => "\\\\",
            '\n' => "\\n",
            '\r' => "\\r",
            '\t' => "\\t",
            < ' ' or > '~' => $"\\u{{{(int)c:X}}}",
            _ => c.ToString(),
        })) + "\"";
    }
}
