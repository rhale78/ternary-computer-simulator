using System.Diagnostics;
using TernarySim.Circuits;
using TernarySim.Hardware;
using TernarySim.Isa;
using TernarySim.Server.Machine;
using TernarySim.Server.Protocol;
using TernarySim.Server.Web;

namespace TernarySim.Server.Circuits;

/// <summary>Either a capture or the reason why there is none.</summary>
internal sealed record CaptureOutcome(CaptureDto? Capture, string? Missed);

/// <summary>
/// The logic analyser. The real machine is only asked for its state; the cycles are computed in a copy on a thread of the pool, so the
/// program goes on as if nobody had looked. One capture at a time.
/// </summary>
internal sealed class CaptureService(MachineHost host) : IDisposable
{
    public const int MinCycles = 9;
    public const int MaxCycles = 729;
    public const int MaxBefore = 81;

    /// <summary>With this much of a lead every stage is busy again when "now" comes.</summary>
    private const int FillUp = 27;

    /// <summary>So many cycles are looked at in the circuits before a long search on the fast engine begins.</summary>
    private const int NearCycles = 1500;

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(2);

    private readonly SemaphoreSlim _turn = new SemaphoreSlim(1);
    private CaptureBench? _bench;

    public void Dispose()
    {
        _turn.Dispose();
    }

    /// <exception cref="ApiException">The request cannot be fulfilled.</exception>
    public async Task<CaptureOutcome> Capture(CaptureRequest request, CancellationToken stop)
    {
        if (request.Cycles is < MinCycles or > MaxCycles)
        {
            throw ApiException.Bad($"A capture is {MinCycles} to {MaxCycles} cycles long, not {request.Cycles}.");
        }
        if (request.Before is < 0 or > MaxBefore)
        {
            throw ApiException.Bad($"At most {MaxBefore} cycles before the event can be kept, not {request.Before}.");
        }
        if (request.Before >= request.Cycles)
        {
            throw ApiException.Bad("The cycles before the event count toward the length, so there must be fewer of them.");
        }
        await _turn.WaitAsync(stop);
        try
        {
            return await Task.Run(() => Work(request, stop), stop);
        }
        finally
        {
            _turn.Release();
        }
    }

    private async Task<CaptureOutcome> Work(CaptureRequest request, CancellationToken stop)
    {
        CaptureTrigger trigger = request.Trigger;
        string? address = trigger.Kind == "address" ? trigger.Address ?? "" : null;
        CaptureMoment moment = await host.Ask(() => host.DescribeForCapture(address));
        CaptureProbe probe = CreateProbe(moment.Circuit.Simulator.Design, request);
        CaptureCondition condition = CreateCondition(trigger, probe, moment.Address, request.Signals.Length);
        if (_bench is null || !ReferenceEquals(_bench.Design, moment.Circuit.Simulator.Design))
        {
            _bench = new CaptureBench(moment.Circuit.Options);
        }
        CaptureBench bench = _bench;
        try
        {
            return await Work(request, probe, condition, moment, bench, stop);
        }
        finally
        {
            host.Post(bench.Release);
        }
    }

    private async Task<CaptureOutcome> Work(
        CaptureRequest request, CaptureProbe probe, CaptureCondition condition, CaptureMoment moment, CaptureBench bench, CancellationToken stop)
    {
        CaptureTrigger trigger = request.Trigger;
        long deadline = Stopwatch.GetTimestamp() + (long)(Patience.TotalSeconds * Stopwatch.Frequency);
        Func<int, int[]>? places = trigger.Kind switch
        {
            "address" => (int _) => [moment.Address!.Value],
            "interrupt" => (int vectors) => Enumerable.Range(0, 9).Select((int line) => vectors + (9 * (-10 - line))).ToArray(),
            _ => null,
        };

        // 2026-12-26: an interrupt that came a few cycles after the start was shown with fewer cycles before it than were asked for.
        // A machine that runs has the next one soon. The short one is kept, in case there is no other.
        CaptureOutcome? early = null;
        while (true)
        {
            bool running = moment.Running;
            CaptureEnd end;
            if (places is not null && await Follow(bench, places, deadline, stop) is int[] seen)
            {
                end = Return(bench, probe, condition, seen, request.Before, stop);
            }
            else
            {
                (end, running) = await LookAhead(bench, probe, condition, places, request, deadline, stop);
            }
            if (end != CaptureEnd.Found)
            {
                return early ?? new CaptureOutcome(null, Explain(end, trigger, running));
            }
            int at = bench.Cycles.Count - 1;
            CaptureEnd? cut = bench.Record(probe, request.Cycles, stop);
            CaptureOutcome found = new CaptureOutcome(await Describe(bench.Cycles, probe, request, moment, at, running, cut), null);
            if (trigger.Kind != "interrupt" || !running || at >= request.Before || Stopwatch.GetTimestamp() > deadline)
            {
                return found;
            }
            early = found;
        }
    }

