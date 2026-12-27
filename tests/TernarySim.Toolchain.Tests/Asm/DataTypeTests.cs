using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.C;
using TernarySim.Toolchain.Formats;
using TernarySim.Toolchain.Tests.C;

namespace TernarySim.Toolchain.Tests.Asm;

/// <summary>The symbol file says what stands in the data of a program, so that memory can be shown the way the program means it.</summary>
public sealed class DataTypeTests
{
    private static AssemblyOutput Assemble(string text)
    {
        return Assembler.Assemble([new SourceText("test.asm", text)], new AssemblerOptions());
    }

    /// <summary>One line per record: the nearest name, the distance to it, and the type.</summary>
    private static string TypesOf(AssemblyOutput output)
    {
        Assert.True(output.Success, string.Join("\n", output.Diagnostics));
        SymbolFile symbols = output.Symbols!;
        return string.Join('\n', symbols.Types.Select((TypeRecord type) =>
        {
            (string Name, int Offset)? near = symbols.SymbolAt(type.Offset);
            string place = near is null ? $"{type.Offset}" : near.Value.Offset == type.Offset ? near.Value.Name : $"{near.Value.Name}+{type.Offset - near.Value.Offset}";
            return $"{place}: {type.Repeat} x {string.Join(", ", type.Groups.Select((TypeGroup group) => $"{group.Kind.Name()} {group.Count}"))}";
        }));
    }

    private static string InData(string lines)
    {
        return TypesOf(Assemble(".data\n" + lines + "\n"));
    }

    private static string OfC(string text)
    {
        CompilerOutput compiled = CProgram.Compile(text);
        Assert.True(compiled.Success, string.Join("\n", compiled.Diagnostics));
        return TypesOf(Assembler.Assemble([new SourceText("test.asm", compiled.Assembly)], new AssemblerOptions { EntrySymbol = "main" }));
    }

    [Theory]
    [InlineData("a: .word 1, 2, 3", "a: 1 x word 3")]
    [InlineData("a: .float 0.5, 2", "a: 1 x float 2")]
    [InlineData("a: .tcd 1995", "a: 1 x tcd 1")]
    [InlineData("a: .asciz \"hello\"", "a: 1 x char 6")]
    [InlineData("a: .tryte 13, \"hello\", 0", "a: 1 x char 7")]
    [InlineData("a: .pack ascii, \"hello\"", "a: 1 x ascii 4")]
    [InlineData("a: .pack self, upper, \"HELLO\"", "a: 1 x self 5")]
    [InlineData("a: .tryte 1, 2, 3", "")]
    [InlineData("a: .space 20", "")]
    public void TheDirectiveTells(string line, string want)
    {
        Assert.Equal(want, InData(line));
    }

    [Fact]
    public void LinesOfOneKindAreOneRecord_AndAGapEndsIt()
    {
        Assert.Equal("a: 1 x word 5\nc: 1 x word 1\nd: 1 x word 1\nd+2: 1 x float 1",
            InData("a: .word 1, 2\n.word 3\nb: .word 4, 5\n.space 2\nc: .word 6\n.align 1\nd: .word 7\n.float 1.5"));
    }

    [Fact]
    public void TheTypeDirectiveWinsOverWhatFollows()
    {
        Assert.Equal("a: 1 x word 1, char 4\nb: 1 x word 1\nroom: 10 x float 1, trit 2",
            InData("a: .type word, char, 4\n.word 7\n.tryte \"abc\", 0\nb: .word 1\n.bss\nroom: .type 10, float, trit, 2\n.space 40"));
    }

    [Theory]
    [InlineData(".type", "kind of data")]
    [InlineData(".type wort", "wort")]
    [InlineData(".type word, 0", "1 to")]
    [InlineData(".type 10", "kind of data")]
    [InlineData(".type word, 3000000", "all memory")]
    public void Mistakes_AreExplained(string line, string part)
    {
        Diagnostic error = Assert.Single(Assemble(".data\n" + line + "\n").Diagnostics, (Diagnostic diagnostic) => diagnostic.IsError);
        Assert.Contains(part, error.Message);
    }

