using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.C;

namespace TernarySim.Toolchain;

/// <summary>
/// Makes one program out of C and assembly sources. There is no linker: everything is assembled together, with the
/// library files that are needed, and the assembler leaves out the functions nobody uses.
/// </summary>
public static partial class ProgramBuilder
{
    private const string StartFile = "crt0.asm";

    /// <summary>For programs with shared libraries: main is in the program and the code that calls it is not, so this passes its address on.</summary>
    private const string SharedStartFile = "start.asm";

    /// <summary>A piece of assembly with the names it defines and the names it mentions.</summary>
    internal sealed record Part(SourceText Assembly, HashSet<string> Public, HashSet<string> Private, HashSet<string> Mentioned)
    {
        /// <summary>In a shared library: what every program has for itself.</summary>
        public IReadOnlyList<string> Variables { get; init; } = [];
    }

    private sealed record Library(string Stamp, IReadOnlyList<Part> Parts, IReadOnlyList<Diagnostic> Diagnostics);

    private static readonly ConcurrentDictionary<string, Library> Libraries = new();

    /// <summary>What is different when a library file becomes a part of a shared library: see <see cref="CompilerOptions.Library"/>.</summary>
    internal sealed record SharedOptions(string Library, IReadOnlyDictionary<string, string> VariablesOfOthers, IReadOnlyDictionary<string, string> Defines);

    /// <summary>.c and .asm sources in, one program out. libFolder holds crt0.asm, the headers and the library sources.</summary>
    /// <param name="withRuntime">False for the kernel and the ROM: no crt0.asm and no library files, only the headers.</param>
    /// <param name="optimize">False compiles the given C sources to plain code that follows them line by line.</param>
    /// <param name="faster">-O2 for the given C sources, see <see cref="CompilerOptions.Faster"/>. The library always has it.</param>
    /// <param name="checks">Which C sources get index checks (CC /B), by path; null for none. With any, the library and malloc check, too.</param>
    /// <param name="onlyLibrary">True for sources from elsewhere, such as a web page: see <see cref="LibraryIncludes"/>.</param>
    /// <param name="shared">Shared libraries (docs/spec/14-shared-libraries.md), the C library first. What they have does not come into the program. None: a complete program.</param>
    public static AssemblyOutput Build(
        IReadOnlyList<SourceText> sources,
        string libFolder,
        AssemblerOptions? options = null,
        bool withRuntime = true,
        bool optimize = true,
        bool onlyLibrary = false,
        Func<string, bool>? checks = null,
        bool faster = false,
        IReadOnlyList<SharedLibrary>? shared = null)
    {
        shared ??= [];
        IncludeLoader include = onlyLibrary ? LibraryIncludes(libFolder) : Loader(libFolder, options?.Include);
        Library library = withRuntime ? LoadLibrary(libFolder, checks is not null) : new Library("", [], []);
        List<Diagnostic> diagnostics = [.. library.Diagnostics.Where(item => item.IsError)];

        HashSet<string> taken = [];
        foreach (Part part in library.Parts)
        {
            taken.UnionWith(part.Public);
            taken.UnionWith(part.Private);
        }
        (List<Part> parts, List<Diagnostic> messages, int boundsOff) = CompileAll(sources, include, taken, optimize, faster, checks, options?.Stop ?? default);
        diagnostics.AddRange(messages);
        if (diagnostics.Exists(item => item.IsError))
        {
            return new AssemblyOutput(false, diagnostics, null, null);
        }

        List<SourceText> assembly = [.. parts.Select(part => part.Assembly)];
        if (withRuntime)
        {
            string startPath = shared.Count == 0 ? Path.Combine(libFolder, StartFile) : Path.Combine(libFolder, "..", SharedLibraryBuilder.Folder, SharedStartFile);
            if (!File.Exists(startPath))
            {
                diagnostics.Add(new Diagnostic(startPath, 0, $"the start code {Path.GetFileName(startPath)} is missing", true));
                return new AssemblyOutput(false, diagnostics, null, null);
            }
            Part start = ReadAssembly(new SourceText(shared.Count == 0 ? "lib/" + StartFile : SharedLibraryBuilder.Folder + "/" + SharedStartFile, File.ReadAllText(startPath)));
            assembly.Insert(0, start.Assembly);
            parts.Add(start);
            (List<SourceText> needed, HashSet<string> defined) = NeededParts(library, parts, shared);
            assembly.AddRange(needed);
            // Whoever writes a malloc of his own wants everybody to use it. The library would go on with its own, and only the program would call the new one.
            // Names of the other libraries are not that well known: a function with the same name has nothing to do with theirs, and the program uses its own.
            foreach (SharedLibrary one in shared.Take(1))
            {
                foreach (string twice in one.Reference.Names.Keys.Where(defined.Contains).Order(StringComparer.Ordinal))
                {
                    string from = sources.Count > 0 ? sources[0].Path : "";
                    diagnostics.Add(new Diagnostic(from, 0, $"'{twice}' is in the program and in the shared library {one.File.Name}. A shared library cannot use a function of the program in place of its own: build this program without shared libraries.", true));
                }
            }
            if (diagnostics.Exists(item => item.IsError))
            {
                return new AssemblyOutput(false, diagnostics, null, null);
            }
        }

        AssemblerOptions wanted = options ?? new AssemblerOptions();
        AssemblyOutput output = Assembler.Assemble(assembly, new AssemblerOptions
        {
            AbsoluteBase = wanted.AbsoluteBase,
            DropUnused = wanted.DropUnused,
            EntrySymbol = wanted.EntrySymbol,
            StackSize = wanted.StackSize,
            Include = include,
            Libraries = [.. shared.Select(one => one.Reference)],
            Stop = wanted.Stop,
        });
        return output with { Diagnostics = [.. diagnostics, .. output.Diagnostics], BoundsOff = boundsOff };
    }

