using TernarySim.SystemImage.Tests.Native;
using TernarySim.SystemImage.Tests.Tercet;
using Xunit.Abstractions;

namespace TernarySim.SystemImage.Tests.Tide;

/// <summary>TCT /D: the program that TIDE can stop does the same as the ordinary one. Nobody waits for it here, so it goes
/// on by itself after five seconds.</summary>
public sealed class DebugProgramTests(ITestOutputHelper log)
{
    /// <summary>One program of six is enough for every day. On 2026-12-26 all 116 ran, which takes five minutes: set 1 for that.</summary>
    private const int OneOf = 6;

    private static string Run(string source, string name)
    {
        NativeMachine machine = TercetTools.Machine();
        TercetTools.WriteSources(machine, source);
        return machine.Run(TercetTools.Tct, "/D", "/R", name).Output;
    }

    [Fact]
    public void A_small_program()
    {
        string said = Run("fun twice(a: int) -> int\n    let b = a * 2\n    return b\nend fun\nvar n = 1\nif n > 0\n    let inside = twice(4)\n    say inside\nend if\n", "A.TCT");
        log.WriteLine(said);
        Assert.EndsWith(" trytes\n8\n", said.Replace("\r", ""));
    }

    [Theory]
    [InlineData("core")]
    [InlineData("data")]
    [InlineData("more")]
    [InlineData("classes")]
    [InlineData("watches")]
    [InlineData("events")]
    [InlineData("kinds")]
    [InlineData("series")]
    [InlineData("pointers")]
    [InlineData("foreign")]
    public void Programs_of_the_other_tests_say_the_same(string file)
    {
        List<string> wrong = [];
        int count = 0;
        foreach (TercetCase one in TercetTools.Cases("../Tercet/" + file))
        {
            if (one.Expected.Contains(".TCT(", StringComparison.Ordinal) || one.Source.Contains("cycles", StringComparison.Ordinal))
            {
                continue;                              // mistakes, and measured times
            }
            if (count++ % OneOf != 0)
            {
                continue;
            }
            NativeMachine machine = TercetTools.Machine();
            machine.MaxCycles = 3_000_000_000;
            TercetTools.WriteSources(machine, one.Source);
            NativeRun run = machine.Run(TercetTools.Tct, "/D", "A.TCT");
            string said = run.Output;
            if (run.ExitCode == 0)
            {
                run = machine.Run(@"C:\T\DEBUG$$$.EXE");
                said = run.Output + (run.ExitCode != 0 ? $"[exit {run.ExitCode}]" : "");
            }
            if (said.TrimEnd('\n') != one.Expected.TrimEnd('\n'))
            {
                wrong.Add($"#### {one.Name}\n{said}\n---- expected\n{one.Expected}");
            }
        }
        log.WriteLine($"one of {OneOf} of {count} programs, {wrong.Count} differ");
        Assert.True(wrong.Count == 0, string.Join("\n", wrong.Take(6)));
    }
}
