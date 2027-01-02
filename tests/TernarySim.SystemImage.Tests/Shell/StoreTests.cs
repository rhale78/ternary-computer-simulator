using TernarySim.Storage;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.Formats;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>The command STORE and what happens when a program needs a library that is not there: docs/spec/14-shared-libraries.md.</summary>
public sealed class StoreTests
{
    private static SharedLibrary Stdc => SharedLibraryBuilder.BuildAll(LibraryHost.OsFolder).Libraries.Single(one => one.File.Name == "STDC");

    internal static string PathOf(SharedLibrary library, string store = @"C:\STORE")
    {
        return $@"{store}\{library.File.Name}\{library.File.Version}\{library.File.Checksum}.LIB";
    }

    internal static short[] Hello(SharedLibrary? library = null)
    {
        AssemblyOutput built = ProgramBuilder.Build([new SourceText("hello.c", "#include <stdio.h>\nint main() { puts(\"good day\"); return 0; }")],
            Path.Combine(LibraryHost.OsFolder, "lib"), shared: [library ?? Stdc]);
        Assert.True(built.Success, string.Join('\n', built.Diagnostics));
        return built.Program!.ToTrytes();
    }

    /// <summary>The C library with another version number: for the store it is another library.</summary>
    internal static SharedLibrary Version(string version, string name = "STDC")
    {
        SharedLibrary real = Stdc;
        LibraryFile file = new()
        {
            Name = name, Version = version, Shared = real.File.Shared, Values = real.File.Values, ZeroSize = real.File.ZeroSize,
            Relocations = real.File.Relocations, SharedAddresses = real.File.SharedAddresses, OwnAddresses = real.File.OwnAddresses, Libraries = real.File.Libraries,
        };
        return new SharedLibrary(file, real.Reference with { Name = name, Version = version, Checksum = file.Checksum, Digest = file.Digest }, real.Symbols);
    }

    [Fact]
    public void The_list_shows_versions_and_who_uses_them()
    {
        SharedLibrary other = Version("0.9.1");
        ShellSystem shell = ShellSystem.Boot(volume =>
        {
            volume.WriteFile(PathOf(other), other.File.ToTrytes());
            volume.WriteFile(@"C:\T\OLD.EXE", Hello(other));
        });
        string list = shell.Run("store");
        Assert.Matches(@"STDC 0\.9\.1 +\d+  1(\n|$)", list);
        Assert.Matches(@"STDC 1\.0\.0 +\d+  [5-9]\d", list);
    }

    [Fact]
    public void Clean_removes_only_what_nobody_uses()
    {
        ShellSystem shell = ShellSystem.Boot(volume => volume.WriteFile(PathOf(Version("0.9.1")), Version("0.9.1").File.ToTrytes()));
        Assert.Contains("STDC 0.9.1 is gone", shell.Run("store clean /y"), StringComparison.Ordinal);
        Assert.DoesNotContain("0.9.1", shell.Run("store"), StringComparison.Ordinal);
        Assert.Contains("Every library in the store is in use", shell.Run("store clean /y"), StringComparison.Ordinal);
        Assert.Contains("1.0.0", shell.Run("store"), StringComparison.Ordinal);
        shell.CheckedVolume();
    }

    /// <summary>A program for others brings its library along, and the first start puts it into the store.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_library_beside_the_program_is_found_by_itself(bool inFolders)
    {
        SharedLibrary next = Version("2.0.0");
        ShellSystem shell = ShellSystem.Boot(volume =>
        {
            volume.WriteFile(@"C:\T\HELLO.EXE", Hello(next));
            volume.WriteFile(inFolders ? PathOf(next, @"C:\T") : @"C:\T\STDC.LIB", next.File.ToTrytes());
        });
        string first = shell.Run(@"c:\t\hello");
        Assert.Contains("STDC 2.0.0 is in the store now", first, StringComparison.Ordinal);
        Assert.Contains("good day", first, StringComparison.Ordinal);
        Assert.Equal("good day", shell.Run(@"c:\t\hello").Trim());
        shell.CheckedVolume();
    }

