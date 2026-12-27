using System.ComponentModel;
using System.Diagnostics;
using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.C;

namespace TernarySim.Toolchain.Tests;

/// <summary>
/// Compiles in a process of its own with little memory: a stack that runs over ends the whole process and cannot be
/// caught, and that must not be the process of all the other tests. The test program is that process itself.
/// </summary>
internal static class CompileInChild
{
    /// <summary>For the .NET runtime of the child, in hexadecimal: 640 MB.</summary>
    private const string HeapLimit = "0x28000000";

    // 2026-12-26: this was 30 seconds on the clock, which a busy computer can use up while the child waits for its turn.
    /// <summary>Seconds of its own processor time that a source may take.</summary>
    private const int Work = 30;

    /// <summary>Seconds on the clock, only for a child that hangs without working.</summary>
    private const int Patience = 600;

    public static int Main(string[] arguments)
    {
        if (arguments.Length != 2)
        {
            return 0;
        }
        SourceText source = new(Path.GetFileName(arguments[1]), File.ReadAllText(arguments[1]));
        IEnumerable<Diagnostic> messages = arguments[0] == "asm"
            ? Assembler.Assemble([source], new AssemblerOptions()).Diagnostics
            : TernCompiler.Compile(source, new CompilerOptions { Optimize = arguments[0] == "c" }).Diagnostics;
        foreach (Diagnostic message in messages)
        {
            Console.WriteLine(message);
        }
        // Said by the child itself: Linux forgets it when the process has ended.
        Console.Error.Write(Environment.CpuUsage.TotalTime.Ticks);
        return 0;
    }

    /// <param name="kind">c, c0 (without optimising) or asm.</param>
    /// <param name="text">The source.</param>
    /// <returns>The messages. Fails the test when the process crashed, or worked for too long.</returns>
    public static string Run(string kind, string text)
    {
        return Measure(kind, text).Messages;
    }

    /// <returns>The messages, and the processor time of the child: waiting for other programs does not count.</returns>
    public static (string Messages, TimeSpan Time) Measure(string kind, string text)
    {
        string path = Path.Combine(Path.GetTempPath(), $"ternarysim-{Guid.NewGuid():N}.txt");
        File.WriteAllText(path, text);
        try
        {
            ProcessStartInfo start = new("dotnet") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
            start.ArgumentList.Add(typeof(CompileInChild).Assembly.Location);
            start.ArgumentList.Add(kind);
            start.ArgumentList.Add(path);
            start.Environment["DOTNET_GCHeapHardLimit"] = HeapLimit;
            using Process process = Process.Start(start)!;
            Task<string> errors = process.StandardError.ReadToEndAsync();
            Task<string> output = process.StandardOutput.ReadToEndAsync();
            Stopwatch watch = Stopwatch.StartNew();
            string? tooLong = null;
            while (!process.WaitForExit(100))
            {
                process.Refresh();
                tooLong = TimeOf(process).TotalSeconds > Work ? $"no answer after {Work} seconds of work"
                    : watch.Elapsed.TotalSeconds > Patience ? $"no answer after {Patience} seconds" : null;
                if (tooLong is not null)
                {
                    process.Kill(true);
                    process.WaitForExit();
                    break;
                }
            }
            Assert.True(tooLong is null, $"{kind}: {tooLong}");
            string error = errors.Result;
            Assert.True(process.ExitCode == 0, $"{kind}: exit code {process.ExitCode}, {error[..Math.Min(error.Length, 300)]}");
            Assert.True(long.TryParse(error.Trim(), out long ticks), $"{kind}: the child does not say its processor time but {error}");
            return (output.Result, new TimeSpan(ticks));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Zero when it has just ended. Windows and Linux say that with different exceptions.</summary>
    private static TimeSpan TimeOf(Process process)
    {
        try
        {
            return process.TotalProcessorTime;
        }
        catch (Exception ended) when (ended is InvalidOperationException or Win32Exception)
        {
            return TimeSpan.Zero;
        }
    }
}
