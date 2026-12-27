using System.Runtime.InteropServices;
using System.Security.Cryptography;
using TernarySim.Toolchain.Formats;

namespace TernarySim.SystemImage;

/// <summary>A program of the system whose symbols do not lie on drive C.</summary>
/// <param name="Path">Where the program lies on the disk.</param>
/// <param name="Mark">What tells its content from every other one.</param>
/// <param name="Symbols">Its names and lines.</param>
public sealed record ProgramNames(string Path, string Mark, SymbolFile Symbols);

/// <summary>
/// The folder <c>symbols</c> beside a disk image: the symbols of the programs of the system. They are found by the content of the program
/// and not by its name, so another program with the same name never gets them, and a copy with another name does.
/// </summary>
public static class SymbolFolder
{
    public const string Name = "symbols";

    /// <summary>Files of older systems that are kept, for saved moments in which their programs still run. A system has about 80.</summary>
    private const int MostFiles = 500;

    public static string MarkOf(ReadOnlySpan<short> content)
    {
        return Convert.ToHexStringLower(SHA256.HashData(MemoryMarshal.AsBytes(content)).AsSpan(0, 16));
    }

    /// <param name="folder">The folder with the disk image.</param>
    /// <param name="programs">The programs of the system on it.</param>
    public static void Write(string folder, IEnumerable<ProgramNames> programs)
    {
        string symbols = Path.Combine(folder, Name);
        Directory.CreateDirectory(symbols);
        foreach (ProgramNames program in programs)
        {
            string name = program.Path[(program.Path.LastIndexOf('\\') + 1)..program.Path.LastIndexOf('.')];
            File.WriteAllText(Path.Combine(symbols, $"{name}-{program.Mark}.sym"), program.Symbols.ToText());
        }
        foreach (string old in Directory.GetFiles(symbols, "*.sym").OrderByDescending(File.GetLastWriteTimeUtc).Skip(MostFiles))
        {
            File.Delete(old);
        }
    }

    /// <summary>The symbols of this program as text, or null when it is not one of the system.</summary>
    public static string? Find(string folder, ReadOnlySpan<short> program)
    {
        string symbols = Path.Combine(folder, Name);
        return Directory.Exists(symbols) && Directory.EnumerateFiles(symbols, $"*-{MarkOf(program)}.sym").FirstOrDefault() is string found
            ? File.ReadAllText(found)
            : null;
    }
}
