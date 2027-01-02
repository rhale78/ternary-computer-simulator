# Devices

This page describes every device from the C# side: `src/TernarySim.Machine/Devices/`. The port tables are the contract between the hardware and the operating system and live in `docs/spec/02-machine.md`; where this page and the spec agree, the code was checked against it. Where they differ, the page says so.

> **State of the code when this was checked (2026-12-26).** The second interrupt controller (`InterruptController.cs`, base port 126) is the newest device.

## How a device is reached

A program talks to a device with the instructions `IN rd, port` and `OUT port, rs`. A port is a number from -4 to 4 plus nine times the device slot, and the slots begin at -1 (`Computer.FirstDevice`). `Computer` keeps its devices in an array of 15 slots (`_devices`), and `Computer.Find` maps a port to a slot and a register:

```text
number   = port + 4 + 9        (never negative)
slot     = number / 9 - 1      (-1 .. 13)
register = (number % 9) - 4    (-4 .. 4)
```

So slot *k* owns the ports 9k-4 to 9k+4 and its *base port* is 9k. A port outside the array, or in a slot with no device, reads 0 and ignores writes. Every device implements the two-method interface:

```csharp
public interface IPortDevice
{
    int Read(int register);        // some reads take something out of the device: call once per IN
    void Write(int register, int value);
}
```

`Computer.ReadPort(port)` and `WritePort(port, value)` are the entry points for both engines and for the host.

| Slot | Base | Device | Class | Interrupt line |
|---|---|---|---|---|
| -1 | -9 | Block mover | `DmaDevice` | 10 (pulse, when asked for) |
| 0 | 0 | Pins | `PinsDevice` | 8 (level) |
| 1 | 9 | Interrupt controller | `InterruptController` | |
| 2 | 18 | Timer | `TimerDevice` | 0 (pulse) |
| 3 | 27 | Keyboard | `KeyboardDevice` | 1 (level) |
| 4 | 36 | Mouse | `MouseDevice` | 3 (level) |
| 5 | 45 | Video | `VideoDevice` | |
| 6 | 54 | Disk | `DiskController` | 2 (pulse) |
| 7 | 63 | Host bridge | `HostBridge` | 4 (pulse) |
| 8 | 72 | Clock U23 | `ClockDevice` | 9 (level while RANG is on) |
| 9 | 81 | Sound | `SoundDevice` | |
| 10 | 90 | Serial port | `SerialPort` | 5 (level while a character waits) |
| 11 | 99 | System port | `SystemPort` | |
| 12 | 108 | Network controller | `NetworkPort` | 6 (level while a frame waits, or while the sender rests) |
| 13 | 117 | Counters | `CounterDevice` | 7 (level) |
| 14 | 126 | Second interrupt controller U24 | `InterruptController` | |
| 16 | 144 | Math chip U25 | `MathDevice` | 11 (pulse, when asked for) |
| 15 | 135 | Binary coprocessor U27 | `BinaryDevice` | none |
| 17 | 153 | Bus watcher U26 | `WatchDevice` | 12 (level) |

A *pulse* line is set once by an event and stays pending until the program acknowledges it. A *level* line follows a condition and drops when the cause is gone.

Four more things belong to every device:

- `Reset()` is called by `Computer.Reset`.
- `Save(BinaryWriter)` and `Load(BinaryReader)` put the state into and out of a snapshot (`Snapshot.cs`).
- Devices that count time have `Advance(cycles)`, called by `Computer.Advance`, and `CyclesUntilEvent`. The engine never advances time by more than the smallest `CyclesUntilEvent` between two device checks, so that an interrupt never arrives late. `Computer.CyclesUntilNextEvent` is the minimum over the timer, the disk, the serial port and the network.
- The disk, the network and the block mover write RAM behind the CPU's back through `BusMove.Store`, which tells `MemorySystem.ChangedByChip` which trytes changed, and the caches of the engine drop them. The host bridge may write anywhere through `MemorySystem.WriteBlock`; it calls `Computer.FlushCaches`, which bumps `CacheFlushes`.

