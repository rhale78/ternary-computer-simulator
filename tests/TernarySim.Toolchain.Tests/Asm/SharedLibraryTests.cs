using TernarySim.Core;
using TernarySim.Isa;
using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.Formats;

namespace TernarySim.Toolchain.Tests.Asm;

/// <summary>Names that live in a shared library: docs/spec/14-shared-libraries.md.</summary>
public sealed class SharedLibraryTests
{
    private static readonly LibraryReference Math = new("MATH", "1.0.0", 4711, 9, new Dictionary<string, LibraryName>
    {
        ["square"] = new(LibraryPart.Shared, 300),
        ["table"] = new(LibraryPart.Shared, 20),
        ["count"] = new(LibraryPart.Own, 4),
    });

    private static readonly LibraryReference Text = new("TEXT", "2.1.0", 815, 2, new Dictionary<string, LibraryName>
    {
        ["print"] = new(LibraryPart.Shared, 60),
        ["column"] = new(LibraryPart.Own, 0),
    });

    private static AssemblyOutput Run(string text, bool isLibrary = false)
    {
        return Assembler.Assemble([new SourceText("test.asm", text)], new AssemblerOptions { Libraries = [Math, Text], IsLibrary = isLibrary });
    }

    private static ExecutableFile Build(string text, bool isLibrary = false)
    {
        AssemblyOutput output = Run(text, isLibrary);
        Assert.True(output.Success, string.Join("\n", output.Diagnostics));
        return output.Program!;
    }

    private static string OnlyError(string text, bool isLibrary = false)
    {
        AssemblyOutput output = Run(text, isLibrary);
        Assert.False(output.Success);
        return Assert.Single(output.Diagnostics, diagnostic => diagnostic.IsError).ToString();
    }

    private static int WordAt(ExecutableFile program, int offset)
    {
        return T3.Join(program.Image[offset], program.Image[offset + 1]);
    }

    [Fact]
    public void A_call_into_a_library_is_long_and_counts_as_if_both_stood_at_0()
    {
        ExecutableFile program = Build("""
            _start: CALL square
                    JMP  print
            """);
        Assert.Equal(6, program.Image.Length);
        Assert.Equal(300 - 3, WordAt(program, 1));
        Assert.Equal(60 - 6, WordAt(program, 4));
        Assert.Equal(Form.L, Instruction.Decode(program.Image[0], program.Image[1], program.Image[2]).Form);
        Assert.Empty(program.Relocations);
        Assert.Equal([1], program.Libraries[0].Calls);
        Assert.Equal([4], program.Libraries[1].Calls);
        Assert.Equal(("MATH", "1.0.0", 4711), (program.Libraries[0].Name, program.Libraries[0].Version, program.Libraries[0].Checksum));
    }

    [Fact]
    public void Addresses_and_variables_of_a_library_have_lists_of_their_own()
    {
        ExecutableFile program = Build("""
            _start: MOV  A, table+2
                    LD   B, [count]
                    LD   C, [mine]
                    .data
            mine:   .word square
                    .word count+2
                    .word mine
            """);
        Assert.Equal([1, 9], program.Libraries[0].Addresses);
        Assert.Equal([4, 11], program.Libraries[0].Variables);
        Assert.Equal([7, 13], program.Relocations);
        Assert.Equal(22, WordAt(program, 1));
        Assert.Equal(4, WordAt(program, 4));
        Assert.Equal(300, WordAt(program, 9));
        Assert.Equal(6, WordAt(program, 11));
    }

    /// <summary>The value of a constant was kept as a bare number, and the second use of the name went to a wrong place without a word.</summary>
    [Fact]
    public void Another_name_for_a_name_of_a_library_works_every_time()
    {
        ExecutableFile program = Build("""
                    .equ sq, square
                    .equ alias, count+2
            _start: CALL sq
                    CALL sq
                    LD   A, [alias]
                    LD   B, [alias]
            """);
        Assert.Equal([1, 4], program.Libraries[0].Calls);
        Assert.Equal([7, 10], program.Libraries[0].Variables);
        Assert.Equal(300 - 6, WordAt(program, 4));
    }

    [Theory]
    [InlineData(" .bss\n .space square")]
    [InlineData(" .data\n .align count")]
    public void The_address_in_a_library_is_no_number(string text)
    {
        Assert.Contains("plain constant", OnlyError("_start: CALL print\n" + text), StringComparison.Ordinal);
    }

    [Fact]
    public void A_library_nobody_uses_is_not_in_the_program()
    {
        ExecutableFile program = Build("_start: CALL print");
        LibraryUse only = Assert.Single(program.Libraries);
        Assert.Equal("TEXT", only.Name);
    }

    [Fact]
    public void A_name_of_the_program_hides_the_one_of_the_library()
    {
        ExecutableFile program = Build("""
            _start: CALL square
            square: RET
            """);
        Assert.Empty(program.Libraries);
    }

    [Theory]
    [InlineData("_start: BR3 square, square", "another library")]
    [InlineData("_start: MOV A, square-count", "different parts")]
    [InlineData("_start: MOV A, square-_start", "different parts")]
    [InlineData("_start: CALL.I square", "another library")]
    public void What_the_loader_cannot_do_is_an_error(string text, string expected)
    {
        Assert.Contains(expected, OnlyError(text), StringComparison.Ordinal);
    }

    [Fact]
    public void The_distance_between_two_names_of_one_part_is_a_number()
    {
        ExecutableFile program = Build("_start: MOV A, square-table");
        Assert.Equal(280, program.Image[1]);
        Assert.Empty(program.Libraries);
    }

    [Fact]
    public void In_a_library_the_variables_count_from_their_own_beginning()
    {
        ExecutableFile program = Build("""
            add:    LD   B, [__base]
                    LD   A, [B+second-first]
                    RET
            __base: .word 0
                    .data
            first:  .word add
            second: .word third
                    .bss
            third:  .space 2
            """, true);
        Assert.Equal([1], program.Relocations);
        Assert.Equal([program.TextSize], program.SharedAddresses);
        Assert.Equal([program.TextSize + 2], program.OwnAddresses);
        Assert.Equal(0, WordAt(program, program.TextSize));
        Assert.Equal(4, WordAt(program, program.TextSize + 2));
    }

    [Theory]
    [InlineData("LD A, [count2]")]
    [InlineData("MOV A, count2+1")]
    [InlineData(".word count2")]
    public void The_shared_part_of_a_library_may_not_know_where_a_variable_is(string line)
    {
        string error = OnlyError($"""
            read:   {line}
                    RET
                    .data
            count2: .word 1
            """, true);
        Assert.Contains("read", error, StringComparison.Ordinal);
        Assert.Contains("base word", error, StringComparison.Ordinal);
    }
}