    /// <summary>Waits for the running program to come to one of these places by itself.</summary>
    /// <returns>Null when it did not, or when it does not run on the fast engine.</returns>
    private async Task<int[]?> Follow(CaptureBench bench, Func<int, int[]> places, long deadline, CancellationToken stop)
    {
        CaptureWatch watch = new CaptureWatch(places, bench.Checkpoints);
        if (!await host.Ask(() => host.BeginWatch(bench, watch)))
        {
            return null;
        }
        try
        {
            while (!watch.Seen.Task.IsCompleted)
            {
                await Task.WhenAny(watch.Seen.Task, Task.Delay(30, stop));
                stop.ThrowIfCancellationRequested();
                if (Stopwatch.GetTimestamp() > deadline || (!watch.Seen.Task.IsCompleted && !await host.Ask(() => host.StillWatching(watch))))
                {
                    break;
                }
            }
        }
        finally
        {
            // Afterwards the machine thread does not touch the saved moments any more.
            await host.Ask(() =>
            {
                host.EndWatch(watch);
                return true;
            });
        }
        return watch.Seen.Task.IsCompleted ? await watch.Seen.Task : null;
    }

    private async Task<(CaptureEnd End, bool Running)> LookAhead(
        CaptureBench bench, CaptureProbe probe, CaptureCondition condition, Func<int, int[]>? places, CaptureRequest request, long deadline,
        CancellationToken stop)
    {
        while (true)
        {
            (bool running, bool onCircuits) = await host.Ask(() => host.CopyForCapture(bench));
            if (Stopwatch.GetTimestamp() > deadline)
            {
                return (CaptureEnd.TimeUp, running);
            }
            CaptureEnd end;
            if (request.Trigger.Kind == "now")
            {
                // A machine that stands still, or whose every cycle can be seen, is shown from exactly where it is.
                int lead = running && !onCircuits ? Math.Max(request.Before, FillUp) : 0;
                int passed = 0;
                end = bench.Search(
                    probe, new CaptureCondition((CaptureCycle _, CaptureCycle? _) => passed++ >= lead), request.Before, false, long.MaxValue, deadline, stop);
            }
            else if (places is null)
            {
                end = bench.Search(probe, condition, request.Before, running, long.MaxValue, deadline, stop);
            }
            else
            {
                end = bench.Search(probe, condition, request.Before, false, NearCycles, deadline, stop);
                if (end is CaptureEnd.TimeUp && Stopwatch.GetTimestamp() <= deadline)
                {
                    int[] addresses = [];
                    end = bench.RunTo((int vectors) => addresses = places(vectors), deadline, stop);
                    if (end == CaptureEnd.Found)
                    {
                        end = Return(bench, probe, condition, addresses, request.Before, stop);
                    }
                }
            }
            if (end is CaptureEnd.Found or CaptureEnd.TimeUp || !running)
            {
                return (end, running);
            }
            // The real machine is further by now, and perhaps the user has pressed a key.
            await Task.Delay(20, stop);
        }
    }

    private static CaptureEnd Return(CaptureBench bench, CaptureProbe probe, CaptureCondition condition, int[] addresses, int before, CancellationToken stop)
    {
        CaptureEnd end = bench.Return(addresses, before);
        // The event is known to come within a few hundred cycles, so this does not depend on how much time is left.
        return end == CaptureEnd.Found
            ? bench.Search(probe, condition, before, false, 20 * CaptureBench.WarmUp, long.MaxValue, stop)
            : end;
    }

    /// <summary>The signals of the request, and behind them the one the trigger looks at.</summary>
    private static CaptureProbe CreateProbe(Design design, CaptureRequest request)
    {
        CaptureTrigger trigger = request.Trigger;
        if (trigger.Kind is not ("value" or "change"))
        {
            return new CaptureProbe(design, request.Signals);
        }
        if (trigger.Path is null || trigger.Port is null)
        {
            throw ApiException.Bad("This trigger needs a signal: path and port.");
        }
        return new CaptureProbe(design, [.. request.Signals, new CaptureSignal(trigger.Path, trigger.Port)]);
    }

