using TernarySim.Core;
using TernarySim.Toolchain.Asm;

namespace TernarySim.Toolchain.Tests.Asm;

/// <summary>.pack, .tcd, .float and numbers with a point.</summary>
public sealed class PackedDataTests
{
    [Theory]
    [InlineData(".pack upper, \"TERNARY\"", Packing.Upper, "TERNARY")]
    [InlineData(".PACK ascii, \"Hi\", 13, 10, '!'", Packing.Ascii, "Hi\r\n!")]
    [InlineData(".pack base64dense, \"TernarySimulator\"", Packing.Base64Dense, "TernarySimulator")]
    [InlineData(".pack bytes, 1, 2, 255", Packing.Bytes, "\u0001\u0002\u00FF")]
    [InlineData(".pack wide, \"a\\u{1F600}\"", Packing.Wide, "a\U0001F600")]
    [InlineData(".pack repeat, digits, \"000000000000\"", Packing.Digits, "000000000000")]
    [InlineData(".pack self, upper, \"ROOM \", digits, \"42\"", Packing.Base64Dense, "ROOM 42")]
    [InlineData(".pack self, repeat, ascii, \"------------\", unicode, 8364", Packing.Base64Dense, "------------\u20AC")]
    public void Pack_StoresWhatTheEncoderWrites(string line, Packing packing, string text)
    {
        short[] image = Data(line);
        UnpackedText back = PackedText.Decode(image, packing);
        Assert.Equal((text, image.Length, true), (back.Text, back.Length, back.IsComplete));
    }

    [Fact]
    public void Repeat_SavesMemory()
    {
        Assert.Equal([.. PackedText.Encode(Enumerable.Repeat((int)'-', 60).ToArray(), Packing.Ascii, true)], Data($".pack repeat, ascii, \"{new string('-', 60)}\""));
    }

    [Theory]
    [InlineData(".tcd 123456", "0z123456")]
    [InlineData(".tcd 40+2", "0z42")]
    public void Tcd_ReadsLikeDecimal(string line, string word)
    {
        Assert.True(T3.TryParse(word, out int expected));
        short[] image = Data(line);
        Assert.Equal(expected, T3.Join(image[0], image[1]));
    }

    [Theory]
    [InlineData(".float 3.14159", "3.14159")]
    [InlineData(".float -6.02e13", "-6.02e13")]
    [InlineData(".float 1e-5", "1e-5")]
    [InlineData(".float 2E+3", "2000")]
    [InlineData(".float 7", "7")]
    [InlineData(".float -7", "-7")]
    [InlineData(".float 0.0", "0")]
    [InlineData(".word 2.5", "2.5")]
    [InlineData(".word -(2.5)", "-2.5")]
    [InlineData(".equ half, 0.5\n.word half", "0.5")]
    [InlineData(".equ half, 0.5\n.float -half", "-0.5")]
    [InlineData(".equ n, 40\n.float n+2", "42")]
    public void Float_IsTheWordOfTernC(string line, string value)
    {
        Assert.True(TernaryFloat.TryParse(value, out int expected));
        short[] image = Data(line);
        Assert.Equal(expected, T3.Join(image[0], image[1]));
    }

    [Fact]
    public void Float_CanBeAnOperand()
    {
        AssemblyOutput output = Assemble("_start:\n    MOV A, 3.14\n    HLT\n");
        Assert.True(output.Success, string.Join("\n", output.Diagnostics));
        TernaryFloat.TryParse("3.14", out int word);
        Assert.Equal(word, T3.Join(output.Program!.Image[1], output.Program.Image[2]));
    }

    [Theory]
    [InlineData("bits(5)", 10)]
    [InlineData("BITS(255)", 3280)]
    [InlineData("bits(-1)", 193_710_244)]
    [InlineData("bits(n*2)+1", 31)]
    public void Bits_PutsOneBitInEachTrit(string expression, int value)
    {
        short[] image = Data($".equ n, 5\n.word {expression}");
        Assert.Equal(value, T3.Join(image[0], image[1]));
    }

    [Theory]
    [InlineData(".word bits(262144)", "18 bits")]
    [InlineData(".word bits(later)\nlater:", "known")]
    [InlineData(".word bits(1.5)", "whole")]
    [InlineData(".pack roman, \"X\"", "roman")]
    [InlineData(".pack", "base64dense")]
    [InlineData(".pack upper", "text")]
    [InlineData(".pack upper, \"abc\"", "'a'")]
    [InlineData(".pack upper, \"A\", digits, \"1\"", "self")]
    [InlineData(".pack upper, \"ABC   DEF\"", "self")]
    [InlineData(".pack ascii, later\nlater:", "known")]
    [InlineData(".tcd 1000000", "999999")]
    [InlineData(".tcd later\nlater:", "known")]
    [InlineData(".tcd 1.5", "whole")]
    [InlineData(".float later\nlater:", "known")]
    [InlineData(".float \"1\"", "number")]
    [InlineData(".float 1e99", "large")]
    [InlineData(".word 1.5 + 1", "whole numbers")]
    [InlineData(".word 2 * 1.5", "whole numbers")]
    [InlineData(".tryte 1.5", "word")]
    [InlineData(".space 2.0", "whole")]
    [InlineData(".word 1.2.3", "not a number")]
    [InlineData(".word 1e", "not a number")]
    [InlineData(".asciz \"\\u{1F600}\"", "does not fit in a tryte")]
    public void Mistakes_AreExplained(string line, string part)
    {
        AssemblyOutput output = Assemble(".data\n" + line + "\n");
        Diagnostic error = Assert.Single(output.Diagnostics, (Diagnostic diagnostic) => diagnostic.IsError);
        Assert.Contains(part, error.ToString());
    }

    private static short[] Data(string line)
    {
        AssemblyOutput output = Assemble(".data\n" + line + "\n");
        Assert.True(output.Success, string.Join("\n", output.Diagnostics));
        return output.Program!.Image[output.Program.TextSize..];
    }

    private static AssemblyOutput Assemble(string text)
    {
        return Assembler.Assemble([new SourceText("test.asm", text)], new AssemblerOptions());
    }
}
