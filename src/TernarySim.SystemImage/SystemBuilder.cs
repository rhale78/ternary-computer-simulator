using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using TernarySim.Storage;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.Formats;

namespace TernarySim.SystemImage;

/// <summary>
/// A ROM and a disk made from the os folder. <see cref="Success"/> is true only when everything was built.
/// <see cref="Bootable"/> is true when the machine can start and reach a prompt, even if some program is missing.
/// </summary>
public sealed record SystemBuildResult(
    bool Success,
    IReadOnlyList<Diagnostic> Diagnostics,
    short[] Rom,
    MemoryDisk Disk,
    SymbolFile KernelSymbols,
    SymbolFile RomSymbols)
{
    public bool Bootable { get; init; }

    /// <summary>Disk paths of the programs that could not be built.</summary>
    public IReadOnlyList<string> FailedPrograms { get; init; } = [];

    /// <summary>The symbols of COMMAND and of the programs in \BIN. They took up a third of drive C, and nothing on the machine reads them.</summary>
    public IReadOnlyList<ProgramNames> Programs { get; init; } = [];

    /// <summary>All errors, one per line; warnings are left out.</summary>
    public string ErrorText => string.Join('\n', Diagnostics.Where(d => d.IsError));
}

/// <summary>Turns the os folder into a ROM and a bootable disk. The table is in docs/spec/04-os.md, "Source tree".</summary>
public static partial class SystemBuilder
{
    public const int RomBase = -1_604_164;
    private const int RomSize = 19_683;
    public const int BootBase = -790_000;
    public const int KernelBase = -729_360;
    private const string VolumeLabel = "TERNDOS";

