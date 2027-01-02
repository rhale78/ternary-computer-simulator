using TernarySim.Core;

namespace TernarySim.Core.Tests;

/// <summary>Both ways to pack: the one of a computer and the one of a browser.</summary>
public sealed class CompressedTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WhatWasPackedComesBack(bool inBrowser)
    {
        byte[] plain = [.. Enumerable.Range(0, 300_000).Select((int i) => (byte)(i % 1000 < 900 ? 0 : i * 7))];
        byte[] packed = Compressed.Pack(plain, inBrowser);
        Assert.True(packed.Length < plain.Length / 5);
        Assert.Equal(plain, Compressed.Unpack(packed, plain.Length, inBrowser));
        Assert.Throws<InvalidDataException>(() => Compressed.Unpack(packed, plain.Length - 1, inBrowser));
        packed.AsSpan(packed.Length / 2, 40).Fill(255);
        Assert.False(Unpacked(packed, plain.Length, inBrowser)?.AsSpan().SequenceEqual(plain) ?? false);
        Assert.Empty(Compressed.Unpack(Compressed.Pack([], inBrowser), 10, inBrowser));
    }

    private static byte[]? Unpacked(byte[] packed, int most, bool inBrowser)
    {
        try
        {
            return Compressed.Unpack(packed, most, inBrowser);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }
}
