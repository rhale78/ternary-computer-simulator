using TernarySim.Core;
using TernarySim.Isa;
using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.Formats;

namespace TernarySim.Toolchain.Tests.Asm;

public sealed class AssemblerTests
{
    private static AssemblyOutput Run(string text, AssemblerOptions? options = null)
    {
        return Assembler.Assemble([new SourceText("test.asm", text)], options ?? new AssemblerOptions());
    }

    /// <summary>Assembles and fails with the messages when it does not work.</summary>
    private static ExecutableFile Build(string text, AssemblerOptions? options = null)
    {
        AssemblyOutput output = Run(text, options);
        Assert.True(output.Success, string.Join("\n", output.Diagnostics));
        return output.Program!;
    }

    private static List<string> Listing(ExecutableFile program)
    {
        List<string> lines = [];
        for (int i = 0; i < program.TextSize;)
        {
            Instruction instruction = Instruction.Decode(program.Image[i], At(program, i + 1), At(program, i + 2));
            lines.Add(Disassembler.Format(instruction, i) + (instruction.Form == Form.L ? " (L)" : ""));
            i += instruction.Length;
        }
        return lines;
    }

    private static short At(ExecutableFile program, int index)
    {
        return index < program.Image.Length ? program.Image[index] : (short)0;
    }

    private static int WordAt(ExecutableFile program, int offset)
    {
        return T3.Join(program.Image[offset], program.Image[offset + 1]);
    }

    private static string OnlyError(string text, AssemblerOptions? options = null)
    {
        AssemblyOutput output = Run(text, options);
        Assert.False(output.Success);
        Assert.Null(output.Program);
        return Assert.Single(output.Diagnostics, diagnostic => diagnostic.IsError).ToString();
    }

    // ---- the specification's own example

    [Fact]
    public void The_example_of_the_specification_assembles()
    {
        ExecutableFile program = Build("""
            ; comment
            print:                          ; global label
                    MOV   A, 42             ; form I
                    MOV   X, buffer         ; address constant: form L with a relocation
                    ADD   X, FP, -6         ; three operands with a constant
                    ADD   A, B
                    CMP   A, 10
                    JLT   .small            ; local label, belongs to the last global label
                    BR3   less, greater     ; zero falls through
            .small: LD    A, [FP+4]
                    LDT   A, [X]+
                    STT   -[Y], A
                    LD    A, [counter]      ; absolute: becomes LDA
                    PUSH  A
                    CALL  print
                    CALL  [B]               ; through a register: CALL form R
                    INT   33
                    OUT   99, A
                    MFS   A, EPC
                    MTS   IVEC, A
                    RET
            less:
            greater:
                    .bss
            buffer: .space 10
            counter: .space 2
            """);
        Assert.Equal(
        [
            "MOV A, 42", "MOV X, 33 (L)", "ADD X, FP, -6", "ADD A, B", "CMP A, 10", "JLT 15", "BR3 33, 33 (L)", "LD A, [FP+4]",
            "LDT A, [X]+", "STT -[Y], A", "LD A, [43] (L)", "PUSH A", "CALL 0", "CALL [B]", "INT 33", "OUT 99, A",
            "MFS A, EPC", "MTS IVEC, A", "RET",
        ], Listing(program));
        Assert.Equal([3, 20], program.Relocations);
        Assert.Equal(12, program.BssSize);
        Assert.Equal(program.TextSize, program.Image.Length);
    }

    // ---- instructions

