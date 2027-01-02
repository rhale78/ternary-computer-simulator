using TernarySim.Server.Machine;
using TernarySim.Storage;
using TernarySim.SystemImage;
using TernarySim.Toolchain.Formats;

namespace TernarySim.Server.Tests;

/// <summary>What an update of the system does to the files that already lie on drive C.</summary>
public sealed class SystemUpdateTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("ternarysim-update-").FullName;
    private int _changes;

    private string Os => Path.Combine(_folder, "os");

    private string Data => Path.Combine(_folder, "data");

    private string DiskPath => Path.Combine(Data, "disk.tfs");

    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    /// <summary>A system of these files. Its kernel is another one for each version.</summary>
    private static SystemBuildResult Build(int version, params (string Path, string Text)[] files)
    {
        MemoryDisk disk = new MemoryDisk();
        TfsVolume volume = TfsVolume.Format(disk, "SYSTEM");
        volume.InstallKernel(Enumerable.Repeat((short)version, 2000).ToArray(), SystemBuilder.KernelBase, SystemBuilder.KernelBase);
        volume.WriteText(@"C:\COMMAND.EXE", $"command {version}");
        volume.WriteText(@"C:\AUTOEXEC.BAT", $"auto {version}");
        foreach ((string path, string text) in files)
        {
            volume.WriteText(path, text);
        }
        SymbolFile none = new SymbolFile([], [], []);
        return new SystemBuildResult(true, [], new short[] { (short)version }, disk, none, none) { Bootable = true };
    }

    private InstalledSystem Install(SystemBuildResult system)
    {
        Directory.CreateDirectory(Os);
        // Another length each time, so that the system counts as changed.
        File.WriteAllText(Path.Combine(Os, "a.c"), new string('x', ++_changes));
        return new SystemSetup(Os, Data, (string _) => system).Prepare(out string? _)!;
    }

    private TfsVolume Volume()
    {
        TfsVolume volume = TfsVolume.Open(MemoryDisk.Load(DiskPath));
        Assert.Empty(volume.Check());
        return volume;
    }

    private void Change(Action<TfsVolume> change)
    {
        using DiskFile file = new DiskFile(DiskPath);
        change(TfsVolume.Open(file));
    }

    /// <summary>As a version of TernarySim left it that did not write down which files are its own.</summary>
    private void ForgetRecord()
    {
        File.Delete(Path.Combine(Data, "system", "files.txt"));
    }

    /// <summary>What was chosen on the page of settings in the ROM stands in sector 0, behind the boot code.</summary>
    [Fact]
    public void TheSettingsOfTheRomStay()
    {
        Install(Build(1, (@"C:\BOOT\CLOCK.EXE", "clock 1")));
        using (DiskFile file = new DiskFile(DiskPath))
        {
            short[] sector = new short[729];
            file.ReadSector(0, sector);
            sector[700] = (short)'S';
            sector[701] = (short)'E';
            sector[702] = 2;
            file.WriteSector(0, sector);
        }
        Change((TfsVolume v) => v.WriteText(@"C:\BOOT\MINE.EXE", "mine"));
        InstalledSystem second = Install(Build(2, (@"C:\BOOT\CLOCK.EXE", "clock 2")));
        Assert.Null(second.Problem);
        short[] after = new short[729];
        MemoryDisk.Load(DiskPath).ReadSector(0, after);
        Assert.Equal(new short[] { (short)'S', (short)'E', 2 }, after[700..703]);
        Assert.Equal("clock 2", Volume().ReadText(@"C:\BOOT\CLOCK.EXE"));
        Assert.Equal("mine", Volume().ReadText(@"C:\BOOT\MINE.EXE"));
    }

    [Fact]
    public void AFileThatIsNoLongerPartOfTheSystemGoes()
    {
        Install(Build(1, (@"C:\BIN\QB.EXE", "qb"), (@"C:\HELP\QB.TXT", "help"), (@"C:\LIB\OLD.H", "old"), (@"C:\BIN\TB.EXE", "tb 1")));
        Change((TfsVolume v) => v.WriteText(@"C:\BIN\MINE.EXE", "mine"));
        InstalledSystem second = Install(Build(2, (@"C:\BIN\TB.EXE", "tb 2")));
        Assert.Null(second.Problem);
        TfsVolume after = Volume();
        Assert.All((string[])[@"C:\BIN\QB.EXE", @"C:\HELP\QB.TXT", @"C:\LIB\OLD.H"], (string path) => Assert.False(after.Exists(path), path));
        Assert.Equal("tb 2", after.ReadText(@"C:\BIN\TB.EXE"));
        Assert.Equal("command 2", after.ReadText(@"C:\COMMAND.EXE"));
        Assert.Equal("mine", after.ReadText(@"C:\BIN\MINE.EXE"));
        Assert.Equal("auto 1", after.ReadText(@"C:\AUTOEXEC.BAT"));
    }

    /// <summary>A program that the user has built asks for exactly the version it was built with. So a new one comes beside it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnOldVersionOfASharedLibraryStays(bool hasRecord)
    {
        Install(Build(1, (@"C:\STORE\STDC\1.0.0.LIB", "old"), (@"C:\BIN\A.EXE", "one")));
        if (!hasRecord)
        {
            ForgetRecord();
        }
        Install(Build(2, (@"C:\STORE\STDC\1.1.0.LIB", "new"), (@"C:\BIN\A.EXE", "two")));
        TfsVolume volume = Volume();
        Assert.Equal("old", volume.ReadText(@"C:\STORE\STDC\1.0.0.LIB"));
        Assert.Equal("new", volume.ReadText(@"C:\STORE\STDC\1.1.0.LIB"));
        Assert.Equal("two", volume.ReadText(@"C:\BIN\A.EXE"));
    }

    /// <summary>The name of the file is its checksum, so another content is damage and not the work of the user.</summary>
    [Fact]
    public void ADamagedSharedLibraryIsReplaced()
    {
        (string, string) library = (@"C:\STORE\STDC\1.0.0\5.LIB", "good");
        Install(Build(1, library));
        Change(volume => volume.WriteText(@"C:\STORE\STDC\1.0.0\5.LIB", "bad"));
        Install(Build(2, library));
        Assert.Equal("good", Volume().ReadText(@"C:\STORE\STDC\1.0.0\5.LIB"));
    }

    [Fact]
    public void WhatTheUserHasChangedStaysAndIsNamed()
    {
        Install(Build(1, (@"C:\BIN\QB.EXE", "qb"), (@"C:\SAMPLES\HI.C", "hi 1"), (@"C:\SAMPLES\HO.C", "ho 1")));
        Change((TfsVolume v) =>
        {
            v.WriteText(@"C:\BIN\QB.EXE", "my own qb");
            v.WriteText(@"C:\SAMPLES\HI.C", "my own hi");
            v.WriteText(@"C:\BIN\WEAVE.EXE", "my own weave");
        });
        for (int version = 2; version < 4; version++)
        {
            InstalledSystem next = Install(Build(version, (@"C:\SAMPLES\HI.C", $"hi {version}"), (@"C:\SAMPLES\HO.C", $"ho {version}"), (@"C:\BIN\WEAVE.EXE", $"weave {version}")));
            TfsVolume after = Volume();
            Assert.Equal("my own qb", after.ReadText(@"C:\BIN\QB.EXE"));
            Assert.Equal("my own hi", after.ReadText(@"C:\SAMPLES\HI.C"));
            Assert.Equal("my own weave", after.ReadText(@"C:\BIN\WEAVE.EXE"));
            Assert.Equal($"ho {version}", after.ReadText(@"C:\SAMPLES\HO.C"));
            Assert.Equal(version, next.Rom[0]);
            Assert.Contains(@"C:\SAMPLES\HI.C", next.Problem);
            Assert.Contains(@"C:\BIN\WEAVE.EXE", next.Problem);
            Assert.DoesNotContain("HO.C", next.Problem);
        }
    }

    [Fact]
    public void AShippedFileThatTheUserHasDeletedComesBack()
    {
        Install(Build(1, (@"C:\SAMPLES\HI.C", "hi 1")));
        Change((TfsVolume v) => v.Delete(@"C:\SAMPLES\HI.C"));
        Assert.Null(Install(Build(2, (@"C:\SAMPLES\HI.C", "hi 2"))).Problem);
        Assert.Equal("hi 2", Volume().ReadText(@"C:\SAMPLES\HI.C"));
    }

    /// <summary>The names of a shipped program lay beside it. A user can have a program of the same name with names of its own.</summary>
    [Fact]
    public void WithoutARecordOnlyOldNamesAndQbGo()
    {
        Install(Build(1, (@"C:\BIN\CALC.EXE", "calc 1"), (@"C:\BIN\CALC.SYM", "F 1 lib/crt0.asm\nF 2 bin/calc/calc.c\nS 0 main\n"),
            (@"C:\BIN\QB.EXE", "qb"), (@"C:\BIN\QB.SYM", "F 1 lib/crt0.asm\nF 2 bin/qb/main.c\n"), (@"C:\LIB\OLD.H", "old"), (@"C:\SAMPLES\HI.SYM", "F 1 samples/hi.c\n"),
            (@"C:\BIN\TOP.EXE", "top 1"), (@"C:\BIN\TOP.SYM", "F 1 lib/crt0.asm\nF 2 bin/top/top.c\n")));
        ForgetRecord();
        Change((TfsVolume v) =>
        {
            v.WriteText(@"C:\BIN\TOP.EXE", "my own top");
            v.WriteText(@"C:\BIN\TOP.SYM", "F 1 C:\\LIB\\CRT0.ASM\nF 2 C:\\T\\TOP.C\n");
            v.WriteText(@"C:\BIN\MINE.EXE", "mine");
            v.WriteText(@"C:\BIN\MINE.SYM", "F 1 C:\\LIB\\CRT0.ASM\nF 2 C:\\T\\MINE.C\n");
            v.WriteText(@"C:\HELP\QB.TXT", "my notes about QB");
        });
        InstalledSystem second = Install(Build(2, (@"C:\BIN\CALC.EXE", "calc 2"), (@"C:\BIN\TOP.EXE", "top 2")));
        TfsVolume after = Volume();
        Assert.All((string[])[@"C:\BIN\CALC.SYM", @"C:\BIN\QB.EXE", @"C:\BIN\QB.SYM"], (string path) => Assert.False(after.Exists(path), path));
        Assert.All((string[])[@"C:\BIN\MINE.SYM", @"C:\BIN\TOP.SYM", @"C:\LIB\OLD.H", @"C:\SAMPLES\HI.SYM", @"C:\HELP\QB.TXT"], (string path) => Assert.True(after.Exists(path), path));
        Assert.Equal("calc 2", after.ReadText(@"C:\BIN\CALC.EXE"));
        Assert.Equal("my own top", after.ReadText(@"C:\BIN\TOP.EXE"));
        Assert.Contains(@"C:\BIN\TOP.EXE", second.Problem);
    }

    /// <summary>The user's QB.EXE beside the names of the old one: nobody knows what it is, so it stays.</summary>
    [Fact]
    public void WithoutARecordAQbThatWasReplacedStays()
    {
        Install(Build(1, (@"C:\BIN\QB.EXE", "qb"), (@"C:\BIN\QB.SYM", "F 1 lib/crt0.asm\nF 2 bin/qb/main.c\n")));
        ForgetRecord();
        Change((TfsVolume v) => v.WriteFile(@"C:\BIN\QB.EXE", new short[50], DateTime.Now.AddDays(1)));
        Install(Build(2));
        Assert.True(Volume().Exists(@"C:\BIN\QB.EXE"));
    }

    /// <summary>The record belongs to a certain disk. On another one, an old version of a file must not pass for a change of the user.</summary>
    [Fact]
    public void AnOlderDiskIsBroughtUpToDate()
    {
        Install(Build(1, (@"C:\BIN\CALC.EXE", "calc 1")));
        byte[] old = File.ReadAllBytes(DiskPath);
        Install(Build(2, (@"C:\BIN\CALC.EXE", "calc 2")));
        File.WriteAllBytes(DiskPath, old);
        Assert.Null(Install(Build(3, (@"C:\BIN\CALC.EXE", "calc 3"))).Problem);
        Assert.Equal("calc 3", Volume().ReadText(@"C:\BIN\CALC.EXE"));

        SystemSetup.BuildAgainUnless(Data, "another system");
        Assert.False(File.Exists(Path.Combine(Data, "system", "files.txt")));
    }

    /// <summary>The disk was already new when the computer went off, and the record was not.</summary>
    [Fact]
    public void AnUpdateThatWasCutShortIsNoChangeOfTheUser()
    {
        Install(Build(1, (@"C:\BIN\CALC.EXE", "calc 1")));
        Install(Build(1, (@"C:\BIN\CALC.EXE", "calc 2")));
        byte[] disk = File.ReadAllBytes(DiskPath);
        string rom = Path.Combine(Data, "system", "rom.bin");
        File.Delete(rom);
        Directory.CreateDirectory(rom);                        // the first file that is written after the disk
        Assert.ThrowsAny<Exception>(() => Install(Build(1, (@"C:\BIN\CALC.EXE", "calc 3"))));
        Assert.NotEqual(disk, File.ReadAllBytes(DiskPath));
        Directory.Delete(rom);
        TryteFile.Write(rom, [1]);
        Assert.Null(Install(Build(1, (@"C:\BIN\CALC.EXE", "calc 4"))).Problem);
        Assert.Equal("calc 4", Volume().ReadText(@"C:\BIN\CALC.EXE"));
    }

    /// <summary>A program with a mistake in its source is missing in the new system, but it is not gone for good.</summary>
    [Fact]
    public void AProgramThatCouldNotBeBuiltKeepsItsOldVersion()
    {
        Install(Build(1, (@"C:\BIN\CALC.EXE", "calc 1")));
        Install(Build(2) with { Success = false, FailedPrograms = [@"C:\BIN\CALC.EXE"] });
        Assert.Equal("calc 1", Volume().ReadText(@"C:\BIN\CALC.EXE"));
        Assert.Null(Install(Build(3, (@"C:\BIN\CALC.EXE", "calc 3"))).Problem);
        Assert.Equal("calc 3", Volume().ReadText(@"C:\BIN\CALC.EXE"));
    }

    [Fact]
    public void WhatGoesMakesRoomForWhatComes()
    {
        Install(Build(1, (@"C:\BIN\QB.EXE", new string('q', 50 * 729))));
        Change((TfsVolume v) => v.WriteFile(@"C:\BIG.DAT", new short[v.FreeSectors * 729], DateTime.Now));
        Assert.Null(Install(Build(2, (@"C:\BIN\TB.EXE", new string('t', 45 * 729)))).Problem);
        Assert.False(Volume().Exists(@"C:\BIN\QB.EXE"));
    }

    [Fact]
    public void AFullDiskKeepsTheOldSystemAndTheUserIsToldHowMuchIsMissing()
    {
        Install(Build(1, (@"C:\BIN\QB.EXE", "qb"), (@"C:\BIN\TB.EXE", "tb 1")));
        Change((TfsVolume v) => v.WriteFile(@"C:\BIG.DAT", new short[(v.FreeSectors - 10) * 729], DateTime.Now));
        byte[] before = File.ReadAllBytes(DiskPath);
        SystemBuildResult large = Build(2, (@"C:\BIN\TB.EXE", new string('t', 100 * 729)));
        InstalledSystem same = Install(large);
        Assert.Equal(before, File.ReadAllBytes(DiskPath));
        Assert.Equal(1, same.Rom[0]);
        Assert.Contains("The disk is full", same.Problem);
        Assert.Contains("65,000 trytes", same.Problem);          // 99 sectors more for TB, 10 free and 1 of QB
        Assert.Contains("unchanged", same.Problem);

        Change((TfsVolume v) => v.Delete(@"C:\BIG.DAT"));
        InstalledSystem second = Install(large);
        Assert.Null(second.Problem);
        Assert.False(Volume().Exists(@"C:\BIN\QB.EXE"));
    }
}
