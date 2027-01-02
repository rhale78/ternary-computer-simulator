using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;
using Xunit;

namespace TernarySim.SystemImage.Tests.Native;

/// <summary>Both assemblers say the same about the same mistake, in the same line.</summary>
public class AssemblerErrorTests
{
    [Theory]
    [InlineData("MVO A, 1")]
    [InlineData("INC A")]
    [InlineData("loop MOV A, 1")]
    [InlineData("ADD A, B, C")]
    [InlineData("ADD A")]
    [InlineData("MOV Q, 1")]
    [InlineData("MOV A, x+1")]
    [InlineData("JMP B")]
    [InlineData("MOV A, [X]")]
    [InlineData("LD A, X")]
    [InlineData("LD A, [4+X]")]
    [InlineData("LD A, [X+4]+")]
    [InlineData("LD A, -[X+4]")]
    [InlineData("DIVM A, 5")]
    [InlineData("MULW A")]
    [InlineData("SWP A, [100]")]
    [InlineData("SWP A, -[X]")]
    [InlineData("SWP [X], A")]
    [InlineData("LDP A, [5]")]
    [InlineData("SHL A, 10000")]
    [InlineData("SHL.L A, 1")]
    [InlineData("MOV.I A, B")]
    [InlineData("MOV.I A, 10000")]
    [InlineData("BR3.I a1, a1\na1:")]
    [InlineData("INT 41")]
    [InlineData("OUT 99")]
    [InlineData("MTS PC, A")]
    [InlineData("NOP 5")]
    [InlineData("counter: NOP\nLD A, [countre]")]
    [InlineData("Print: NOP\nCALL print")]
    [InlineData("f: NOP\n.loop: JMP .lop")]
    [InlineData("f: NOP\nJMP .nowhere")]
    [InlineData("a1: NOP\na1: NOP")]
    [InlineData(".pack roman, \"X\"")]
    [InlineData(".pack")]
    [InlineData(".pack upper")]
    [InlineData(".pack self upper, \"A\"")]
    [InlineData(".pack upper, \"abc\"")]
    [InlineData(".pack ascii, 200")]
    [InlineData(".pack upper, \"A\", digits, \"1\"")]
    [InlineData(".pack upper, \"ABC   DEF\"")]
    [InlineData(".pack unicode, \"\\u{1F600}\"")]
    [InlineData(".pack ascii, later\nlater:")]
    [InlineData(".tcd 1000000")]
    [InlineData(".tcd later\nlater:")]
    [InlineData(".tcd 1.5")]
    [InlineData(".float later\nlater:")]
    [InlineData(".float \"1\"")]
    [InlineData(".float 1e99")]
    [InlineData(".word 1.5 + 1")]
    [InlineData(".equ half, 0.5\n.word 2 * half")]
    [InlineData(".tryte 1.5")]
    [InlineData(".space 2.0")]
    [InlineData(".word 1.2.3")]
    [InlineData(".word 1e")]
    [InlineData(".word bits(262144)")]
    [InlineData(".word bits(later)\nlater:")]
    [InlineData(".word bits(1.5)")]
    [InlineData(".tryte 9842")]
    [InlineData(".tryte \"abc")]
    [InlineData(".tryte \"\\q\"")]
    [InlineData(".tryte 'ab'")]
    [InlineData(".word 0t12")]
    [InlineData(".word 12ab")]
    [InlineData(".word 193710245")]
    [InlineData(".word 5/0")]
    [InlineData("a1: .word a1*2")]
    [InlineData("a1: .word a1+a1")]
    [InlineData("a1: .word -a1")]
    [InlineData("a1: .tryte a1")]
    [InlineData("a1: .space a1")]
    [InlineData(".space -1")]
    [InlineData(".align 0")]
    [InlineData(".org 5")]
    [InlineData(".equ a1, b1\n.equ b1, a1\n.word a1")]
    [InlineData(".equ a1, 5\n.equ a1, 6")]
    [InlineData(".bss\n.word 1")]
    [InlineData(".bss\nNOP")]
    [InlineData(".dat")]
    [InlineData(".func f\nNOP")]
    [InlineData(".endfunc")]
    [InlineData("CALL f\n.func f\nRET\n.endfunc")]
    [InlineData(".macro M1 a\nNOP")]
    [InlineData(".macro M1 abc\nMOV A, \\abd\n.endm")]
    [InlineData(".macro M1 a\nMOV A, \\a\n.endm\nM1")]
    [InlineData(".macro NOP\n.endm")]
    [InlineData("BR3 far, far\n.space 10000\nfar:")]
    [InlineData("JMP.I far\n.space 10000\nfar:")]
    [InlineData("MOV A, “x”")]
    [InlineData("MOV A, #5")]
    [InlineData(".include \"NOSUCH.INC\"")]
    [InlineData("x1 = 5")]
    [InlineData("MOV A, 1 2")]
    [InlineData("MOV A, (1+2")]
    [InlineData("NOP\nMVO A, 1\nNOP\nMVO B, 1\n\nADD A\n.line 77 \"other.c\"\nADD A")]
    public void TheSameMessage(string source)
    {
        AssemblyOutput host = Assembler.Assemble([new SourceText("E.ASM", source)], new AssemblerOptions());
        Assert.False(host.Success);
        NativeMachine machine = NativeTools.Machine();
        machine.Write("E.ASM", source);
        NativeRun run = machine.Run(NativeTools.Asm, "E.ASM");
        Assert.Equal(1, run.ExitCode);
        Assert.False(machine.Exists("E.EXE"));
        Assert.Equal(
            string.Join('\n', host.Diagnostics.Where(d => d.IsError)),
            string.Join('\n', run.Output.Split('\n').Where(line => line.Contains("): error: "))));
    }

    [Fact]
    public void ANumberThatGrowsTooLarge()
    {
        NativeMachine machine = NativeTools.Machine();
        machine.Write("E.ASM", "NOP\n.word 193710244+1\n.word 100000*100000");
        NativeRun run = machine.Run(NativeTools.Asm, "E.ASM");
        Assert.Equal([2, 3], NativeTools.Messages(run.Output).Select(m => m.Line));
        Assert.Contains("fits in a word (up to 193710244)", run.Output);
    }

    [Fact]
    public void ItStopsAfterTwentyErrors()
    {
        NativeMachine machine = NativeTools.Machine();
        machine.Write("E.ASM", string.Concat(Enumerable.Repeat("MVO A, 1\n", 50)));
        NativeRun run = machine.Run(NativeTools.Asm, "E.ASM");
        Assert.Equal(1, run.ExitCode);
        Assert.Equal(20, NativeTools.Messages(run.Output).Count);
    }

    [Fact]
    public void AMissingFileAndAMissingNameAreReported()
    {
        NativeMachine machine = NativeTools.Machine();
        NativeRun missing = machine.Run(NativeTools.Asm, "NOSUCH.ASM");
        Assert.Equal(1, missing.ExitCode);
        Assert.Contains("NOSUCH.ASM", missing.Output);
        Assert.Equal(1, machine.Run(NativeTools.Asm).ExitCode);
        NativeRun help = machine.Run(NativeTools.Asm, "/?");
        Assert.Equal(0, help.ExitCode);
    }
}