    [Theory]
    [InlineData("EI", "EI")]
    [InlineData("di", "DI")]
    [InlineData("pop fp", "POP FP")]
    [InlineData("TST A", "AND A, A")]
    [InlineData("JCS [B]", "JCS [B]")]
    [InlineData("CALLNE [B]", "CALLNE [B]")]
    [InlineData("RETGE", "RETGE")]
    [InlineData("SETLE Y", "SETLE Y")]
    [InlineData("NEG A", "NEG A")]
    [InlineData("NEG A, B", "NEG A, B")]
    [InlineData("LDP A, [SP]", "POP A")]
    [InlineData("STM [SP], A", "PUSH A")]
    [InlineData("LDM A, [X]", "LD A, -[X]")]
    [InlineData("LDTA A, [5]", "LDT A, [5] (L)")]
    [InlineData("LD A, [X-5+2]", "LD A, [X-3]")]
    [InlineData("LD A, [X]", "LD A, [X]")]
    [InlineData("LD A, [X+0]", "LD A, [X+0]")]
    [InlineData("swp a, [x]", "SWP A, [X]")]
    [InlineData("SWP A, [SP+4]", "SWP A, [SP+4]")]
    [InlineData("SWP A, [X-10000]", "SWP A, [X-10000] (L)")]
    [InlineData("LD A, [X+10000]", "LD A, [X+10000] (L)")]
    [InlineData("divm b, a", "DIVM B, A")]
    [InlineData("MULW X, SP", "MULW X, SP")]
    [InlineData("MOV A, 9841", "MOV A, 9841")]
    [InlineData("MOV A, 9842", "MOV A, 9842 (L)")]
    [InlineData("MOV.L A, 1", "MOV A, 1 (L)")]
    [InlineData("mov.i a, 1", "MOV A, 1")]
    [InlineData("JMP.L 0", "JMP 0 (L)")]
    [InlineData("DJNZ B, $", "DJNZ B, 0")]
    [InlineData("IN A, [B]", "IN A, [B]")]
    [InlineData("OUT [B], A", "OUT [B], A")]
    [InlineData("MFS A, scr0", "MFS A, SCR0")]
    public void Instruction_is_encoded_as_expected(string source, string expected)
    {
        Assert.Equal(expected, Assert.Single(Listing(Build(source))));
    }

    [Fact]
    public void Every_legal_instruction_survives_printing_and_assembling()
    {
        const int Address = 3000;
        int[] small = [0, 1, -1, 5, -13, 13, 364, -9841, 9841];
        int[] large = [9842, -9842, 19683, 1594323, -1594323, T3.WordMax, -T3.WordMax, 123456789];
        List<Instruction> cases = [];
        foreach (OpInfo info in InstructionSet.All)
        {
            foreach (Form form in Enum.GetValues<Form>())
            {
                if (!info.Allows(form))
                {
                    continue;
                }
                foreach ((int rd, int rs) in Fields(info, form))
                {
                    foreach (int constant in form == Form.R ? [0] : form == Form.I ? small : [.. large, .. small])
                    {
                        if (info.Shape != Shape.Trap || constant is >= 1 and <= 40)
                        {
                            cases.Add(new Instruction(info.Op, form, rd, rs, constant));
                        }
                    }
                }
            }
        }

        short[] trytes = new short[3];
        foreach (Instruction[] chunk in cases.Chunk(2000))
        {
            // One program per chunk. Every instruction gets a fixed place of three trytes, because the printed jump
            // targets are plain numbers that do not move along when the code before them changes size.
            List<string> lines = [];
            List<short> expected = [];
            foreach (Instruction instruction in chunk)
            {
                int length = instruction.Encode(trytes);
                lines.Add($".org {Address + expected.Count}");
                lines.Add(Text(instruction, Address + expected.Count));
                trytes.AsSpan(length).Clear();
                expected.AddRange(trytes);
            }
            ExecutableFile program = Build(string.Join('\n', lines), new AssemblerOptions { AbsoluteBase = Address });
            Assert.Equal(expected.Take(program.Image.Length), program.Image);
            Assert.InRange(expected.Count - program.Image.Length, 0, 2);
        }
        Assert.True(cases.Count > 10000, $"only {cases.Count} cases");
    }

