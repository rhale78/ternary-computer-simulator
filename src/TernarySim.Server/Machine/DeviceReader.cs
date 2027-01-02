using System.Globalization;
using TernarySim.Core;
using TernarySim.Hardware;
using TernarySim.Hardware.Chips;
using TernarySim.Machine;
using TernarySim.Server.Circuits;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Machine;

/// <summary>
/// Reads what the devices hold, for the browser. It never goes through the ports: a port read takes keys out of the queue and clears flags,
/// and somebody who only looks must not change what the program will see. Machine thread only.
/// </summary>
internal sealed class DeviceReader
{
    // By operation number, see docs/spec/02-machine.md, k=7.
    private static readonly string?[] HostOperations =
    [
        null, "open", "close", "read", "write", "seek", "look up", "list", "delete", "make folder", "remove folder", "rename", "replace",
        "set attributes", "discard",
    ];

    private readonly Computer _computer;
    private ClockReading _clock = new ClockReading(0, "");
    private long _clockCycle = -1;

    public DeviceReader(Computer computer)
    {
        _computer = computer;
    }

    /// <param name="circuit">The circuits while they run, null while the fast engine does.</param>
    /// <param name="running">False while the machine stands still.</param>
    public DevicesBlock Read(ICircuitEngine? circuit, bool running)
    {
        BoardDevices board = circuit is null ? GateEngine.ReadDevices(_computer) : circuit.ReadDevices();
        return new DevicesBlock(
            Interrupts(board),
            new TimerRegisters(board.TimerCount, board.TimerReload, board.TimerRunning),
            Counters(board.Counters),
            Pins(board.Pins),
            Mover(board.Mover),
            Math(board.Math),
            new KeyboardQueue(board.Input.Count, board.Input.Next, board.Input.Modifiers),
            Mouse(board.Input),
            Video(),
            Disk(board.Disk),
            Host(board.HostRequest),
            Clock(board.Clock, running),
            Sound(board.Sound),
            new SystemRegisters(
                _computer.System.PostCode, _computer.System.LastRandom, (int)_computer.System.PowerRequest, _computer.System.ClockKilohertz),
            new SerialRegisters(board.Serial.Count, board.Serial.Rate, (board.Serial.InterruptOn ? 1 : 0) + (board.Serial.Loopback ? 3 : 0)),
            Network(board.Network),
            new CableState(_computer.Serial.Cable.Waiting, _computer.Serial.Cable.Sent, _computer.Serial.Cable.Received),
            new CableState(_computer.Network.Cable.Waiting, _computer.Network.Cable.Sent, _computer.Network.Cable.Received));
    }

    private static InterruptLines Interrupts(BoardDevices board)
    {
        int active = board.Pending & board.Enabled;
        // 2026-12-26: 18 lines of two chips. CURRENT is that of the chip which is heard.
        return new InterruptLines(
            T3.FromPlanes((uint)board.Pending, 0),
            T3.FromPlanes((uint)board.Enabled, 0),
            active == 0 ? -1 : int.TrailingZeroCount(active));
    }

    private CounterChip Counters(CountersState state)
    {
        CounterRegisters[] list = Enumerable.Range(0, CounterDevice.Counters).Select((int i) =>
        {
            CounterState counter = state[i];
            return new CounterRegisters(counter.Count, counter.Reload, counter.Compare, counter.Mode, counter.Out, _computer.Header.Read(PinHeader.Pins + i, 1));
        }).ToArray();
        return new CounterChip(state.Channel, T3.FromPlanes((uint)state.Flags, 0), list);
    }

    private static BlockMoverRegisters Mover(DmaState state)
    {
        return new BlockMoverRegisters(
            state.Status, state.Source, state.Destination, state.Count, state.Rows, T3.Wrap9(state.Buffer), state.SourceStep, state.DestinationStep,
            state.Left, state.Fill, state.Down, state.Owns, state.Looks, state.Found);
    }

    private MathRegisters? Math(MathState state)
    {
        return _computer.HasMathChip ? new MathRegisters(state.A, state.B, state.Result, state.Order, MathDevice.StatusOf(state)) : null;
    }

