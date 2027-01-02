using TernarySim.Hardware.Chips;
using TernarySim.Machine;

namespace TernarySim.Hardware;

/// <summary>What the registers of the devices that are made of gates hold: U9 to U13, U15 to U19, and U23 to U27.</summary>
/// <param name="Pending">Latched interrupt lines, bit i for line i.</param>
/// <param name="Enabled">Enabled interrupt lines, bit i for line i.</param>
/// <param name="HostRequest">The address in U13.</param>
/// <param name="Copy">The part of U16 that copies frames over the bus.</param>
public sealed record BoardDevices(int Pending, int Enabled, int TimerCount, int TimerReload, bool TimerRunning, SerialState Serial, NetworkState Network,
    CountersState Counters, PinsState Pins, DmaState Mover, ClockState Clock, int HostRequest, DiskState Disk, NetworkCopy Copy, InputState Input, MathState Math, SoundState Sound, WatchState Watch, BinaryState Binary);

/// <summary>A look at the devices for a viewer. While the engine is live their state is in the circuit and the computer object is out of date.</summary>
public sealed partial class GateEngine
{
    /// <summary>Reads nets only. Nothing in the circuit or in the computer changes.</summary>
    public BoardDevices ReadDevices()
    {
        if (!IsLive)
        {
            return ReadDevices(_computer);
        }
        (int pending, int enabled, int count, int reload, bool running) = _probe.ReadDevices();
        return new BoardDevices(pending, enabled, count, reload, running, _serial.Read(), _network.Read(), _counters.Read(), _pins.Read(), _mover.Read(), _clock.Read(), _host.Request,
            _disk.Read(), _network.ReadCopy(), _mouse.Read(_keyboard), _math.Read(), _system.ReadSound(), _watch.Read(), _binary.Read());
    }

    /// <summary>The same from the computer object, for a machine whose circuits do not run.</summary>
    public static BoardDevices ReadDevices(Computer computer)
    {
        return new BoardDevices(
            computer.PendingLines, computer.EnabledLines, computer.Timer.Count, computer.Timer.Reload, computer.Timer.Running,
            computer.Serial.State, computer.Network.State, computer.Counters.State, computer.Pins.State, computer.Dma.State, computer.Clock.State, computer.Host.Request,
            computer.Disk.State, computer.Network.Copy,
            new InputState(computer.Keyboard.Next, computer.Keyboard.Count, computer.Keyboard.Modifiers, computer.Mouse.Column, computer.Mouse.Row, computer.Mouse.PixelX, computer.Mouse.PixelY,
                computer.Mouse.Buttons, computer.Mouse.Wheel, computer.Mouse.Events),
            computer.MathChip.State, computer.Sound.State, computer.Watcher.State, computer.Binary.State);
    }
}
