using TernarySim.Machine;
using Xunit.Abstractions;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>
/// What the two sizes of the caches are worth: whole programs in the RAM and in the upper RAM, to the clock cycle. The table in the documents
/// (docs/hardware/processor.md) comes from here.
/// </summary>
public sealed class CacheMeasurements(ITestOutputHelper output)
{
    /// <summary>Takes all that is left of the RAM, so that the program it then starts gets its place in the upper RAM.</summary>
    private const string Above = """
        #include <sys.h>
        int main(int argc, char **argv) {
            for (int size = 700000; size > 300; ) {
                int got = __syscall(SYS_ALLOC, size, 0, 0, 0);
                if (got > 0 && got < 797161) continue;
                if (got > 0) __syscall(SYS_FREE, got, 0, 0, 0);
                size = size * 3 / 4;
            }
            int pid = __syscall(SYS_SPAWN, argv[1], argv + 1, 0, 0);
            return pid < 0 ? pid : __syscall(SYS_WAIT, pid, 0, 0, 0);
        }
        """;

    /// <summary>Counts primes with a sieve of 900 numbers again and again: a small loop with a table of 1,800 trytes.</summary>
    private const string Sieve = """
        #include <stdio.h>
        int marks[900];
        int main(void) {
            int found = 0;
            for (int round = 0; round < 60; round++) {
                for (int i = 0; i < 900; i++) marks[i] = 0;
                for (int i = 2; i < 900; i++) {
                    if (marks[i]) continue;
                    found++;
                    for (int k = i + i; k < 900; k += i) marks[k] = 1;
                }
            }
            printf("%d\n", found);
            return 0;
        }
        """;

    private sealed record Result(long Cycles, double Instructions, double Data);

    [Fact]
    [Trait("Kind", "Long")]
    public void TheLargeCaches_MakeEveryProgramFaster()
    {
        string words = string.Concat(Enumerable.Range(0, 500).Select((int i) => $"line {i * 7919 % 1000:D3} of the list to sort\n"));
        (string Name, string Command)[] programs =
        [
            ("CC LIFE.C", @"C:\BIN\CC.EXE C:\SAMPLES\LIFE.C -o C:\T\L.EXE"),
            ("SORT, 500 lines", @"C:\BIN\SORT.EXE C:\T\W.TXT"),
            ("sieve", @"C:\T\SIEVE.EXE"),
        ];
        Dictionary<(string, bool Above, bool Large), Result> results = new();
        Parallel.ForEach(new[] { false, true }, (bool large) =>
        {
            ShellSystem system = ShellSystem.BootWithCaches(large, (@"C:\T\UP.EXE", Above), (@"C:\T\SIEVE.EXE", Sieve), (@"C:\T\W.TXT", words));
            Result boot = Since(system.Session, (0, 0, 0, 0, 0));
            lock (results)
            {
                results[("start to the prompt", false, large)] = boot;
            }
            foreach ((string name, string command) in programs)
            {
                foreach (bool above in new[] { false, true })
                {
                    Result result = Measure(system, command, above);
                    lock (results)
                    {
                        results[(name, above, large)] = result;
                    }
                }
            }
        });
        foreach ((string name, bool above, bool _) in results.Keys.Where(((string, bool, bool Large) k) => !k.Large).OrderBy(((string Name, bool Above, bool) k) => k.Above).ToArray())
        {
            Result small = results[(name, above, false)];
            Result large = results[(name, above, true)];
            output.WriteLine($"{name,-20} {(above ? "upper RAM" : "RAM"),-10} small {small.Cycles,12:N0} {small.Instructions,6:P1} {small.Data,6:P1}   large {large.Cycles,12:N0} {large.Instructions,6:P1} {large.Data,6:P1}   {(double)small.Cycles / large.Cycles:F2}");
            Assert.True(large.Cycles < small.Cycles, name);
        }
    }

    private static Result Measure(ShellSystem system, string command, bool above)
    {
        Computer computer = system.Session.Computer;
        int pid = 0;
        (long, long, long, long, long) start = default;
        Result? result = null;
        void Watch(ProgramNotice notice)
        {
            if (notice.Kind == ProgramEventKind.Loaded && !notice.Path.Contains("UP.EXE", StringComparison.OrdinalIgnoreCase))
            {
                Assert.Equal(above, notice.LoadBase >= MemorySystem.UpperMin);
                pid = notice.Pid;
                start = Now(system.Session);
            }
            else if (notice.Kind == ProgramEventKind.Ended && notice.Pid == pid)
            {
                result ??= Since(system.Session, start);
            }
        }
        computer.System.ProgramEvent += Watch;
        string printed = system.Run((above ? @"C:\T\UP " : "") + command + @" > C:\T\O", 4_000_000_000);
        computer.System.ProgramEvent -= Watch;
        Assert.Equal("", printed.Trim());
        return result ?? throw new InvalidOperationException(command + " did not run.");
    }

    private static (long, long, long, long, long) Now(HeadlessSession session)
    {
        EngineStatistics now = session.Engine.Statistics;
        return (session.Computer.Cpu.Cycles, now.InstructionCacheHits, now.InstructionCacheMisses, now.DataCacheHits, now.DataCacheMisses);
    }

    private static Result Since(HeadlessSession session, (long Cycles, long Hits, long Misses, long DataHits, long DataMisses) start)
    {
        (long cycles, long hits, long misses, long dataHits, long dataMisses) = Now(session);
        (hits, misses, dataHits, dataMisses) = (hits - start.Hits, misses - start.Misses, dataHits - start.DataHits, dataMisses - start.DataMisses);
        return new Result(cycles - start.Cycles, (double)hits / (hits + misses), (double)dataHits / Math.Max(1, dataHits + dataMisses));
    }
}
