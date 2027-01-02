using System.Text;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.C;
using TernarySim.Toolchain.Formats;
using Xunit;

namespace TernarySim.SystemImage.Tests.Native;

/// <summary>ASM.EXE has to write the same trytes and the same symbols as the assembler on the host.</summary>
public class AssemblerTests
{
    private static AssemblyOutput Host(params (string Name, string Text)[] sources)
    {
        IncludeLoader include = (name, _) => sources.Where(s => s.Name == name).Select(s => new SourceText(s.Name, s.Text)).FirstOrDefault();
        return Assembler.Assemble([new SourceText(sources[0].Name, sources[0].Text)], new AssemblerOptions { Include = include });
    }

    private static void Same(params (string Name, string Text)[] sources)
    {
        AssemblyOutput host = Host(sources);
        Assert.True(host.Success, string.Join('\n', host.Diagnostics));
        NativeMachine machine = NativeTools.Machine();
        foreach ((string name, string text) in sources)
        {
            machine.Write(name, text);
        }
        NativeRun run = machine.Run(NativeTools.Asm, sources[0].Name);
        Assert.True(run.ExitCode == 0, run.Output);
        string program = Path.ChangeExtension(sources[0].Name, ".EXE");
        Same(host.Program!.ToTrytes(), machine.Read(program));
        Assert.Equal(Sorted(host.Symbols!), Sorted(SymbolFile.Parse(machine.ReadText(Path.ChangeExtension(program, ".SYM")))));
    }

    private static void Same(short[] want, short[] got)
    {
        int at = want.AsSpan().CommonPrefixLength(got);
        Assert.True(at == want.Length && at == got.Length,
            $"differs at {at}: want {want.Length} trytes {string.Join(' ', want.Skip(at).Take(8))}, got {got.Length} trytes {string.Join(' ', got.Skip(at).Take(8))}");
    }

    /// <summary>Labels at the same address may come in any order.</summary>
    private static string Sorted(SymbolFile symbols)
    {
        return string.Join('\n', symbols.ToText().Split('\n').Order(StringComparer.Ordinal));
    }

    [Fact]
    public void TypesOfTheData()
    {
        Same(("T.ASM", """
            _start: MOV A, kept
                    HLT
            table:  .word 1, 2, _start
                    .data
            one:    .word 1, 2
                    .word 3
            two:    .word 4
                    .space 2
            three:  .word 5
                    .align 1
            four:   .word 6
                    .float 1.5
                    .tcd 1995
                    .tryte 1, 2
                    .tryte 10, "text"
                    .asciz "more"
                    .pack ascii, "hello"
                    .pack self, upper, "HELLO"
                    .pack wide, "a"
            person: .type char, 4, word, FLOAT, 2
                    .tryte "Ada", 0
                    .word 7
                    .space 4
            far:    .type word, 200
                    .word 1
                    .space 398
            behind: .word 8
                    .func kept
                    .data
            kept:   .type pointer
                    .word one
                    .endfunc
                    .func gone
                    .data
            gone:   .type float
                    .word 2
                    .endfunc
                    .bss
            room:   .type 10, float, trit, 2, base64dense
                    .space 50
            """));
    }

    /// <summary>Notes of a block that is dropped go with it, and a jump that grows moves the ones behind it.</summary>
    [Fact]
    public void NotesForTheDebugger()
    {
        Same(("T.ASM", """
            _start: JMP kept
                    .func gone
            gone:   .note "P"
                    RET
                    .note "E"
                    .endfunc
                    .func kept
            kept:   .note "P other"
                    .note "V count i p"
                    .note "V text *c l 3 9"
                    MOV A, 1
                    .note "W 0 A 1 =-5"
                    JMP far
                    .note "W 0 -"
                    .space 12000
            far:    .note "W 1 &table+3"
                    CALL kept
                    .note "E"
                    .data
            table:  .note "G [2]*#1"
                    .word 1, 2
                    .endfunc
                    .func alsogone
            alsogone: RET
                    .endfunc
                    .note "Y #1 s 4 node value 0 i next 2 *#1"
                    .bss
            room:   .note "G #1"
                    .space 4
            """));
    }

