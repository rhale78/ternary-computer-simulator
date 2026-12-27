using System.Text;
using TernarySim.Core;
using TernarySim.Server.Debug;

namespace TernarySim.Server.Tests;

/// <summary>Finding texts in memory: every packing, and few things that only look like text.</summary>
public sealed class StringFinderTests
{
    private const int Base = 1000;

    /// <summary>Trytes as they stand in programs and tables: half of them any number, half of them small ones, and many zeros.</summary>
    private static short[] Noise(int count, int seed)
    {
        Random random = new Random(seed);
        return Enumerable.Range(0, count).Select((int _) => (short)(random.Next(8) switch
        {
            0 => 0,
            1 or 2 or 3 => random.Next(-40, 41),
            _ => random.Next(-T3.TryteMax, T3.TryteMax + 1),
        })).ToArray();
    }

    private static int[] Points(string text)
    {
        return text.EnumerateRunes().Select((Rune r) => r.Value).ToArray();
    }

    private static void Put(short[] memory, int at, params short[][] pieces)
    {
        foreach (short[] piece in pieces)
        {
            piece.CopyTo(memory, at);
            at += piece.Length;
        }
    }

    [Theory]
    [InlineData(Packing.Unicode, "No such file")]
    [InlineData(Packing.Unicode, "Größe: %d\n")]
    [InlineData(Packing.Wide, "Hello world")]
    [InlineData(Packing.Ascii, "The quick brown fox jumps")]
    [InlineData(Packing.Bytes, "The quick brown fox jumps")]
    [InlineData(Packing.Lower, "drive c is full and the file on the other disk was not saved")]
    [InlineData(Packing.Upper, "DRIVE C IS FULL AND THE FILE ON THE OTHER DISK WAS NOT SAVED")]
    [InlineData(Packing.Base64, "TheQuickBrownFoxJumpsOverTheLazyDogAndThenSleeps")]
    [InlineData(Packing.Base64Dense, "TheQuickBrownFoxJumpsOverTheLazyDogAndThenSleeps")]
    [InlineData(Packing.Digits, "31415926535897932384626433832795028841971693993751058209749445923078")]
    public void ATextIsFoundAmongNumbers(Packing packing, string text)
    {
        short[] memory = Noise(20_000, 1);
        short[] packed = PackedText.Encode(Points(text), packing);
        Put(memory, 7001, [0], packed);
        foreach (Packing? wanted in new Packing?[] { packing, null })
        {
            if (wanted is null && packing == Packing.Lower)
            {
                // The same trytes as capitals.
                continue;
            }
            FoundString found = Assert.Single(StringFinder.Find(memory, Base, wanted, 4), (FoundString f) => f.Text.Contains(text[4..^4]));
            Assert.Equal((Base + 7002, packed.Length, packing, text), (found.Address, found.Length, found.Packing, found.Text));
        }
    }

    [Fact]
    public void ATextThatNamesItsPackingIsFoundWhereverItStands()
    {
        short[] memory = Noise(20_000, 2);
        short[] packed = PackedText.EncodeSelf([new PackedPart(Packing.Upper, Points("ROOM ")), new PackedPart(Packing.Digits, Points("1024"))]);
        Put(memory, 5000, packed);
        FoundString found = Assert.Single(StringFinder.Find(memory, Base, null, 4), (FoundString f) => f.Packing is null);
        Assert.Equal((Base + 5000, packed.Length, "ROOM 1024"), (found.Address, found.Length, found.Text));
    }

    [Fact]
    public void AShortTextNeedsALabelOrASmallPlace()
    {
        short[] memory = Noise(20_000, 3);
        Put(memory, 5000, [0], PackedText.Encode(Points("THE OTHER SIDE"), Packing.Upper));
        Assert.DoesNotContain(StringFinder.Find(memory, Base, null, 4), (FoundString f) => f.Text == "THE OTHER SIDE");
        Assert.Contains(StringFinder.Find(memory, Base, null, 4, (int a) => a == Base + 5001), (FoundString f) => f.Text == "THE OTHER SIDE");
        Assert.Contains(StringFinder.Find(memory.AsSpan(4990, 20), Base + 4990, Packing.Upper, 4), (FoundString f) => f.Text == "THE OTHER SIDE");
    }

    [Fact]
    public void NeighboursAreTwoTexts()
    {
        short[] memory = new short[60];
        Put(memory, 5, PackedText.Encode(Points("first"), Packing.Unicode), PackedText.Encode(Points("second"), Packing.Unicode));
        Assert.Equal(["first", "second"], StringFinder.Find(memory, Base, null, 4).Select((FoundString f) => f.Text));
        Assert.Equal(["second"], StringFinder.Find(memory, Base, null, 6).Select((FoundString f) => f.Text));
    }

    /// <summary>The honest limit: with this much memory, a few numbers look like text by chance.</summary>
    [Fact]
    public void NumbersAreSeldomTakenForText()
    {
        List<FoundString> found = StringFinder.Find(Noise(1_600_000, 4), 0, null, 4);
        Assert.True(found.Count <= 10, string.Join("\n", found.Take(40)));
        Assert.Empty(StringFinder.Find(new short[1000], 0, null, 4));
        Assert.Empty(StringFinder.Find([], 0, null, 4));
    }
}