    private static string Text(Instruction instruction, int address)
    {
        string text = Disassembler.Format(instruction, address);
        // Format does not say when form L holds a constant that form I could hold too, so say it here.
        bool absolute = instruction.Op is Op.Lda or Op.Sta or Op.Ldta or Op.Stta or Op.Br3;
        // A backward jump of 9842 fits as well, because form I ends one tryte earlier.
        int lowest = instruction.Op is Op.Jmp or Op.Call or Op.Djnz ? -9842 : -9841;
        if (instruction.Form == Form.L && !absolute && instruction.Imm >= lowest && instruction.Imm <= 9841)
        {
            int blank = text.IndexOf(' ');
            text = text[..blank] + ".L" + text[blank..];
        }
        return text;
    }

    private static IEnumerable<(int Rd, int Rs)> Fields(OpInfo info, Form form)
    {
        bool usesRd = info.Shape is not (Shape.None or Shape.Return or Shape.ThreeWay or Shape.Trap or Shape.SetInterrupt)
            && !(info.Shape == Shape.Jump && form != Form.R) && !(info.Shape == Shape.Compare && form != Form.R);
        bool usesRs = info.Shape is not (Shape.None or Shape.ThreeWay or Shape.Trap or Shape.CountLoop or Shape.LoadAbsolute or Shape.StoreAbsolute)
            && !(info.Shape is Shape.Move or Shape.PortIn or Shape.PortOut && form != Form.R);
        for (int rd = usesRd ? -4 : 0; rd <= (usesRd ? 4 : 0); rd++)
        {
            for (int rs = usesRs ? -4 : 0; rs <= (usesRs ? 4 : 0); rs++)
            {
                if (info.Shape != Shape.SetInterrupt || rs is 1 or -1)
                {
                    yield return (rd, rs);
                }
            }
        }
    }

    // ---- expressions and literals

    [Theory]
    [InlineData("2+3*4", 14)]
    [InlineData("(2+3)*4", 20)]
    [InlineData("-7/2", -3)]
    [InlineData("-7%4", -3)]
    [InlineData("-(3-5)", 2)]
    [InlineData("--3", 3)]
    [InlineData("10-3-2", 5)]
    [InlineData("0t1T0", 6)]
    [InlineData("0t1-0 + 1", 2)]
    [InlineData("0t1+1", 2)]
    [InlineData("0t+-0+1", 58)]
    [InlineData("0t+-0 + 1", 7)]
    [InlineData("0z1M", 14)]
    [InlineData("0x1F", 31)]
    [InlineData("'A'", 65)]
    [InlineData("'\\n'+1", 11)]
    [InlineData("'\\u{2550}'", 0x2550)]
    [InlineData("';'", 59)]
    [InlineData("lo(100000)", 1585)]
    [InlineData("HI(100000)", 5)]
    [InlineData("LATER*2", 14)]
    [InlineData("end-start", 3)]
    [InlineData("(end-start)*100/7", 42)]
    [InlineData("100/(end-start)", 33)]
    [InlineData("193710244", 193710244)]
    [InlineData("@LATER", 7)]
    public void Expression_has_the_value(string expression, int expected)
    {
        ExecutableFile program = Build($".data\n.word {expression}\nstart: .tryte 1,2,3\nend:\n.equ LATER, 7");
        Assert.Equal(expected, WordAt(program, 0));
        Assert.Empty(program.Relocations);
    }

    [Fact]
    public void Dollar_is_the_address_of_the_line()
    {
        ExecutableFile program = Build("NOP\n.word $, $+1\n.equ here, $\nNOP\n.word here");
        Assert.Equal(1, WordAt(program, 1));
        Assert.Equal(2, WordAt(program, 3));
        Assert.Equal(5, WordAt(program, 6));
        Assert.Equal([1, 3, 6], program.Relocations);
    }