    [Fact]
    public void NotesOfTheHostCompiler()
    {
        string text = """
            struct item { int number; char name[6]; struct item *next; };
            struct item items[3]; int total;
            int sum(struct item *first) { int all = 0; while (first) { all += first->number; first = first->next; } return all; }
            int main() { int i; for (i = 0; i < 2; i++) { items[i].number = i; items[i].next = items + i + 1; } total = sum(items); return total; }
            """;
        CompilerOutput output = TernCompiler.Compile(new SourceText("p.c", text), new CompilerOptions { Debug = true });
        Same(("T.ASM", "_start: CALL main\n HLT\n" + output.Assembly));
    }

    [Theory]
    [InlineData(".note")]
    [InlineData(".note W")]
    [InlineData(".note \"X 1\"")]
    [InlineData(".note \"Word\"")]
    [InlineData(".type")]
    [InlineData(".type wort")]
    [InlineData(".type word, 0")]
    [InlineData(".type 10")]
    [InlineData(".type word, 3000000")]
    [InlineData(".type 2.5, word")]
    public void MistakesInTypes(string line)
    {
        string text = $"_start: HLT\n .data\n {line}\n";
        Diagnostic want = Assert.Single(Host([("T.ASM", text)]).Diagnostics, (Diagnostic diagnostic) => diagnostic.IsError);
        NativeMachine machine = NativeTools.Machine();
        machine.Write("T.ASM", text);
        NativeRun run = machine.Run(NativeTools.Asm, "T.ASM");
        Assert.Equal(1, run.ExitCode);
        Assert.Contains(want.Message, run.Output.ReplaceLineEndings(" "));
    }

    [Fact]
    public void PackedTextsDecimalsAndFloats()
    {
        Same(("T.ASM", """
            .equ count, 40+2
            .equ half, 0.5
            _start:
                MOV A, 3.14159
                MOV B, half
                MOV C, -(2.5)
                MOV.L D, 1e-5
                HLT
            .data
            .tcd 123456, -42, 0, 999999, count
            .float 1.5, -2.25, 7, -7, 1e10, 6.02E-3, 0.1, half, 0.0, count
            .word half, 2.5, -half, -(-half)
            .tryte lo(2.5), hi(2.5), bits(9), Bits(count)
            .word bits(262143), bits(-1), bits(-131072), bits (count*2)+1, bits
            .equ bits, 6
            .pack upper, "HELLO WORLD"
            .pack lower, "tern"
            .pack symbols, "12+30=42 & 3.14E"
            .pack digits, "19871225", '1', 50
            .pack ascii, "Hello, World!", 13, 10
            .pack base64, "TernaryX/+9"
            .pack base64dense, "TernarySimulator"
            .pack base64dense, "ABCDE"
            .pack bytes, 0, 1, 255, 128, "abcdef", 200
            .pack bytes, 7
            .pack unicode, "Größe ─"
            .pack wide, "a\u{1F600}", count
            .pack repeat, ascii, "----------------------------------------"
            .pack repeat, base64dense, "ABCDEFGABCDEFGABCDEFGH"
            .pack self, upper, "TERNARY"
            .pack self, upper, "ROOM", digits, "42", ascii, "ok!"
            .pack self, upper, "ABC   DEF"
            .pack Self, Repeat, digits, "0000000000000000", lower, "end "
            .pack self, lower, "", bytes, 1, 2, 3, upper, ""
            .pack ascii, ""
            """));
    }

