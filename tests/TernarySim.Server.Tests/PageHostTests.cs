using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using TernarySim.Core;
using TernarySim.Machine;
using TernarySim.Server.Machine;
using TernarySim.Server.Protocol;
using TernarySim.Storage;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;
using TernarySim.Web;

namespace TernarySim.Server.Tests;

/// <summary>The machine in a page without a server: one thread, messages as text, answers as JSON.</summary>
public sealed class PageHostTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("ternarysim-page-").FullName;
    private readonly PageHost _page;

    public PageHostTests()
    {
        _page = new PageHost(_folder, TimeProvider.System);
    }

    public void Dispose()
    {
        _page.Dispose();
        Directory.Delete(_folder, true);
    }

    [Fact]
    public async Task ThePageGetsFramesAndAnswers()
    {
        StartMachine();
        _page.Receive("""{"t":"subscribe","blocks":["status","cpu"],"fps":30}""");
        JsonElement status = Until(() => HostBench.Json(_page.TakeFrame() is byte[] frame ? Frame.Parse(frame) : null, Block.Status), s => s.GetProperty("running").GetBoolean());
        Assert.True(status.GetProperty("powered").GetBoolean());
        Assert.Contains(_page.TakeEvents(), (string e) => e.StartsWith("""{"t":"hello""", StringComparison.Ordinal));
        Assert.True((await Ask("GET", "/design")).GetProperty("gates").GetInt32() > 10_000);
        Assert.Equal(["STI", "SUM"], (await Ask("GET", "/cells?names=STI%2CSUM,nothing")).EnumerateArray().Select((JsonElement c) => c.GetProperty("name").GetString()));
        Assert.True((await Ask("GET", "/cells/SUM/transistors")).GetProperty("wires").GetArrayLength() > 5);
        Assert.Equal(3, (await Ask("GET", "/disassembly?address=-1594323&count=3")).GetArrayLength());
        Assert.Equal(7, (await Ask("GET", "/evaluate?expression=3%2B4")).GetProperty("value").GetInt32());
    }

    [Fact]
    public async Task FilesOfDriveCAreReadWrittenAndKept()
    {
        StartMachine();
        _page.Receive("""{"t":"power","on":false}""");
        await Ask("PUT", "/file?path=C%3A%5CNOTE.TXT", """{"text":"three states\n"}""", 204);
        await Ask("POST", "/folder?path=C%3A%5CMINE", "", 204);
        Assert.Equal(["LIB", "MINE", "NOTE.TXT"], (await Ask("GET", "/files?path=C%3A%5C")).EnumerateArray().Select((JsonElement f) => f.GetProperty("name").GetString()));
        byte[] written = _page.Disk!.TakeWritten(1000);
        Assert.NotEmpty(written);

        // The next visit: the same system, and on top of it what has changed.
        using PageHost later = new PageHost(Path.Combine(_folder, "later"), TimeProvider.System);
        StartMachine(later, written);
        Assert.Equal("three states\n", (await Ask("GET", "/file?path=C%3A%5CNOTE.TXT", page: later)).GetProperty("text").GetString());
    }

    [Fact]
    public async Task AMomentBringsTheComputerBack()
    {
        StartMachine();
        _page.Host.Computer.Memory.WriteWord(500, 1958);
        byte[] moment = await Finish(_page.TakeMoment());
        _page.Host.Computer.Memory.WriteWord(500, 0);
        await Finish(Nothing(_page.LoadMoment(moment, false)));
        Assert.Equal(1958, _page.Host.Computer.Memory.ReadWord(500));
        await Assert.ThrowsAsync<InvalidDataException>(() => _page.LoadMoment(new byte[50], false));

        static async Task<bool> Nothing(Task work)
        {
            await work;
            return true;
        }
    }

    private async Task<T> Finish<T>(Task<T> work)
    {
        while (!work.IsCompleted)
        {
            _page.Tick();
            await Task.Delay(1);
        }
        return await work;
    }

    /// <summary>A new version of the page brings a new drive. What the user wrote moves to it, and the files of the system are the new ones.</summary>
    [Fact]
    public void FilesMoveOntoTheDriveOfANewVersion()
    {
        byte[] before = Drive((@"C:\LIB\SYSTEM.TXT", "old"), (@"C:\LIB\CHANGED.TXT", "old"));
        byte[] after = Drive((@"C:\LIB\SYSTEM.TXT", "new"), (@"C:\LIB\CHANGED.TXT", "new"), (@"C:\MORE.TXT", "more"));
        BufferedDisk used = new BufferedDisk(MemoryMarshal.Cast<byte, short>(before).ToArray());
        TfsVolume volume = TfsVolume.Open(used);
        volume.WriteText(@"C:\MINE.TXT", "my own");
        volume.WriteText(@"C:\LIB\CHANGED.TXT", "by me");
        byte[] written = PageHost.Renew(after, before, used.TakeWritten(100_000), out IReadOnlyList<string> kept);
        Assert.Equal([@"C:\LIB\CHANGED.TXT"], kept);
        BufferedDisk next = new BufferedDisk(MemoryMarshal.Cast<byte, short>(after).ToArray());
        next.PutWritten(written);
        TfsVolume result = TfsVolume.Open(next);
        Assert.Equal(["my own", "by me", "new", "more"], new[] { "MINE", @"LIB\CHANGED", @"LIB\SYSTEM", "MORE" }.Select((string n) => result.ReadText($@"C:\{n}.TXT")));
    }

    private static byte[] Drive(params (string Path, string Text)[] files)
    {
        MemoryDisk disk = new MemoryDisk();
        TfsVolume volume = TfsVolume.Format(disk, "TEST");
        volume.MakeDirectory(@"C:\LIB");
        foreach ((string path, string text) in files)
        {
            volume.WriteText(path, text);
        }
        short[] trytes = new short[disk.SectorCount * 729];
        for (int i = 0; i < disk.SectorCount; i++)
        {
            disk.ReadSector(i, trytes.AsSpan(i * 729, 729));
        }
        return MemoryMarshal.AsBytes(trytes.AsSpan()).ToArray();
    }

    /// <summary>A moment from an older version brings its kernel back onto the drive. The next visit has to see that.</summary>
    [Fact]
    public void AnOldKernelOnTheDriveIsNoticed()
    {
        byte[] drive = Drive();
        BufferedDisk used = new BufferedDisk(MemoryMarshal.Cast<byte, short>(drive).ToArray());
        TfsVolume.Open(used).WriteText(@"C:\MINE.TXT", "my own");
        Assert.True(PageHost.IsCurrent(drive, used.TakeWritten(1000)));
        short[] sector = new short[729];
        sector[5] = 1;
        used.WriteSector(60, sector);
        Assert.False(PageHost.IsCurrent(drive, used.TakeWritten(1000)));
    }

    [Fact]
    public async Task ThereIsNoDriveH()
    {
        StartMachine();
        Assert.Equal(["C:"], (await Ask("GET", "/files")).EnumerateArray().Select((JsonElement f) => f.GetProperty("name").GetString()));
        Assert.Contains("your own computer", (await Ask("PUT", "/file?path=H%3A%5CA.TXT", """{"text":"x"}""", 501)).GetProperty("error").GetString());
        Assert.Contains("your own computer", (await Ask("POST", "/folder?path=h%3A%5CF", "", 501)).GetProperty("error").GetString());
    }

    [Fact]
    public void AMessageThatCannotBeReadIsANotice()
    {
        _page.TakeEvents();
        _page.Receive("""{"t":"runTo","address":1.5}""");
        Assert.Contains(_page.TakeEvents(), (string e) => e.Contains("could not be read", StringComparison.Ordinal));
    }

    /// <summary>In a page no second thread notices that the time is over.</summary>
    [Fact]
    public void WorkGivesUpByItself()
    {
        string many = string.Join('\n', Enumerable.Repeat(".word 1 + 2", 200));
        Assert.Throws<OperationCanceledException>(() => Patience.For(TimeSpan.Zero, () => Assembler.Assemble([new SourceText("a.asm", many)], new AssemblerOptions { AbsoluteBase = 0 })));
        Assert.True(Patience.For(TimeSpan.FromMinutes(1), () => Assembler.Assemble([new SourceText("a.asm", many)], new AssemblerOptions { AbsoluteBase = 0 })).Success);
        Assert.True(Assembler.Assemble([new SourceText("a.asm", many)], new AssemblerOptions { AbsoluteBase = 0 }).Success);
    }

    [Fact]
    public async Task WhatNeedsARealComputerIsRefusedWithASentence()
    {
        Assert.Contains("your own computer", (await Ask("GET", "/network", "", 501)).GetProperty("error").GetString());
        Assert.Contains("still being prepared", (await Ask("POST", "/bare", "{}", 409)).GetProperty("error").GetString());
        Assert.Contains("not of the expected shape", (await Ask("PUT", "/breakpoints", "{", 400)).GetProperty("error").GetString());
    }

    [Fact]
    public void AnArchiveIsUnpackedAndCannotLeaveItsFolder()
    {
        PageHost.Unpack([.. Entry("lib/a.h", "one"), .. Entry("b.txt", "")], _page.Sources);
        Assert.Equal("one", File.ReadAllText(Path.Combine(_page.Sources, "lib", "a.h")));
        Assert.True(File.Exists(Path.Combine(_page.Sources, "b.txt")));
        Assert.Throws<InvalidDataException>(() => PageHost.Unpack(Entry("../out.txt", "x"), _page.Sources));
        Assert.Throws<InvalidDataException>(() => PageHost.Unpack(Entry("c.txt", "123")[..^1], _page.Sources));
        Assert.False(File.Exists(Path.Combine(_folder, "out.txt")));
    }

    private void StartMachine()
    {
        StartMachine(_page, []);
    }

    private static void StartMachine(PageHost page, byte[] written)
    {
        short[] rom = new short[MemorySystem.RomSize];
        HostBench.Assemble("here: JMP here").CopyTo(rom, MemorySystem.RomSize / 2);
        page.Start(MemoryMarshal.AsBytes(rom.AsSpan()), Drive(), written, "", "");
        page.Tick();
    }

    private T Until<T>(Func<T?> look, Func<T, bool> good) where T : struct
    {
        for (int i = 0; i < 500; i++)
        {
            _page.Tick();
            if (look() is T found && good(found))
            {
                return found;
            }
            Thread.Sleep(5);
        }
        throw new TimeoutException("It has not come.");
    }

    private async Task<JsonElement> Ask(string method, string address, string body = "", int status = 200, PageHost? page = null)
    {
        page ??= _page;
        Task<string> asked = page.Ask(method, address, body);
        while (!asked.IsCompleted)
        {
            page.Tick();
            await Task.Delay(1);
        }
        JsonElement answer = JsonDocument.Parse(await asked).RootElement;
        Assert.True(status == answer.GetProperty("status").GetInt32(), answer.ToString());
        return answer.GetProperty("body");
    }

    private static byte[] Entry(string name, string text)
    {
        byte[] a = Encoding.UTF8.GetBytes(name);
        byte[] b = Encoding.UTF8.GetBytes(text);
        return [.. BitConverter.GetBytes(a.Length), .. a, .. BitConverter.GetBytes(b.Length), .. b];
    }
}