    [Fact]
    public void Register_names_can_be_symbols_with_an_at_sign()
    {
        ExecutableFile program = Build("MOV A, @x\nLD B, [@x+2]\nCALL @b\nb: RET\n.data\nx: .word 1, 2");
        Assert.Equal(["MOV A, 9 (L)", "LD B, [11] (L)", "CALL 8", "RET"], Listing(program));
    }

    [Fact]
    public void Text_becomes_one_tryte_per_character()
    {
        ExecutableFile program = Build(".data\n.tryte \"a\\\"b;\", 0, 'c', \"\\e[\\u{263A}é═\"\n.asciz \"\"\n.asciz \"x\\0y\"");
        Assert.Equal(['a', '"', 'b', ';', 0, 'c', 27, '[', 0x263A, 'é', '═', 0, 'x', 0, 'y', 0], program.Image.Select(tryte => (int)tryte));
    }

    // ---- sections, labels, relaxation

    [Fact]
    public void Sections_are_laid_out_as_text_data_bss_across_files()
    {
        AssemblyOutput output = Assembler.Assemble(
        [
            new SourceText("a.asm", ".data\none: .word two\n.text\n_start: CALL f\n.bss\nb1: .space 3\n.align 5\nb2: .space 1"),
            new SourceText("b.asm", "f: RET\n.data\ntwo: .word b2"),
        ], new AssemblerOptions());
        Assert.True(output.Success, string.Join("\n", output.Diagnostics));
        Assert.Equal(3, output.Program!.TextSize);
        Assert.Equal(5, WordAt(output.Program, 3));
        Assert.Equal(7 + 5, WordAt(output.Program, 5));
        Assert.Equal(6, output.Program.BssSize);
        Assert.Equal([3, 5], output.Program.Relocations);
    }

    [Fact]
    public void Local_labels_belong_to_the_global_label_before_them()
    {
        ExecutableFile program = Build("one:\n.x: JMP .x\ntwo:\n.x: JMP .x\nJMP one.x");
        Assert.Equal(["JMP 0", "JMP 2", "JMP 0"], Listing(program));
    }

    [Theory]
    [InlineData(9841, 2)]
    [InlineData(9842, 3)]
    public void Forward_jump_grows_exactly_when_it_must(int gap, int length)
    {
        ExecutableFile program = Build($"JMP far\n.space {gap}\nfar: HLT");
        Assert.Equal(length + gap + 1, program.TextSize);
        Instruction jump = Instruction.Decode(program.Image[0], program.Image[1], program.Image[2]);
        Assert.Equal(gap, jump.Imm);
    }

    [Theory]
    [InlineData(9839, 2)]
    [InlineData(9840, 3)]
    public void Backward_jump_grows_exactly_when_it_must(int gap, int length)
    {
        ExecutableFile program = Build($"far:\n.space {gap}\nJMP far");
        Assert.Equal(length + gap, program.TextSize);
        Instruction jump = Instruction.Decode(program.Image[gap], At(program, gap + 1), At(program, gap + 2));
        Assert.Equal(-gap - length, jump.Imm);
    }

    [Fact]
    public void One_long_jump_can_push_others_out_of_reach()
    {
        // Each jump just reaches its label as long as the jumps between them stay short.
        ExecutableFile program = Build("JMP a1\nJMP b1\n.space 9839\na1: NOP\n.space 2\nb1: HLT");
        Assert.Equal([Form.L, Form.L], new[] { Instruction.Decode(program.Image[0], 0, 0).Form, Instruction.Decode(program.Image[3], 0, 0).Form });
        Instruction first = Instruction.Decode(program.Image[0], program.Image[1], program.Image[2]);
        Assert.Equal(1, Instruction.Decode(program.Image[3 + first.Imm], 0, 0).Op == Op.Nop ? 1 : 0);
    }

