using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using TernarySim.SystemImage.Tests.Native;
using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Tercet;

/// <summary>
/// The programs of docs/toolchain/tercet.md. One with a block "text" behind it has to write that, one with a block "c" has to become
/// that, and one with neither has to be accepted by the compiler.
/// </summary>
public sealed partial class TercetBookTests
{
    [GeneratedRegex("```tercet\n(.*?)```\n(?:\n```(text|c)\n(.*?)```)?", RegexOptions.Singleline)]
    private static partial Regex Example();

    [Fact]
    public void EveryExampleDoesWhatThePageSays()
    {
        string page = File.ReadAllText(Page()).ReplaceLineEndings("\n");
        Match[] examples = [.. Example().Matches(page).Cast<Match>()];
        Assert.True(examples.Length > 20, $"only {examples.Length} examples found");
        ConcurrentBag<string> wrong = [];
        Parallel.ForEach(examples, (Match example) =>
        {
            string source = example.Groups[1].Value;
            string expected = Trimmed(example.Groups[3].Value);
            string got = example.Groups[2].Value switch
            {
                "text" when source.Contains("every ", StringComparison.Ordinal) || source.Contains("end graphics", StringComparison.Ordinal) => TercetSystem.Run(ShellSystem.Built, TercetTools.Machine(), source),
                "text" => TercetTools.Run(source),
                "c" => InC(source, expected),
                _ => Checked(source)
            };
            if (Trimmed(got) != expected)
            {
                wrong.Add($"{source}--- the page\n{expected}\n--- the machine\n{got}");
            }
        });
        Assert.True(wrong.IsEmpty, string.Join("\n\n", wrong));
    }

    private static string Checked(string source)
    {
        NativeMachine machine = TercetTools.Machine();
        machine.MaxCycles = 3_000_000_000;
        TercetTools.WriteSources(machine, source);
        return machine.Run(@"C:\BIN\TCT.EXE", "/C", "A.TCT").Output;
    }

    /// <summary>The expected part, when it is there; otherwise all of the C program.</summary>
    private static string InC(string source, string expected)
    {
        NativeMachine machine = TercetTools.Machine();
        machine.MaxCycles = 3_000_000_000;
        TercetTools.WriteSources(machine, source);
        NativeRun run = machine.Run(@"C:\BIN\TCT.EXE", "/S", "A.TCT");
        if (run.ExitCode != 0)
        {
            return run.Output;
        }
        string program = string.Concat(machine.Read(@"C:\T\A.C").Select(c => (char)c));
        return Trimmed(program).Contains(expected, StringComparison.Ordinal) ? expected : program;
    }

    private static string Trimmed(string text)
    {
        return string.Join('\n', text.Split('\n').Select(line => line.TrimEnd())).Trim('\n');
    }

    private static string Page([CallerFilePath] string here = "")
    {
        return Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "..", "docs", "toolchain", "tercet.md"));
    }
}