## Interrupt controller (base 9)

Collects the interrupt lines and picks which one the CPU takes.

| Port | Register | Read | Write |
|---|---|---|---|
| 9 | PENDING | lines waiting, one trit each (line n = trit n, + when pending) | a + trit **acknowledges** that line: it is cleared, unless the line is a level line whose cause is still there |
| 10 | ENABLE | which lines are enabled | sets them |
| 11 | CURRENT | the line that would be taken now, -1 when none | |

There are two controllers with nine lines each (`Computer.Interrupts` and `Computer.MoreInterrupts`, `AllLines` 511). The second has the lines 9 to 17 and the ports 126 to 128 with the same meaning, and its turn comes when the first has nothing to say. The CPU takes the **lowest-numbered** line that is both enabled and pending, and its vector is `-10 - line`, so line 0 (the timer) is vector -10, the keyboard -11, the disk -12, the mouse -13, the host bridge -14, the serial port -15, the network -16. `InterruptController.Pulse(line)` sets a pending line, `SetLevel(line, asserted)` follows a level. The CPU also needs its own I flag at + (set with `EI`).

## Timer (base 18)

| Port | Register | Meaning |
|---|---|---|
| 18 | COUNT | cycles left (read) |
| 19 | RELOAD | cycles in the period |
| 20 | CONTROL | write a positive number to start (COUNT := RELOAD), 0 or less to stop; reads 1 while running |

When COUNT passes 0 the timer pulses line 0 and reloads. `CyclesUntilEvent` is the cycles until that; it is never 0, because the chip needs a cycle to see the end. TernDOS sets the reload from the clock register of the system port (`os/kernel/irq.c`: `kHz × (1000 / HZ)` cycles, at least 10,000), so the tick follows the clock speed the user chose.

## Keyboard (base 27)

A queue of key events (capacity 243; more are dropped and `Press` returns false). Line 1 is **held** while the queue is not empty.

| Port | Register | Meaning |
|---|---|---|
| 27 | DATA | reading takes the oldest event out; 0 if none |
| 28 | STATUS | number of events waiting |
| 29 | MODS | live modifiers: shift 1, ctrl 3, alt 9 (sums) |

An event is one word whose **low tryte** is the character (0 when the key has none) and whose **high tryte** is `code + 243 × modifiers + 6561 × released`. Key codes run from 0 to 121 (`KeyMap` in `src/TernarySim.SystemImage/KeyMap.cs` and the keyboard table of the spec); F1 to F12 are 96 to 107. A code outside that range makes `Press` throw `ArgumentOutOfRangeException`.

The host calls `Keyboard.Press(code, character, shift, ctrl, alt)` and `Release(...)`.

## Mouse (base 36)

Position, buttons and wheel, with line 3 held from a change until EVENTS is read.

| Port | Register | Meaning |
|---|---|---|
| 34 | PY | pixel row, 0 to 161 |
| 35 | PX | pixel column, 0 to 242 |
| 36 | COL | text column, 0 to 79 |
| 37 | ROW | text row, 0 to 24 |
| 38 | BUTTONS | left 1, right 3, middle 9 (sums, 0 to 13) |
| 39 | WHEEL | movement since the last read; reading clears it |
| 40 | EVENTS | number of changes since the last read; reading clears it and drops line 3 |

The host calls `Mouse.Update(col, row, px, py, buttons, wheel)`; it clamps every value and does nothing when nothing changed. The wheel adds up until a program reads it.

## Video (base 45)

Two modes over the same VRAM: 80 × 25 text (2,000 cells of two trytes: character, attribute) and 243 × 162 graphics (one tryte per pixel). There are 27 colours (-13 to +13). The `Palette` array maps palette indexes to colours.