    [Fact]
    public void What_is_nowhere_is_named()
    {
        ShellSystem shell = ShellSystem.Boot(volume => volume.WriteFile(@"C:\T\HELLO.EXE", Hello(Version("2.0.0"))));
        string answer = shell.Run(@"c:\t\hello");
        Assert.Contains("HELLO.EXE needs the shared library STDC 2.0.0, and it is nowhere to be found", answer, StringComparison.Ordinal);
        Assert.Contains("A shared library is missing", answer, StringComparison.Ordinal);
    }

    /// <summary>The store has never heard of this name, and a store that is gone altogether is made again.</summary>
    [Theory]
    [InlineData("")]
    [InlineData(@"c:\store\stdc\1.0.0")]
    public void A_library_with_a_new_name_gets_its_folders(string removed)
    {
        SharedLibrary fresh = Version("1.0.0", "FRESH");
        ShellSystem shell = ShellSystem.Boot(volume =>
        {
            volume.WriteFile(@"C:\T\HELLO.EXE", Hello(fresh));
            volume.WriteFile(@"C:\T\FRESH.LIB", fresh.File.ToTrytes());
        });
        if (removed.Length > 0)
        {
            shell.Run("del " + PathOf(Stdc));
            shell.Run("rd " + removed);
            shell.Run(@"rd c:\store\stdc");
            shell.Run(@"rd c:\store");
        }
        Assert.Contains("good day", shell.Run(@"c:\t\hello"), StringComparison.Ordinal);
        Assert.Equal(fresh.File.ToTrytes(), shell.CheckedVolume().ReadFile(PathOf(fresh)));
    }

    /// <summary>One wrong tryte in the store: the kernel does not run it, and the good one beside the program takes its place.</summary>
    [Fact]
    public void A_damaged_library_in_the_store_is_repaired()
    {
        SharedLibrary next = Version("2.0.0");
        short[] damaged = next.File.ToTrytes();
        damaged[4000]++;
        ShellSystem shell = ShellSystem.Boot(volume =>
        {
            volume.WriteFile(PathOf(next), damaged);
            volume.WriteFile(@"C:\T\HELLO.EXE", Hello(next));
            volume.WriteFile(@"C:\T\STDC.LIB", next.File.ToTrytes());
        });
        Assert.Contains("good day", shell.Run(@"c:\t\hello"), StringComparison.Ordinal);
        Assert.Equal(next.File.ToTrytes(), shell.CheckedVolume().ReadFile(PathOf(next)));
    }

    /// <summary>Whoever cannot see all programs does not know what is in use.</summary>
    [Fact]
    public void Clean_removes_nothing_when_a_program_cannot_be_read()
    {
        ShellSystem shell = ShellSystem.Boot(volume =>
        {
            volume.WriteFile(PathOf(Version("0.9.1")), Version("0.9.1").File.ToTrytes());
            volume.WriteFile(@"C:\T\HALF.EXE", Hello()[..60]);
        });
        string answer = shell.Run("store clean /y");
        Assert.Contains("HALF.EXE", answer, StringComparison.Ordinal);
        Assert.Contains("nothing is removed", answer, StringComparison.Ordinal);
        Assert.Contains("0.9.1", shell.Run("store"), StringComparison.Ordinal);
    }

    /// <summary>The path of the library would be longer than any path may be.</summary>
    [Fact]
    public void A_program_in_a_very_deep_folder()
    {
        string folder = @"C:\T" + string.Concat(Enumerable.Repeat(@"\ABCDEFGHIJKLMN", 9));
        ShellSystem shell = ShellSystem.Boot(volume => volume.WriteFile(folder + @"\H.EXE", Hello(Version("2.0.0"))));
        string answer = shell.Run(folder + @"\h");
        Assert.DoesNotContain("was stopped", answer, StringComparison.Ordinal);
        Assert.Contains("nowhere to be found", answer, StringComparison.Ordinal);
    }

