using TernarySim.Core;
using TernarySim.Machine;
using TernarySim.Server.Protocol;
using TernarySim.Storage;
using TernarySim.SystemImage;

namespace TernarySim.Server.Machine;

/// <summary>
/// Runs a program on machines of its own, without a screen, and counts from the moment it is loaded until it ends.
/// </summary>
public static class Bench
{
    private const long BootCycles = 400_000_000;
    private const long StartCycles = 100_000_000;
    private const long MostCycles = 3_000_000_000;
    private const long LookEvery = 5_000_000;

    /// <param name="rom">ROM image.</param>
    /// <param name="disk">Content of drive C. It is copied.</param>
    /// <param name="command">What to type at the prompt.</param>
    /// <param name="features">Settings of this run.</param>
    /// <param name="stop">Ends the run early.</param>
    /// <exception cref="InvalidOperationException">The program did not start or did not end.</exception>
    public static BenchResult Run(short[] rom, short[] disk, string command, Features features, CancellationToken stop)
    {
        MemoryDisk copy = new MemoryDisk(disk.Length / 729);
        for (int i = 0; i < copy.SectorCount; i++)
        {
            copy.WriteSector(i, disk.AsSpan(i * 729, 729));
        }
        HeadlessSession session = new HeadlessSession(rom, copy);
        Computer computer = session.Computer;
        computer.Switches = features.ToCfg();
        computer.WaitStates = Math.Clamp(features.WaitStates, 0, 8);
        computer.LargeCache = features.LargeCache;
        computer.LargeGuard = features.LargeGuard;
        computer.HasMathChip = features.MathChip;
        computer.Reset();
        if (!session.RunUntil((HeadlessSession s) => stop.IsCancellationRequested || AtPrompt(s), BootCycles))
        {
            throw new InvalidOperationException("The system did not start.");
        }

        int pid = 0;
        Counters? start = null;
        Counters? end = null;
        computer.System.ProgramEvent += (ProgramNotice notice) =>
        {
            if (notice is { Kind: ProgramEventKind.Loaded, Pid: > 0 } && start is null)
            {
                pid = notice.Pid;
                start = Read(session);
            }
            else if (notice.Kind == ProgramEventKind.Ended && notice.Pid == pid && start is not null)
            {
                end ??= Read(session);
            }
        };
        session.Type(command + "\n");
        session.RunUntil((HeadlessSession _) => stop.IsCancellationRequested || start is not null, StartCycles);
        stop.ThrowIfCancellationRequested();
        if (start is null)
        {
            throw new InvalidOperationException($"'{command}' did not start a program.");
        }
        for (long used = 0; end is null && used < MostCycles && !session.PoweredOff; used += LookEvery)
        {
            stop.ThrowIfCancellationRequested();
            session.RunUntil((HeadlessSession _) => end is not null, LookEvery);
        }
        return end is null
            ? throw new InvalidOperationException($"'{command}' did not end by itself within {MostCycles / 1_000_000_000} billion cycles.")
            : new BenchResult(command, features, end.Since(start));
    }

    private static bool AtPrompt(HeadlessSession session)
    {
        return session.Screen.TrimEnd().EndsWith('>') && session.Computer.Cpu.Halted;
    }

    /// <summary>The engine adds up cycles and instructions only at the end of a slice, so those two come from the CPU itself.</summary>
    private static Counters Read(HeadlessSession session)
    {
        CpuState cpu = session.Computer.Cpu;
        return MachineHost.CountersOf(session.Engine.Statistics) with { Cycles = cpu.Cycles, Instructions = cpu.Instructions };
    }
}
