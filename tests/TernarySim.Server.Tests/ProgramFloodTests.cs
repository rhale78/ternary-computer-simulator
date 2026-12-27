using System.Diagnostics;
using TernarySim.Core;
using TernarySim.Machine;
using TernarySim.Server.Machine;

namespace TernarySim.Server.Tests;

/// <summary>Any program may tell the debugger that a program was loaded, as often as it likes. That must not cost the server its memory.</summary>
public sealed class ProgramFloodTests : IDisposable
{
    private const int Notice = 400;
    private const int Name = 500;

    private readonly ManualResetEventSlim _diskAnswers = new ManualResetEventSlim();
    private readonly HostBench _bench;
    private int _reads;
    private int _reading;
    private int _mostAtOnce;

    public ProgramFloodTests()
    {
        _bench = new HostBench(disk: SlowDisk);
    }

    public void Dispose()
    {
        _diskAnswers.Set();
        _bench.Dispose();
    }

    /// <summary>Counts the reads and answers only when the test allows it.</summary>
    private ISectorStore? SlowDisk()
    {
        Interlocked.Increment(ref _reads);
        int now = Interlocked.Increment(ref _reading);
        InterlockedMax(ref _mostAtOnce, now);
        _diskAnswers.Wait(TimeSpan.FromSeconds(20));
        Interlocked.Decrement(ref _reading);
        return null;
    }

    private static void InterlockedMax(ref int place, int value)
    {
        int seen = Volatile.Read(ref place);
        while (value > seen)
        {
            int before = Interlocked.CompareExchange(ref place, value, seen);
            if (before == seen)
            {
                return;
            }
            seen = before;
        }
    }

    /// <summary>Lays out the notice "C:\Q.EXE was loaded as process 50" and runs a program that sends it.</summary>
    private void Run(string program)
    {
        _bench.Run(program);
        MemorySystem memory = _bench.Computer.Memory;
        memory.WriteBlock(Name, @"C:\Q.EXE".Select((char c) => (short)c).Append((short)0).ToArray());
        foreach ((int offset, int value) in ((int, int)[])[(0, 1), (2, 50), (4, 30_000), (6, Name), (8, 100)])
        {
            memory.WriteWord(Notice + offset, value);
        }
    }

    [Theory]
    [InlineData("the same process", "")]
    [InlineData("a new process each time", "    ADD B, 1\n    ST [402], B\n")]
    public async Task ManyNoticesAreReadOneAfterTheOther(string kind, string change)
    {
        ClientSession client = _bench.Connect();
        Run($"_start:\n    MOV A, {Notice}\n    MOV B, 50\nloop:\n    OUT 98, A\n{change}    JMP loop\n");
        _bench.Pass(200);
        int events = client.TakeEvents().Count((string e) => e.Contains("\"loaded\""));
        await Task.Delay(300);
        Assert.True(_bench.Computer.Cpu.Cycles > 100_000, "The program did not run.");
        Assert.True(_mostAtOnce == 1, $"{kind}: {_mostAtOnce} reads at the same time");
        Assert.InRange(events, 1, MachineHost.MaxProgramEvents);
        _diskAnswers.Set();
        await Task.Delay(300);
        Assert.InRange(Volatile.Read(ref _reads), 1, SymbolWatch.MostPrograms + 1);
    }

    /// <summary>What was held back comes when the flood is over, so that the browser knows the last program.</summary>
    [Fact]
    public void TheLastOfTooManyNoticesStillArrives()
    {
        _diskAnswers.Set();
        ClientSession client = _bench.Connect();
        Run($$"""
            _start:
                MOV A, {{Notice}}
                MOV B, 2000
            loop:
                OUT 98, A
                DJNZ B, loop
                MOV B, 77
                ST [402], B
                OUT 98, A
            here:
                JMP here
            """);
        _bench.Pass(100);
        Assert.DoesNotContain(client.TakeEvents(), (string e) => e.Contains("\"pid\":77"));
        _bench.Pass(1500);
        Assert.Contains(client.TakeEvents(), (string e) => e.Contains("\"loaded\"") && e.Contains("\"pid\":77"));
    }
}