    /// <summary>The levels are those on the wires. A program sees an input two cycles later.</summary>
    private PinChip Pins(PinsState state)
    {
        int levels = PinsDevice.WiresOf(state, _computer.Header);
        PinBank Bank(Func<int, int> half)
        {
            return new PinBank(half(levels), half(state.Latch), half(state.Direction), half(state.Changed), half(state.Enable));
        }
        int?[] outside = Enumerable.Range(0, PinHeader.Contacts).Select((int i) => _computer.Header[i]).ToArray();
        return new PinChip([Bank((int word) => T3.Lo(word)), Bank((int word) => T3.Hi(word))], outside);
    }

    private static MouseCounters Mouse(InputState mouse)
    {
        return new MouseCounters(mouse.Column, mouse.Row, mouse.PixelX, mouse.PixelY, mouse.Buttons, mouse.Wheel, mouse.Events);
    }

    private VideoRegisters Video()
    {
        VideoDevice video = _computer.Video;
        return new VideoRegisters(
            video.Mode, video.Start, video.Cursor, video.Shape, video.Border, video.PaletteIndex, video.Palette, Beam());
    }

    /// <summary>The same rule that puts the levels on the wires of U8, so the block and the nets of a frame agree. It also holds while only the fast engine runs.</summary>
    private BeamPosition Beam()
    {
        BeamMoment beam = VideoBeam.At(_computer.Video, _computer.Memory, _computer.Cpu.Cycles);
        return new BeamPosition(
            beam.Line, beam.Along, T3.Shr(beam.Colour, 6), T3.ShiftCount(T3.Shr(beam.Colour, 3)), T3.ShiftCount(beam.Colour), beam.Sync);
    }

    private DiskRegisters Disk(DiskState disk)
    {
        ISectorStore? store = _computer.Disk.Store;
        // Nine bursts of 27 moves with three trytes make a sector.
        int moved = (81 * (disk.Burst + 4)) + (disk.Wants ? 3 * (disk.Beat + 13) : 0);
        int left = disk.Status == DiskController.Busy ? (disk.Count * DiskController.SectorSize) - moved : 0;
        return new DiskRegisters(DiskController.StatusOf(disk.Status, store is not null), disk.Sector, disk.Address, disk.Count, disk.Command, left, store?.SectorCount ?? 0);
    }

    private HostRegisters Host(int request)
    {
        int operation = _computer.Host.LastOperation;
        // A program may ask for an operation that does not exist. It gets an error, and the viewer sees the number.
        string? name = operation > 0 && operation < HostOperations.Length ? HostOperations[operation] : operation == 0 ? null : $"unknown {operation}";
        return new HostRegisters(request, name, _computer.Host.LastResult);
    }

    /// <summary>The clock follows real time, also while the machine stands still. The page then keeps the reading that belongs to the cycle on show.</summary>
    private ClockReading Clock(in ClockState state, bool running)
    {
        if (running || _clockCycle != _computer.Cpu.Cycles)
        {
            _clockCycle = _computer.Cpu.Cycles;
            _clock = new ClockReading(
                _computer.Clock.ElapsedMilliseconds, Text(state.Time),
                state.IsArmed ? Text(state.Alarm) : null, state.IsHeld, state.Rang);
        }
        return _clock;
    }

    /// <summary>Digit by digit, because a program can write a day 40 into the registers.</summary>
    private static string Text(in ClockFields time)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{time.Year:D4}-{time.Month:D2}-{time.Day:D2} {time.Hour:D2}:{time.Minute:D2}:{time.Second:D2}");
    }

    private static SoundRegisters Sound(SoundState state)
    {
        VoiceInfo[] voices = new[] { state.Minus, state.Zero, state.Plus }
            .Select((VoiceState v) => new VoiceInfo { Frequency = v.Frequency, Volume = v.Volume, Wave = v.Wave, Side = v.Side, Envelope = v.Envelope }).ToArray();
        return new SoundRegisters(state.Voice, voices);
    }

    private NetworkRegisters Network(NetworkState state)
    {
        int[] lengths = new int[NetworkFrames.Places];
        for (int i = 0; i < lengths.Length; i++)
        {
            lengths[i] = (state.Used & (1 << i)) != 0 ? _computer.Network.Frames.LengthOf(i - 1) : 0;
        }
        return new NetworkRegisters(state.Station, int.PopCount(state.Used), state.Sending, state.Length, lengths);
    }
}