    [Fact]
    public void EveryInstructionInEveryForm()
    {
        StringBuilder text = new(".equ later, 7\n_start:\n");
        string[] registers = ["A", "B", "C", "D", "E", "X", "Y", "FP", "SP"];
        string[] constants = ["0", "-1", "13", "9841", "9842", "-9842", "193710244", "-193710244", "0t1T0", "0z1M", "0x1F", "'A'", "later", "word", "word+7", "far-word"];
        foreach (string op in "ADD SUB ADC SBB AND OR XOR MSK MUL MULH DIV MOD CNS DOT MOV CMP".Split(' '))
        {
            foreach (string constant in constants)
            {
                text.Append($" {op} E, {constant}\n");
            }
            text.Append($" {op} X, FP\n {op}.L SP, 1\n {op}.I A, later\n {op.ToLowerInvariant()} b, 5\n");
            if (op is not ("MOV" or "CMP"))
            {
                text.Append($" {op} A, X, -6\n {op} A, FP, word\n {op} E, SP, 20000\n");
            }
        }
        foreach (string op in "SHL SHR ROL".Split(' '))
        {
            text.Append($" {op} A, B\n {op} A, 2\n {op} C, D, -13\n {op} C, later-7\n {op}.I C, 9\n");
        }
        text.Append(" MULW A, B\n divm sp, X\n DIVM E, E\n");
        foreach (string op in "NEG ABS SGN NTI PTI DAA DAS".Split(' '))
        {
            text.Append($" {op} A\n {op} A, Y\n");
        }
        foreach (string cc in "GE NE LE CC AL CS LT EQ GT".Split(' '))
        {
            text.Append($" SET{cc} A\n J{cc} _start\n J{cc} [X]\n J{cc}.L far\n CALL{cc} far\n CALL{cc} [D]\n RET{cc}\n");
        }
        foreach (string register in registers)
        {
            text.Append($" PUSH {register}\n POP {register}\n TST {register}\n");
            foreach (string op in (string[])["LD", "LDT"])
            {
                string store = op.Replace("LD", "ST");
                foreach (string place in (string[])[$"[{register}]", $"[{register}+4]", $"[{register}-6+2]", $"[{register}+later]", $"[{register}+20000]", $"[{register}]+", $"-[{register}]", "[word]", "[word+2]", "[0]", "[@word]"])
                {
                    text.Append($" {op} A, {place}\n {store} {place}, {register}\n");
                }
                text.Append($" {op}A A, [word]\n {store}A [word+1], C\n {op}P A, [X]\n {op}M A, [X]\n {store}P [X], A\n {store}M [X], A\n");
            }
        }
        foreach (string special in "SCR1 SCR0 CAUSE CYC FLAGS EPC EFL IVEC CFG".Split(' '))
        {
            text.Append($" MFS A, {special}\n MTS {special}, FP\n");
        }
        text.Append(" NOP\n HLT\n RETI\n EI\n DI\n RET\n JMP $\n JMP $+5\n JMP [A]\n CALL [B]\n DJNZ B, _start\n DJNZ.L C, far\n BR3 _start, far\n BR3 $, $\n");
        text.Append(" INT 1\n INT 40\n INT later+26\n IN A, 27\n IN A, [B]\n OUT 99, A\n OUT [B], A\n JMP 0\n JMP.L 0\n");
        text.Append("far: RET\n.data\nword: .word 5\n");
        Same(("FORMS.ASM", text.ToString()));
    }

    /// <summary>A constant that is defined after its use takes the long form here, one tryte more than on the host. It means the same.</summary>
    [Fact]
    public void AConstantDefinedLaterWorksToo()
    {
        NativeMachine machine = NativeTools.Machine();
        machine.Write("L.ASM", "_start: MOV B, later\nSUB B, later-3\nMOV A, 1\nINT later+26\n.equ later, 7");
        Assert.Equal(0, machine.Run(NativeTools.Asm, "L.ASM").ExitCode);
        Assert.Equal(3, machine.Run("L.EXE").ExitCode);
    }

    [Fact]
    public void DirectivesAndExpressions()
    {
        Same(("D.ASM", """
            ; a comment
            .equ SIZE, 3*4+1
            .equ SIZE, 13           ; the same again is fine
            .equ __stack, 9999
            .equ __trusted, 1
            .equ __windows, 1
            .global _start, other
            _start: NOP
                .word 2+3*4, (2+3)*4, -7/2, -7%4, -(3-5), --3, 10-3-2, 0t1-0 + 1, 0t1+1, 0t+-0 + 1, 0t+-0+1, '\n'+1, '\u{2550}', ';', '\'', '"'
                .word lo(100000), HI(100000), LATER*2, end-start, (end-start)*100/7, 100/(end-start), 193710244, @LATER
                .word hi(LATER*10000), lo(end-start), -LATER, SIZE, $, $-_start, $ - start
            .data
            start: .tryte 1, "two", 'c', -5, "", LATER, end - start - 5
                .asciz "text; with \"quotes\" \\ and \t tabs\0"
                .tryte "äöü ═║ €"
            end:
                .align 9
            nine: .word nine, end+4, start-4, 5+nine, _start, zero, zero+3
            .space 5
            .text
            .loop: JMP .loop
            other: JMP .loop
            .loop: JNE other
            .bss
            zero: .space SIZE
            .align 27
            one: .space LATER
            .align LATER+1
            two: .space 1
            .space 0
            three:
            .text
            .space 300
            after: JMP _start
            .align 81
            again: JMP after
            .space LATER
            last: MOV A, two
            .equ LATER, 7
            """));
    }