    private static CaptureCondition CreateCondition(CaptureTrigger trigger, CaptureProbe probe, int? address, int signal)
    {
        switch (trigger.Kind)
        {
            case "now":
                return new CaptureCondition((CaptureCycle _, CaptureCycle? _) => true);
            case "value":
                double limit = Math.Pow(3, probe.WidthOf(signal)) / 2;
                if (trigger.Value is not double wanted || wanted != Math.Floor(wanted) || Math.Abs(wanted) > limit)
                {
                    throw ApiException.Bad($"This signal has {probe.WidthOf(signal)} trits, so its values go from {-Math.Floor(limit)} to {Math.Floor(limit)}.");
                }
                long value = (long)wanted;
                return new CaptureCondition(
                    (CaptureCycle now, CaptureCycle? last) => last is not null && probe.ValueOf(now, signal) == value && probe.ValueOf(last, signal) != value, signal);
            case "change":
                return new CaptureCondition(
                    (CaptureCycle now, CaptureCycle? last) => last is not null && !probe.LevelsOf(now, signal).SequenceEqual(probe.LevelsOf(last, signal)), signal);
            case "address":
                // Only what reaches Execute is really carried out; Fetch and Decode also hold wrong guesses.
                return new CaptureCondition((CaptureCycle now, CaptureCycle? _) => IsAt(now.Pipeline.Execute, address!.Value));
            case "interrupt":
                return new CaptureCondition((CaptureCycle now, CaptureCycle? _) => TakesInterrupt(now.Pipeline));
            case "wrongGuess":
                return new CaptureCondition((CaptureCycle now, CaptureCycle? _) => GuessedWrong(now.Pipeline));
            case "cacheMiss":
                return new CaptureCondition((CaptureCycle now, CaptureCycle? last) => last is not null && (Misses(now, last, false) || Misses(now, last, true)));
            default:
                throw ApiException.Bad($"There is no trigger of the kind '{trigger.Kind}'.");
        }
    }

    private static bool IsAt(StageView stage, int address)
    {
        return stage.Valid && !stage.Interrupt && stage.Address == address;
    }

    private static bool TakesInterrupt(PipelineSnapshot now)
    {
        return now.TakesInterrupt;
    }

    private static bool GuessedWrong(PipelineSnapshot now)
    {
        return now.WrongPath && GateCircuit.IsConditional(now.Execute.Instruction);
    }

    /// <summary>A miss lasts as long as the bus needs. It counts in its first cycle.</summary>
    private static bool Misses(CaptureCycle now, CaptureCycle? last, bool data)
    {
        CacheActivity Of(CaptureCycle? cycle)
        {
            return cycle is null ? CacheActivity.Idle : data ? cycle.Pipeline.DataCache : cycle.Pipeline.InstructionCache;
        }
        return Of(now) == CacheActivity.Miss && Of(last) != CacheActivity.Miss;
    }

    private static string Explain(CaptureEnd end, CaptureTrigger trigger, bool running)
    {
        string wanted = trigger.Kind switch
        {
            "value" => $"{trigger.Path}/{trigger.Port} did not become {trigger.Value}",
            "change" => $"{trigger.Path}/{trigger.Port} did not change",
            "address" => $"The program did not come to {trigger.Address}",
            "interrupt" => "No interrupt was taken",
            "wrongGuess" => "No branch was guessed wrong",
            "cacheMiss" => "No cache missed",
            _ => "Nothing could be captured",
        };
        string why = end switch
        {
            CaptureEnd.Asleep => "The processor sleeps, and only a key or the mouse can wake it.",
            CaptureEnd.AsksForFile => "The program asks the real computer for a file first, and a copy of the machine must not do that. Try again while it runs.",
            CaptureEnd.PowerOff => "The program resets the machine or switches it off first.",
            _ => "Capture again, or choose another event.",
        };
        return end == CaptureEnd.TimeUp
            ? $"{wanted} within {Patience.TotalSeconds} seconds of {(running ? "waiting" : "looking ahead")}. {why}"
            : $"{wanted}. {why}";
    }

