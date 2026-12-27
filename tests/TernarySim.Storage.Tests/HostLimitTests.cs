using TernarySim.Core;

namespace TernarySim.Storage.Tests;

/// <summary>What programs on drive H: can use up on the real computer. All limits here are a few kilobytes.</summary>
public sealed class HostLimitTests : IDisposable
{
    private const int Growth = 20_000;

    private readonly TempFolder _temp = new();
    private readonly string _shared;
    private HostFolder _host;

    public HostLimitTests()
    {
        _shared = _temp.File("shared");
        _host = new HostFolder(_shared, new HostLimits { Growth = Growth, Spare = 0 });
    }

    public void Dispose()
    {
        _host.Dispose();
        _temp.Dispose();
    }

    private void Restart(HostLimits limits)
    {
        _host.Dispose();
        _host = new HostFolder(_shared, limits);
    }

    /// <summary>Writes blocks of 1000 trytes until the bridge refuses, at most 100, and gives the refusal.</summary>
    private int Fill(string path, bool binary)
    {
        int handle = _host.Open(path, 1, binary);
        if (handle < 0)
        {
            return handle;
        }
        int result = 0;
        for (int i = 0; i < 100 && result >= 0; i++)
        {
            result = _host.Write(handle, new short[1000]);
        }
        int closed = _host.Close(handle);
        return result < 0 ? result : closed;
    }

    private long Used()
    {
        return Directory.GetFiles(_shared, "*", SearchOption.AllDirectories).Sum(file => new FileInfo(file).Length);
    }

    [Theory]
    [InlineData("a.bin", true)]
    [InlineData("a.exe", true)]
    [InlineData("a.txt", false)]
    public void One_file_cannot_fill_the_disk_of_the_computer(string path, bool binary)
    {
        Assert.Equal(HostError.DiskFull, Fill(path, binary));
        Assert.InRange(Used(), Growth / 2, Growth);
    }

    [Fact]
    public void Many_small_files_cannot_either()
    {
        int made = 0;
        int result = 0;
        while (made < 100 && result >= 0)
        {
            result = _host.Open($"f{made}", 1, true);
            if (result > 0)
            {
                _host.Close(result);
                made++;
            }
        }
        Assert.Equal(HostError.DiskFull, result);
        Assert.InRange(made, 5, 20);
        Assert.Equal(HostError.DiskFull, _host.MakeDirectory("d"));
    }

    [Fact]
    public void What_is_deleted_or_overwritten_can_be_used_again()
    {
        for (int i = 0; i < 10; i++)
        {
            Assert.Equal(HostError.DiskFull, Fill("a.bin", true));
            Assert.Equal(0, _host.Delete("a.bin"));
        }
        for (int i = 0; i < 10; i++)
        {
            int handle = _host.Open("b.bin", 1, true);
            Assert.True(handle > 0, $"round {i}: {handle}");
            // 15,000 until 2026-12-24. Now the old file stays until the new one is complete, so there must be room for both.
            Assert.Equal(9000, _host.Write(handle, new short[9000]));
            Assert.Equal(0, _host.Seek(handle, 0));
            Assert.Equal(9000, _host.Write(handle, new short[9000]));
            Assert.Equal(0, _host.Close(handle));
        }
        Assert.Equal(0, _host.Delete("b.bin"));
        for (int i = 0; i < 10; i++)
        {
            int handle = _host.Open("new.txt", 1, false);
            Assert.True(handle > 0, $"round {i}: {handle}");
            Assert.Equal(7000, _host.Write(handle, new short[7000]));
            Assert.Equal(0, _host.Close(handle));
            Assert.Equal(0, _host.Replace("new.txt", "old.txt"));
        }
    }

    [Fact]
    public void Files_of_the_owner_do_not_count()
    {
        File.WriteAllBytes(Path.Combine(_shared, "film.bin"), new byte[5 * Growth]);
        int handle = _host.Open("a.bin", 1, true);
        Assert.True(handle > 0);
        Assert.Equal(1000, _host.Write(handle, new short[1000]));
    }

    [Fact]
    public void Some_space_stays_free_for_the_computer()
    {
        long free = 1_000_000;
        Restart(new HostLimits { Spare = 900_000, FreeSpace = _ => free });
        int handle = _host.Open("a.bin", 1, true);
        Assert.Equal(1000, _host.Write(handle, new short[1000]));
        free = 900_500;
        Assert.Equal(0, _host.Close(handle));
        Assert.Equal(HostError.DiskFull, Fill("b.bin", true));
    }

    [Fact]
    public void All_open_text_files_share_one_limit_of_memory()
    {
        Restart(new HostLimits { Text = 10_000 });
        File.WriteAllText(Path.Combine(_shared, "t.txt"), new string('x', 4000));
        int first = _host.Open("t.txt", 0, false);
        int second = _host.Open("t.txt", 0, false);
        Assert.True(first > 0 && second > 0);
        Assert.Equal(HostError.Failed, _host.Open("t.txt", 0, false));
        int written = _host.Open("w.txt", 1, false);
        Assert.Equal(1500, _host.Write(written, new short[1500]));
        Assert.Equal(HostError.Failed, _host.Write(written, new short[1500]));

        Assert.Equal(0, _host.Close(first));
        Assert.Equal(1500, _host.Write(written, new short[1500]));
        Assert.Equal(0, _host.Close(written));
        Assert.True(_host.Open("t.txt", 0, false) > 0);
    }
}