    [Fact]
    public void Absolute_build_uses_org_and_plain_addresses()
    {
        AssemblerOptions options = new() { AbsoluteBase = -1000, EntrySymbol = "go" };
        AssemblyOutput output = Run(".word lo(go)\n.org -990\ngo: MOV A, go\nJMP go\n.tryte go/10", options);
        Assert.True(output.Success, string.Join("\n", output.Diagnostics));
        Assert.Empty(output.Diagnostics);
        Assert.Equal(-990, WordAt(output.Program!, 0));
        Assert.Equal(10, output.Program!.EntryOffset);
        Assert.Equal(-990, WordAt(output.Program, 11));
        Assert.Equal(-99, output.Program.Image[15]);
        Assert.Empty(output.Program.Relocations);
        Assert.Equal(10, output.Symbols!.Find("go"));
    }

    // ---- .func

    [Fact]
    public void Blocks_nobody_reaches_are_dropped()
    {
        const string Source = """
            _start: CALL used
                    HLT
            .func used
            used:   LD A, [table]
                    RET
            .data
            table:  .word helper
            .endfunc
            .func helper
            helper: RET
            .endfunc
            .func circle
            circle: CALL circle2
                    JMP missing
            .endfunc
            .func circle2
            circle2: JMP circle
            .endfunc
            after:  NOP
            """;
        AssemblyOutput output = Run(Source);
        Assert.True(output.Success, string.Join("\n", output.Diagnostics));
        Assert.Equal(["_start", "used", "helper", "after", "table"], output.Symbols!.Symbols.Select(symbol => symbol.Name));
        Assert.Contains("'missing' is not defined", Assert.Single(Run(Source, new AssemblerOptions { DropUnused = false }).Diagnostics).Message);
    }

    [Fact]
    public void The_entry_block_is_kept_and_found()
    {
        AssemblyOutput output = Run(".func a1\na1: RET\n.endfunc\n.func main\nNOP\nmain: HLT\n.endfunc", new AssemblerOptions { EntrySymbol = "main" });
        Assert.True(output.Success);
        Assert.Equal(1, output.Program!.EntryOffset);
        Assert.Equal(2, output.Program.TextSize);
    }

    [Fact]
    public void A_constant_that_names_a_label_keeps_its_block()
    {
        ExecutableFile program = Build("JMP alias\n.func f\nf: RET\n.endfunc\n.equ alias, f");
        Assert.Equal(["JMP 2", "RET"], Listing(program));
    }

    // ---- macros and includes

    [Fact]
    public void Macro_arguments_are_replaced_and_local_labels_are_new_each_time()
    {
        ExecutableFile program = Build("""
            .macro REPEAT count, body, cc
                    MOV B, \count      ; \nothing in comments
            .again: \body
                    J\cc .out
                    DJNZ B, .again
            .endm
            main:   repeat 3, ADD A, LT
                    HLT
            """.Replace("ADD A, LT", "NEG A, LT") + "\n        REPEAT (1+1)*2, NOP, GT\n.out:   HLT\n");
        Assert.Equal(["MOV B, 3", "NEG A", "JLT 15", "DJNZ B, 2", "HLT", "MOV B, 4", "NOP", "JGT 15", "DJNZ B, 10", "HLT"], Listing(program));
    }

    [Fact]
    public void Macro_leaves_quotes_alone_and_accepts_quoted_commas()
    {
        ExecutableFile program = Build(".macro TEXT n\n.tryte \"\\n\", \\n\n.endm\n.data\nTEXT \"a,b\"");
        Assert.Equal([10, 'a', ',', 'b'], program.Image.Select(tryte => (int)tryte));
    }

    [Fact]
    public void Includes_can_repeat_constants_and_macros()
    {
        Dictionary<string, string> files = new()
        {
            ["defs.inc"] = ".equ SIZE, 5\n.macro CLEAR r\nMOV \\r, 0\n.endm",
            ["outer.inc"] = ".include \"defs.inc\"\nMOV B, SIZE",
        };
        AssemblerOptions options = new() { Include = (name, from) => files.TryGetValue(name, out string? text) ? new SourceText(name, text) : null };
        Assert.Equal(["MOV B, 5", "MOV A, 0"], Listing(Build(".include \"outer.inc\"\n.include \"defs.inc\"\nCLEAR A", options)));
        Assert.Contains("cannot become 6", OnlyError(".include \"defs.inc\"\n.equ SIZE, 6", options));
        Assert.StartsWith("test.asm(2): error: Cannot find the file \"nope\"", OnlyError("NOP\n.include \"nope\"\nJMP gone", options));
    }

