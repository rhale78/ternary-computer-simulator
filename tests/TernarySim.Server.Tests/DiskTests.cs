using System.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using TernarySim.Server.Machine;
using TernarySim.Storage;
using TernarySim.SystemImage;
using TernarySim.Toolchain.Formats;

namespace TernarySim.Server.Tests;

public sealed class DiskTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("ternarysim-disk-").FullName;

    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    [Fact]
    public void WritesReachTheImageFile()
    {
        string path = Path.Combine(_folder, "disk.tfs");
        DiskFile.Create(path, new MemoryDisk());
        short[] sector = Enumerable.Range(0, 729).Select((int i) => (short)(i - 364)).ToArray();
        short[] back = new short[729];
        using (BufferedDisk disk = new BufferedDisk(path, NullLogger.Instance))
        {
            disk.WriteSector(17, sector);
            disk.ReadSector(17, back);
            Assert.Equal(sector, back);
        }
        MemoryDisk.Load(path).ReadSector(17, back);
        Assert.Equal(sector, back);
    }

    [WindowsFact]
    public void WhatCouldNotBeSavedIsTriedAgain()
    {
        string path = Path.Combine(_folder, "disk.tfs");
        DiskFile.Create(path, new MemoryDisk());
        using ManualResetEventSlim failed = new ManualResetEventSlim();
        short[] one = Enumerable.Repeat((short)1, 729).ToArray();
        short[] two = Enumerable.Repeat((short)2, 729).ToArray();
        using (BufferedDisk disk = new BufferedDisk(path, NullLogger.Instance))
        {
            disk.Failed += (string _) => failed.Set();
            using (FileStream other = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                other.Lock(0, other.Length);
                disk.WriteSector(5, one);
                Assert.True(failed.Wait(TimeSpan.FromSeconds(10)), "The other program should have been in the way.");
                other.Unlock(0, other.Length);
            }
            disk.WriteSector(9, two);
        }
        MemoryDisk saved = MemoryDisk.Load(path);
        short[] back = new short[729];
        saved.ReadSector(9, back);
        Assert.Equal(two, back);
        saved.ReadSector(5, back);
        Assert.Equal(one, back);
    }

    /// <summary>The machine may not write anything more for hours.</summary>
    [WindowsFact]
    public void WhatCouldNotBeSavedIsTriedAgainWithoutAnotherWrite()
    {
        string path = Path.Combine(_folder, "disk.tfs");
        DiskFile.Create(path, new MemoryDisk());
        int failures = 0;
        short[] one = Enumerable.Repeat((short)1, 729).ToArray();
        using BufferedDisk disk = new BufferedDisk(path, NullLogger.Instance);
        disk.Failed += (string _) => Interlocked.Increment(ref failures);
        using (FileStream other = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            other.Lock(0, other.Length);
            disk.WriteSector(5, one);
            // Long enough for a second try that fails as well.
            Thread.Sleep(3500);
            other.Unlock(0, other.Length);
        }
        Assert.Equal(1, failures);
        short[] back = new short[729];
        Stopwatch watch = Stopwatch.StartNew();
        while (back[0] != 1 && watch.Elapsed < TimeSpan.FromSeconds(10))
        {
            Thread.Sleep(50);
            using DiskFile file = new DiskFile(path, true);
            file.ReadSector(5, back);
        }
        Assert.Equal(one, back);
    }

    /// <summary>One bad place on the real disk must not keep everything else in memory.</summary>
    [WindowsFact]
    public void ASectorThatCannotBeSavedDoesNotHoldUpTheOthers()
    {
        string path = Path.Combine(_folder, "disk.tfs");
        DiskFile.Create(path, new MemoryDisk());
        short[] one = Enumerable.Repeat((short)1, 729).ToArray();
        short[] back = new short[729];
        int saved = 0;
        using BufferedDisk disk = new BufferedDisk(path, NullLogger.Instance);
        using FileStream other = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        const int SectorBytes = 729 * 2;
        other.Lock(5 * SectorBytes, SectorBytes);
        for (int sector = 5; sector < 15; sector++)
        {
            disk.WriteSector(sector, one);
        }
        Stopwatch watch = Stopwatch.StartNew();
        using DiskFile file = new DiskFile(path, true);
        while (saved < 9 && watch.Elapsed < TimeSpan.FromSeconds(7))
        {
            Thread.Sleep(50);
            saved = 0;
            for (int sector = 6; sector < 15; sector++)
            {
                file.ReadSector(sector, back);
                saved += back[0];
            }
        }
        other.Unlock(5 * SectorBytes, SectorBytes);
        Assert.Equal(9, saved);
    }

    [Fact]
    public void ADamagedDiskIsKeptAndTheUserIsTold()
    {
        string os = Path.Combine(_folder, "os");
        string data = Path.Combine(_folder, "data");
        Directory.CreateDirectory(os);
        File.WriteAllText(Path.Combine(os, "a.c"), "1");
        string path = new SystemSetup(os, data, (string _) => SmallSystem(1)).Prepare(out _)!.DiskPath;
        using (DiskFile file = new DiskFile(path))
        {
            // The table that says which sectors belong to which file.
            for (int sector = 1; sector < 55; sector++)
            {
                file.WriteSector(sector, Enumerable.Repeat((short)4321, 729).ToArray());
            }
        }
        File.WriteAllText(Path.Combine(os, "a.c"), "22");
        InstalledSystem system = new SystemSetup(os, data, (string _) => SmallSystem(2)).Prepare(out string? problem)!;
        string kept = Path.GetFileName(Assert.Single(Directory.GetFiles(data, "disk.tfs.damaged-*")));
        Assert.NotNull(problem);
        Assert.Contains(kept, problem);
        Assert.Equal(problem, system.Problem);
        Assert.Equal("edit 2", TfsVolume.Open(MemoryDisk.Load(system.DiskPath)).ReadText(@"C:\BIN\EDIT.EXE"));
        // It was said once and the new disk is fine, so the next start is an ordinary one.
        Assert.NotNull(new SystemSetup(os, data, (string _) => SmallSystem(2)).Prepare(out problem));
        Assert.Null(problem);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ADiskThatCannotTakeTheNewSystemIsNotDamagedAndStaysAsItIs(bool full)
    {
        string os = Path.Combine(_folder, "os");
        string data = Path.Combine(_folder, "data");
        Directory.CreateDirectory(os);
        File.WriteAllText(Path.Combine(os, "a.c"), "1");
        string path = new SystemSetup(os, data, (string _) => SmallSystem(1)).Prepare(out _)!.DiskPath;
        using (DiskFile file = new DiskFile(path))
        {
            TfsVolume volume = TfsVolume.Open(file);
            volume.WriteText(@"C:\MINE.TXT", "mine");
            if (full)
            {
                volume.WriteFile(@"C:\BIG.DAT", new short[volume.FreeSectors * 729], DateTime.Now);
            }
            else
            {
                volume.Delete(@"C:\BIN\EDIT.EXE");
                volume.MakeDirectory(@"C:\BIN\EDIT.EXE");
            }
        }
        byte[] before = File.ReadAllBytes(path);
        File.WriteAllText(Path.Combine(os, "a.c"), "22");
        SystemBuildResult larger = SmallSystem(2);
        TfsVolume.Open(larger.Disk).WriteFile(@"C:\BIN\EDIT.EXE", new short[3000], DateTime.Now);

        InstalledSystem system = new SystemSetup(os, data, (string _) => larger).Prepare(out string? problem)!;

        Assert.Empty(Directory.GetFiles(data, "disk.tfs.damaged-*"));
        Assert.Equal(before, File.ReadAllBytes(path));
        // The kernel is on the disk, and the ROM has to fit it.
        Assert.Equal(1, system.Rom[0]);
        Assert.Contains(full ? "The disk is full" : "EDIT.EXE is a directory", problem);
        Assert.Contains("unchanged", problem);

        using (DiskFile file = new DiskFile(path))
        {
            TfsVolume.Open(file).Delete(full ? @"C:\BIG.DAT" : @"C:\BIN\EDIT.EXE");
        }
        Assert.Equal(2, new SystemSetup(os, data, (string _) => larger).Prepare(out problem)!.Rom[0]);
        Assert.Null(problem);
        Assert.Equal("mine", TfsVolume.Open(MemoryDisk.Load(path)).ReadText(@"C:\MINE.TXT"));
    }

    private static SystemBuildResult SmallSystem(int version)
    {
        MemoryDisk disk = new MemoryDisk();
        TfsVolume volume = TfsVolume.Format(disk, "SYSTEM");
        volume.MakeDirectory(@"C:\BIN");
        volume.WriteText(@"C:\BIN\EDIT.EXE", $"edit {version}");
        volume.WriteText(@"C:\COMMAND.EXE", $"command {version}");
        volume.WriteText(@"C:\AUTOEXEC.BAT", $"auto {version}");
        SymbolFile none = new SymbolFile([], [], []);
        return new SystemBuildResult(true, [], new short[] { (short)version }, disk, none, none) { Bootable = true };
    }

    [Fact]
    public void ARebuildReplacesTheSystemAndKeepsTheUsersFiles()
    {
        string os = Path.Combine(_folder, "os");
        Directory.CreateDirectory(os);
        File.WriteAllText(Path.Combine(os, "a.c"), "1");
        int version = 1;
        int builds = 0;
        SystemBuildResult Build(string _)
        {
            builds++;
            return SmallSystem(version);
        }
        string data = Path.Combine(_folder, "data");
        InstalledSystem first = new SystemSetup(os, data, Build).Prepare(out string? problem)!;
        Assert.Null(problem);
        Assert.True(first.Rebuilt);
        using (DiskFile file = new DiskFile(first.DiskPath))
        {
            TfsVolume volume = TfsVolume.Open(file);
            volume.WriteText(@"C:\MINE.TXT", "mine");
            volume.WriteText(@"C:\BIN\MYTOOL.EXE", "tool");
            volume.WriteText(@"C:\AUTOEXEC.BAT", "changed by me");
        }

        Assert.False(new SystemSetup(os, data, Build).Prepare(out _)!.Rebuilt);
        Assert.Equal(1, builds);

        version = 2;
        File.WriteAllText(Path.Combine(os, "a.c"), "22");
        InstalledSystem second = new SystemSetup(os, data, Build).Prepare(out _)!;
        Assert.True(second.Rebuilt);
        Assert.Equal(2, second.Rom[0]);
        TfsVolume after = TfsVolume.Open(MemoryDisk.Load(second.DiskPath));
        Assert.Equal("edit 2", after.ReadText(@"C:\BIN\EDIT.EXE"));
        Assert.Equal("command 2", after.ReadText(@"C:\COMMAND.EXE"));
        Assert.Equal("mine", after.ReadText(@"C:\MINE.TXT"));
        Assert.Equal("tool", after.ReadText(@"C:\BIN\MYTOOL.EXE"));
        Assert.Equal("changed by me", after.ReadText(@"C:\AUTOEXEC.BAT"));
    }

    /// <summary>In a page there is no file and no thread. Somebody takes what has changed, and a disk with that on top is the same one.</summary>
    [Fact]
    public void ADiskInMemoryHandsOverWhatHasChanged()
    {
        short[] system = new short[5 * 729];
        Random random = new Random(3);
        for (int i = 0; i < system.Length; i++)
        {
            system[i] = (short)random.Next(-9841, 9842);
        }
        using BufferedDisk disk = new BufferedDisk((short[])system.Clone());
        Assert.Equal(5, disk.SectorCount);
        Assert.Empty(disk.TakeWritten(10));
        short[] sector = new short[729];
        for (int i = 0; i < 3; i++)
        {
            Array.Fill(sector, (short)(100 + i));
            disk.WriteSector(4, sector);
            disk.WriteSector(i, sector);
        }
        byte[] first = disk.TakeWritten(3);
        byte[] rest = disk.TakeWritten(3);
        Assert.Equal(3 * (4 + 1458), first.Length);
        Assert.Equal(4 + 1458, rest.Length);
        Assert.Empty(disk.TakeWritten(3));

        using BufferedDisk again = new BufferedDisk((short[])system.Clone());
        again.PutWritten(first);
        again.PutWritten(rest);
        Assert.Equal(disk.Copy(), again.Copy());
        Assert.Empty(again.TakeWritten(10));
        Assert.Throws<InvalidDataException>(() => again.PutWritten(new byte[100]));
        Assert.Throws<InvalidDataException>(() => again.PutWritten([99, 0, 0, 0, .. new byte[1458]]));
    }
}