    [Fact]
    public void MacrosAndIncludes()
    {
        Same(("M.ASM", """
            .include "SUB/DEFS.INC"
            .macro TWICE op, count
            .again: \op
                SUB B, \count
                JNE .again          ; \nothing here
                .asciz "op stays"
            .endm
            _start:
                TWICE CALL [X], 1
                TWICE NOP, SIZE
            .again: PUTS "a, b", 'x'
                JMP .again
                JMPBY L, _start
                EMPTY
            """),
            ("SUB/DEFS.INC", """
            .equ SIZE, 5
            .macro PUTS text, c
                .tryte \text, \c
            .endm
            .macro JMPBY form, to
                JMP.\form \to
            .endm
            .macro EMPTY
            .endm
            """));
    }

    /// <summary>The text of a use was given back to the system and then written to while the next macro was checked.</summary>
    [Theory]
    [InlineData(5)]
    [InlineData(20)]
    [InlineData(60)]
    [InlineData(400)]
    public void MacrosCanBeDefinedAfterOthersWereUsed(int lines)
    {
        string body = string.Concat(Enumerable.Range(0, lines).Select((int i) => $"    ADD A, A, {i % 7}\n"));
        string later = string.Concat(Enumerable.Range(0, 9).Select((int i) => $"""
            .macro LATER{i} first, second
                MOV \first, \second
                ADD \first, \first, {i}
                SUB \second, \first
            .endm
                LATER{i} B, C
                BIG

            """));
        Same(("M.ASM", ".macro BIG\n" + body + ".endm\n_start:\n    BIG\n" + later + "    RET\n"));
    }

    [Theory]
    [InlineData(9841)]
    [InlineData(9842)]
    public void JumpsGrowOnlyWhenTheyMust(int distance)
    {
        Same(("J.ASM", $"_start: JMP far\nCALL far2\n.space {distance - 2}\nfar: JMP _start\nfar2: JNE _start\nDJNZ B, far\n"));
    }

    /// <summary>-2 or -3 and 0: in the first function, in one behind an empty and a dropped function, and outside of all.</summary>
    [Fact]
    public void JumpsToThemselvesAndToTheNextInstruction()
    {
        const string jumps = """
            .a: JMP .a
            .b: JEQ .b
            .c: DJNZ C, .c
            .d: BR3 .d, .d
            .e: CALL .e
            .f: JMP.L .f
                JMP .g
            .g: JNE .h
            .h: DJNZ B, .i
            .i: BR3 .j, .j
            .j: CALL .k
            .k: JMP.L .l
            .l:

            """;
        Same(("SELF.ASM", $"""
            .func _start
            _start: JMP _start
            {jumps}
                CALL empty
                CALL last
            .endfunc
            .func empty
            empty:
            .endfunc
            .func dropped
            dropped: JMP dropped
            .endfunc
            .func last
            last: JMP last
            {jumps}
            .endfunc
            outside: JMP outside
            {jumps}
            """));
    }

    [Fact]
    public void ManyJumpsGrowTogether()
    {
        Random random = new(5);
        StringBuilder text = new("_start:\n");
        for (int i = 0; i < 4000; i++)
        {
            text.Append($"l{i}: ").Append(random.Next(6) switch
            {
                0 => $"JMP l{random.Next(4000)}\n",
                1 => $"JEQ l{Math.Clamp(i + random.Next(-1500, 1500), 0, 3999)}\n",
                2 => $"DJNZ B, l{random.Next(4000)}\n",
                3 => $"MOV A, l{random.Next(4000)}\n",
                4 => $".space {random.Next(30)}\n",
                _ => ".align 9\n",
            });
        }
        Same(("G.ASM", text.ToString()));
    }

