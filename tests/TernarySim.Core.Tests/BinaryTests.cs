using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using TernarySim.Core.Binary;

namespace TernarySim.Core.Tests;

/// <summary>The C# side of docs/spec/12-binary.md against the cases that all sides share.</summary>
public class BinaryTests
{
    private static readonly JsonElement Cases = Load();

    [Fact]
    public void TritFiles_BothWays()
    {
        foreach (JsonElement item in All("trb"))
        {
            short[] trytes = Trytes(item.GetProperty("trytes"));
            byte[] file = Hex(item, "file");
            Assert.Equal(file, TritFile.Write(trytes));
            Assert.Equal(trytes, TritFile.Read(file, out TritFileKind kind));
            Assert.Equal(item.GetProperty("kind").GetInt32(), (int)kind);
            Assert.Equal(trytes.Length, TritFile.TrytesIn(file.Length));
        }
    }

    [Fact]
    public void DamagedTritFiles_AreRefused()
    {
        foreach (JsonElement item in All("badTrb"))
        {
            byte[] file = Hex(item, "file");
            Assert.True(Refused(() => TritFile.Read(file, out _)), item.GetProperty("why").GetString());
        }
    }

    [Fact]
    public void AnySingleDamage_IsNoticed()
    {
        short[] trytes = [.. Enumerable.Range(0, 23).Select(i => (short)(i * 700 - 7000))];
        byte[] file = TritFile.Write(trytes);
        for (int i = 0; i < file.Length * 8; i++)
        {
            byte[] damaged = [.. file];
            damaged[i / 8] ^= (byte)(1 << (i % 8));
            // The kind is a hint: another valid one is no damage that a reader could see.
            bool otherKind = i / 8 == 4 && damaged[4] <= 3;
            Assert.Equal(!otherKind, Refused(() => TritFile.Read(damaged, out _)));
        }
        for (int length = 0; length < file.Length; length++)
        {
            Assert.True(Refused(() => TritFile.Read(file.AsSpan(0, length), out _)));
        }
    }

    [Fact]
    public void TheLargestCount_FitsAWordOfTheMachine()
    {
        Assert.InRange(TritFile.BytesFor(TritFile.MostTrytes), 0, T3.WordMax);
        Assert.Throws<ArgumentOutOfRangeException>(() => TritFile.BytesFor(TritFile.MostTrytes + 1));
        Assert.True((9L * (TritFile.MostTrytes + 1) + 4) / 5 > T3.WordMax);
    }

    [Fact]
    public void RandomTrytes_SurviveEveryForm()
    {
        Random random = new(12);
        for (int length = 0; length < 60; length++)
        {
            short[] trytes = [.. Enumerable.Range(0, length).Select(_ => (short)random.Next(-T3.TryteMax, T3.TryteMax + 1))];
            byte[] bytes = [.. Enumerable.Range(0, length).Select(_ => (byte)random.Next(256))];
            Assert.Equal(trytes, TritFile.Read(TritFile.Write(trytes), out _));
            Assert.Equal(bytes, Codings.FromPacked(Codings.ToPacked(bytes)));
            Assert.Equal(bytes, Codings.FromHex(Codings.ToHex(bytes, true)));
            Assert.Equal(bytes, Codings.FromBase64(Codings.ToBase64(bytes, true)));
        }
    }

    [Fact]
    public void Integers()
    {
        foreach (JsonElement item in All("integers"))
        {
            byte[] bytes = Hex(item, "hex");
            BigInteger value = Big(item, "value");
            bool signed = item.GetProperty("signed").GetBoolean();
            bool big = item.GetProperty("big").GetBoolean();
            Assert.Equal(value, Numbers.ReadInteger(bytes, signed, big));
            byte[] back = new byte[bytes.Length];
            Assert.True(Numbers.TryWriteInteger(value, back, signed, big));
            Assert.Equal(bytes, back);
        }
        foreach (JsonElement item in All("integersUnfit"))
        {
            byte[] bytes = [.. Enumerable.Repeat((byte)77, item.GetProperty("size").GetInt32())];
            Assert.False(Numbers.TryWriteInteger(Big(item, "value"), bytes, item.GetProperty("signed").GetBoolean(), false));
            Assert.All(bytes, one => Assert.Equal(77, one));
        }
    }

