using TernarySim.Toolchain.Formats;

namespace TernarySim.Toolchain.Tests.Asm;

public sealed class FormatTests
{
    private static ExecutableFile Sample()
    {
        return new ExecutableFile
        {
            Image = [1, -9841, 9841, 100, 0, 5],
            EntryOffset = 2,
            TextSize = 4,
            BssSize = 20000,
            Relocations = [3],
        };
    }

    [Fact]
    public void Executable_round_trips()
    {
        short[] file = Sample().ToTrytes();
        Assert.Equal(27 + 6 + 2, file.Length);
        Assert.Equal(84, file[0]);
        Assert.Equal(88, file[1]);
        ExecutableFile back = ExecutableFile.Parse(file);
        Assert.Equal(Sample().Image, back.Image);
        Assert.Equal(2, back.EntryOffset);
        Assert.Equal(4, back.TextSize);
        Assert.Equal(20000, back.BssSize);
        Assert.Equal(6561, back.StackSize);
        Assert.Equal([3], back.Relocations);
        Assert.Equal(1100, back.RelocateTo(1000)[3]);
    }

    [Theory]
    [InlineData(0, 85, "TX header")]
    [InlineData(2, 2, "version")]
    [InlineData(4, 6, "entry point")]
    [InlineData(6, 7, "promises")]
    [InlineData(9, -2, "negative")]
    [InlineData(12, 2, "promises")]
    [InlineData(14, 7, "text size")]
    [InlineData(33, 5, "relocation 0")]
    public void Damaged_executable_is_refused(int index, int value, string expected)
    {
        short[] file = Sample().ToTrytes();
        file[index] = (short)value;
        InvalidDataException error = Assert.Throws<InvalidDataException>(() => ExecutableFile.Parse(file));
        Assert.Contains(expected, error.Message);
    }

    [Fact]
    public void Truncated_executable_is_refused()
    {
        short[] file = Sample().ToTrytes();
        Assert.Throws<InvalidDataException>(() => ExecutableFile.Parse(file.AsSpan(0, 10)));
        Assert.Throws<InvalidDataException>(() => ExecutableFile.Parse(file.AsSpan(0, file.Length - 1)));
    }

    [Fact]
    public void Symbols_look_up_both_ways_after_a_round_trip()
    {
        SymbolFile symbols = SymbolFile.Parse("F 1 my file.c\nF 2 b.asm\nL 0 2 1\nL 27 1 12\nL 30 1 13\nL 40 1 12\nL 50 0 0\nS 27 main\nS 27 alias\nS 60 data\n");
        symbols = SymbolFile.Parse(symbols.ToText());
        Assert.Equal(("b.asm", 1), symbols.LineAt(26));
        Assert.Equal(("my file.c", 12), symbols.LineAt(29));
        Assert.Null(symbols.LineAt(50));
        Assert.Null(symbols.LineAt(-1));
        Assert.Equal([27, 40], symbols.OffsetsOfLine("MY FILE.C", 12));
        Assert.Empty(symbols.OffsetsOfLine("my file.c", 99));
        Assert.Equal(("main", 27), symbols.SymbolAt(59));
        Assert.Null(symbols.SymbolAt(26));
        Assert.Equal(60, symbols.Find("data"));
        Assert.Null(symbols.Find("nothing"));
    }

    [Theory]
    [InlineData("L 5 1 1")]
    [InlineData("S five main")]
    [InlineData("Q 1 2")]
    public void Damaged_symbol_file_is_refused(string text)
    {
        Assert.Throws<InvalidDataException>(() => SymbolFile.Parse(text));
    }

    /// <summary>The message goes into the log, and the file may be one endless line.</summary>
    [Fact]
    public void A_damaged_symbol_file_is_quoted_only_in_part()
    {
        InvalidDataException error = Assert.Throws<InvalidDataException>(() => SymbolFile.Parse("F 1 a.c\nxyz" + new string('q', 100_000)));
        Assert.Contains("line 2 is \"xyzqqq", error.Message);
        Assert.InRange(error.Message.Length, 60, 200);
    }
}