    // ---- debug information

    [Fact]
    public void Line_records_follow_the_line_directive()
    {
        AssemblyOutput output = Run("""
            _start: NOP
            .line 12 "hello.c"
                    MOV A, 1
                    MOV B, 2
            .line 13 "hello.c"
                    NOP
            .line 12 "hello.c"
                    HLT
                    .data
            value:  .word 1
            """);
        SymbolFile symbols = output.Symbols!;
        Assert.Equal(("test.asm", 1), symbols.LineAt(0));
        Assert.Equal(("hello.c", 12), symbols.LineAt(4));
        Assert.Equal([1, 6], symbols.OffsetsOfLine("hello.c", 12));
        Assert.Null(symbols.LineAt(7));
        Assert.Equal(("value", 7), symbols.SymbolAt(8));
    }

    // ---- messages

    [Theory]
    [InlineData("MVO A, 1", "Did you mean MOV?")]
    [InlineData("INC A", "Here it is ADD A, 1")]
    [InlineData("loop MOV A, 1", "put a colon after it")]
    [InlineData("ADD A, B, C", "MOV A, B then ADD A, C")]
    [InlineData("ADD A", "a comma was expected, but found the end of the line")]
    [InlineData("MOV Q, 1", "a register (A B C D E X Y FP SP) was expected, but found 'Q'")]
    [InlineData("MOV A, x+1", "write @x")]
    [InlineData("JMP B", "JMP [B]")]
    [InlineData("MOV A, [X]", "LD, LDT, ST and STT")]
    [InlineData("DIVM A", "DIVM A, B")]
    [InlineData("MULW A, 5", "MULW A, B")]
    [InlineData("SWP A, [100]", "SWP needs a register in the brackets")]
    [InlineData("SWP A, [X]+", "SWP needs a register in the brackets")]
    [InlineData("SWP [X], A", "SWP A, [X] or [X+4]")]
    [InlineData("LD A, X", "an address in [ ]")]
    [InlineData("LD A, [4+X]", "cannot be part of a constant")]
    [InlineData("SHL A, 10000", "9 trits")]
    [InlineData("SHL.L A, 1", "no form L")]
    [InlineData("MOV.I A, B", "suffix .I")]
    [InlineData("INT 41", "from 1 to 40")]
    [InlineData("OUT 99", "a comma was expected")]
    [InlineData("MTS PC, A", "special register")]
    [InlineData("NOP 5", "after the last operand")]
    [InlineData("counter: NOP\nLD A, [countre]", "Did you mean 'counter'?")]
    [InlineData("Print: NOP\nCALL print", "Capital and small letters differ")]
    [InlineData("f: NOP\n.loop: JMP .lop", "Did you mean '.loop'?")]
    [InlineData("a1: NOP\na1: NOP", "already defined at test.asm(1)")]
    [InlineData(".tryte 9842", "Use .word")]
    [InlineData(".tryte \"abc", "not closed")]
    [InlineData(".tryte \"\\q\"", "Unknown escape \\q")]
    [InlineData(".tryte \"\\", "Unknown escape")]
    [InlineData(".tryte '😀'", "U+1F600 does not fit")]
    [InlineData(".tryte 'ab'", "one character")]
    [InlineData(".word 0t12", "digits T, 0 and 1")]
    [InlineData(".word 12ab", "cannot start with a digit")]
    [InlineData(".word 193710245", "does not fit in a word")]
    [InlineData(".word 193710244+1", "does not fit in a word")]
    [InlineData(".word 5/0", "divides by zero")]
    [InlineData("a1: .word a1*2", "Only a constant can be added")]
    [InlineData("a1: .word a1+a1", "Only label + constant")]
    [InlineData("a1: .word -a1", "Only label + constant")]
    [InlineData("a1: .tryte a1", "Use .word")]
    [InlineData("a1: .space a1", "plain constant")]
    [InlineData(".space -1", ".space takes")]
    [InlineData(".align 0", ".align takes")]
    [InlineData(".org 5", "absolute builds")]
    [InlineData(".equ a1, b1\n.equ b1, a1\n.word a1", "defined by itself")]
    [InlineData(".bss\n.word 1", "only .space")]
    [InlineData(".bss\nNOP", "Write .text")]
    [InlineData(".dat", "Did you mean .data?")]
    [InlineData(".func f\nNOP", ".func f is not closed")]
    [InlineData(".endfunc", "without a .func")]
    [InlineData("CALL f\n.func f\nRET\n.endfunc", "needs the label f:")]
    [InlineData(".macro M1 a\nNOP", "not closed")]
    [InlineData(".macro M1 abc\nMOV A, \\abd\n.endm", "Did you mean \\abc?")]
    [InlineData(".macro M1 a\nMOV A, \\a\n.endm\nM1", "takes 1: a, but got 0")]
    [InlineData(".macro M1\nM1\n.endm\nM1", "Does M1 use itself?")]
    [InlineData(".macro NOP\n.endm", "already an instruction")]
    [InlineData("BR3 far, far\n.space 10000\nfar:", "Use JLT and JGT")]
    [InlineData("JMP.I far\n.space 10000\nfar:", "Leave out the suffix")]
    [InlineData(".space 4782969\nNOP", "larger than the whole memory")]
    [InlineData("MOV A, “x”", "straight quotes")]
    public void Mistakes_get_one_helpful_message(string source, string expected)
    {
        Assert.Contains(expected, OnlyError(source));
    }