    [Fact]
    public void UnusedFunctionsAreLeftOut()
    {
        Same(("F.ASM", """
            .func unused
            unused: CALL alone
                MOV A, text1
                RET
            .data
            text1: .asciz "gone"
            .endfunc
            _start: CALL used
                RET
            .func alone
            alone: RET
            .endfunc
            .func used
            .line 7 "used.c"
            used: MOV A, text2
            .line 8 "used.c"
                LD B, [number]
            .loop: JNE .loop
                RET
            .data
            text2: .asciz "stays"
            .bss
            number: .space 2
            .endfunc
            .func table
            .data
            table: .word unused_too
            .endfunc
            .func unused_too
            unused_too: RET
            .endfunc
            .func big
            .bss
            big: .space 5000
            .endfunc
            NOP
            """));
    }

    /// <summary>A very large input: the assembly of a real program together with the library of C.</summary>
    /// <remarks>
    /// 2026-12-26: it was the whole library, and that no longer fits into the memory of the machine since the run-time of Tercet has grown.
    /// Nobody assembles that: CC takes only the parts that a program uses, by LIBC.IDX. So what belongs to other languages and
    /// special programs stays out, or this test would fail again with the next library.
    /// </remarks>
    [Fact]
    public void TheCompilersOutputOfAWholeProgram()
    {
        string folder = Path.Combine(Shell.LibraryHost.OsFolder, "bin", "find");
        IncludeLoader include = (name, _) => File.Exists(Path.Combine(NativeTools.LibFolder, name))
            ? new SourceText("lib/" + name, File.ReadAllText(Path.Combine(NativeTools.LibFolder, name)))
            : null;
        StringBuilder text = new();
        foreach (string file in Directory.GetFiles(folder, "*.c"))
        {
            CompilerOutput output = TernCompiler.Compile(new SourceText(Path.GetFileName(file), File.ReadAllText(file)), new CompilerOptions { Include = include });
            Assert.True(output.Success);
            text.Append(output.Assembly);
        }
        text.Append(File.ReadAllText(Path.Combine(NativeTools.LibFolder, "crt0.asm")));
        // text.Append(NativeTools.LibraryText);        2026-12-26: see above
        text.Append(LibraryWithout("tercet"));
        Same(("WHOLE.ASM", text.ToString()));
    }

    private static string LibraryWithout(params string[] beginnings)
    {
        string folder = Directory.CreateTempSubdirectory("tern-lib-").FullName;
        try
        {
            foreach (string file in Directory.GetFiles(NativeTools.LibFolder))
            {
                string name = Path.GetFileName(file);
                if (name.EndsWith(".h", StringComparison.Ordinal) || !beginnings.Any((string b) => name.StartsWith(b, StringComparison.Ordinal)))
                {
                    File.Copy(file, Path.Combine(folder, name));
                }
            }
            List<Diagnostic> problems = [];
            SourceText? library = SystemBuilder.BuildLibrary(folder, problems);
            Assert.True(library is not null, string.Join('\n', problems));
            return library.Text;
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void A_listing_shows_addresses_and_trytes_beside_the_source()
    {
        NativeMachine machine = NativeTools.Machine();
        machine.Write("P.ASM", "; small\n_start: MOV A, 5\n PUSH A\n RET\n .data\nt: .tryte 1, 2, 3, 4, 5\n");
        Assert.Equal(0, machine.Run(NativeTools.Asm, "P.ASM", "-l", "P.LST").ExitCode);
        string[] lines = machine.ReadText("P.LST").Split('\n');
        short[] image = ExecutableFile.Parse(machine.Read("P.EXE")).Image.ToArray();
        Assert.Contains(lines, line => line.EndsWith("; small", StringComparison.Ordinal) && line.StartsWith("      ", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith($"000000 {image[0],5} {image[1],5} ", StringComparison.Ordinal) && line.EndsWith("_start: MOV A, 5", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith($"000002 {image[2],5} ", StringComparison.Ordinal) && line.EndsWith("PUSH A", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("000004     1     2     3     4+", StringComparison.Ordinal));
    }
}