    /// <summary>What lies beside the program has the right name, but it is not the library that the program was built with.</summary>
    [Fact]
    public void Another_library_with_the_same_version_is_not_taken()
    {
        short[] damaged = Version("2.0.0").File.ToTrytes();
        damaged[5000]++;
        ShellSystem shell = ShellSystem.Boot(volume =>
        {
            volume.WriteFile(@"C:\T\HELLO.EXE", Hello(Version("2.0.0")));
            volume.WriteFile(@"C:\T\STDC.LIB", damaged);
        });
        Assert.Contains("nowhere to be found", shell.Run(@"c:\t\hello"), StringComparison.Ordinal);
        Assert.Contains("no shared library, or it is damaged", shell.Run(@"store add c:\t\stdc.lib"), StringComparison.Ordinal);
    }

    /// <summary>
    /// Somebody has changed the library and then another word, so that the checksum is right again. That is easy with 18 trits. The program knows
    /// half a SHA-256 of the real one.
    /// </summary>
    [Fact]
    public void A_forged_library_with_the_right_checksum_is_not_taken()
    {
        SharedLibrary real = Version("2.0.0");
        // The checksum is a sum: a change of one tryte by 1 moves it by a power of 31, and the difference can be put right with the next trytes.
        short[] file = real.File.ToTrytes();
        short[] forged = [.. file];
        int room = Enumerable.Range(LibraryFile.HeaderSize + 1000, 3000).First(i => file[i] is > -9000 and < 9000 && file[i + 1] is > -9000 and < 9000);
        forged[room] += 1;
        forged[room + 1] -= 31;
        Assert.Equal(real.File.Checksum, LibraryFile.Parse(forged).Checksum);
        ShellSystem shell = ShellSystem.Boot(volume =>
        {
            volume.WriteFile(@"C:\T\HELLO.EXE", Hello(real));
            volume.WriteFile(@"C:\T\STDC.LIB", forged);
        });
        string answer = shell.Run(@"c:\t\hello");
        Assert.Contains("nowhere to be found", answer, StringComparison.Ordinal);
        Assert.DoesNotContain("good day", answer, StringComparison.Ordinal);
    }

    /// <summary>The system must not lock itself out: the shell and STORE have everything in them.</summary>
    [Fact]
    public void A_lost_store_is_repaired_with_STORE()
    {
        SharedLibrary stdc = Stdc;
        ShellSystem shell = ShellSystem.Boot(volume => volume.WriteFile(@"C:\T\SAVED.LIB", stdc.File.ToTrytes()));
        shell.Run("del " + PathOf(stdc));
        Assert.Contains("missing", shell.Run("calc 1+1"), StringComparison.Ordinal);
        Assert.DoesNotContain("STDC 1.0.0", shell.Run("store"), StringComparison.Ordinal);
        Assert.Contains("STDC 1.0.0 is in the store now", shell.Run(@"store add c:\t\saved.lib"), StringComparison.Ordinal);
        Assert.StartsWith("decimal  2", shell.Run("calc 1+1").Trim(), StringComparison.Ordinal);
        foreach (SharedLibrary library in SharedLibraryBuilder.BuildAll(LibraryHost.OsFolder).Libraries)
        {
            shell.Run("del " + PathOf(library));
        }
        Assert.Contains("There are no shared libraries", shell.Run("store"), StringComparison.Ordinal);
        shell.CheckedVolume();
    }

    [Fact]
    public void Drive_H_has_a_store_too()
    {
        string folder = Directory.CreateTempSubdirectory("ternstore").FullName;
        try
        {
            SharedLibrary next = Version("2.0.0");
            string path = Path.Combine(folder, "STORE", "STDC", "2.0.0", next.File.Checksum + ".LIB");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            TryteFile.Write(path, next.File.ToTrytes());
            ShellSystem shell = ShellSystem.Boot(new HostFolder(folder), volume => volume.WriteFile(@"C:\T\HELLO.EXE", Hello(next)));
            Assert.Contains("good day", shell.Run(@"c:\t\hello"), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Theory]
    [InlineData("store from 93.184.215.14", "not a computer of this network")]
    [InlineData("store from", "No other computer is asked")]
    [InlineData("store get command", "COMMAND.EXE needs no shared library")]
    [InlineData("store get nothing", "File not found")]
    [InlineData("store foo", "Try HELP STORE")]
    public void Answers(string command, string expected)
    {
        Assert.Contains(expected, ShellSystem.Boot().Run(command), StringComparison.Ordinal);
    }
}
