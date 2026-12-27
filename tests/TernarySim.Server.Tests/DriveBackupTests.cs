using System.Net;
using System.Text.Json;
using TernarySim.Server.Protocol;
using TernarySim.Storage;

namespace TernarySim.Server.Tests;

/// <summary>Drive C as one file: out of the simulator, and back into it.</summary>
public sealed class DriveBackupTests(SystemFixture fixture) : IClassFixture<SystemFixture>
{
    private const int KernelSector = 60;

    private HttpClient Http => fixture.Server.Http;

    private string BackupFolder => Path.Combine(fixture.Server.Folder, "data", "backups");

    private static MemoryDisk Disk(byte[] image)
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, image);
            return MemoryDisk.Load(path);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static byte[] Image(MemoryDisk disk)
    {
        string path = Path.GetTempFileName();
        try
        {
            disk.Save(path);
            return File.ReadAllBytes(path);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static string? Text(MemoryDisk disk, string path)
    {
        TfsVolume volume = TfsVolume.Open(disk);
        return volume.Exists(path) ? volume.ReadText(path) : null;
    }

    private async Task<MemoryDisk> Download()
    {
        return Disk(await Http.GetByteArrayAsync("/api/drive"));
    }

    /// <summary>TernDOS writes to the disk a moment after the command has ended.</summary>
    private async Task<MemoryDisk> DownloadWith(string path, string text)
    {
        for (int i = 0; i < 100; i++)
        {
            MemoryDisk disk = await Download();
            if (Text(disk, path)?.Trim() == text)
            {
                return disk;
            }
            await Task.Delay(100);
        }
        throw new TimeoutException($"{path} did not reach the disk.");
    }

    private async Task<(HttpStatusCode Status, JsonElement Answer)> Restore(byte[] image)
    {
        using HttpResponseMessage response = await Http.PutAsync("/api/drive", new ByteArrayContent(image));
        string text = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, text.Length == 0 ? default : JsonDocument.Parse(text).RootElement);
    }

    private static async Task Say(TestSocket socket, string command, string expected)
    {
        await SystemFixture.Order(socket, "{'t':'text','text':'CLS\\n" + command + "\\n'}");
        await socket.NextBlock(Block.Screen, 0, (byte[] b) => SystemFixture.ScreenText(b).Contains("\n" + expected + " "), 30_000);
    }

    [Fact]
    public async Task ARestoredDriveHasItsOldFilesAndTheReplacedOneIsKept()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt();
        await Say(socket, "ECHO before> C:\\\\MINE.TXT\\nECHO done", "done");
        MemoryDisk backup = await DownloadWith(@"C:\MINE.TXT", "before");
        await Say(socket, "ECHO after> C:\\\\MINE.TXT\\nECHO done", "done");
        await DownloadWith(@"C:\MINE.TXT", "after");

        (HttpStatusCode status, JsonElement answer) = await Restore(Image(backup));
        Assert.Equal(HttpStatusCode.OK, status);
        string kept = Path.Combine(BackupFolder, answer.GetProperty("kept").GetString()!);
        Assert.Equal("after", Text(MemoryDisk.Load(kept), @"C:\MINE.TXT")?.Trim());

        // The machine has started again from the restored disk.
        await socket.NextBlock(Block.Screen, 0, (byte[] b) => SystemFixture.ScreenText(b).TrimEnd().EndsWith(@"C:\>", StringComparison.Ordinal) && !SystemFixture.ScreenText(b).Contains("done"), 60_000);
        await Say(socket, "TYPE C:\\\\MINE.TXT", "before");
    }

    [Fact]
    public async Task ABackupOfAnOlderSystemGetsTheSystemOfToday()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt();
        MemoryDisk present = await Download();
        MemoryDisk old = Disk(Image(present));
        short[] wrong = new short[729];
        old.WriteSector(KernelSector, wrong);
        TfsVolume volume = TfsVolume.Open(old);
        volume.WriteText(@"C:\OLD.TXT", "old");
        volume.WriteText(@"C:\SAMPLES\OWN.C", "own");
        volume.Delete(@"C:\BIN\SORT.EXE");

        (HttpStatusCode status, _) = await Restore(Image(old));
        Assert.Equal(HttpStatusCode.OK, status);
        MemoryDisk now = await Download();
        short[] expected = new short[729];
        short[] actual = new short[729];
        present.ReadSector(KernelSector, expected);
        Assert.NotEqual(wrong, expected);
        now.ReadSector(KernelSector, actual);
        Assert.Equal(expected, actual);
        Assert.Equal("old", Text(now, @"C:\OLD.TXT"));
        Assert.Equal("own", Text(now, @"C:\SAMPLES\OWN.C"));
        Assert.True(TfsVolume.Open(now).Exists(@"C:\BIN\SORT.EXE"));
        await Say(socket, "TYPE C:\\\\OLD.TXT", "old");
    }

    [Fact]
    public async Task WhatIsNoBackupIsRefusedAndChangesNothing()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt();
        byte[] image = Image(await Download());
        byte[] rubbish = new byte[image.Length];
        foreach (byte[] wrong in (byte[][])[[], [1, 2, 3], image[..^1458], [.. image, .. new byte[1458]], rubbish])
        {
            (HttpStatusCode status, JsonElement answer) = await Restore(wrong);
            Assert.Equal(HttpStatusCode.BadRequest, status);
            Assert.Contains("backup", answer.GetProperty("error").GetString());
        }
        await Say(socket, "ECHO still here", "still here");
    }

    [Fact]
    public async Task OnlyTheNewestReplacedDrivesAreKept()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt();
        byte[] image = Image(await Download());
        string[] last = new string[4];
        for (int i = 0; i < last.Length; i++)
        {
            last[i] = (await Restore(image)).Answer.GetProperty("kept").GetString()!;
        }
        Assert.Equal(last[1..].Order(), Directory.GetFiles(BackupFolder).Select(Path.GetFileName).Order());
    }
}
