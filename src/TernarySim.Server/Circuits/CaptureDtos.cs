using System.Text.Json.Serialization;

namespace TernarySim.Server.Protocol;

// The shapes of POST /api/capture, see web/src/net/protocol.ts.

/// <param name="Path">Instance path in the design, '' for the board.</param>
/// <param name="Port">A port of that part, or the name of a net inside it.</param>
public sealed record CaptureSignal(string Path, string Port);

/// <summary>The event a capture waits for. Which properties count depends on <see cref="Kind"/>.</summary>
public sealed record CaptureTrigger
{
    /// <summary>now, value, change, address, interrupt, wrongGuess or cacheMiss.</summary>
    public string Kind { get; init; } = "now";

    public string? Path { get; init; }

    public string? Port { get; init; }

    public double? Value { get; init; }

    /// <summary>A number, a symbol or an expression with both, such as main + 4.</summary>
    public string? Address { get; init; }
}

public sealed record CaptureRequest
{
    public CaptureSignal[] Signals { get; init; } = [];

    public int Cycles { get; init; } = 243;

    /// <summary>Cycles before the event that should be kept.</summary>
    public int Before { get; init; }

    public CaptureTrigger Trigger { get; init; } = new CaptureTrigger();
}

/// <param name="Path">As asked for.</param>
/// <param name="Port">As asked for.</param>
/// <param name="Title">Title of the part.</param>
/// <param name="Width">Trits.</param>
/// <param name="Role">Role of the net, for example address.</param>
/// <param name="Binary">Only uses - and +.</param>
/// <param name="Values">Every combination of levels that occurred, highest trit first: one of - 0 + ~ (floating) ! (conflict) per trit.</param>
/// <param name="Changes">Pairs: quarter cycle since the start, index in Values. The first pair is at 0.</param>
public sealed record CapturedSignal(string Path, string Port, string Title, int Width, string Role, bool Binary, string[] Values, int[] Changes);

public sealed record CapturedInstruction(int Address, string Text);

/// <param name="Cycle">Cycles since the start of the capture.</param>
/// <param name="Kind">interrupt, trap, wrongGuess or cacheMiss.</param>
/// <param name="Text">In words.</param>
public sealed record CapturedEvent(int Cycle, string Kind, string Text);

public sealed record CaptureDto
{
    /// <summary>Number of the first clock cycle since the reset.</summary>
    public required long FirstCycle { get; init; }

    public required int Cycles { get; init; }

    /// <summary>The cycle in which the event happened, counted from the start of the capture.</summary>
    public required int Event { get; init; }

    public required string EventText { get; init; }

    /// <summary>True: the machine stood still and this is what it will do next.</summary>
    public required bool Ahead { get; init; }

    /// <summary>What to know about this capture: computed on a copy, and perhaps why it is shorter than asked.</summary>
    public required string Note { get; init; }

    public required double ClockHz { get; init; }

    public required string DesignHash { get; init; }

    public required CapturedSignal[] Signals { get; init; }

    public required CapturedInstruction[] Instructions { get; init; }

    /// <summary>For each of the five stages, for each cycle: index in Instructions, or -1 for an empty stage.</summary>
    public required int[][] Stages { get; init; }

    /// <summary>For each cycle: index of the instruction that leaves the pipeline at its end, or -1.</summary>
    public required int[] Retired { get; init; }

    public required CapturedEvent[] Events { get; init; }
}

/// <summary>The event did not come in time.</summary>
public sealed record CaptureMissedDto(string Missed);
