using System.Runtime.CompilerServices;
using System.Text.Json;

namespace TernarySim.Core.Tests;

public class PackedTextTests
{
    private static readonly JsonElement Cases = Load();

    public static TheoryData<string, string> Plain()
    {
        TheoryData<string, string> data = new TheoryData<string, string>();
        foreach (JsonElement item in Cases.GetProperty("plain").EnumerateArray())
        {
            data.Add(item.GetProperty("packing").GetString()!, item.GetRawText());
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Plain))]
    public void SharedCases_BothWays(string name, string json)
    {
        JsonElement item = JsonDocument.Parse(json).RootElement;
        string text = item.GetProperty("text").GetString()!;
        short[] trytes = Trytes(item);
        Assert.True(PackedText.TryParse(name, out Packing packing));
        Assert.Equal(trytes, PackedText.Encode(Points(text), packing));
        UnpackedText back = PackedText.Decode([.. trytes, 77, 77], packing);
        Assert.Equal((text, trytes.Length, true), (back.Text, back.Length, back.IsComplete));
    }

    [Fact]
    public void MixedSharedCases_BothWays()
    {
        foreach (JsonElement item in Cases.GetProperty("mixed").EnumerateArray())
        {
            List<PackedPart> parts = [];
            string text = "";
            foreach (JsonElement part in item.GetProperty("parts").EnumerateArray())
            {
                Assert.True(PackedText.TryParse(part[0].GetString()!, out Packing packing));
                parts.Add(new PackedPart(packing, Points(part[1].GetString()!)));
                text += part[1].GetString();
            }
            short[] trytes = Trytes(item);
            Assert.Equal(trytes, PackedText.EncodeSelf(parts));
            UnpackedText back = PackedText.Decode(trytes, Packing.Base64Dense);
            Assert.Equal((text, trytes.Length, true), (back.Text, back.Length, back.IsComplete));
        }
    }

    [Fact]
    public void APartThatDoesNotFillItsLastTryte_KeepsItsLength()
    {
        // The two letters left over travel as ASCII, so that no blank appears between the parts.
        AssertSelf("ROOM42", new PackedPart(Packing.Upper, Points("ROOM")), new PackedPart(Packing.Digits, Points("42")));
        AssertSelf("AB ", new PackedPart(Packing.Upper, Points("AB ")));
    }

    [Theory]
    [InlineData("   A")]
    [InlineData("ABC   DE")]
    [InlineData("   ")]
    [InlineData("AB   ")]
    [InlineData("A  B")]
    public void Blanks_AreKeptWhenTheTextNamesItsPacking(string text)
    {
        foreach (Packing packing in new[] { Packing.Upper, Packing.Lower, Packing.Symbols })
        {
            string own = packing == Packing.Lower ? text.ToLowerInvariant() : packing == Packing.Symbols ? text.Replace('A', '1').Replace('B', '2').Replace('C', '3').Replace('D', '4') : text;
            AssertSelf(own, new PackedPart(packing, Points(own)));
        }
    }

    [Fact]
    public void ThreeBlanksInOneTryte_NeedACount()
    {
        ArgumentException e = Assert.Throws<ArgumentException>(() => PackedText.Encode(Points("ABC   DEF"), Packing.Upper));
        Assert.Contains("self", e.Message);
        AssertSelf("ABC   DEF", new PackedPart(Packing.Upper, Points("ABC   DEF")));
    }

    [Theory]
    [InlineData(Packing.Ascii, 100, 3)]
    [InlineData(Packing.Base64Dense, 700, 5)]
    // 2,250 groups are more than one mark can count.
    [InlineData(Packing.Digits, 9000, 5)]
    [InlineData(Packing.Bytes, 21, 6)]
    public void Repeats_AreCounted(Packing packing, int count, int size)
    {
        string text = new string('1', count);
        short[] trytes = PackedText.Encode(Points(text), packing, repeat: true);
        Assert.Equal(size, trytes.Length);
        Assert.Equal(text, PackedText.Decode(trytes, packing).Text);
    }

    [Theory]
    [InlineData(Packing.Upper, "a", "'a'")]
    [InlineData(Packing.Digits, "12x", "'x'")]
    [InlineData(Packing.Ascii, "é", "U+00E9")]
    [InlineData(Packing.Ascii, "\0", "U+0000")]
    [InlineData(Packing.Bytes, "€", "U+20AC")]
    [InlineData(Packing.Unicode, "😀", "wide")]
    public void ACharacterOutsideTheSet_IsNamed(Packing packing, string text, string part)
    {
        Assert.Contains(part, Assert.Throws<ArgumentException>(() => PackedText.Encode(Points(text), packing)).Message);
    }

    [Fact]
    public void RandomTexts_ComeBack()
    {
        Random random = new Random(3);
        foreach (Packing packing in Enum.GetValues<Packing>())
        {
            string set = packing switch
            {
                Packing.Base64Dense or Packing.Base64 => "ABab01+/",
                Packing.Lower => "abcxyz",
                Packing.Upper => "ABCXYZ",
                Packing.Digits => "0123456789",
                Packing.Symbols => "0123456789+-.,:;/*=()%$#&E",
                Packing.Bytes => "\0\u0001\u007F\u0080ÿ",
                _ => "aZ9~ ",
            };
            for (int i = 0; i < 300; i++)
            {
                string text = string.Concat(Enumerable.Range(0, random.Next(40)).Select((int _) => set[random.Next(set.Length)]));
                bool repeat = random.Next(2) == 0;
                Assert.Equal(text, PackedText.Decode(PackedText.Encode(Points(text), packing, repeat), packing).Text);
                AssertSelf(text + "12" + text, new PackedPart(packing, Points(text)), new PackedPart(Packing.Digits, Points("12")), new PackedPart(packing, Points(text)));
            }
        }
    }

    [Fact]
    public void HostileMemory_NeitherNestsNorGrowsWithoutEnd()
    {
        // 300,000 changes of packing, one after the other: this may not use the stack.
        short[] changes = Enumerable.Range(0, 600_000).Select((int i) => (short)(i % 2 == 0 ? 16400 - 19683 : 0)).ToArray();
        Assert.False(PackedText.Decode(changes, Packing.Base64Dense).IsComplete);
        // Two trytes can stand for 4,372 characters.
        short[] repeats = Enumerable.Range(0, 200_000).Select((int i) => (short)(i % 2 == 0 ? 8385 : 17000 + 2186 - 19683)).ToArray();
        UnpackedText text = PackedText.Decode(repeats, Packing.Ascii);
        Assert.False(text.IsComplete);
        Assert.InRange(text.Text.Length, 1, PackedText.MostCharacters);
    }

    [Fact]
    public void AnyMemory_CanBeRead()
    {
        // The memory view reads whatever stands there: no exception, never past the end, nothing without a length.
        Random random = new Random(5);
        for (int i = 0; i < 20_000; i++)
        {
            short[] trytes = Enumerable.Range(0, random.Next(12)).Select((int _) => (short)random.Next(-T3.TryteMax, T3.TryteMax + 1)).ToArray();
            UnpackedText text = PackedText.Decode(trytes, (Packing)random.Next(10));
            Assert.InRange(text.Length, 0, trytes.Length);
        }
        Assert.False(PackedText.Decode([5, 6], Packing.Unicode).IsComplete);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(-123_456)]
    [InlineData(999_999)]
    public void CodedDecimal_ReadsLikeDecimal(int value)
    {
        int word = CodedDecimal.FromInt(value);
        Assert.Equal(value, CodedDecimal.ToInt(word));
        Assert.Equal(CodedDecimal.FromInt(-value), -word);
        Assert.True(T3.TryParse("0z" + Math.Abs(value), out int read));
        Assert.Equal(Math.Abs(word), read);
    }

    [Fact]
    public void CodedDecimal_HasSixDigits()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CodedDecimal.FromInt(1_000_000));
    }

    /// <summary>An ordinary sum of two coded numbers with the same sign, put right: DAA of the processor.</summary>
    [Fact]
    public void AfterASum_TheDigitsArePutRight()
    {
        Random random = new Random(29);
        (int, int)[] edges = [(0, 0), (9, 1), (999_999, 1), (999_999, 999_999), (499_999, 500_001), (505_050, 505_050), (99_999, 900_001), (888_888, 111_111)];
        foreach ((int a, int b) in edges.Concat(Enumerable.Range(0, 20_000).Select((int _) => (random.Next(1_000_000), random.Next(1_000_000)))))
        {
            foreach (int sign in new[] { 1, -1 })
            {
                for (int more = 0; more <= 1; more++)
                {
                    int sum = T3.Add(sign * CodedDecimal.FromInt(a), sign * CodedDecimal.FromInt(b), sign * more, out int carry);
                    int word = CodedDecimal.Adjust(sum, carry != 0 ? carry : Math.Sign(sum), true, out int decimalCarry);
                    Assert.Equal((a + b + more) / 1_000_000 * sign, decimalCarry);
                    Assert.Equal(CodedDecimal.FromInt((a + b + more) % 1_000_000 * sign), word);
                }
            }
        }
    }

    /// <summary>An ordinary difference: DAS.</summary>
    [Fact]
    public void AfterADifference_TheDigitsArePutRight()
    {
        Random random = new Random(30);
        (int, int)[] edges = [(0, 0), (9, 10), (100_000, 1), (1, 100_000), (999_999, 0), (0, 999_999), (500_000, 499_999)];
        foreach ((int a, int b) in edges.Concat(Enumerable.Range(0, 20_000).Select((int _) => (random.Next(1_000_000), random.Next(1_000_000)))))
        {
            Assert.Equal(CodedDecimal.FromInt(a - b), CodedDecimal.Adjust(CodedDecimal.FromInt(a) - CodedDecimal.FromInt(b), Math.Sign(a - b), false, out int over));
            Assert.Equal(0, over);
        }
    }

    private static void AssertSelf(string text, params PackedPart[] parts)
    {
        short[] trytes = PackedText.EncodeSelf(parts);
        UnpackedText back = PackedText.Decode(trytes, Packing.Base64Dense);
        Assert.Equal((text, trytes.Length, true), (back.Text, back.Length, back.IsComplete));
    }

    private static int[] Points(string text)
    {
        return text.EnumerateRunes().Select((System.Text.Rune rune) => rune.Value).ToArray();
    }

    private static short[] Trytes(JsonElement item)
    {
        return item.GetProperty("trytes").EnumerateArray().Select((JsonElement t) => t.GetInt16()).ToArray();
    }

    private static JsonElement Load([CallerFilePath] string here = "")
    {
        string file = Path.Combine(Path.GetDirectoryName(here)!, "..", "shared", "packed-text.json");
        return JsonDocument.Parse(File.ReadAllText(file)).RootElement;
    }
}
