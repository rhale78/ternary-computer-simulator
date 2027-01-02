using TernarySim.SystemImage.Tests.Shell;
using TernarySim.Toolchain;
using Xunit;

namespace TernarySim.SystemImage.Tests.Native;

/// <summary>C:\LIB\LIBC.IDX says where each function of LIBC.ASM is, so that ASM.EXE reads only what a program needs.</summary>
public class LibraryIndexTests
{
    [Fact]
    public void EveryLabelOfABlockLeadsToTheWholeBlock()
    {
        const string library = "; comment\n.func two\ntwo:\n.x: RET\nalso: RET\n.endfunc\n.func b\n  B: RET\n.endfunc\n";
        string index = SystemBuilder.IndexLibrary(library);

        string[] lines = index.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(["B", "also", "two"], lines.Select(line => line.Split(' ')[0]));
        Assert.Equal(".func b\n  B: RET\n.endfunc\n", Cut(library, lines[0]));
        Assert.Equal(".func two\ntwo:\n.x: RET\nalso: RET\n.endfunc\n", Cut(library, lines[1]));
        Assert.Equal(Cut(library, lines[1]), Cut(library, lines[2]));
    }

    [Fact]
    public void TheRealLibraryIsCompletelyCovered()
    {
        List<Diagnostic> problems = [];
        SourceText library = SystemBuilder.BuildLibrary(Path.Combine(LibraryHost.OsFolder, "lib"), problems)!;
        string[] lines = SystemBuilder.IndexLibrary(library.Text).Split('\n', StringSplitOptions.RemoveEmptyEntries);

        Assert.Contains(lines, line => line.StartsWith("printf ", StringComparison.Ordinal));
        Assert.Equal(lines.Order(StringComparer.Ordinal), lines);
        Assert.All(lines, line => Assert.Contains($"\n{line.Split(' ')[0]}:", Cut(library.Text, line)));
        Assert.All(lines, line => Assert.EndsWith(".endfunc\n", Cut(library.Text, line)));
    }

    /// <summary>The disk leaves CR out of a text. With one file from Windows in the library every place behind it was wrong.</summary>
    [Fact]
    public void LineEndsFromWindowsMoveNothing()
    {
        string folder = Directory.CreateTempSubdirectory("library").FullName;
        try
        {
            foreach (string path in Directory.GetFiles(Path.Combine(LibraryHost.OsFolder, "lib")))
            {
                File.Copy(path, Path.Combine(folder, Path.GetFileName(path)));
            }
            string sum = Path.Combine(folder, "netcheck.asm");
            File.WriteAllText(sum, File.ReadAllText(sum).ReplaceLineEndings("\r\n"));
            Assert.DoesNotContain('\r', SystemBuilder.BuildLibrary(folder, [])!.Text);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    private static string Cut(string library, string line)
    {
        string[] parts = line.Split(' ');
        return library.Substring(int.Parse(parts[1]), int.Parse(parts[2]));
    }
}
