using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.C;
using TernarySim.Toolchain.Formats;

namespace TernarySim.Toolchain;

/// <summary>A shared library that is ready for the store: the file, its names for building programs, and its symbols for the debugger.</summary>
public sealed record SharedLibrary(LibraryFile File, LibraryReference Reference, SymbolFile Symbols);

/// <param name="Libraries">Each one stands behind those that it needs. Empty when something is wrong.</param>
public sealed record SharedLibrarySet(IReadOnlyList<SharedLibrary> Libraries, IReadOnlyList<Diagnostic> Diagnostics);

/// <summary>
/// Makes the shared libraries of docs/spec/14-shared-libraries.md from the sources in <c>lib</c>. A plan in <c>store</c>, one text file for each library,
/// says what belongs into it: <c>name</c>, <c>version</c>, <c>uses</c> for other libraries and <c>file</c> for the sources.
/// </summary>
public static partial class SharedLibraryBuilder
{
    public const string Folder = "store";

    /// <summary>Defined while a shared library is compiled.</summary>
    private const string Mark = "__SHARED__";

    private const string OwnLoad = "__load_own";
    private const string OwnAddress = "__address_of_own";

    /// <summary>One line stays one line, so the debugger shows the right ones.</summary>
    private const string OwnMacro = $"        .macro {OwnLoad} r, base, distance\n        LD    \\r, [\\base]\n        LD    \\r, [\\r+\\distance]\n        .endm\n"
        + $"        .macro {OwnAddress} r, base, distance\n        LD    \\r, [\\base]\n        ADD   \\r, \\distance\n        .endm\n";

    private static readonly ConcurrentDictionary<string, (string Stamp, SharedLibrarySet Set)> Known = new();
    private static readonly Lock Building = new();

    private sealed class Plan(string path)
    {
        public string Path { get; } = path;

        public string Name { get; set; } = "";

        public string Version { get; set; } = "";

        public List<string> Uses { get; } = [];

        public List<string> Files { get; } = [];

        public bool HasTables { get; set; }
    }

    /// <param name="osFolder">The folder that has <c>lib</c> and <c>store</c> in it. Without a store there are no libraries.</param>
    public static SharedLibrarySet BuildAll(string osFolder)
    {
        string store = Path.Combine(osFolder, Folder);
        string lib = Path.Combine(osFolder, "lib");
        if (!Directory.Exists(store))
        {
            return new SharedLibrarySet([], []);
        }
        string[] files = [.. Directory.GetFiles(store).Concat(Directory.Exists(lib) ? Directory.GetFiles(lib) : []).Order(StringComparer.Ordinal)];
        string stamp = string.Join('|', files.Select(file => $"{file}:{File.GetLastWriteTimeUtc(file).Ticks}:{new FileInfo(file).Length}"));
        string key = Path.GetFullPath(osFolder);
        if (Known.TryGetValue(key, out (string Stamp, SharedLibrarySet Set) known) && known.Stamp == stamp)
        {
            return known.Set;
        }
        // The programs of a system are built at the same time, and each of them asks.
        lock (Building)
        {
            return Known.TryGetValue(key, out known) && known.Stamp == stamp ? known.Set : Build(store, lib, key, stamp);
        }
    }

    private static SharedLibrarySet Build(string store, string lib, string key, string stamp)
    {
        List<Diagnostic> problems = [];
        List<Plan> plans = [.. Directory.GetFiles(store, "*.txt").Order(StringComparer.Ordinal).Select(path => Read(path, problems))];
        CheckTogether(plans, problems);
        List<SharedLibrary> built = [];
        foreach (Plan plan in InOrder(plans, problems))
        {
            if (problems.Count == 0 && Build(plan, lib, built, problems) is { } library)
            {
                built.Add(library);
            }
        }
        SharedLibrarySet set = new(problems.Count == 0 ? built : [], problems);
        Known[key] = (stamp, set);
        return set;
    }