    /// <summary>The whole C library as one assembly file, for the compiler inside TernDOS (LIBC.ASM). crt0.asm is not part of it.</summary>
    public static CompilerOutput CompileLibrary(string libFolder)
    {
        Library library = LoadLibrary(libFolder, false);
        string text = string.Join('\n', library.Parts.Select(part => part.Assembly.Text));
        return new CompilerOutput(!library.Diagnostics.Any(item => item.IsError), library.Diagnostics, text)
        {
            PublicSymbols = library.Parts.SelectMany(part => part.Public).ToList(),
            StaticSymbols = library.Parts.SelectMany(part => part.Private).ToList(),
        };
    }

    /// <summary>
    /// Finds only the files directly in the library folder, by their plain names. A path in an #include leads nowhere,
    /// so a source cannot show what else is on this computer or make it call another one.
    /// </summary>
    public static IncludeLoader LibraryIncludes(string libFolder)
    {
        Dictionary<string, string> files = new(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(libFolder))
        {
            foreach (string path in Directory.GetFiles(libFolder))
            {
                files[Path.GetFileName(path)] = path;
            }
        }
        ConcurrentDictionary<string, string> texts = new();
        return (name, _) => files.TryGetValue(name, out string? path)
            ? new SourceText("lib/" + Path.GetFileName(path), texts.GetOrAdd(path, File.ReadAllText))
            : null;
    }

    // ---- compiling ----