    public static SystemBuildResult Build(string osFolder)
    {
        string lib = Path.Combine(osFolder, "lib");
        AssemblyOutput? rom = null;
        AssemblyOutput? boot = null;
        AssemblyOutput? kernel = null;
        SourceText? library = null;
        List<Diagnostic> libraryProblems = [];
        ConcurrentDictionary<string, AssemblyOutput> built = new();
        List<ProgramSource> programs = FindPrograms(osFolder);

        List<Action> work =
        [
            () => rom = Guard("bios.asm", () => BuildRom(osFolder)),
            () => boot = Guard("boot.asm", () => BuildBoot(osFolder)),
            () => kernel = Guard("kernel", () => BuildKernel(osFolder)),
            () => library = BuildLibrary(lib, libraryProblems),
        ];
        foreach (ProgramSource program in programs)
        {
            work.Add(() => built[program.Target] = Guard(program.Target, () => BuildProgram(program.Files, lib)));
        }
        Parallel.ForEach(work, action => action());

        MemoryDisk disk = new();
        TfsVolume volume = TfsVolume.Format(disk, VolumeLabel);
        List<Diagnostic> copyProblems = [];
        bool systemFits = TryStore("kernel", copyProblems, () => InstallSystem(volume, boot!, kernel!));
        CopyTree(volume, lib, @"C:\LIB", copyProblems);
        CopyTree(volume, Path.Combine(osFolder, "samples"), @"C:\SAMPLES", copyProblems);
        CopyTree(volume, Path.Combine(osFolder, "alone"), @"C:\BOOT", copyProblems);
        CopyTree(volume, Path.Combine(osFolder, "disk"), @"C:\", copyProblems, keepCase: true);
        if (library is not null)
        {
            TryStore("LIBC.ASM", copyProblems, () => volume.WriteText(@"C:\LIB\LIBC.ASM", library.Text));
            TryStore("LIBC.IDX", copyProblems, () => volume.WriteText(@"C:\LIB\LIBC.IDX", IndexLibrary(library.Text)));
        }
        SharedLibrarySet shared = SharedLibraryBuilder.BuildAll(osFolder);
        copyProblems.AddRange(shared.Diagnostics);
        List<ProgramNames> names = [];
        TryStore("STORE", copyProblems, () => names = InstallStore(volume, shared));
        TryStore("SHARED.IDX", copyProblems, () =>
        {
            foreach ((string path, short[] trytes) in LibraryReferences(osFolder, shared))
            {
                volume.WriteFile(path, trytes);
            }
        });
        List<string> failed = [];
        foreach (ProgramSource program in programs)
        {
            AssemblyOutput output = built[program.Target];
            bool isSample = program.Target.StartsWith(@"C:\SAMPLES\", StringComparison.Ordinal) || program.Target.StartsWith(@"C:\BOOT\", StringComparison.Ordinal);
            if (!output.Success || !TryStore(program.Target, copyProblems, () => InstallProgram(volume, program.Target, output, isSample)))
            {
                failed.Add(program.Target);
            }
            else if (!isSample && output.Symbols is not null)
            {
                names.Add(new ProgramNames(program.Target, SymbolFolder.MarkOf(output.Program!.ToTrytes()), output.Symbols));
            }
        }

        List<Diagnostic> diagnostics = [.. rom!.Diagnostics, .. boot!.Diagnostics, .. kernel!.Diagnostics, .. libraryProblems];
        diagnostics.AddRange(programs.SelectMany(program => built[program.Target].Diagnostics));
        diagnostics.AddRange(copyProblems);
        bool system = rom.Success && boot.Success && kernel.Success && systemFits;
        bool everything = system && failed.Count == 0 && !diagnostics.Any(d => d.IsError);
        return new SystemBuildResult(
            everything,
            [.. diagnostics.Distinct()],
            rom.Program?.Image ?? [],
            disk,
            kernel.Symbols ?? new SymbolFile([], [], []),
            rom.Symbols ?? new SymbolFile([], [], []))
        {
            Bootable = system && volume.Exists(@"C:\COMMAND.EXE"),
            FailedPrograms = failed,
            Programs = names,
        };
    }

    public static AssemblyOutput BuildRom(string osFolder)
    {
        string folder = Path.Combine(osFolder, "bios");
        string first = Path.Combine(folder, "bios.asm");
        // 2026-12-31: first stood in front. The processor starts at the centre of the ROM, and the lower half was empty but for the vectors. Now the C part
        // lies there. What the assembler adds, the library and all constants, comes at the end. A .org that goes back says when the half is full.
        // List<string> files = [first, .. SourcesIn(folder).Where(file => !file.Equals(first, StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal)];
        List<string> files = [.. SourcesIn(folder).Where(file => !file.Equals(first, StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal), first];
        AssemblerOptions options = new() { AbsoluteBase = RomBase, Include = Beside(osFolder) };
        AssemblyOutput output = ProgramBuilder.Build([.. files.Select(file => Read(osFolder, file))], Path.Combine(osFolder, "lib"), options, withRuntime: false);
        int size = (output.Program?.Image.Length ?? 0) + (output.Program?.BssSize ?? 0);
        return size > RomSize || output.Program?.BssSize > 0
            ? output with { Success = false, Diagnostics = [.. output.Diagnostics, new Diagnostic(first, 0, size > RomSize ? $"{size} trytes do not fit into the {RomSize} of the ROM." : "Nobody can write to a ROM: a variable of the file is not possible there.", true)] }
            : output;
    }

    public static AssemblyOutput BuildBoot(string osFolder)
    {
        return AssembleAbsolute(osFolder, Path.Combine(osFolder, "boot", "boot.asm"), BootBase, 729);
    }

    /// <summary>
    /// trap.asm comes first, because the kernel begins with its vector table, and zend.asm last, because it marks the end. library.c stands before it: it only
    /// runs while a program is loaded, and between the others it moved what runs all the time to places in the small instruction cache that drive each other
    /// out (measured on 2027-01-01: a system call took 343 cycles there and 200 here).
    /// </summary>
    public static AssemblyOutput BuildKernel(string osFolder)
    {
        string folder = Path.Combine(osFolder, "kernel");
        List<string> files = [.. SourcesIn(folder)
            .OrderBy(file => Path.GetFileName(file) switch { "trap.asm" => 0, "library.c" => 2, "zend.asm" => 3, _ => 1 })
            .ThenBy(file => file, StringComparer.Ordinal)];
        AssemblerOptions options = new() { AbsoluteBase = KernelBase, Include = Beside(osFolder) };
        return ProgramBuilder.Build([.. files.Select(file => Read(osFolder, file))], Path.Combine(osFolder, "lib"), options, withRuntime: false, faster: true);
    }

    /// <summary>
    /// Built with checks (CC /B): the programs that open files or pages from strangers. All their sources are checked, but of
    /// WIN only Paint; its windows and the other programs in it read nothing foreign. The rest of the system pays nothing.
    /// </summary>
    private static readonly Dictionary<string, string?> CheckedPrograms = new(StringComparer.OrdinalIgnoreCase)
    {
        ["bin/browse"] = null,
        ["bin/web"] = null,
        ["bin/view"] = null,
        ["bin/image"] = null,
        ["bin/ftp"] = null,
        ["bin/win"] = "bin/win/paint.c",
        ["samples/OVERRUN.C"] = null,
    };

    /// <summary>
    /// The programs in C:\BIN use the shared libraries. Not those that are wanted when something is broken: a damaged store must lock nobody out. And not
    /// the samples, which are as CC on the machine makes them.
    /// </summary>
    private static readonly HashSet<string> CompletePrograms = new(StringComparer.OrdinalIgnoreCase) { "chkdsk", "diag", "restart", "store", "undelete" };

    private static bool IsShared(List<SourceText> sources)
    {
        string[] parts = sources.Count > 0 ? sources[0].Path.Replace('\\', '/').Split('/') : [];
        return parts is ["bin", string name, ..] && !CompletePrograms.Contains(Path.GetFileNameWithoutExtension(name));
    }

    private static Func<string, bool>? ChecksFor(string path)
    {
        string folder = Path.GetDirectoryName(path)!.Replace('\\', '/');
        return CheckedPrograms.TryGetValue(folder, out string? only) || CheckedPrograms.TryGetValue(path, out only) ? file => only is null || file == only : null;
    }

    /// <summary>One program from .c and .asm files. An assembly program that brings its own _start gets no C runtime.</summary>
    /// <param name="files">Its sources.</param>
    /// <param name="libFolder">The C library.</param>
    /// <param name="complete">True: without shared libraries, also when it is a program of the system that usually has them.</param>
    public static AssemblyOutput BuildProgram(IReadOnlyList<string> files, string libFolder, bool complete = false)
    {
        string osFolder = Path.GetDirectoryName(Path.GetFullPath(libFolder))!;
        List<SourceText> sources = [.. files.Select(file => Read(osFolder, file))];
        Func<string, bool>? checks = sources.Count > 0 ? ChecksFor(sources[0].Path) : null;
        bool ownStart = sources.All(source => source.Path.EndsWith(".asm", StringComparison.OrdinalIgnoreCase))
            && sources.Any(source => OwnStart().IsMatch(source.Text));
        return ProgramBuilder.Build(sources, libFolder, new AssemblerOptions { Include = Beside(osFolder) }, withRuntime: !ownStart,
            checks: checks,
            // Checks bring a malloc of their own, and a shared library cannot use it.
            shared: !complete && checks is null && !ownStart && IsShared(sources) ? SharedLibraryBuilder.BuildAll(osFolder).Libraries : null,
            // The programs of the system are fast, and the samples are as CC on the machine makes them: the books show their code and count their cycles.
            faster: sources.Exists(source => source.Path.Replace('\\', '/').StartsWith("bin/", StringComparison.Ordinal)));
    }

    /// <summary>Boot sector, kernel sectors and the parameter block that ties them together.</summary>
    public static void InstallSystem(TfsVolume volume, AssemblyOutput boot, AssemblyOutput kernel)
    {
        if (boot.Program is not null && boot.Success)
        {
            volume.InstallBoot(boot.Program.Image);
        }
        if (kernel.Program is not null && kernel.Success)
        {
            volume.InstallKernel(kernel.Program.Image, KernelBase, KernelBase + kernel.Program.EntryOffset);
        }
    }

    /// <summary>Puts the shared libraries into C:\STORE, where the programs in C:\BIN look for them. Returns their names for the debugger.</summary>
    public static List<ProgramNames> InstallStore(TfsVolume volume, SharedLibrarySet libraries)
    {
        List<ProgramNames> names = [];
        foreach (SharedLibrary library in libraries.Libraries)
        {
            string path = $@"C:\STORE\{library.File.Name}\{library.File.Version}\{library.File.Checksum}.LIB";
            short[] trytes = library.File.ToTrytes();
            volume.WriteFile(path, trytes);
            names.Add(new ProgramNames(path, SymbolFolder.MarkOf(trytes), library.Symbols));
        }
        return names;
    }

    /// <summary>
    /// What ASM /SHARED on the machine has to know about the shared libraries, for C:\LIB: the names, what a program says about each library, and the start
    /// code. os/bin/asm/shared.c reads them.
    /// </summary>
    public static IReadOnlyList<(string Path, short[] Trytes)> LibraryReferences(string osFolder, SharedLibrarySet shared)
    {
        if (shared.Libraries.Count == 0)
        {
            return [];
        }
        IEnumerable<(string Name, string Line)> names = shared.Libraries.SelectMany((SharedLibrary library, int i) => library.Reference.Names
            .Select((KeyValuePair<string, LibraryName> name) => (name.Key, $"{name.Key} {(2 * i) + (name.Value.Part == LibraryPart.Own ? 1 : 0)} {name.Value.Offset}\n")));
        List<short> records = [(short)shared.Libraries.Count, 0];
        foreach (SharedLibrary library in shared.Libraries)
        {
            LibraryUse use = new()
            {
                Name = library.File.Name, Version = library.File.Version, Checksum = library.File.Checksum, Digest = library.File.Digest, VariablesSize = library.File.VariablesSize,
            };
            records.AddRange(LibraryFile.RecordOf(use));
            records.AddRange(Enumerable.Range(0, ExecutableFile.MaxLibraries)
                .Select(k => k < shared.Libraries.Count && library.Reference.Needs!.Contains(shared.Libraries[k].File.Name) ? (short)1 : (short)0));
        }
        return
        [
            (@"C:\LIB\SHARED.IDX", TryteText.Encode(string.Concat(names.OrderBy(name => name.Name, StringComparer.Ordinal).Select(name => name.Line)))),
            (@"C:\LIB\SHARED.REF", [.. records]),
            (@"C:\LIB\SHARED.ASM", TryteText.Encode(File.ReadAllText(Path.Combine(osFolder, SharedLibraryBuilder.Folder, "start.asm")).ReplaceLineEndings("\n"))),
        ];
    }

    /// <summary>Writes NAME.EXE and NAME.SYM. A program that failed leaves nothing behind.</summary>
    public static void InstallProgram(TfsVolume volume, string target, AssemblyOutput output, bool withSymbols = true)
    {
        if (!output.Success || output.Program is null)
        {
            return;
        }
        volume.WriteFile(target, output.Program.ToTrytes());
        if (withSymbols && output.Symbols is not null)
        {
            volume.WriteText(Path.ChangeExtension(target, ".SYM"), output.Symbols.ToText());
        }
    }

    private sealed record ProgramSource(string Target, IReadOnlyList<string> Files);

    private static List<ProgramSource> FindPrograms(string osFolder)
    {
        List<ProgramSource> programs = [];
        List<string> command = SourcesIn(Path.Combine(osFolder, "command"));
        if (command.Count > 0)
        {
            programs.Add(new ProgramSource(@"C:\COMMAND.EXE", command));
        }
        string bin = Path.Combine(osFolder, "bin");
        if (Directory.Exists(bin))
        {
            foreach (string folder in Directory.GetDirectories(bin).Order(StringComparer.Ordinal))
            {
                List<string> files = SourcesIn(folder);
                if (files.Count > 0)
                {
                    programs.Add(new ProgramSource($@"C:\BIN\{Path.GetFileName(folder).ToUpperInvariant()}.EXE", files));
                }
            }
        }
        foreach (string file in SourcesIn(Path.Combine(osFolder, "samples")))
        {
            if (File.Exists(Path.ChangeExtension(file, ".TCT")) || File.Exists(Path.ChangeExtension(file, ".tct")))
            {
                continue;                   // functions for the Tercet program of that name: it takes them with `use "NAME.C"`
            }
            programs.Add(new ProgramSource($@"C:\SAMPLES\{Path.GetFileNameWithoutExtension(file).ToUpperInvariant()}.EXE", [file]));
        }
        foreach (string file in SourcesIn(Path.Combine(osFolder, "alone")))
        {
            programs.Add(new ProgramSource($@"C:\BOOT\{Path.GetFileNameWithoutExtension(file).ToUpperInvariant()}.EXE", [file]));
        }
        return programs;
    }

    private static List<string> SourcesIn(string folder)
    {
        return Directory.Exists(folder)
            ? [.. Directory.GetFiles(folder)
                .Where(file => Path.GetExtension(file).ToLowerInvariant() is ".c" or ".asm")
                .Order(StringComparer.Ordinal)]
            : [];
    }

    private static AssemblyOutput AssembleAbsolute(string osFolder, string file, int address, int limit)
    {
        AssemblyOutput output = Assembler.Assemble([Read(osFolder, file)], new AssemblerOptions { AbsoluteBase = address, Include = Beside(osFolder) });
        int size = output.Program?.Image.Length ?? 0;
        return size > limit
            ? output with { Success = false, Diagnostics = [.. output.Diagnostics, new Diagnostic(file, 0, $"{size} trytes do not fit into {limit}.", true)] }
            : output;
    }

    /// <summary>A crash of the toolchain on one program must not take the others with it.</summary>
    private static AssemblyOutput Guard(string name, Func<AssemblyOutput> build)
    {
        try
        {
            return build();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return new AssemblyOutput(false, [new Diagnostic(name, 0, $"The toolchain failed: {e.GetType().Name}: {e.Message} {e.StackTrace}", true)], null, null);
        }
    }

    /// <summary>Sources are named from the os folder on, as in kernel/disk.c, so messages and .SYM files are the same on every computer.</summary>
    private static SourceText Read(string osFolder, string file)
    {
        return new SourceText(Path.GetRelativePath(osFolder, file).Replace('\\', '/'), File.ReadAllText(file));
    }

    /// <summary>Finds an included file in the folder of the file that includes it.</summary>
    private static IncludeLoader Beside(string osFolder)
    {
        return (name, includedFrom) =>
        {
            string file = Path.Combine(osFolder, Path.GetDirectoryName(includedFrom) ?? string.Empty, name);
            return File.Exists(file) ? Read(osFolder, file) : null;
        };
    }

    /// <summary>A name the disk does not allow, or a full disk, is reported like a compiler error; the rest is still built.</summary>
    private static bool TryStore(string name, List<Diagnostic> problems, Action store)
    {
        try
        {
            store();
            return true;
        }
        catch (IOException e)
        {
            problems.Add(new Diagnostic(name, 0, e.Message, true));
            return false;
        }
    }

    private static void CopyTree(TfsVolume volume, string folder, string target, List<Diagnostic> problems, bool keepCase = false)
    {
        if (!Directory.Exists(folder))
        {
            return;
        }
        foreach (string file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string relative = Path.GetRelativePath(folder, file).Replace('/', '\\');
            string path = target.TrimEnd('\\') + "\\" + (keepCase ? relative : relative.ToUpperInvariant());
            TryStore(relative, problems, () => CopyFile(volume, file, path));
        }
    }

    /// <summary>The same rule as drive H: these kinds hold bytes, one to a tryte; everything else is text.</summary>
    private static void CopyFile(TfsVolume volume, string file, string path)
    {
        if (ByteFile.IsFor(file))
        {
            volume.WriteFile(path, Array.ConvertAll(File.ReadAllBytes(file), b => (short)b), File.GetLastWriteTime(file));
        }
        else
        {
            volume.WriteText(path, File.ReadAllText(file).Replace("\r\n", "\n"), File.GetLastWriteTime(file));
        }
    }

    [GeneratedRegex(@"^\s*_start\s*:", RegexOptions.Multiline)]
    private static partial Regex OwnStart();
}
