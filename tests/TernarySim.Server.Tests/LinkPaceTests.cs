using TernarySim.Machine;
using TernarySim.Server.Machine;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Tests;

/// <summary>Time in a machine without a speed limit that waits for another one.</summary>
public sealed class LinkPaceTests
{
    /// <summary>A program that works for 200,000 cycles, then sleeps for some timer ticks, over and over. Counts the ticks in D.</summary>
    private const string WorkAndSleep = """
        .equ IVEC_BASE, 2187
        _start:
            MOV  SP, 30000
            MOV  A, IVEC_BASE
            MTS  IVEC, A
            MOV  A, 1
            OUT  10, A
            MOV  A, 50000
            OUT  19, A
            MOV  A, 1
            OUT  20, A
            MOV  D, 0
            EI
        loop:
            MOV  B, 60000
        work:
            DJNZ B, work
            MOV  C, 10
        sleep:
            HLT
            DJNZ C, sleep
            JMP  loop
        .org 2097
            JMP  tick
        .org 2200
        tick:
            PUSH A
            MOV  A, 1
            OUT  9, A
            ADD  D, 1
            POP  A
            RETI
        """;

    /// <summary>The other side lives in real time. Ten ticks of patience must be a tenth of a second, however fast the work in between goes. Until 2026-12-26 that was so only with a cable: a program that slept for 10 s was done after one when the host was busy.</summary>
    [Theory]
    [InlineData("serial")]
    [InlineData("network")]
    [InlineData("no cable")]
    public void A_sleep_is_never_leapt_over(string cable)
    {
        using HostBench bench = new HostBench();
        // Every look at the clock costs time, as if the work took longer than the host stays alert after a sleep.
        bench.Clock.Drift = 1500;
        ClientSession client = bench.Connect("status");
        bench.Send(client, new ClientMessage { T = "clock", Hz = 0 });
        bench.Host.Post(() =>
        {
            bench.Computer.Serial.Cable.Plug = cable == "serial" ? SerialPlug.Cable : SerialPlug.None;
            bench.Computer.Network.Cable.Station = cable == "network" ? 1 : 0;
        });
        bench.Run(WorkAndSleep);
        double start = bench.Clock.Milliseconds;
        long before = bench.Computer.Cpu.Cycles;
        bench.Pass(3000);
        double seconds = (bench.Clock.Milliseconds - start) / 1000;
        double told = (bench.Computer.Cpu.Cycles - before) / 5_000_000.0;
        Assert.InRange(told, 0, seconds * 1.6);
    }
}