    private static (List<Part> Parts, List<Diagnostic> Messages, int BoundsOff) CompileAll(
        IReadOnlyList<SourceText> sources, IncludeLoader include, HashSet<string> taken, bool optimize, bool faster, Func<string, bool>? checks, CancellationToken stop)
    {
        string[] unitNames = UnitNames(sources);
        CompilerOutput?[] outputs = new CompilerOutput?[sources.Count];
        Part?[] parts = new Part?[sources.Count];

        void Compile(int i, IReadOnlySet<string> names)
        {
            outputs[i] = TernCompiler.Compile(sources[i], new CompilerOptions
            {
                Include = include,
                TakenNames = names,
                UnitName = unitNames[i],
                Optimize = optimize,
                Faster = faster,
                // Not for the library: nobody steps through it, and its records would only make every program longer to load.
                Debug = true,
                Bounds = checks is not null && checks(sources[i].Path),
                CheckedProgram = checks is not null,
                StructPrefix = i == 0 ? "" : $"{i + 1}.",
                Stop = stop,
            });
            parts[i] = PartOf(sources[i].Path, outputs[i]!, false);
        }

        Parallel.For(0, sources.Count, new ParallelOptions { CancellationToken = stop }, i =>
        {
            if (IsC(sources[i].Path))
            {
                Compile(i, taken);
            }
            else
            {
                parts[i] = ReadAssembly(sources[i]);
            }
        });

        // A static name that another file uses too gets a new name. This is rare, so it costs a second compilation.
        HashSet<string> known = [.. taken];
        foreach (Part? part in parts)
        {
            known.UnionWith(part!.Public);
        }
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i]!.Private.Any(known.Contains))
            {
                Compile(i, known);
            }
            known.UnionWith(parts[i]!.Private);
        }
        List<Diagnostic> messages = [.. outputs.Where(output => output is not null).SelectMany(output => output!.Diagnostics).Distinct()];
        return ([.. parts.Select(part => part!)], messages, outputs.Sum(output => output?.BoundsOff ?? 0));
    }

    private static bool IsC(string path)
    {
        return path.EndsWith(".c", StringComparison.OrdinalIgnoreCase);
    }

    private static string[] UnitNames(IReadOnlyList<SourceText> sources)
    {
        HashSet<string> used = [];
        string[] names = new string[sources.Count];
        for (int i = 0; i < names.Length; i++)
        {
            string plain = NotInNames().Replace(Path.GetFileNameWithoutExtension(sources[i].Path), "_");
            string name = plain;
            for (int number = 2; !used.Add(name); number++)
            {
                name = plain + number;
            }
            names[i] = name;
        }
        return names;
    }

    private static Part PartOf(string path, CompilerOutput output, bool isLibrary)
    {
        return new Part(
            new SourceText(Path.ChangeExtension(path, ".asm"), output.Assembly),
            // asm(".equ malloc, other;"): the program brings its own, and the library one is left out.
            [.. output.PublicSymbols, .. isLibrary ? [] : ConstantLine().Matches(output.Assembly).Select(match => match.Groups[1].Value)],
            [.. output.StaticSymbols],
            [.. output.ExternalSymbols, .. output.MentionedInAssembly]);
    }

    private static Part ReadAssembly(SourceText source, bool isLibrary = false)
    {
        HashSet<string> labels = [];
        foreach (Match match in LabelLine().Matches(source.Text))
        {
            labels.Add(match.Groups[1].Value);
        }
        if (!isLibrary)
        {
            labels.UnionWith(ConstantLine().Matches(source.Text).Select(match => match.Groups[1].Value));
        }
        HashSet<string> words = [];
        foreach (Match match in Word().Matches(source.Text))
        {
            words.Add(match.Value);
        }
        words.ExceptWith(labels);
        return new Part(source, labels, [], words);
    }

    // ---- library ----

    /// <param name="folder">Where its sources are.</param>
    /// <param name="checks">With index checks, for a program that has them.</param>
    private static Library LoadLibrary(string folder, bool checks)
    {
        string[] files = Directory.Exists(folder)
            ? [.. Directory.GetFiles(folder).Where(file => Path.GetExtension(file).ToLowerInvariant() is ".c" or ".h" or ".asm").Order(StringComparer.OrdinalIgnoreCase)]
            : [];
        string stamp = string.Join('|', files.Select(file => $"{Path.GetFileName(file)}:{File.GetLastWriteTimeUtc(file).Ticks}:{new FileInfo(file).Length}"));
        string key = Path.GetFullPath(folder) + (checks ? "|checks" : "");
        if (Libraries.TryGetValue(key, out Library? known) && known.Stamp == stamp)
        {
            return known;
        }
        string[] sources = [.. files.Where(file => Path.GetExtension(file).ToLowerInvariant() is ".c" or ".asm" && !Path.GetFileName(file).Equals(StartFile, StringComparison.OrdinalIgnoreCase))];
        IncludeLoader include = Loader(folder, null);
        Part[] parts = new Part[sources.Length];
        IReadOnlyList<Diagnostic>[] messages = new IReadOnlyList<Diagnostic>[sources.Length];
        Parallel.For(0, sources.Length, i =>
        {
            SourceText source = new("lib/" + Path.GetFileName(sources[i]), File.ReadAllText(sources[i]));
            (parts[i], messages[i]) = ReadLibraryFile(source, include, null, checks);
        });
        Library library = new(stamp, parts, [.. messages.SelectMany(item => item)]);
        Libraries[key] = library;
        return library;
    }

    /// <summary>One file of the library as assembly.</summary>
    internal static (Part Part, IReadOnlyList<Diagnostic> Messages) ReadLibraryFile(SourceText source, IncludeLoader include, SharedOptions? shared, bool checks = false)
    {
        if (!IsC(source.Path))
        {
            // The start code stays with the program.
            return (ReadAssembly(shared is null ? source : source with { Text = RemoveBlock(source.Text, "_start") }, true), []);
        }
        CompilerOutput output = TernCompiler.Compile(source, new CompilerOptions
        {
            Include = include,
            Faster = true,
            Bounds = checks,
            // Private names of the library always get the file name added, so they never meet those of a program.
            DecorateStatics = true,
            UnitName = "lib_" + NotInNames().Replace(Path.GetFileNameWithoutExtension(source.Path), "_"),
            Library = shared?.Library,
            VariablesOfOthers = shared?.VariablesOfOthers ?? new Dictionary<string, string>(),
            Defines = shared?.Defines ?? new Dictionary<string, string>(),
        });
        return (PartOf(source.Path, output, true) with { Variables = output.Variables }, output.Diagnostics);
    }

    /// <summary>The library files that define something still missing, followed until nothing more is, and the names that the program defines with them.</summary>
    private static (List<SourceText> Texts, HashSet<string> Defined) NeededParts(Library library, List<Part> parts, IReadOnlyList<SharedLibrary> shared)
    {
        HashSet<string> defined = [];
        Queue<string> missing = new();
        foreach (Part part in parts)
        {
            defined.UnionWith(part.Public);
        }
        foreach (Part part in parts)
        {
            foreach (string name in part.Mentioned)
            {
                missing.Enqueue(name);
            }
        }
        Dictionary<string, Part> home = [];
        foreach (Part part in library.Parts)
        {
            foreach (string name in part.Public)
            {
                home.TryAdd(name, part);
            }
        }
        List<SourceText> result = [];
        HashSet<Part> added = [];
        while (missing.TryDequeue(out string? name))
        {
            if (defined.Contains(name) || shared.Any(one => one.Reference.Names.ContainsKey(name)) || !home.TryGetValue(name, out Part? part) || !added.Add(part))
            {
                continue;
            }
            // A program may bring its own version of a library function; then the library one is left out.
            SourceText text = part.Assembly;
            foreach (string twice in part.Public.Where(defined.Contains))
            {
                text = text with { Text = RemoveBlock(text.Text, twice) };
            }
            result.Add(text);
            defined.UnionWith(part.Public);
            foreach (string next in part.Mentioned)
            {
                missing.Enqueue(next);
            }
        }
        return (result, defined);
    }

    private static string RemoveBlock(string text, string name)
    {
        Match start = Regex.Match(text, $@"^[ \t]*\.func[ \t]+{Regex.Escape(name)}[ \t]*\r?$", RegexOptions.Multiline);
        if (!start.Success)
        {
            return text;
        }
        const string EndMark = ".endfunc";
        int end = text.IndexOf(EndMark, start.Index, StringComparison.Ordinal);
        return end < 0 ? text : text.Remove(start.Index, end + EndMark.Length - start.Index);
    }

    /// <summary>Looks beside the including file first, then in the library folder, then asks the caller.</summary>
    private static IncludeLoader Loader(string libFolder, IncludeLoader? fallback)
    {
        ConcurrentDictionary<string, string> texts = new();
        return (name, includedFrom) =>
        {
            string? folder = includedFrom is null ? null : Path.GetDirectoryName(includedFrom);
            if (folder is not null && !includedFrom!.StartsWith("lib/", StringComparison.Ordinal))
            {
                string beside = Path.Combine(folder, name);
                if (File.Exists(beside))
                {
                    return new SourceText(beside.Replace('\\', '/'), texts.GetOrAdd(beside, File.ReadAllText));
                }
                if (fallback?.Invoke(name, includedFrom) is { } given)
                {
                    return given;
                }
            }
            string inLibrary = Path.Combine(libFolder, name);
            if (File.Exists(inLibrary))
            {
                return new SourceText("lib/" + name.Replace('\\', '/'), texts.GetOrAdd(inLibrary, File.ReadAllText));
            }
            return fallback?.Invoke(name, includedFrom);
        };
    }

    [GeneratedRegex(@"[^A-Za-z0-9_]")]
    private static partial Regex NotInNames();

    [GeneratedRegex(@"^([A-Za-z_][A-Za-z0-9_]*)\s*:", RegexOptions.Multiline)]
    private static partial Regex LabelLine();

    [GeneratedRegex(@"^[ \t]*\.equ[ \t]+([A-Za-z_][A-Za-z0-9_]*)", RegexOptions.Multiline)]
    private static partial Regex ConstantLine();

    [GeneratedRegex(@"(?<![.\w])[A-Za-z_][A-Za-z0-9_]*")]
    private static partial Regex Word();
}