    [Fact]
    public void Reals()
    {
        foreach (JsonElement item in All("reals"))
        {
            byte[] bytes = Hex(item, "hex");
            RealResult result = Numbers.ReadReal(bytes, true, out int word);
            Assert.Equal((item.GetProperty("kind").GetString(), item.GetProperty("word").GetInt32()), (Name(result), word));
            Array.Reverse(bytes);
            Assert.Equal(result, Numbers.ReadReal(bytes, false, out int same));
            Assert.Equal(word, same);
        }
        foreach (JsonElement item in All("floats"))
        {
            foreach ((string form, int size) in new[] { ("half", 2), ("single", 4), ("double", 8) })
            {
                byte[] bytes = new byte[size];
                RealResult result = Numbers.WriteReal(item.GetProperty("word").GetInt32(), bytes, true);
                Assert.Equal((item.GetProperty(form).GetString(), item.GetProperty(form + "Kind").GetString()), (Codings.ToHex(bytes), Name(result)));
            }
        }
    }

    [Fact]
    public void RealsWithMoreDigits()
    {
        foreach (JsonElement item in All("realsToWide"))
        {
            BigInteger most = (BigInteger.Pow(3, 18 * item.GetProperty("words").GetInt32()) - 1) / 2;
            Numbers.ReadWide(Hex(item, "hex"), true, item.GetProperty("base").GetInt32(), most, out BigInteger digits, out int exponent, out bool exact);
            Assert.Equal((Big(item, "digits"), item.GetProperty("exponent").GetInt32(), item.GetProperty("exact").GetBoolean()), (digits, exponent, exact));
        }
        foreach (JsonElement item in All("wideToReals"))
        {
            foreach ((string form, int size) in new[] { ("single", 4), ("double", 8) })
            {
                byte[] bytes = new byte[size];
                RealResult result = Numbers.WriteWide(Big(item, "digits"), item.GetProperty("base").GetInt32(), item.GetProperty("exponent").GetInt32(), bytes, true);
                Assert.Equal((item.GetProperty(form).GetString(), item.GetProperty(form + "Kind").GetString()), (Codings.ToHex(bytes), Name(result)));
            }
        }
    }

    [Fact]
    public void Texts()
    {
        foreach (JsonElement item in All("texts"))
        {
            short[] text = ByteText.Decode(Hex(item, "hex"), Code(item), out TextLoss loss);
            Assert.Equal(Trytes(item.GetProperty("points")), text);
            Assert.Equal((item.GetProperty("broken").GetInt32(), item.GetProperty("foreign").GetInt32()), (loss.Broken, loss.Foreign));
            Assert.Equal(loss.Count == 0, loss.First < 0);
        }
        foreach (JsonElement item in All("textWrites"))
        {
            byte[] bytes = ByteText.Encode(Trytes(item.GetProperty("points")), Code(item), out TextLoss loss);
            Assert.Equal((item.GetProperty("hex").GetString(), item.GetProperty("foreign").GetInt32()), (Codings.ToHex(bytes), loss.Foreign));
        }
    }

    [Fact]
    public void ACharacterCutOffAtTheEnd_IsStillText()
    {
        byte[] euro = [0x41, 0xE2, 0x82, 0xAC];
        Assert.True(ByteText.LooksLikeText(euro, false));
        Assert.True(ByteText.LooksLikeText(euro.AsSpan(0, 3), true));
        Assert.False(ByteText.LooksLikeText(euro.AsSpan(0, 3), false));
        Assert.False(ByteText.LooksLikeText([0x41, 0xE2, 0x41], true));
        Assert.False(ByteText.LooksLikeText([0x41, 0x80], true));
        Assert.False(ByteText.LooksLikeText([0x41, 0], true));
    }