    /// <summary>What can only be seen with all plans side by side.</summary>
    private static void CheckTogether(List<Plan> plans, List<Diagnostic> problems)
    {
        if (plans.Count > ExecutableFile.MaxLibraries)
        {
            problems.Add(new Diagnostic(Folder, 0, $"there are {plans.Count} plans, and the header of a program has room for nine libraries", true));
        }
        List<Plan> alone = plans.FindAll(plan => plan.Uses.Count == 0);
        if (alone.Count > 1)
        {
            // The first library is the C library for everybody: nobody may replace its functions, and the start code is in it.
            problems.Add(new Diagnostic(alone[0].Path, 0, $"only the C library stands on its own. Of {string.Join(", ", alone.Select(plan => plan.Name))} the others need a line uses", true));
        }
        Dictionary<string, string> owners = new(StringComparer.OrdinalIgnoreCase);
        foreach (Plan plan in plans)
        {
            foreach (string file in plan.Files)
            {
                if (!owners.TryAdd(file, plan.Name))
                {
                    problems.Add(new Diagnostic(plan.Path, 0, $"{file} is in {owners[file]} already", true));
                }
            }
        }
    }

    private static Plan Read(string path, List<Diagnostic> problems)
    {
        Plan plan = new(Folder + "/" + Path.GetFileName(path));
        string[] lines = File.ReadAllLines(path);
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Split(';')[0].Trim();
            if (line.Length == 0)
            {
                continue;
            }
            if (line == "tables")
            {
                plan.HasTables = true;
                continue;
            }
            string[] words = line.Split(' ', 2, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            switch (words.Length == 2 ? words[0] : "")
            {
                case "name":
                    plan.Name = words[1];
                    break;
                case "version" when VersionNumber().IsMatch(words[1]):
                    plan.Version = words[1];
                    break;
                case "uses":
                    plan.Uses.Add(words[1]);
                    break;
                // Only files of lib itself: the stamp looks at no others, and a plan shall not reach anywhere else.
                case "file" when Path.GetFileName(words[1]) == words[1]:
                    plan.Files.Add(words[1]);
                    break;
                default:
                    problems.Add(new Diagnostic(plan.Path, i + 1, $"'{line}' is not right here. A plan has the lines name, version (three numbers, such as 1.0.12), uses, tables and file (a file in the folder lib).", true));
                    break;
            }
        }
        if (plan.Name.Length == 0 || plan.Version.Length == 0 || plan.Files.Count == 0)
        {
            problems.Add(new Diagnostic(plan.Path, 0, "a plan needs a name, a version and at least one file", true));
        }
        return plan;
    }

    /// <summary>Each library behind those that it uses.</summary>
    private static List<Plan> InOrder(List<Plan> plans, List<Diagnostic> problems)
    {
        List<Plan> result = [];
        List<Plan> left = [.. plans];
        while (left.Count > 0)
        {
            Plan? next = left.Find(plan => plan.Uses.TrueForAll(name => result.Exists(other => other.Name == name)));
            if (next is null)
            {
                Plan stuck = left[0];
                string missing = stuck.Uses.Find(name => !result.Exists(other => other.Name == name))!;
                problems.Add(new Diagnostic(stuck.Path, 0, plans.Exists(plan => plan.Name == missing)
                    ? $"{stuck.Name} and {missing} use each other"
                    : $"there is no plan for the library {missing}", true));
                break;
            }
            if (result.Exists(other => other.Name == next.Name))
            {
                problems.Add(new Diagnostic(next.Path, 0, $"there is a second plan for {next.Name}", true));
            }
            result.Add(next);
            left.Remove(next);
        }
        return result;
    }

    [GeneratedRegex(@"^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$")]
    private static partial Regex VersionNumber();

    /// <summary>
    /// Assembly files do not know of base words. Of what they do with variables, LD r, [name] and MOV r, name can be made right without them: the register
    /// that gets the result carries the base word first. (The second one changes the flags, which MOV does not.) For everything else the assembler says
    /// where it is.
    /// </summary>
    private static SourceText WithBase(SourceText source, Dictionary<string, string> libraryOf)
    {
        return source with
        {
            Text = UseOfName().Replace(source.Text, match => libraryOf.TryGetValue(match.Groups["name"].Value, out string? library)
                ? $"{(match.Groups["load"].Success ? OwnLoad : OwnAddress)} {match.Groups["register"].Value}, {SharedNames.Base(library)}, {match.Groups["name"].Value}-{SharedNames.Variables(library)}{match.Groups["more"].Value}"
                : match.Value),
        };
    }

