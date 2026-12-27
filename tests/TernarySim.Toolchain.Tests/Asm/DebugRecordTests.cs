using TernarySim.Isa;
using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.Formats;

namespace TernarySim.Toolchain.Tests.Asm;

public sealed class DebugRecordTests
{
    private const string Sample = """
        F 1 a.c
        L 0 1 1
        S 0 add
        S 40 table
        P 0
        V a i p
        V b *#1 p
        V sum i l 3 9
        V calls i s 2 9 add__calls
        W 6 2 A
        W 9 2 X 0 -
        W 12 2 =-5 1 &table+4
        W 15 2 ? 1 -8
        E 20
        Y 0 #1 s 5 node value 0 i tag 2 c next 3 *#1
        G 40 [3]*#1

        """;

    /// <summary>Written the way the file has it: V records carry the offset too.</summary>
    private static string Text => Sample.ReplaceLineEndings("\n").Replace("V ", "V 0 ");

    [Fact]
    public void Records_of_the_debugger_survive_a_round_trip()
    {
        SymbolFile symbols = SymbolFile.Parse(Text);
        Assert.Equal(Text, symbols.ToText());
        Assert.Equal(12, symbols.Notes.Count);
    }

    [Fact]
    public void A_function_knows_its_variables_and_where_they_are()
    {
        DebugRecords debug = SymbolFile.Parse(Text).Debug;
        FunctionRecord function = Assert.Single(debug.Functions);
        Assert.Equal(("add", 0, 20), (function.Name, function.Offset, function.End));
        Assert.Same(function, debug.At(19));
        Assert.Null(debug.At(20));
        Assert.Equal(["a", "b", "sum", "calls"], function.Variables.Select(variable => variable.Name));
        Assert.Equal([true, true, false, false], function.Variables.Select(variable => variable.IsParameter));

        VariableRecord a = function.Variables[0];
        Assert.Equal(new VariablePlace(StorageKind.Stack, 2), a.PlaceAt(0));
        Assert.Equal(new VariablePlace(StorageKind.Unknown), a.PlaceAt(9));
        VariableRecord b = function.Variables[1];
        Assert.Equal(new VariablePlace(StorageKind.Stack, 4), b.PlaceAt(11));
        Assert.Equal(new VariablePlace(StorageKind.Address, 4, "table"), b.PlaceAt(12));
        Assert.Equal(new VariablePlace(StorageKind.Stack, -8), b.PlaceAt(19));
        VariableRecord sum = function.Variables[2];
        Assert.Equal(StorageKind.Unset, sum.PlaceAt(5).Kind);
        Assert.Equal(new VariablePlace(StorageKind.Register, (int)Reg.A), sum.PlaceAt(6));
        Assert.Equal(new VariablePlace(StorageKind.Register, (int)Reg.X), sum.PlaceAt(11));
        Assert.Equal(new VariablePlace(StorageKind.Constant, -5), sum.PlaceAt(12));
        Assert.Equal(StorageKind.Unset, sum.PlaceAt(15).Kind);
        Assert.True(sum.IsVisibleIn(9));
        Assert.False(sum.IsVisibleIn(10));
        Assert.Equal(new VariablePlace(StorageKind.Static, 0, "add__calls"), function.Variables[3].PlaceAt(0));

        StructRecord node = debug.Structs["#1"];
        Assert.Equal(("node", false, 5), (node.Name, node.IsUnion, node.Size));
        Assert.Equal([new MemberRecord("value", 0, "i"), new MemberRecord("tag", 2, "c"), new MemberRecord("next", 3, "*#1")], node.Members);
        Assert.Equal("[3]*#1", debug.GlobalTypes[40]);
    }

    [Theory]
    [InlineData("i", 2)]
    [InlineData("t", 1)]
    [InlineData("*c", 2)]
    [InlineData("[3][2]c", 6)]
    [InlineData("[4]#1", 20)]
    [InlineData("#9", 0)]
    [InlineData("x", 0)]
    [InlineData("[2", 0)]
    [InlineData("[99999999][99999999]i", 193710244)]
    public void Types_have_a_size(string type, int size)
    {
        Assert.Equal(size, SymbolFile.Parse(Text).Debug.SizeOf(type));
    }

    /// <summary>The records only help. A file with nonsense in them still gives lines and names.</summary>
    [Theory]
    [InlineData("W 3 0 A\nE 5\n")]
    [InlineData("P 0 f\nV 0 a\nW 1 7 A\nW 1 x A 0\nW 1 -1 A\nE 5\n")]
    [InlineData("Y 0 #1 s\nY 0 #1 s many node\nY 0 #2 s 2 n a b c d\nG 0\n")]
    [InlineData("P 0 f\nP 3 g\nE 2\nE 9\n")]
    public void Nonsense_in_the_records_does_no_harm(string text)
    {
        DebugRecords debug = SymbolFile.Parse("S 0 f\n" + text).Debug;
        Assert.All(debug.Functions, function => Assert.All(function.Variables, variable => variable.PlaceAt(3)));
        Assert.Null(debug.At(1000));
    }

    [Theory]
    [InlineData("W five 0 A")]
    [InlineData("P")]
    public void A_record_without_an_offset_is_damage(string line)
    {
        Assert.Throws<InvalidDataException>(() => SymbolFile.Parse(line));
    }

    [Fact]
    public void The_directive_note_writes_the_offset_and_takes_no_space()
    {
        AssemblyOutput output = Assembler.Assemble(
            [new SourceText("a.asm", """
                        .text
                _start: MOV   A, 1
                        CALL  used
                        HLT
                        .func used
                used:
                        .note "P"
                        .note "V n i p"
                        LD    A, [SP+2]
                        .note "W 0 A"
                        RET
                        .note "E"
                        .endfunc
                        .func unused
                unused:
                        .note "P"
                        RET
                        .note "E"
                        .endfunc
                """)],
            new AssemblerOptions());
        Assert.True(output.Success, string.Join('\n', output.Diagnostics));
        int used = output.Symbols!.Find("used")!.Value;
        Assert.Equal(
            [
                new NoteRecord('P', used, ""), new NoteRecord('V', used, "n i p"), new NoteRecord('W', used + 2, "0 A"),
                new NoteRecord('E', used + 3, ""),
            ],
            output.Symbols.Notes);
        Assert.Equal(used + 3, output.Program!.Image.Length);
        Assert.Equal("used", Assert.Single(output.Symbols.Debug.Functions).Name);
    }

    [Theory]
    [InlineData(".note")]
    [InlineData(".note P")]
    [InlineData(".note \"Q 1\"")]
    [InlineData(".note \"PV\"")]
    [InlineData(".note \"P\\n\"")]
    public void A_wrong_note_is_refused(string line)
    {
        AssemblyOutput output = Assembler.Assemble([new SourceText("a.asm", "_start: RET\n        " + line + "\n")], new AssemblerOptions());
        Assert.False(output.Success);
        Assert.Contains(".note", output.Diagnostics[0].Message);
    }
}