| Port | Register | Meaning |
|---|---|---|
| 42 | BORDER | border colour |
| 43 | PALDATA | colour of the palette entry selected by PALINDEX |
| 44 | PALINDEX | selects a palette entry (-13 to 13) |
| 45 | MODE | 0 text, 1 graphics |
| 46 | START | address in VRAM, counted from the start of VRAM, of the first cell shown |
| 47 | CURSOR | cell number of the cursor |
| 48 | SHAPE | cursor shape, one trit |
| 49 | FRAME | read: frame counter at 60 Hz, from real time |

`VideoDevice.Version` goes up with every write. The device does not render anything; it only holds registers. Rendering is up to the host: the server copies the cells (or pixels) out of VRAM into a screen block and the browser paints them ([server.md](server.md), [README.md](README.md#from-a-key-press-to-pixels)).

`VideoBeam.At(video, memory, cycle)` says what the monitor cable carries in a cycle: line, place in the line, colour and SYNC. It keeps no state. `VideoBehavior` drives the four outputs of the quick U8 with it; the U8 made of gates ([video.md](../hardware/video.md)) is tested against it dot by dot; and `DeviceReader` puts it into the devices block. Its glyphs are in `CharacterRom.Font.cs`; `web/tools/font/build.mjs` writes that file and the page's `web/src/screen/font.ts` from one source.

## Disk (base 54)

A controller for an `ISectorStore` (`SectorCount`, `ReadSector`, `WriteSector`; a sector is 729 trytes). The store is `Computer.Disk.Store`, set through `ComputerOptions.Disk`.

| Port | Register | Meaning |
|---|---|---|
| 53 | SIZE | sectors on the disk (read), 0 without one |
| 54 | COMMAND | write 1 to read sectors into RAM, 2 to write sectors from RAM; starts the transfer |
| 55 | SECTOR | first sector |
| 56 | ADDRESS | RAM address |
| 57 | COUNT | number of sectors |
| 58 | STATUS | 0 ready, 1 busy, -1 bad request, -2 no disk |

A transfer goes over the bus, three trytes per transaction, in bursts of 27 moves with pauses of 81 cycles; a sector takes about 1,470 cycles at two wait states, or 811 while the processor sleeps and the pauses are left out ([disk.md](../hardware/disk.md)). While it runs the registers are locked (writes are ignored) and STATUS is 1. SECTOR, ADDRESS and COUNT go on with it, so a program sets all three before every order. At the end the controller sets STATUS and **pulses line 2**. Command 3 copies sectors on the disk itself: ADDRESS is the first sector of the target, no tryte goes over the bus, and a sector takes 729 cycles. A request that is invalid (command not 1, 2 or 3, `COUNT` below 1, a sector range outside the disk, a RAM range outside RAM, or a copy onto a place that overlaps the source) fails at once with STATUS -1 and still pulses line 2. Without a disk STATUS is -2.

The server puts a `BufferedDisk` (`src/TernarySim.Server/Machine/BufferedDisk.cs`) behind this interface: sector writes go to memory at once and to the file after a delay of 100 ms. See [storage.md](storage.md).

## Host bridge (base 63)

Lets a program use files on the real computer, confined to one folder. It is the only device that is driven by a block in RAM.

| Port | Register | Meaning |
|---|---|---|
| 63 | RUN | write 1 to run the request |
| 64 | REQUEST | RAM address of the request block |

The block is made of 18-trit words (two trytes each), so the fields sit at tryte offsets 0, 2, 4, 6, 8 and 10:

| Offset | Field | Meaning |
|---|---|---|
| +0 | op | operation, 1 to 14 (below) |
| +2 | handle | file handle |
| +4 | p1 | address of a path or a buffer |
| +6 | n | count, mode or position |
| +8 | p2 | second address |
| +10 | result | written by the bridge: 0 or positive, or a negative error |

| Op | Operation | Fields used |
|---|---|---|
| 1 | open | p1 path, n mode (0 read, 1 create, 2 read and write; add 9 for a binary file) |
| 2 | close | handle |
| 3 | read | handle, p1 buffer, n trytes |
| 4 | write | handle, p1 buffer, n trytes |
| 5 | seek | handle, n position |
| 6 | stat | p1 path, p2 a 27-tryte directory entry to fill |
| 7 | list | p1 path, n index, p2 entry to fill (1 = filled, 0 = past the end) |
| 8 | delete | p1 path |
| 9 | make directory | p1 path |
| 10 | remove directory | p1 path |
| 11 | rename | p1 old, p2 new |
| 12 | replace: rename a file, and a file with the new name is gone | p1 old, p2 new |
| 13 | set attributes | p1 path, n the sum of 3 read-only, 9 hidden, 27 system |
| 14 | discard: close, and the old file is back | handle, n = 1 to delete a file that was new |

The request runs **at once** inside the `OUT 63` instruction (the bridge does not model a delay), writes the result into the block, flushes the caches and pulses line 4. The work is done by an `IHostFiles` object supplied in `ComputerOptions.HostFiles`; without one every request returns -1. Errors: -1 failed, -2 not found, -3 exists, -4 bad handle, -5 denied (`HostError`). The implementation with all the safety rules is `HostFolder` ([storage.md](storage.md#host-folder-bridge)).

## Clock (base 72)

The registers are 68 to 76. All can be written except MILLIS; how to set the time and the alarm is in [clock.md](../hardware/clock.md). Time comes from the `TimeProvider` in `ComputerOptions.Time` (the system clock by default, a fake one in tests).

| Port | Register | Meaning |
|---|---|---|
| 68 | CONTROL | five switches, + on, - off, 0 as it is: 1 HOLD, 3 ALARM BANK, 9 ARMED, 27 RANG, 81 FOLLOW |
| 69 | WEEKDAY | 0 Sunday to 6 Saturday |
| 70 | YEAR | year |
| 71 | MONTH | month |
| 72 | MILLIS | milliseconds since the machine started |
| 73 | SECOND | second |
| 74 | MINUTE | minute |
| 75 | HOUR | hour |
| 76 | DAY | day of the month |

`ClockDevice.Sync` says how often it follows the host: `EverySecond` (then it does not count itself; it asks the host when somebody looks), `EveryFiveMinutes` or `Never`. `Battery` is what the server stores while the computer is off. The device is part of snapshots since version 10; in older ones the clock shows the time of the host.

## Sound (base 81)

Three voices. Writing VOICE (-1, 0 or +1) selects one; the other registers act on the selected voice.

| Port | Register | Meaning |
|---|---|---|
| 81 | VOICE | selected voice (one trit) |
| 82 | FREQ | frequency in hertz, 0 or more |
| 83 | VOL | volume, 0 to 13 |
| 84 | WAVE | waveform, one trit |

`SoundDevice` makes no sound. The oscillators of the gate version ([sound-and-system.md](../hardware/sound-and-system.md)) have no counterpart here. It raises `Changed(voice, state)` when a voice changes and keeps `Voices`. The server copies the voices into every status block and the browser plays them with the Web Audio API (`web/src/screen/sound.ts`).

## Serial port (base 90)

Sends and receives trytes over one ternary wire in each direction, with a character of 12 trits on the wire: a start trit, nine data trits, a check trit and a stop trit (`SerialCable.FrameTrits`). The chip is simulated cycle by cycle so that it agrees with the gate version in `src/TernarySim.Hardware/Board/SerialChip.cs`; `SerialState` is the full register set that the engines pass to each other.

| Port | Register | Read | Write |
|---|---|---|---|
| 90 | DATA | oldest received tryte (0 when none) | tryte to send |
| 91 | STATUS | `Count + 9 × transmit + 27 × sense`: Count = trytes waiting (0 to 3), transmit = -1 holding register full, 0 sending, +1 idle, sense = -1 nothing plugged in, 0 loopback plug, +1 a running computer | |
| 92 | RATE | clock cycles per trit (default 81) | sets it |
| 93 | CONTROL | trit 0 interrupt on, trit 1 loopback | trit 0 > 0 interrupt on, trit 1 > 0 loopback |
| 94 | ERRORS | check errors + 27 × lost trytes; reading clears both (each stops at 13) | |

`SerialPort.Cable` (`SerialCable`) is the socket. `Cable.Plug` is `None`, `Loopback` or `Cable`; with `Cable` the host feeds characters in with `Receive(tryte)` (up to 6,561 wait; more are dropped and counted) and takes what the machine sent with `TryTakeSent`. The server does this in `src/TernarySim.Server/Link/SerialLink.cs`, which connects two TernarySim servers on the same computer (see [server.md](server.md#the-serial-link)); TernDOS's `LINK` command is the program that uses it.

## System port (base 99)

| Port | Register | Read | Write |
|---|---|---|---|
| 98 | EVENT | | the operating system announces a program: a block with the kind 1 (loaded), 2 (ended) or 3 (now running) |
| 99 | DEBUG | | a character; `SystemPort.DebugText` is called with it |
| 100 | POST | last POST code | sets it, raises `PostCodeChanged` |
| 97 | SECRET | a word from the secure random numbers of the host, for keys. Not from the seed, not in a snapshot; the same again only after a step back | |
| 101 | RANDOM | next number from a xorshift32 generator (seed in `ComputerOptions.RandomSeed`) | |
| 102 | POWER | `PowerRequest` | 1 power off, 2 reset |
| 103 | CLOCK | clock in kHz (5000 by default, set by the host) | |

A power request makes the engine stop with `StopReason.PowerOff` or `Reset`. The server uses EVENT to know which program is running (the "program" message and the Where line in the debugger).

## Network controller (base 108)

Sends whole frames from RAM and keeps up to three received ones. The registers are in `docs/spec/02-machine.md`, k=12, and explained in [network.md](../hardware/network.md).

| Class | What it is |
|---|---|
| `NetworkPort` | the chip, cycle by cycle like the gates in `NetworkChip.cs`; `NetworkState` is the register set that the engines pass to each other |
| `NetworkFrames` | the memory in the chip; both engines use the same object |
| `NetworkCable` | the socket. The host sets `Station` (0: nothing plugged in), gives frames with `Receive` (up to 81 wait) and takes them with `TryTakeSent` |

When nothing moves on the wires, `Advance` skips the time in one step. The server connects the cable in `src/TernarySim.Server/Network/VirtualNetwork.cs` (see [server.md](server.md#the-network)).

## Block mover (base -9)

Copies, fills, searches and compares blocks and rectangles in memory. The registers are in `docs/spec/02-machine.md`, k=-1, and the chip is explained in [block-mover.md](../hardware/block-mover.md).

It is the only device that needs the bus for itself. `DmaDevice` works cycle by cycle like the gates in `BlockMoverChip.cs`, so both engines can take over from each other in the middle of a burst; `DmaState` is the register set that they pass on. `CyclesUntilHold` says when it asks for the bus, `Grant` gives it and returns the length of the burst, and `CyclesUntilRelease` is what is left of a burst that is already going on. How the fast engine makes room for it is in [fast-engine.md](fast-engine.md#other-chips-take-the-bus).

## Math chip (base 144)

Adds, subtracts, compares, multiplies and divides floating point numbers. The registers are in `docs/spec/02-machine.md`, k=16, and the chip is explained in [math-chip.md](../hardware/math-chip.md).

`MathDevice` goes through the same steps as the circuit in `MathChip.cs`, one per clock cycle. `MathState` is its register set, and `MathTransfer` carries it from one engine to the other, also in the middle of a quotient. `Computer.HasMathChip` is the switch SW4: false makes the device answer 0 and forget everything. It may change while the machine runs.

## How the browser feeds the devices

The browser never touches a `Computer`. It sends JSON messages to the server, and the machine thread of the server turns them into calls on the device objects (`MachineHost.Commands.cs`):

| Message | Call |
|---|---|
| `key` | `Keyboard.Press` or `Keyboard.Release` (code 0 to 121, otherwise ignored) |
| `text` | queue of characters; `FeedKeyboard` types one at a time, only when the keyboard queue is empty, by pressing and releasing the key for it (`KeyMap.For`) |
| `mouse` | `Mouse.Update` with clamped values |
| `power` | switches the machine on or off |
| `setRegister`, `setMemory` | write the CPU state or RAM directly |

Output goes the other way: each frame the server reads the video registers and VRAM into a *screen block* and the sound voices into the status block. The disk is a `BufferedDisk`; the host bridge is a `HostFolder` on the shared folder. See [server.md](server.md).

## Adding a device: a worked example

The array has no registration call. A device is added by editing `Computer.cs`, and that is a deliberate property of this design: the port map, the snapshot format and the gate-level board all have to change together. The example adds a dice at slot 0 (base port 0): reading ROLL throws it, writing SIDES sets the faces, and throwing the highest number pulses interrupt line 6. Slot 0 was the only free slot then. **Since this example was run, the network controller has taken line 6 and snapshot version 3.** Pins, counters and the block mover have come since, too: all slots from -1 to 14 and slot 16 are taken now, and the snapshot has version 14. To repeat the example today, make the array one longer, use slot 15 (base port 135), interrupt line 12, and the next version. The output below is from before.

### Steps

1. Write the class (`Devices/DiceDevice.cs`): implement `IPortDevice`, keep all state in the object, give it `Reset`, `Save` and `Load`.
2. In `Computer.cs`: add the property, construct it after `Interrupts`, register it in `_devices[DiceDevice.Base / 9]`, call its `Reset()` from `Computer.Reset()`.
3. In `Snapshot.cs`: save and load it, **raise `Snapshot.Version`**, and keep old snapshots readable (`version >= 3`, otherwise `Reset()` the device).
4. If the device raises an interrupt, add its line constant to `InterruptController` and pick a free line (the controller has nine; all are used now).
5. If the device has to appear in the debugger, add its names to `src/TernarySim.Server/Debug/PortNames.cs` and, if the gate board is to run it, a chip and a decoder line in `src/TernarySim.Hardware/Board/` (this is circuit design work; see below).
6. Update `docs/spec/02-machine.md`.

### The code

`Devices/DiceDevice.cs`:

```csharp
using TernarySim.Core;

namespace TernarySim.Machine;

/// <summary>A dice on the port bus. Reading ROLL throws it; throwing the highest number pulses line 6. Base port 0.</summary>
public sealed class DiceDevice : IPortDevice
{
    public const int Base = 0;
    public const int Line = 6;
    private const int DefaultSides = 6;
    private const int MaxSides = 729;

    private readonly InterruptController _interrupts;
    private uint _random;

    internal DiceDevice(InterruptController interrupts)
    {
        _interrupts = interrupts;
        Reset();
    }

    public int Sides { get; private set; }

    public int Rolls { get; private set; }

    public int Read(int register)
    {
        switch (register)
        {
            case 0:
                return Roll();
            case 1:
                return Sides;
            case 2:
                return Rolls;
            default:
                return 0;
        }
    }

    public void Write(int register, int value)
    {
        if (register == 1)
        {
            Sides = Math.Clamp(value, 2, MaxSides);
        }
    }

    internal void Reset()
    {
        Sides = DefaultSides;
        Rolls = 0;
        _random = 2463534242u;
    }

    internal void Save(BinaryWriter writer)
    {
        writer.Write(Sides);
        writer.Write(Rolls);
        writer.Write(_random);
    }

    internal void Load(BinaryReader reader)
    {
        Sides = Math.Clamp(reader.ReadInt32(), 2, MaxSides);
        Rolls = reader.ReadInt32();
        _random = reader.ReadUInt32();
    }

    private int Roll()
    {
        _random ^= _random << 13;
        _random ^= _random >> 17;
        _random ^= _random << 5;
        Rolls++;
        int value = 1 + (int)(_random % (uint)Sides);
        if (value == Sides)
        {
            _interrupts.Pulse(Line);
        }
        return value;
    }
}
```

The changes to the existing files, as a diff against the sources of that day (`diff -u`):

```diff
--- Computer.cs
+++ Computer.cs
@@ -58,6 +58,7 @@
         Serial = new SerialPort(Interrupts);
+        Dice = new DiceDevice(Interrupts);
         System = new SystemPort(Memory, options.RandomSeed);
@@ -69,6 +70,7 @@
         _devices[SerialPort.Base / 9] = Serial;
+        _devices[DiceDevice.Base / 9] = Dice;
         _devices[SystemPort.Base / 9] = System;
@@ -97,6 +99,8 @@
     public SerialPort Serial { get; }
 
+    public DiceDevice Dice { get; }
+
     public SystemPort System { get; }
@@ -163,6 +167,7 @@
         Serial.Reset();
+        Dice.Reset();
         System.Reset();
--- Snapshot.cs
+++ Snapshot.cs
@@ -15,7 +15,7 @@
-    public const int Version = 2;
+    public const int Version = 3;
@@ -119,6 +119,7 @@
         computer.Serial.Save(writer);
+        computer.Dice.Save(writer);
@@ -144,6 +145,14 @@
             computer.Serial.Load(reader);
         }
+        if (version >= 3)
+        {
+            computer.Dice.Load(reader);
+        }
+        else
+        {
+            computer.Dice.Reset();
+        }
```

### A program that uses it, compiled and run

The test program sets the dice to four faces, throws it ten times and adds up the throws in register D:

```asm
        .equ  ROLL, 0
        .equ  SIDES, 1
_start: MOV   B, 4
        OUT   SIDES, B
        MOV   C, 10
        MOV   D, 0
again:  IN    A, ROLL
        ADD   D, A
        DJNZ  C, again
        HLT
```

It was assembled with `Assembler.Assemble` from `TernarySim.Toolchain`, loaded at address 1000 into a `Computer` built from a **copy** of the Machine sources with the diff above (a throwaway project outside the solution, in `artifacts/simdocs/device2`; the repository was not changed), and run with `FastEngine.Run(10_000)`. The host program then read the device state, took a snapshot, rolled once, restored and rolled again, and reset:

```text
stopped: Halted
sides 4, rolls 10, sum of the ten rolls (register D) = 27
ROLLS register read through the port bus: 10
interrupt line 6 pending: True  (pending mask 64)
snapshot 237 bytes; roll after saving 2, roll after restoring 2, same: True
after reset: sides 6, rolls 0
```

The sum 27 for ten throws of a four-sided die is in the range 10 to 40. Line 6 is pending (`Interrupts.Pending` is 64, the bit `1 << 6`) because at least one of the ten throws hit the highest face. The snapshot step proves the state travels with a snapshot: the roll after restoring is the same as the roll right after saving, and `Rolls` and `Sides` return to the default after `Reset()`.

### What this example leaves out

- **The gate board.** On the gate-level engines the dice would not exist, because `GateEngine` clocks a circuit, and the circuit has no dice chip. A chip behaviour class would have to be written, a decoder line added to `SystemController` (`SEL_*`), and the chip placed in `Board.cs`, as was done for the serial port (`SerialChip.cs`, `SerialTransfer.cs`, `SerialSocket` behaviour). The existing devices that have no state of their own in the circuit (RAM, ROM, video, disk, host bridge, keyboard, mouse, clock, sound, system) use *behaviours* that call the same `Computer` objects, so no state has to be handed over; that is the cheapest way to add a device to the board.
- **The debugger names**: `PortNames.cs` in the server (the serial registers are in it, so the dice would need the same), and the ports table of the web UI.
- **Operating system support**: the kernel talks to devices with `__in(port)` and `__out(port, value)` (see `os/kernel`).