    [Fact]
    public void Errors_say_where_and_the_next_lines_are_still_checked()
    {
        AssemblyOutput output = Run("NOP\nMOVE A\r\n.tryte \"\\\nNPO\nJMP gone");
        Assert.Equal([2, 3, 4, 5], output.Diagnostics.Select(diagnostic => diagnostic.Line));
        Assert.StartsWith("test.asm(2): error: ", output.Diagnostics[0].ToString());
    }

    [Fact]
    public void At_most_twenty_errors_are_reported()
    {
        Assert.Equal(20, Run(string.Concat(Enumerable.Repeat("FOO\n", 100))).Diagnostics.Count);
    }

    [Fact]
    public void Errors_in_macros_and_generated_code_name_both_places()
    {
        Assert.StartsWith("test.asm(4): error: 'gone' is not defined. (line 1 of macro BAD)", OnlyError(".macro BAD\nJMP gone\n.endm\nBAD"));
        Assert.StartsWith("hello.c(7): error: 'gone' is not defined. (line 2 of the generated assembly test.asm)", OnlyError(".line 7 \"hello.c\"\nJMP gone"));
    }

    [Fact]
    public void Odd_shift_counts_get_a_warning()
    {
        AssemblyOutput output = Run("_start: SHL A, 14");
        Assert.True(output.Success);
        Diagnostic warning = Assert.Single(output.Diagnostics);
        Assert.False(warning.IsError);
        Assert.Contains("14 means -13", warning.Message);
    }

    // ---- running programs