    private async Task<CaptureDto> Describe(
        List<CaptureCycle> cycles, CaptureProbe probe, CaptureRequest request, CaptureMoment moment, int at, bool running, CaptureEnd? cut)
    {
        Dictionary<(int Address, short First, short Second, short Third, bool Interrupt), int> known = new Dictionary<(int, short, short, short, bool), int>();
        List<StageView> list = new List<StageView>();
        int IndexOf(StageView stage)
        {
            if (!stage.Valid)
            {
                return -1;
            }
            (int, short, short, short, bool) key = (stage.Address, stage.First, stage.Second, stage.Third, stage.Interrupt);
            if (!known.TryGetValue(key, out int index))
            {
                index = list.Count;
                known.Add(key, index);
                list.Add(stage);
            }
            return index;
        }
        int[][] stages = Enumerable.Range(0, 5).Select((int s) => cycles.Select((CaptureCycle c) => IndexOf(c.Pipeline.Stages[s])).ToArray()).ToArray();
        int[] retired = cycles.Select((CaptureCycle c) => c.Pipeline.Retires ? IndexOf(c.Pipeline.Writeback) : -1).ToArray();
        List<CapturedEvent> events = new List<CapturedEvent>();
        for (int i = 0; i < cycles.Count; i++)
        {
            NoteEvents(events, i, cycles[i], i == 0 ? null : cycles[i - 1]);
        }
        (string[] texts, string place, bool passed) = await host.Ask(() => (
            host.DisassembleForCapture(list.Select((StageView s) => (s.Address, s.Instruction)).ToArray()),
            moment.Address is int address ? host.NameForCapture(address) : "",
            host.HasPassed(cycles[^1].Number)));
        return new CaptureDto
        {
            FirstCycle = cycles[0].Number,
            Cycles = cycles.Count,
            Event = at,
            EventText = request.Trigger.Kind switch
            {
                "now" => running ? "Now" : "The machine stands here",
                "value" => $"{request.Trigger.Port} becomes {request.Trigger.Value}",
                "change" => $"{request.Trigger.Port} changes",
                "address" => $"The program comes to {place}",
                _ => events.Find((CapturedEvent e) => e.Cycle == at && e.Kind == request.Trigger.Kind)?.Text ?? "",
            },
            Ahead = !running,
            Note = Note(running, passed, cut),
            ClockHz = moment.ClockHz,
            DesignHash = moment.DesignHash,
            Signals = Enumerable.Range(0, request.Signals.Length).Select((int s) => probe.Describe(s, cycles)).ToArray(),
            Instructions = list.Select((StageView s, int i) => new CapturedInstruction(s.Address, s.Interrupt ? "interrupt" : texts[i])).ToArray(),
            Stages = stages,
            Retired = retired,
            Events = events.ToArray(),
        };
    }

    private static string Note(bool running, bool passed, CaptureEnd? cut)
    {
        string note = running && !passed
            ? "Computed on a copy of the running machine, which was not disturbed. For the machine itself these cycles are still to come, and a key or the mouse may lead it elsewhere."
            : running
            ? "Computed on a copy of the running machine. The program went on meanwhile and was not disturbed."
            : "The machine stands still. This is what it will do next, computed on a copy; the machine itself has not moved.";
        return cut switch
        {
            null => note,
            CaptureEnd.AsksForFile => note + " The capture ends early, because the program now asks the real computer for a file, which a copy must not do.",
            _ => note + " The capture ends early, because the program now resets the machine or switches it off.",
        };
    }

    private static void NoteEvents(List<CapturedEvent> events, int cycle, CaptureCycle now, CaptureCycle? last)
    {
        PipelineSnapshot pipeline = now.Pipeline;
        if (TakesInterrupt(pipeline))
        {
            string[] devices = ["timer", "keyboard", "disk", "mouse", "host bridge", "serial port", "network", "counters", "pins"];
            int line = -10 - pipeline.Trap!.Value;
            events.Add(new CapturedEvent(cycle, "interrupt", line >= 0 && line < devices.Length ? $"Interrupt from the {devices[line]}" : $"Interrupt {pipeline.Trap}"));
        }
        else if (pipeline.Trap is int trap)
        {
            events.Add(new CapturedEvent(cycle, "trap", trap switch { -1 => "Illegal instruction", -2 => "Division by zero", -3 => "Forbidden instruction", -4 => "Page not in the guard", -5 => "Store to a page for reading only", _ => $"System call, vector {trap}" }));
        }
        if (GuessedWrong(pipeline))
        {
            events.Add(new CapturedEvent(cycle, "wrongGuess", pipeline.JumpTaken ? "Wrong guess: the branch is taken after all" : "Wrong guess: the branch is not taken"));
        }
        if (Misses(now, last, false))
        {
            events.Add(new CapturedEvent(cycle, "cacheMiss", "The instruction cache misses"));
        }
        if (Misses(now, last, true))
        {
            events.Add(new CapturedEvent(cycle, "cacheMiss", "The data cache misses"));
        }
    }
}
