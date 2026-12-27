namespace TernarySim.Storage.Tests;

public sealed class TryteTextTests
{
    [Fact]
    public void Encode_gives_one_code_point_per_tryte()
    {
        Assert.Equal(new short[] { 65, 0xE9, 0x2550, 10 }, TryteText.Encode("A\u00E9\u2550\n"));
    }

    [Theory]
    [InlineData("a\r\nb", "a\nb")]
    [InlineData("a\rb", "a\rb")]
    [InlineData("\uFEFFabc", "abc")]
    [InlineData("x\U0001F600y", "x?y")]
    [InlineData("x\u3042y", "x?y")]
    [InlineData("", "")]
    public void Encode_normalises(string input, string expected)
    {
        Assert.Equal(expected, TryteText.Decode(TryteText.Encode(input)));
    }

    [Fact]
    public void A_broken_surrogate_pair_becomes_one_question_mark()
    {
        // Not a theory row: the test runner itself rewrites a lone surrogate in inline data.
        Assert.Equal("x?y", TryteText.Decode(TryteText.Encode("x" + (char)0xD800 + "y")));
    }

    [Fact]
    public void Limit_is_the_largest_tryte()
    {
        Assert.Equal(new short[] { 9841, 63 }, TryteText.Encode("\u2671\u2672"));
        Assert.Equal("?A", TryteText.Decode(new short[] { -5, 65 }));
    }
}