    [GeneratedRegex(@"(?:(?<load>\bLD)|\bMOV)[ \t]+(?<register>[A-EXY]|FP)[ \t]*,[ \t]*(?(load)\[)(?<name>[A-Za-z_]\w*)(?<more>[+-]\d+)?(?(load)\]|(?=[ \t]*(?:;|\r?$)))", RegexOptions.Multiline)]
    private static partial Regex UseOfName();

    private static SharedLibrary? Build(Plan plan, string lib, List<SharedLibrary> built, List<Diagnostic> problems)
    {
        List<LibraryReference> others = [.. built.Select(library => library.Reference).Where(reference => plan.Uses.Contains(reference.Name))];
        Dictionary<string, string> variables = [];
        foreach (LibraryReference other in others)
        {
            foreach ((string name, LibraryName place) in other.Names)
            {
                if (place.Part == LibraryPart.Own)
                {
                    variables[name] = other.Name;
                }
            }
        }
        IncludeLoader include = ProgramBuilder.LibraryIncludes(lib);
        ProgramBuilder.Part?[] parts = new ProgramBuilder.Part?[plan.Files.Count];
        IReadOnlyList<Diagnostic>[] messages = new IReadOnlyList<Diagnostic>[plan.Files.Count];
        Parallel.For(0, parts.Length, i =>
        {
            string path = Path.Combine(lib, plan.Files[i]);
            messages[i] = [];
            if (!File.Exists(path))
            {
                messages[i] = [new Diagnostic(plan.Path, 0, $"there is no file lib/{plan.Files[i]}", true)];
                return;
            }
            SourceText source = new("lib/" + plan.Files[i], File.ReadAllText(path));
            (parts[i], messages[i]) = ProgramBuilder.ReadLibraryFile(source, include, new ProgramBuilder.SharedOptions(plan.Name, variables, new Dictionary<string, string> { [Mark] = "1" }));
        });
        problems.AddRange(messages.SelectMany(items => items).Where(item => item.IsError));
        if (problems.Count > 0)
        {
            return null;
        }
        SourceText[] tables = plan.HasTables ? [new SourceText("store/tables.asm", LibraryTables.Source())] : [];
        foreach (string name in parts.SelectMany(part => part!.Variables))
        {
            variables[name] = plan.Name;
        }
        AssemblyOutput output = Assembler.Assemble(
            [new SourceText(plan.Name, OwnMacro + SharedNames.Source(plan.Name)), .. tables, .. parts.Select((part, i) => plan.Files[i].EndsWith(".asm", StringComparison.OrdinalIgnoreCase) ? WithBase(part!.Assembly, variables) : part!.Assembly), new SourceText(plan.Name, SharedNames.EndSource(plan.Name))],
            new AssemblerOptions { Include = include, IsLibrary = true, DropUnused = false, Libraries = others });
        problems.AddRange(output.Diagnostics.Where(item => item.IsError));
        if (!output.Success)
        {
            return null;
        }
        LibraryFile file = LibraryFile.From(plan.Name, plan.Version, output.Program!);
        try
        {
            file.ToTrytes();
        }
        catch (InvalidDataException error)
        {
            problems.Add(new Diagnostic(plan.Path, 0, error.Message, true));
            return null;
        }
        Dictionary<string, LibraryName> names = [];
        foreach (string name in parts.SelectMany(part => part!.Public).Concat(plan.HasTables ? LibraryTables.Tables().Select(table => table.Name) : []).Append(SharedNames.Base(plan.Name)).Append(SharedNames.Variables(plan.Name)))
        {
            if (output.Symbols!.Find(name) is int offset)
            {
                // A variable of size 0 at the very beginning would look like the end of the code, but there is no such thing in C.
                bool isShared = offset < file.Shared.Length;
                names[name] = new LibraryName(isShared ? LibraryPart.Shared : LibraryPart.Own, isShared ? offset : offset - file.Shared.Length);
            }
        }
        return new SharedLibrary(file, new LibraryReference(plan.Name, plan.Version, file.Checksum, file.VariablesSize, names, file.Digest, [.. file.Libraries.Select(use => use.Name)]), output.Symbols!);
    }
}