    [Fact]
    public void CheckSums()
    {
        foreach (JsonElement item in All("sums"))
        {
            byte[] unit = Hex(item, "hex");
            byte[] bytes = [.. Enumerable.Repeat(unit, item.GetProperty("times").GetInt32()).SelectMany(one => one)];
            Assert.Equal(item.GetProperty("crc32").GetString(), Sums.Crc32(bytes).ToString("x8", CultureInfo.InvariantCulture));
            Assert.Equal(item.GetProperty("internet").GetInt32(), Sums.Internet(bytes));
            Assert.Equal(item.GetProperty("sha256").GetString(), Sums.Sha256(bytes));
        }
    }

    [Fact]
    public void WrittenOutAndPacked()
    {
        foreach (JsonElement item in All("codings"))
        {
            byte[] bytes = Hex(item, "hex");
            Assert.Equal(item.GetProperty("base64").GetString(), Codings.ToBase64(bytes));
            Assert.Equal(bytes, Codings.FromBase64(item.GetProperty("base64").GetString()!));
            Assert.Equal(bytes, Codings.FromHex(item.GetProperty("hex").GetString()!));
        }
        foreach (JsonElement item in All("packed"))
        {
            byte[] bytes = Hex(item, "hex");
            Assert.Equal(Trytes(item.GetProperty("trytes")), Codings.ToPacked(bytes));
            Assert.Equal(bytes, Codings.FromPacked(Trytes(item.GetProperty("trytes"))));
        }
        Assert.All(All("badHex"), item => Assert.True(Refused(() => Codings.FromHex(item.GetString()!)), item.GetRawText()));
        Assert.All(All("badBase64"), item => Assert.True(Refused(() => Codings.FromBase64(item.GetString()!)), item.GetRawText()));
        Assert.All(All("badPacked"), item => Assert.True(Refused(() => Codings.FromPacked(Trytes(item))), item.GetRawText()));
        // A repeat mark, which only the reader of texts knows.
        Assert.True(Refused(() => Codings.FromPacked([1, 1, 1, 1, 17003 - 19683, 0])));
    }

    private static bool Refused(Action action)
    {
        try
        {
            action();
            return false;
        }
        catch (InvalidDataException)
        {
            return true;
        }
    }

    private static string Name(RealResult result)
    {
        return result switch
        {
            RealResult.Infinite => "infinity",
            RealResult.NotANumber => "nan",
            _ => result.ToString().ToLowerInvariant(),
        };
    }

    private static TextCode Code(JsonElement item)
    {
        return item.GetProperty("form").GetString() switch
        {
            "utf8" => TextCode.Utf8,
            "utf16" => TextCode.Utf16,
            "utf16be" => TextCode.Utf16BigEnd,
            "latin1" => TextCode.Latin1,
            _ => TextCode.Cp437,
        };
    }

    private static List<JsonElement> All(string name)
    {
        List<JsonElement> all = [.. Cases.GetProperty(name).EnumerateArray()];
        Assert.NotEmpty(all);
        return all;
    }

    private static byte[] Hex(JsonElement item, string name)
    {
        return Convert.FromHexString(item.GetProperty(name).GetString()!);
    }

    private static BigInteger Big(JsonElement item, string name)
    {
        return BigInteger.Parse(item.GetProperty(name).GetString()!, CultureInfo.InvariantCulture);
    }

    private static short[] Trytes(JsonElement list)
    {
        return [.. list.EnumerateArray().Select(value => value.GetInt16())];
    }

    private static JsonElement Load([CallerFilePath] string here = "")
    {
        return JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "shared", "binary-cases.json"))).RootElement;
    }
}
