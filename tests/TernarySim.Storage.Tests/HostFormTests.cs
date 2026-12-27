using System.Text;
using TernarySim.Core;
using TernarySim.Core.Binary;

namespace TernarySim.Storage.Tests;

/// <summary>What a file on drive H is taken for, and the forms a program can ask for (docs/spec/12-binary.md).</summary>
public sealed class HostFormTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly string _shared;
    private readonly HostFolder _host;

    public HostFormTests()
    {
        _shared = _temp.File("shared");
        _host = new HostFolder(_shared, new HostLimits { Growth = 2_000_000, Spare = 0, Text = 200_000 });
    }

    public void Dispose()
    {
        _host.Dispose();
        _temp.Dispose();
    }

    private string Shared(string name)
    {
        return Path.Combine(_shared, name);
    }

    private (int Form, short[] Trytes) Read(string name, HostForm form = HostForm.ByContent)
    {
        int handle = _host.Open(name, 0, form);
        if (handle < 0)
        {
            return (handle, []);
        }
        short[] trytes = new short[300_000];
        int count = _host.Read(handle, trytes);
        int found = _host.Form(handle);
        Assert.Equal(0, _host.Close(handle));
        return (found, trytes[..count]);
    }

    private int Write(string name, short[] trytes, HostForm form = HostForm.ByContent)
    {
        int handle = _host.Open(name, 1, form);
        if (handle < 0)
        {
            return handle;
        }
        int written = _host.Write(handle, trytes);
        int closed = _host.Close(handle);
        return written < 0 ? written : closed;
    }

    private static byte[] Text(string text)
    {
        return Encoding.UTF8.GetBytes(text);
    }

    public static TheoryData<string, byte[], int> Contents()
    {
        byte[] late = [.. Enumerable.Repeat((byte)'a', 100_000)];
        late[99_000] = 0xFF;
        byte[] cut = [.. Enumerable.Repeat((byte)'a', 65535), 0xC3, 0xA4, (byte)'z'];     // a character over the edge of the first look
        return new TheoryData<string, byte[], int>
        {
            { "a.txt", Text("Grüße €\r\n"), (int)HostForm.Text },
            { "a.txt", [], (int)HostForm.Text },
            { "a.txt", [0xEF, 0xBB, 0xBF, 65], (int)HostForm.Text },
            { "a.txt", [0xFF, 0xFE, 65, 0], (int)HostForm.Text },
            { "a.txt", [0xFE, 0xFF, 0, 65], (int)HostForm.Text },
            { "a.txt", cut, (int)HostForm.Text },
            { "a.txt", [65, 0, 66], (int)HostForm.Bytes },
            { "a.txt", [65, 0xE4, 66], (int)HostForm.Bytes },
            { "a.txt", [65, 0xC3], (int)HostForm.Bytes },
            { "a.txt", [0xFF, 0xFE, 65], (int)HostForm.Bytes },
            { "a.txt", late, (int)HostForm.Bytes },
            { "a.zzz", [0x89, 0x50, 0xFF], (int)HostForm.Bytes },
            { "a.bin", Text("only letters"), (int)HostForm.Bytes },
            { "a.zip", Text("only letters"), (int)HostForm.Bytes },
        };
    }

    [Theory]
    [MemberData(nameof(Contents))]
    public void TheContentDecides(string name, byte[] content, int form)
    {
        File.WriteAllBytes(Shared(name), content);
        (int found, short[] trytes) = Read(name);
        Assert.Equal(form, found);
        if (form == (int)HostForm.Bytes)
        {
            Assert.Equal(content.Select(b => (short)b), trytes);
        }
        else
        {
            using StreamReader reader = new(new MemoryStream(content), Encoding.UTF8, true);
            Assert.Equal(TryteText.Encode(reader.ReadToEnd()), trytes);
        }
    }

    [Fact]
    public void ALargeFileThatIsNoTextNeedsNoMemory()
    {
        byte[] content = new byte[250_000];
        content[0] = 1;
        File.WriteAllBytes(Shared("big"), content);
        Assert.Equal(((int)HostForm.Bytes, 250_000), (Read("big").Form, Read("big").Trytes.Length));
        File.WriteAllBytes(Shared("big"), [.. Enumerable.Repeat((byte)'x', 250_000)]);
        Assert.Equal(HostError.Failed, Read("big").Form);
        Assert.Equal((int)HostForm.Bytes, Read("big", HostForm.Bytes).Form);
    }

    /// <summary>It would come back with other bytes than it had, also where nobody has written.</summary>
    [Fact]
    public void WhatIsNoTextIsChangedAsBytes()
    {
        File.WriteAllBytes(Shared("a.txt"), [65, 0xE4, 66]);
        int handle = _host.Open("a.txt", 2, false);
        Assert.Equal(1, _host.Write(handle, [97]));
        Assert.Equal(HostError.Unfit, _host.Write(handle, [256]));
        _host.Close(handle);
        Assert.Equal([97, 0xE4, 66], File.ReadAllBytes(Shared("a.txt")));
    }

    [Theory]
    [InlineData("a.txt")]
    [InlineData("a.exe")]
    [InlineData("a.trb")]
    public void AnyNameCanHoldBytes(string name)
    {
        Assert.Equal(0, Write(name, [84, 0, 255], HostForm.Bytes));
        Assert.Equal([84, 0, 255], File.ReadAllBytes(Shared(name)));
        Assert.Equal((int)HostForm.Bytes, Read(name, HostForm.Bytes).Form);
        Assert.Equal([84, 0, 255], Read(name, HostForm.Bytes).Trytes);
        Assert.Equal(HostError.Unfit, Write(name, [-1], HostForm.Bytes));
        Assert.Equal([84, 0, 255], File.ReadAllBytes(Shared(name)));
    }

    [Theory]
    [InlineData("a.bin")]
    [InlineData("a.exe")]
    [InlineData("a.trb")]
    public void AnyNameCanHoldText(string name)
    {
        Assert.Equal(0, Write(name, TryteText.Encode("Größe"), HostForm.Text));
        Assert.Equal("Größe", File.ReadAllText(Shared(name)));
        Assert.Equal(((int)HostForm.Text, 5), (Read(name, HostForm.Text).Form, Read(name, HostForm.Text).Trytes.Length));
        File.WriteAllBytes(Shared(name), [65, 0xE4, 66]);
        Assert.Equal(TryteText.Encode("A?B"), Read(name, HostForm.Text).Trytes);
    }

    [Theory]
    [InlineData("p.trb", HostForm.ByContent)]
    [InlineData("P.TRB", HostForm.ByName)]
    [InlineData("p.exe", HostForm.Trits)]
    [InlineData("p", HostForm.Trits)]
    public void TritsInBytesKeepEveryTryte(string name, HostForm form)
    {
        short[] program = [84, 88, -9841, 9841, 13, 10, -1, 0];
        Assert.Equal(0, Write(name, program, form));
        Assert.Equal(TritFile.Write(program), File.ReadAllBytes(Shared(name)));
        (int found, short[] back) = Read(name, form);
        Assert.Equal((int)HostForm.Trits, found);
        Assert.Equal(program, back);
        Assert.Equal(0, Write(name, [], form));
        Assert.Equal(16, File.ReadAllBytes(Shared(name)).Length);
        Assert.Empty(Read(name, form).Trytes);
    }

    [Fact]
    public void TheListedSizeOfTritsIsInTrytes()
    {
        short[] entry = new short[27];
        foreach (int count in new[] { 0, 1, 4, 5, 6, 243, 1000 })
        {
            File.WriteAllBytes(Shared("a.trb"), TritFile.Write(new short[count]));
            Assert.Equal(0, _host.Stat("a.trb", entry));
            Assert.Equal(count, TfsEntry.Read(entry).Size);
        }
        File.WriteAllBytes(Shared("a.trb"), [1, 2, 3]);
        Assert.Equal(0, _host.Stat("a.trb", entry));
        Assert.Equal(0, TfsEntry.Read(entry).Size);
    }

    [Fact]
    public void TritsCanBeChangedInTheMiddleAndAtTheEnd()
    {
        File.WriteAllBytes(Shared("a.trb"), TritFile.Write([1, 2, 3]));
        int handle = _host.Open("a.trb", 2, HostForm.ByContent);
        Assert.Equal(1, _host.Seek(handle, 1));
        Assert.Equal(1, _host.Write(handle, [-2]));
        Assert.Equal(3, _host.Seek(handle, 99));
        Assert.Equal(2, _host.Write(handle, [4, -5]));
        Assert.Equal(0, _host.Close(handle));
        Assert.Equal([1, -2, 3, 4, -5], TritFile.Read(File.ReadAllBytes(Shared("a.trb")), out _));
    }

    [Fact]
    public void DamagedTritsAreRefusedAndStay()
    {
        byte[] good = TritFile.Write([1, 2, 3, -4, 5, 300]);
        List<byte[]> damaged = [[], good[..15], good[..^1], [.. good, 0], [.. "TRB2"u8, .. good[4..]]];
        for (int i = 0; i < good.Length; i++)
        {
            byte[] one = [.. good];
            one[i] ^= 16;
            damaged.Add(one);
        }
        foreach (byte[] file in damaged)
        {
            File.WriteAllBytes(Shared("a.trb"), file);
            Assert.Equal(HostError.Damaged, _host.Open("a.trb", 0, HostForm.ByContent));
            Assert.Equal(HostError.Damaged, _host.Open("a.trb", 2, HostForm.Trits));
            Assert.Equal(file, File.ReadAllBytes(Shared("a.trb")));
            Assert.Equal((int)HostForm.Bytes, Read("a.trb", HostForm.Bytes).Form);
        }
    }

    [Fact]
    public void TritsRespectTheLimits()
    {
        File.WriteAllBytes(Shared("a.trb"), TritFile.Write(new short[200_000]));
        Assert.Equal(200_000, Read("a.trb").Trytes.Length);
        File.WriteAllBytes(Shared("b.trb"), TritFile.Write(new short[200_001]));
        Assert.Equal(HostError.Failed, Read("b.trb").Form);

        int handle = _host.Open("c.trb", 1, HostForm.ByContent);
        Assert.Equal(200_000, _host.Write(handle, new short[200_000]));
        Assert.Equal(HostError.Failed, _host.Write(handle, new short[1]));
        Assert.Equal(HostError.Failed, _host.Open("a.trb", 0, HostForm.ByContent));     // memory is for all together
        _host.Discard(handle, true);
        Assert.False(File.Exists(Shared("c.trb")));
        Assert.Equal(200_000, Read("a.trb").Trytes.Length);

        using HostFolder small = new(_shared, new HostLimits { Growth = 3000, Spare = 0 });
        handle = small.Open("d.trb", 1, HostForm.ByContent);
        Assert.Equal(1000, small.Write(handle, new short[1000]));
        Assert.Equal(HostError.DiskFull, small.Write(handle, new short[1000]));
    }

    [Fact]
    public void FormOfWhatIsNotOpen()
    {
        Assert.Equal(HostError.BadHandle, _host.Form(0));
        Assert.Equal(HostError.BadHandle, _host.Form(5));
        Assert.Equal(HostError.BadHandle, _host.Form(-1));
        Assert.Equal(HostError.BadHandle, _host.Form(999));
        File.WriteAllText(Shared("a"), "x");
        Assert.Equal(HostError.Failed, _host.Open("a", 0, (HostForm)5));
        Assert.Equal(HostError.Failed, _host.Open("a", 0, (HostForm)(-1)));
    }
}