    [Fact]
    public void A_relocated_program_runs()
    {
        ExecutableFile program = Build("""
            _start: MOV   X, message
                    MOV   Y, copy
            .next:  LDT   A, [X]+
                    STT   [Y]+, A
                    CMP   A, 0
                    JEQ   .done
                    ADD   A, [total]
            .done:
            """.Replace("ADD   A, [total]", "CALL  add_total\n        JMP   .next") + """

                    LD    B, [pointers+2]
                    HLT
            .func add_total
            add_total:
                    LD    B, [total]
                    ADD   B, A
                    ST    [total], B
                    RET
            .endfunc
                    .data
            message: .asciz "Hi!"
            pointers: .word 0, total
                    .bss
            total:  .space 2
            copy:   .space 10
            """);
        MiniCpu cpu = MiniCpu.Load(program, 5000);
        cpu.Run();
        int total = cpu[Reg.B];
        Assert.Equal(5000 + program.Image.Length, total);
        Assert.Equal('H' + 'i' + '!', cpu.ReadWord(total));
        Assert.Equal("Hi!", cpu.ReadString(total + 2));
    }

    // ---- speed

    [Theory]
    [InlineData(".equ __stack, gone\nNOP", "test.asm(1): error: 'gone' is not defined")]
    [InlineData("NOP\n.equ __stack, -5", "test.asm(2): error: __stack takes 0 to")]
    [InlineData("_start: NOP\n.equ __stack, _start", "test.asm(2): error: __stack is a number")]
    [InlineData("_start: NOP\n.equ __trusted, 2", "test.asm(2): error: __trusted takes 0 to 1, not 2.")]
    public void The_stack_size_must_make_sense(string source, string message)
    {
        Assert.StartsWith(message, OnlyError(source));
    }

    [Fact]
    public void A_program_says_in_its_header_that_it_is_trusted()
    {
        AssemblyOutput plain = Assembler.Assemble([new SourceText("test.asm", "_start: NOP")], new AssemblerOptions());
        AssemblyOutput trusted = Assembler.Assemble([new SourceText("test.asm", ".equ __trusted, 1\n_start: NOP")], new AssemblerOptions());
        Assert.Equal((0, 1), (plain.Program!.ToTrytes()[16], trusted.Program!.ToTrytes()[16]));
        Assert.True(ExecutableFile.Parse(trusted.Program.ToTrytes()).IsTrusted);
    }

    [Fact]
    public void A_program_says_in_its_header_that_it_brings_windows()
    {
        AssemblyOutput plain = Assembler.Assemble([new SourceText("test.asm", "_start: NOP")], new AssemblerOptions());
        AssemblyOutput guest = Assembler.Assemble([new SourceText("test.asm", ".equ __windows, 1\n_start: NOP")], new AssemblerOptions());
        Assert.Equal((0, 1), (plain.Program!.ToTrytes()[18], guest.Program!.ToTrytes()[18]));
        Assert.True(ExecutableFile.Parse(guest.Program.ToTrytes()).HasWindows);
        Assert.False(guest.Program.IsTrusted);
    }

    [Fact]
    public void Forty_thousand_lines_take_well_under_a_second()
    {
        System.Text.StringBuilder text = new();
        for (int i = 0; i < 4000; i++)
        {
            text.Append($"func{i}:  PUSH FP          ; frame\n        MOV   FP, SP\n        SUB   SP, SP, 12\n.top:   LD    A, [FP+4]\n        CMP   A, table\n");
            text.Append($"        JLT   .top\n        ST    [FP-2*3], A\n        CALL  func{(i * 7919) % 4000}\n        BR3   .top, .end\n.end:   RET\n");
        }
        text.Append(".data\ntable: .word 1, 2, 3\n");
        string source = text.ToString();
        Build(source);
        TimeSpan best = TimeSpan.MaxValue;
        for (int i = 0; i < 5; i++)
        {
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            Build(source);
            TimeSpan elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(start);
            best = elapsed < best ? elapsed : best;
        }
        // Generous, because this also runs in Debug on a busy machine.
        Assert.True(best < TimeSpan.FromMilliseconds(900), $"took {best.TotalMilliseconds:F0} ms");
        Console.WriteLine($"40,000 lines in {best.TotalMilliseconds:F0} ms");
    }
}
