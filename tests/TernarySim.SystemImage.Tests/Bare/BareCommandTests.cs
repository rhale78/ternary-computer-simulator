using TernarySim.Cli;

namespace TernarySim.SystemImage.Tests.Bare;

public sealed class BareCommandTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("ternarysim-bare-").FullName;

    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    private (int Code, string Output, string Errors) Run(string text, params string[] options)
    {
        string file = Path.Combine(_folder, "test.asm");
        File.WriteAllText(file, text);
        StringWriter output = new StringWriter();
        StringWriter errors = new StringWriter();
        int code = BareCommand.Run(["--bare", file, .. options], output, errors);
        return (code, output.ToString().ReplaceLineEndings("\n"), errors.ToString().ReplaceLineEndings("\n"));
    }

    [Fact]
    public void TheRegistersArePrinted()
    {
        (int code, string output, string errors) = Run("_start: MOV A, 42\n ADD A, -84\n HLT\n");
        Assert.Equal((0, ""), (code, errors));
        Assert.StartsWith("The program has ended after 3 instructions and ", output);
        Assert.Contains("\nA               -42  000 000 000 000 0-+ ++0  0000YC\n", output);
        Assert.Contains("\nSP            1,000  ", output);
        Assert.Contains("\nS -  C 0\n", output);
    }

    [Theory]
    [InlineData("fast")]
    [InlineData("gates")]
    [InlineData("transistors")]
    [InlineData("gates", "--every-gate")]
    public void TheTraceIsTheSameOnAllEngines(string engine, params string[] more)
    {
        (int code, string output, _) = Run("""
            _start: MOV  X, table
                    LD   A, [X]+
                    CALL twice
                    ST   [X], A
                    HLT
            twice:  ADD  A, A
                    RET
            table:  .word 21, 0
            """, ["--trace", "--engine", engine, .. more]);
        Assert.Equal(0, code);
        string[] lines = output.Split('\n').TakeWhile((string l) => !l.StartsWith("The program")).Select((string l) => l.TrimEnd()).ToArray();
        Assert.Equal(
            [
                "    1000  _start        MOV X, table             X 0 to 1010",
                "    1003  _start+3      LD A, [X]+               A 0 to 21, X 1010 to 1012",
                "    1004  _start+4      CALL twice               SP 1000 to 998, [998] = 1006",
                "    1008  twice         ADD A, A                 A 21 to 42, S 0 to +",
                "    1009  twice+1       RET                      SP 998 to 1000",
                "    1006  _start+6      ST [X], A                [1012] = 42",
                "    1007  _start+7      HLT",
            ],
            lines.Where((string l) => l.Length > 0));
    }

    [Fact]
    public void WhatGoesWrongIsSaid()
    {
        (int code, string output, _) = Run("_start: DIV A, 0\n");
        Assert.Equal(1, code);
        Assert.StartsWith("A division by zero at _start, and the bare machine has no handler for it.", output);

        (code, output, _) = Run("_start: JMP _start\n", "--seconds", "0.001");
        Assert.Equal(1, code);
        Assert.StartsWith("The program still runs after 0.001 seconds of machine time", output);

        (code, _, string errors) = Run("_start: MOVE A, 1\n");
        Assert.Equal(1, code);
        Assert.Contains("test.asm(1): error: Unknown instruction MOVE", errors);

        Assert.Throws<UsageException>(() => Run("HLT", "--engine", "steam"));
        Assert.Throws<UsageException>(() => Run("HLT", "--type", "x"));
        Assert.Contains("--engine", Assert.Throws<UsageException>(() => Run("HLT", "--every-gate")).Message);
    }

    [Fact]
    public void TheScreenIsPrintedWhenSomethingIsOnIt()
    {
        (_, string output, _) = Run("_start: MOV A, 'Q'\n STT [1594323], A\n HLT\n");
        Assert.Contains("\nScreen:\nQ\n", output);
        (_, output, _) = Run("1000: 0t1T0", "--start", "1000");
        Assert.DoesNotContain("Screen", output);
    }
}
