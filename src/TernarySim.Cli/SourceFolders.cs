using TernarySim.SystemImage;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Formats;

namespace TernarySim.Cli;

/// <summary>Finds the os folder of the repository and the files a source includes.</summary>
internal static class SourceFolders
{
    /// <summary>The folder given, or the first "os" folder with a "lib" in it, looking upwards from here and from the program.</summary>
    public static string FindOs(string? given)
    {
        return FindOsOrNull(given) ?? throw new DirectoryNotFoundException("Cannot find the os folder; start in the repository or name the folder.");
    }

    private static string? FindOsOrNull(string? given)
    {
        if (given is not null)
        {
            return Directory.Exists(given) ? Path.GetFullPath(given) : throw new DirectoryNotFoundException($"There is no folder {given}.");
        }
        foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            for (DirectoryInfo? folder = new(start); folder is not null; folder = folder.Parent)
            {
                string candidate = Path.Combine(folder.FullName, "os");
                if (Directory.Exists(Path.Combine(candidate, "lib")))
                {
                    return candidate;
                }
            }
        }
        return null;
    }

    public static string FindLibrary(string? given)
    {
        if (given is null)
        {
            return Path.Combine(FindOs(null), "lib");
        }
        return Directory.Exists(given) ? Path.GetFullPath(given) : throw new DirectoryNotFoundException($"There is no folder {given}.");
    }

    /// <summary>
    /// The symbols of a program. Those of the system are in a folder beside the disk image and are found by the content of the program:
    /// beside the program itself, where <c>tern build</c> puts them, and in the data folder of the server. For all others there is the .sym file.
    /// </summary>
    /// <returns>Null when there are none.</returns>
    public static SymbolFile? SymbolsOf(string path, ReadOnlySpan<short> program)
    {
        List<string> folders = [Path.GetDirectoryName(Path.GetFullPath(path))!];
        if (FindOsOrNull(null) is string os)
        {
            string root = Path.GetDirectoryName(os)!;
            folders.AddRange([Path.Combine(root, "artifacts", "system"), Path.Combine(root, "data", "system")]);
        }
        foreach (string folder in folders)
        {
            if (SymbolFolder.Find(folder, program) is string text)
            {
                return SymbolFile.Parse(text);
            }
        }
        string beside = Path.ChangeExtension(path, ".sym");
        return File.Exists(beside) ? SymbolFile.Parse(File.ReadAllText(beside)) : null;
    }

    public static SourceText Read(string path)
    {
        return new SourceText(path, File.ReadAllText(path));
    }

    /// <summary>Looks beside the including file first, then in the library.</summary>
    public static IncludeLoader Includes(string libraryFolder)
    {
        return (string name, string? includedFrom) =>
        {
            string beside = Path.GetDirectoryName(includedFrom) is string folder ? Path.Combine(folder, name) : name;
            string inLibrary = Path.Combine(libraryFolder, name);
            return File.Exists(beside) ? Read(beside) : File.Exists(inLibrary) ? Read(inLibrary) : null;
        };
    }

    public static void Print(IEnumerable<Diagnostic> diagnostics, TextWriter errors)
    {
        foreach (Diagnostic diagnostic in diagnostics)
        {
            errors.WriteLine(diagnostic);
        }
    }
}
