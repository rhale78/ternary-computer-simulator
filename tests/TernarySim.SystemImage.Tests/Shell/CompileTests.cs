using TernarySim.Toolchain;
using TernarySim.Toolchain.C;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>Every C file of the library, the shell and its tools compiles without errors or warnings.</summary>
public sealed class CompileTests
{
    private static readonly string[] Tools = ["more", "find", "sort", "tree", "mem", "ps", "chkdsk", "fc", "debug", "dump", "calc"];

    public static IEnumerable<object[]> Files()
    {
        string os = LibraryHost.OsFolder;
        IEnumerable<string> folders = Tools.Select(tool => Path.Combine(os, "bin", tool))
            .Prepend(Path.Combine(os, "command"))
            .Prepend(Path.Combine(os, "lib"));
        return folders.SelectMany(folder => Directory.GetFiles(folder, "*.c")).Select(file => new object[] { Path.GetRelativePath(os, file) });
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void Compiles(string file)
    {
        string path = Path.Combine(LibraryHost.OsFolder, file);
        CompilerOutput output = TernCompiler.Compile(new SourceText(path, File.ReadAllText(path)), new CompilerOptions { Include = Load });
        Assert.True(output.Success && output.Diagnostics.Count == 0, string.Join('\n', output.Diagnostics));
    }

    private static SourceText? Load(string name, string? includedFrom)
    {
        string[] places = [Path.GetDirectoryName(includedFrom) ?? "", Path.Combine(LibraryHost.OsFolder, "lib")];
        string? found = places.Select(place => Path.Combine(place, name)).FirstOrDefault(File.Exists);
        return found is null ? null : new SourceText(found, File.ReadAllText(found));
    }
}