    [Fact]
    public void DroppedFunctionsLeaveNoTypes()
    {
        AssemblyOutput output = Assembler.Assemble([new SourceText("test.asm", """
            _start: MOV A, kept
                    HLT
                    .func kept
                    .data
            kept:   .word 1
                    .endfunc
                    .func gone
                    .data
            gone:   .type float
                    .word 2
                    .endfunc
            """)], new AssemblerOptions { DropUnused = true });
        Assert.Equal("kept: 1 x word 1", TypesOf(output));
    }

    [Fact]
    public void VariablesOfCHaveTheirDeclaredTypes()
    {
        Assert.Equal("""
            count: 1 x word 1
            ratio: 1 x float 1
            name: 1 x char 12
            grid: 1 x word 12
            next: 1 x pointer 1
            people: 5 x char 10, word 1, float 2, pointer 1
            """.ReplaceLineEndings("\n"),
            OfC("""
                struct person { char name[10]; int age; float size[2]; struct person *friend; };
                int count = 3;
                float ratio = 0.5;
                char name[12] = "Ada";
                int grid[3][4] = { 1 };
                int *next = &count;
                struct person people[5] = { { "Bob", 1 } };
                int main(void) { return count + *(int *)&ratio + name[0] + grid[0][0] + *next + people[1].age; }
                """));
    }

    [Fact]
    public void AnOverlayIsNotGuessedAt_AndALongTypeEndsInPlainTrytes()
    {
        string fields = string.Concat(Enumerable.Range(0, 30).Select((int i) => $"int w{i}; char c{i}; "));
        string types = OfC($$"""
            union both { int whole; char half[2]; };
            struct { int kind; union both value; } cell = { 1 };
            struct { {{fields}} } big[2] = { { 1 } };
            int main(void) { return cell.kind + big[0].w0; }
            """);
        Assert.Contains("cell: 1 x word 1, tryte 2", types);
        string line = Assert.Single(types.Split('\n'), (string text) => text.StartsWith("big: ", StringComparison.Ordinal));
        Assert.StartsWith("big: 2 x word 1, char 1, word 1", line);
        // 90 trytes, of which the first 19 fields take 29.
        Assert.EndsWith("word 1, tryte 61", line);
    }

    /// <summary>What costs a compiler nothing to declare must cost nothing to describe.</summary>
    [Fact]
    public void HugeAndEmptyTypesAreDescribedAtOnce()
    {
        string nested = string.Concat(Enumerable.Range(1, 19).Select((int i) => $"struct s{i} {{ struct s{i - 1} a, b; }}; "));
        string many = string.Concat(Enumerable.Range(0, 300).Select((int i) => $"struct s19 v{i}; struct {{ struct point p[250000]; }} w{i}; struct {{ struct nothing none[1000000]; int x; }} u{i}; "));
        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
        CompilerOutput output = CProgram.Compile($"struct nothing {{ }}; struct point {{ int x, y; }}; struct s0 {{ int x; }}; {nested} {many} int main(void) {{ return 0; }}");
        Assert.True(output.Success, string.Join("\n", output.Diagnostics.Take(3)));
        Assert.Contains(".type word, 524288\n", output.Assembly);
        Assert.Contains(".type word, 500000\n", output.Assembly);
        Assert.InRange(watch.ElapsedMilliseconds, 0, 3000);
    }

    [Fact]
    public void TheFileKeepsThem()
    {
        SymbolFile symbols = SymbolFile.Parse("S 27 people\nT 27 5 char 10 word 1\nT 90 1 base64dense 3\n");
        Assert.Equal("S 27 people\nT 27 5 char 10 word 1\nT 90 1 base64dense 3\n", symbols.ToText());
        Assert.Equal(60, symbols.Types[0].Size);
    }

    [Theory]
    [InlineData("T 27 5")]
    [InlineData("T 27 0 word 1")]
    [InlineData("T 27 1 word")]
    [InlineData("T 27 1 wort 1")]
    [InlineData("T 27 1 word -1")]
    public void DamagedRecords_AreRefused(string text)
    {
        Assert.Throws<InvalidDataException>(() => SymbolFile.Parse(text));
    }
}
