# The TERN-1 board

The board (`src/TernarySim.Hardware/Board/Board.cs`, module `TERN1`, or `TERN1Fast` with fast adders, which is what the web server starts with) puts the T18 processor together with memory, devices, a clock, a reset circuit and the small parts a real board needs. This page lists every chip U1 to U27, the bus with its signals and timing, the address map, the ports, the interrupt controller and timer, and how the clock and reset work. The spec behind it is `docs/spec/02-machine.md`; where this page and the spec differ, the page says so.

Every path was looked up in the elaborated design; every number marked "measured" was printed by running the gate-level board (`GateEngine`) with a throwaway program. Sizes, periods and chip tables are from 2026-12-31 and, for U1 and the whole board, 2027-01-01, printed by `tern bench --sizes`. The two traces further down (bus and timer) were printed before the chips U11, U12 and U14 became gates, and were not run again.

## Size

| | TERN1 (ripple adders) | TERN1Fast |
|---|---|---|
| gates (cells with transistors, flip-flops not counted) | 17,844<!--=board.drivers--> | 18,684<!--=fast.drivers--> |
| flip-flops | 3,360<!--=board.flops--> | 3,360<!--=fast.flops--> |
| cells with transistors in all | 19,394 | 20,234 |
| macros | 30 | 30 |
| transistors | 449,615<!--=board.transistors--> | 470,255<!--=fast.transistors--> |
| parts without transistors (macros, resistors, capacitors, connectors, switches, constants) | 601 | 646 |
| depth (longest gate chain) | 83 | 61 |
| nets | 19,646 | 20,486 |
| minimum clock period | 189.1<!--=board.ns--> ns (5.29<!--=board.mhz--> MHz) | 152.5<!--=fast.ns--> ns (6.56<!--=fast.mhz--> MHz) |

`Design.GateCount`, the page **Hardware** and `GET /api/design` say 17,349<!--=board.gates--> and 18,189<!--=fast.gates-->: they leave out the 495 bus drivers (TBUF), which this table and the chip table count as gates.

The processor can be built with small caches, and the video chip with the memory chips can be built from gates (**every gate**, [video.md](video.md)). Eight boards come out of this:

| Caches | Video and memory | Gates, ripple / fast | Transistors, ripple / fast | Shortest period, ripple / fast |
|---|---|---|---|---|
| large (the standard) | macros | 17,844<!--=board.drivers--> / 18,684<!--=fast.drivers--> | 449,615<!--=board.transistors--> / 470,255<!--=fast.transistors--> | 189.1<!--=board.ns--> / 152.5<!--=fast.ns--> ns |
| small | macros | 16,141 / 16,981 | 422,860 / 443,500 | 187.3 / 150.7 ns |
| large | gates | 19,183 / 20,023 | 466,640 / 487,280 | 197.3 / 160.7 ns |
| small | gates | 19,162 / 20,002 | 466,328 / 486,968 | 197.0 / 160.4 ns |

With the video chip and the memory chips in gates there are 3,549<!--=all.flops--> flip-flops and 46 macros. All sizes and periods were counted again on 2027-01-01 with `tern bench --sizes` (`TransistorTotals`, `TimingAnalysis.Run`). The memory cells themselves are not counted.

A **macro** is a part simulated by behaviour, not by gates. There are 30: inside U1 the six cache banks and for each of them a second copy of its tags; the six RAM chips; the ROM; the video controller; what stands outside the port chips, which is the keys and the mouse and the memory of the key queue (U11), the disk itself (U12), the shared folder (U13), the speaker, power switch and chance numbers (U14), the frame memory (U16) and the time receiver (U23); the sockets j9 (serial) and j7 (network); and the bench at the header j10. Their code is in `ChipBehaviors.cs`, `ClockChip.cs`, `HostChip.cs`, `MacroChips.cs`, `SerialChip.cs`, `NetworkChip.cs` and `Cpu/Cache.cs`. They are the reason a 1.6-million-tryte RAM does not mean 14 million simulated cells.

**Chips that became gates on 2026-12-26.** U11 (keyboard and mouse), U12 (disk) and U14 (sound and system) were one macro each until then. U24 (second interrupt controller) and U25 (math chip) are new, and were gates from the start.

In the circuit explorer each macro opens into a **block diagram**: decoders, cell arrays, selectors, registers and drivers between the real pins. The levels of its inner wires are worked out in the browser from the pins and from what the chip holds, with the function of the behaviour class; they are not simulated gates, and the drawing says so. The drawings are in `web/src/explorer/blocks`, with a test for each that compares it with the behaviour over many cases. A change to a behaviour class or to the pins of a macro belongs into both places. How a memory array is folded into lines and columns is a choice of the drawing where the hardware does not fix it.

The sizes include the buffers that made the board faster, the buffers of the clock tree and the page guard. `timing.md` tells the story of the buffers.

## The chips

```mermaid
flowchart TB
    subgraph board[TERN1 board]
      U2["U2 System controller<br/>clock, reset, port select"]
      U1["U1 T18 processor"]
      U3["U3 Memory controller"]
      U4["U4 RAM bank -"]
      U5["U5 RAM bank 0"]
      U6["U6 RAM bank +"]
      U7["U7 ROM"]
      U8["U8 Video"]
      U9["U9 Interrupt controller"]
      U24["U24 Second interrupt controller"]
      U10["U10 Timer"]
      U11["U11 Keyboard + mouse"]
      U12["U12 Disk"]
      U13["U13 Host bridge"]
      U14["U14 Sound, system"]
      U15["U15 Serial port"]
      U16["U16 Network controller"]
      U17["U17 Three counters"]
      U18["U18 General-purpose pins"]
      U19["U19 Block mover (DMA)"]
      U20["U20 upper RAM bank -"]
      U21["U21 upper RAM bank 0"]
      U22["U22 upper RAM bank +"]
      U23["U23 Clock and calendar"]
      U25["U25 Math chip"]
      U26["U26 Bus watcher"]
      U27["U27 Binary coprocessor"]
    end
    U1 <-->|"A(18) D(27) RW SIZE SPACE READY"| U3
    U3 --> U4 & U5 & U6 & U7 & U8 & U20 & U21 & U22
    U1 <-->|"port transactions"| U8 & U9 & U10 & U11 & U12 & U13 & U14 & U15 & U16 & U17 & U18 & U19 & U23 & U24 & U25 & U26 & U27
    U19 <-->|"HOLD, HLDA, also for U16 and U12"| U1
    U19 -->|"A(18) D(27) RW SIZE while it has the bus"| U3
    U12 -->|"the same, for a sector"| U3
    U16 -->|"the same, for a frame"| U3
    U2 -->|"CLK RST SEL_*"| U1
    U10 -->|"line 0"| U9
    U11 -->|"lines 1, 3"| U9
    U12 -->|"line 2"| U9
    U13 -->|"line 4"| U9
    U15 -->|"line 5"| U9
    U15 <-->|"TX, RX, SENSE"| J9["j9 Serial socket"]
    U16 -->|"line 6"| U9
    U16 <-->|"TX, RX, carriers, station"| J7["j7 Network socket"]
    U17 -->|"line 7"| U9
    U18 -->|"line 8"| U9
    U17 <-->|"OUT, IN"| J10["j10 Pin header"]
    U18 <-->|"A0 to A8, B0 to B8"| J10
    U23 -->|"line 9"| U24
    U19 -->|"line 10"| U24
    U25 -->|"line 11"| U24
    U26 -->|"line 12"| U24
    U1 -->|"CODE, RETIRE, HALTED"| U26
    U24 -->|"IRQ VEC"| U9
    U9 -->|"IRQ VEC"| U1
```

| Ref | Chip | Path | Implementation | Gates / flip-flops / transistors |
|---|---|---|---|---|
| U1 | T18 processor | `u1` | gates (`processor.md`); the six cache arrays and the six copies of their tags are macros | 5,298<!--=u1.gates--> / 1,508<!--=u1.flops--> / 163,148<!--=u1.transistors--> (fast 6,138<!--=u1.fast.gates--> / 1,508<!--=u1.fast.flops--> / 183,788<!--=u1.fast.transistors-->) |
| U2 | System controller: oscillator, reset synchroniser, port decoder, cache-flush OR | `u2` | gates | 84<!--=u2.gates--> / 2<!--=u2.flops--> / 652<!--=u2.transistors--> |
| U3 | Memory controller: bank locator, region select, lane rotators, wait counter | `u3` | gates | 335<!--=u3.gates--> / 2<!--=u3.flops--> / 4,032<!--=u3.transistors--> |
| U4, U5, U6 | RAM banks for lowest address trit −, 0, + (531,441 trytes each) | `u4`, `u5`, `u6` | macro `RamBank`, or gates ([video.md](video.md)) | |
| U7 | ROM, 19,683 trytes | `u7` | macro `Rom`, or gates | |
| U8 | Video controller: 177,147 trytes of video memory and 9 ports | `u8` | macro `VideoController`, or gates ([video.md](video.md)) | |
| U9 | Interrupt controller, lines 0 to 8 | `u9` | gates | 161<!--=u9.gates--> / 18<!--=u9.flops--> / 2,346<!--=u9.transistors--> |
| U24 | Second interrupt controller, lines 9 to 17 | `u24` | gates | 161<!--=u24.gates--> / 18<!--=u24.flops--> / 2,346<!--=u24.transistors--> |
| U10 | Interval timer, 18-trit down-counter | `u10` | gates | 230<!--=u10.gates--> / 37<!--=u10.flops--> / 5,045<!--=u10.transistors--> |
| U11 | Keyboard and mouse port ([keyboard-and-mouse.md](keyboard-and-mouse.md)) | `u11` | gates; macros `KeysAndMouse` and `KeyMemory` | 520<!--=u11.gates--> / 63<!--=u11.flops--> / 11,343<!--=u11.transistors--> |
| U12 | Disk controller; also copies sectors by itself ([disk.md](disk.md)) | `u12` | gates; the disk is the macro `DiskPlatter` | 1,385<!--=u12.gates--> / 67<!--=u12.flops--> / 27,613<!--=u12.transistors--> |
| U13 | Host bridge: files on the real computer ([host-bridge.md](host-bridge.md)) | `u13` | gates; the folder on the real computer is the macro `HostFolder` | 77<!--=u13.gates--> / 19<!--=u13.flops--> / 1,665<!--=u13.transistors--> |
| U14 | Sound and system port ([sound-and-system.md](sound-and-system.md)) | `u14` | gates; the outside world is the macro `SystemOutside` | 1,849<!--=u14.gates--> / 296<!--=u14.flops--> / 50,069<!--=u14.transistors--> |
| U15 | Serial port: one wire out, one wire in, trits one after another (`serial.md`) | `u15` | gates; its cable socket j9 is the macro `SerialSocket` | 352<!--=u15.gates--> / 107<!--=u15.flops--> / 10,376<!--=u15.transistors--> |
| U16 | Network controller: whole frames between RAM and a network (`network.md`) | `u16` | gates; its frame memory and its socket j7 are the macros `NetworkMemory` and `NetworkSocket` | 593<!--=u16.gates--> / 104<!--=u16.flops--> / 12,742<!--=u16.transistors--> |
| U17 | Three counters for programs (`pins-and-counters.md`) | `u17` | gates | 804<!--=u17.gates--> / 190<!--=u17.flops--> / 23,063<!--=u17.transistors--> |
| U18 | 18 general-purpose pins (`pins-and-counters.md`) | `u18` | gates; the header j10 has the macro `bench` | 396<!--=u18.gates--> / 126<!--=u18.flops--> / 10,696<!--=u18.transistors--> |
| U19 | Block mover: copies, fills and searches memory by itself (`block-mover.md`) | `u19` | gates | 828<!--=u19.gates--> / 158<!--=u19.flops--> / 21,342<!--=u19.transistors--> |
| U20, U21, U22 | Upper RAM: banks for lowest address trit −, 0, + (1,594,323 trytes each) | `u20`, `u21`, `u22` | macro `UpperRamBank`, or gates | |
| U23 | Clock and calendar with an alarm ([clock.md](clock.md)) | `u23` | gates; the way to the time of the real computer is the macro `TimeReceiver` | 625<!--=u23.gates--> / 84<!--=u23.flops--> / 12,970<!--=u23.transistors--> |
| U25 | Math chip: floating point numbers ([math-chip.md](math-chip.md)) | `u25` | gates | 967<!--=u25.gates--> / 108<!--=u25.flops--> / 19,625<!--=u25.transistors--> |
| U26 | Bus watcher: counts what goes over the bus, and notices who touches a place in memory ([watch-chip.md](watch-chip.md)) | `u26` | gates | 1,442<!--=u26.gates--> / 325<!--=u26.flops--> / 43,885<!--=u26.transistors--> |
| U27 | Binary coprocessor: 32 bits, conversions, CRC-32 ([binary-chip.md](binary-chip.md)) | `u27` | gates | 1,680<!--=u27.gates--> / 128<!--=u27.flops--> / 26,429<!--=u27.transistors--> |

The counts are from the ripple-adder board; bus drivers count as gates. Only U1 differs with the fast adders.

The header j10 itself has 57 gates with 228 transistors. They are the switches of the bench.

Passive parts, named as on a schematic:

| Ref | Part | Job |
|---|---|---|
| x1 | crystal, 5.000 MHz | the clock source; c1, c2 (27 pF) load it; r1 (1 MΩ) is the feedback resistor |
| sw1 | 5 switches, 3 positions each | CFG: the five processor features (`processor.md`); output is the 5-trit CFG input. The sixth trit of the CFG register, GUARD, is not on the board |
| sw2 | 2 switches, 3 positions each | WAITS: wait states (see below) |
| sw4 | 1 switch, 2 positions | the power of U25: + it is there, - its socket is empty |
| sw3 | push button | reset; r2 (10 kΩ) pulls the line to −5 V; c3 (1 µF) debounces |
| r3 | 10 kΩ | pulls the STOP wire of j2 to −5 V |
| j1 | 4-pin DIN | power in: +9 V, 0, −9 V |
| vr1, vr2 | 7805, 7905 regulators | +5 V and −5 V rails; c4, c5 (470 µF) at the inputs, c6, c7 (100 µF) at the outputs |
| d1, r4 | green lamp, 1.5 kΩ | power lamp |
| d2, r5 | red lamp, 3.9 kΩ | disk active |
| d3, r6 | red lamp, 3.9 kΩ | processor halted |
| j2 | 4-pin header | debug: STOP, STOPPED, RETIRE, 0 V |
| j5 | 11-pin DIN | monitor: RED, GREEN, BLUE with three trits each, SYNC. They carry the dot that the beam draws in the present cycle, on every engine that computes circuits ([02-machine.md](../spec/02-machine.md), "Beam") |
| j6 | 2-pin header | the disk's ACTIVE signal, for a lamp in the front of a case |
| j7 | network socket (macro `NetworkSocket`) | TX and RX with a carrier wire each, and three wires with the station number; the far end is played by the simulator (`network.md`) |
| j8 | 2-pin header | speaker (also stays at 0; the browser makes the sound) |
| j9 | serial socket (macro `SerialSocket`) | TX out, RX in, SENSE tells what is plugged in; the far end is played by the simulator (`serial.md`) |
| j10 | pin header, 24 pins | the 18 pins of U18, and OUT and IN of the three counters; the view "Pins" is plugged in here |
| rn1 to rn3 | 9 × 2.2 kΩ each | pull the 27 data-bus wires to 0 V |
| rn10, rn11 | 9 × 2.2 kΩ each | pull the 18 address wires to 0 V |
| rn12 | 2 × 2.2 kΩ | pulls RW and SIZE to 0 V |
| rn4 to rn6 | 9 × 2.2 kΩ each | pull the 27 wires from the memory banks to 0 V |
| rn7 to rn9 | 9, 9 and 3 resistors | pull open pins of j10 to 0 V |
| c11, c12 to c251, c252 | 100 nF each | two per chip, one for each supply (+5 to 0 and 0 to −5) |

The pull-to-zero resistors make an undriven bus read as 0: "an empty address reads as 0", as the memory controller documents it. The simulation and the drawings show those wires at 0 V, too. A wire without such a resistor that nobody drives is shown as floating.

## The supply

Three rails stand for the three trit values: +5 V, 0 V and −5 V. The simulation represents them as constants (`supply_plus`, `supply_zero`, `supply_minus`). The regulators and connectors are parts with names and values; they are not simulated electrically.

## The bus

U1 starts every transaction, except while it has lent the bus to another chip. Three chips can take it: the disk controller U12, the network controller U16 and the block mover U19 (`block-mover.md`). They stand in a row in front of the HOLD pin of U1, and whoever is farther from U1 goes first. Everything else is shared: 18 address wires, 27 data wires, and a few single-trit control wires. At any moment one chip drives the data wires; the others listen or let go (`TBUF` cells, `describing-circuits.md`).

| Signal | Trits | Driven by | Meaning |
|---|---|---|---|
| `A` | 18 | U1, U12, U16 or U19 | address (memory) or port number |
| `D` | 27 | whoever leads the bus on a write, memory or device on a read | data; lane 0 (trits 0 to 8) is the tryte at A, lane 1 the tryte at A+1, lane 2 the tryte at A+2 |
| `RW` | 1 | U1, U12, U16 or U19 | + read, 0 idle, − write |
| `SIZE` | 1 | U1, U12, U16 or U19 | − one tryte, 0 one word (2 trytes), + three trytes |
| `SPACE` | 1 | U1 | + memory, − ports |
| `READY` | 1 | U3 (`u3/wait_counter/ready`) | + in the last cycle of a transaction |
| `IRQ` | 1 | U9 | + when an enabled interrupt is pending |
| `VEC` | 4 | U9 | vector number offered with IRQ (−10 − line) |
| `HOLD` | 1 | U12, U16 or U19, passed along the row | + asks for the bus |
| `HLDA` | 1 | U1 | + when U1 has let go of the bus. Its program goes on from the caches |
| `STOP` | 1 | j2 | + asks U1 to stop fetching, for a debugger |
| `STOPPED` | 1 | U1 | + when the pipeline is empty and nobody has the bus |
| `LENT` | 1 | U1 | + while HLDA or STOPPED is +. U12, U16 and U19 count their pauses with it, and U26 listens |
| `RESET` (`RST` at the chip pins) | 1 | U2 | + resets the chip |
| `CFLUSH` | 1 | U2 | + empties the processor's caches |
| `CDROP` | 1 | U2 | + while U12, U16 or U19 writes: the caches drop the trytes at this address |
| `CLK` | 1 | U2 | the four-level clock |
| `CFG` | 5 | sw1 | processor features |
| `WAITS` | 2 | sw2 | wait states |

One trit per function is the point: RW says read, idle or write in one wire, SIZE says tryte, word or triple in one wire, SPACE says memory or ports in one wire. A binary bus needs separate read, write and idle encodings.

### Timing of a transaction

A transaction takes **1 + W cycles**, where W is the wait-state setting (default 2). READY is + only in the last cycle. U1 holds address, RW and SIZE steady until READY. The trace below is the real output of the gate-level board with W = 2 running this program from ROM:

```
_start:  MOV X, 1000
         MOV A, 5
         ST [X], A
         LD B, [X]
         OUT 99, A
         HLT
```

Each row is the state of U1's pins after one clock edge. The first columns are the control wires, then the address, then the three data lanes in decimal (the lanes show whatever the wires hold; they mean something only when RW is not 0).

```
cyc | RW SIZE SPACE READY | A (decimal) | D lane0 / lane1 / lane2
  1 |  +   +    +     -   |  -1594323 | 396 / 1000 / 405
  2 |  +   +    +     +   |  -1594323 | 396 / 1000 / 405
  3 |  +   +    +     -   |  -1594321 | 405 / 5 / -7777
  4 |  +   +    +     -   |  -1594321 | 405 / 5 / -7777
  5 |  +   +    +     +   |  -1594321 | 405 / 5 / -7777
  ...
 12 |  -   0    +     -   |      1000 | 5 / 0 / 0
 13 |  -   0    +     -   |      1000 | 5 / 0 / 0
 14 |  -   0    +     +   |      1000 | 5 / 0 / 0
 15 |  +   +    +     -   |  -1594317 | -2673 / 99 / -6399
 16 |  +   +    +     -   |  -1594317 | -2673 / 99 / -6399
 17 |  +   +    +     +   |  -1594317 | -2673 / 99 / -6399
 18 |  +   +    +     -   |      1000 | 5 / 0 / 0
 19 |  +   +    +     -   |      1000 | 5 / 0 / 0
 20 |  +   +    +     +   |      1000 | 5 / 0 / 0
 ...
 24 |  -   0    -     -   |        99 | 5 / 0 / 0
 25 |  -   0    -     -   |        99 | 5 / 0 / 0
 26 |  -   0    -     +   |        99 | 5 / 0 / 0
 27 |  +   +    +     -   |  -1594314 | 0 / 0 / 0
```

What the rows show:

1. **Cycles 1 to 2.** The first instruction fetch: RW +, SIZE + (three trytes), SPACE + (memory), address −1,594,323 (the first tryte of the ROM, the reset address). The three lanes carry the trytes `396`, `1000` and `405`: `MOV X, 1000` (first tryte 396, constant 1000) and the first tryte of `MOV A, 5`. Row 1 is the state after the first clock edge, so the transaction had already started; READY is − in all but the last cycle of a transaction and + in the last.
2. **Cycles 3 to 5.** The next fetch, at −1,594,321: three cycles, W = 2.
3. **Cycles 12 to 14.** The store `ST [X], A`: RW −, SIZE 0 (word), address 1000, lane 0 = 5, lane 1 = 0. This is a write of one word (two trytes). A store from Memory goes ahead of the next fetch because the Memory stage has priority on the bus.
4. **Cycles 18 to 20.** The load `LD B, [X]`: the data cache misses and reads three trytes at once (SIZE +), `5 / 0 / 0`.
5. **Cycles 24 to 26.** The port write `OUT 99, A`: SPACE −, address 99 (port number), SIZE 0, data 5. Port 99 is DEBUG of U14.
6. **Cycle 27 on.** Fetch resumes. After the last instruction (cycle 30 on) RW goes to 0: the bus is idle (the processor sleeps in `HLT`).

The transactions cost 3 cycles each at W = 2, 1 + W as the spec says. Port transactions take the same time as memory transactions; the wait counter is in U3, which also answers READY for ports.

### Wait states

U3 contains a two-trit counter (`u3/wait_counter`, 10 gates, 2 flip-flops). Two three-position switches (sw2) give two trits: the nine settings −4 to +4 stand for 0 to 8 wait cycles. The counter rests at −4; while a request waits, it counts up by one per cycle, and when it equals the switches READY goes + and the counter returns to −4. (So the switch value v means W = v + 4; W = 2 is v = −2. `MemoryController.MaxWaitStates` is 8.)

Measured effect on the 5-instruction `hazard` program (`processor.md`): W = 0, 1, 2, 3, 4 give 9, 16, 23, 30, 37 cycles.

## How U3 finds three trytes in one go

U3 turns one bus transaction into work for three RAM banks. The address is written 3 × row + t, where t is the lowest trit (−1, 0, +1) and row is the other 17 trits. Bank − holds all addresses with t = −1, bank 0 those with t = 0, bank + those with t = +1. The trytes at A, A+1 and A+2 have three different lowest trits, so they always lie in three different banks and all three move in one cycle: a binary machine with two or four banks has "misaligned" addresses that cost a second trip.

Two things must be fixed up, and one trit (the lowest address trit, `LANE`) controls both:

| Lowest trit of A | row for bank − | row for bank 0 | row for bank + |
|---|---|---|---|
| − | row | row | row |
| 0 | row + 1 | row | row |
| + | row + 1 | row + 1 | row |

One incrementer (`u3/locator/add_one`) makes row + 1; one MUX3 per bank takes row or row + 1 (`row_minus`, `row_zero`); bank + needs no selector. The data lanes are rotated into place by one row of three-way selectors per direction (`u3/needs` for the lane flags, `u3/write_path` on a write, `u3/read_path/to_lanes` on a read), controlled by the same trit. The memory map is read off the address directly (module `RegionSelect`, three instances `u3/regions/region_minus/zero/plus`, one per bank, because three trytes in a row may straddle the end of a region):

| Address trits | Rule |
|---|---|
| 15 to 17 | must be 0, else no region |
| 14 | + upper RAM, whatever trits 0 to 13 are; − no region; 0: trit 13 decides |
| 13 | − ROM, 0 RAM, + video memory |
| ROM: 9 to 12 | must be 0 (ROM has 3⁹ trytes) |
| VRAM: 11 to 12 | must be 0 (3¹¹ trytes) |

"Because the regions are centred, 'these trits are 0' already means 'at most this far from the centre, on either side'." A tryte that belongs to no region wakes no chip; the pull-down resistors then make it read as 0.

LANES (module `LaneNeeds`): SIZE selects which lanes are used: the first always, the second unless SIZE is −, the third only if SIZE is +. Reads drive lanes onto D (`TBUF` per lane, enabled by READ and the lane flag); on a write, U1 drives D.

## Address map

Addresses are signed 18-trit words. Measured against the code (`RegionSelect`, `MacroChips`):

| Trit 14, 13 | Region | Centre | Range | Size | Chip |
|---|---|---|---|---|---|
| 0, 0 | RAM | 0 | −797,161 .. +797,161 | 3¹³ = 1,594,323 trytes (3 banks of 3¹² = 531,441) | U4, U5, U6 |
| 0, − | ROM | −1,594,323 | centre ± 9,841 | 3⁹ = 19,683 trytes | U7 |
| 0, + | video memory | +1,594,323 | centre ± 88,573 | 3¹¹ = 177,147 trytes | U8 |
| +, any | upper RAM | +4,782,969 | 2,391,485 .. 7,174,453 | 3¹⁴ = 4,782,969 trytes (3 banks of 3¹³ = 1,594,323) | U20, U21, U22 |

- Unmapped reads return 0. Unmapped writes, and writes to ROM, are ignored.
- The processor starts at the centre of the ROM, −1,594,323 (−3¹³).
- By convention the kernel uses negative RAM and programs positive RAM. Address 0 is never handed out, so NULL stays invalid.
- RAM chip number for address A: U4 when the lowest trit is −, U5 when 0, U6 when +. `Board.RamBankTrit` maps `u4 → −1`, `u5 → 0`, `u6 → +1`. In the upper RAM it is U20, U21 and U22 in the same way.
- **The small caches do not keep the upper RAM.** The tag of a cache row holds 14 trits of the address, and the part of `CacheBank` that looks at the address (`IN_RANGE`) lets only transactions through that lie wholly within trits 17 to 14 = 0. The next row has to lie there too, because an instruction may begin in one row and end in the next. So the last addresses before 2,391,485 are not kept either; there is no memory there. Everything behind goes over the bus, with one transaction for each access. The [large caches](processor.md#small-and-large-caches), which are the standard since 2027-01-01, keep it.

## Ports

Ports are reached with `IN` and `OUT` (SPACE −). A device owns nine ports: **port = 9 × k + r**, k the device number, r from −4 to +4. The two lowest trits of the port number are r; the next three are k. U2's port decoder (`u2/decoder`) checks that trits 5 and up are 0 and then wakes the chip whose k matches (`SEL_*` lines). Only when RW is not 0 is any chip selected.

| k | Device | Chip | Select line | Ports (centre) | Registers (spec) |
|---|---|---|---|---|---|
| -1 | block mover | U19 | `SEL_BLOCKS` | -9 | -9 CONTROL and STATUS, -8 SOURCE, -7 DESTINATION, -6 COUNT, -5 ROWS, -10 VALUE, -11 SOURCE STEP, -12 DESTINATION STEP, -13 FOUND |
| 0 | pins | U18 | `SEL_PINS` | 0 | 0 to 3 PINS, DIRECTION, CHANGED, ENABLE of bank A, -1 to -4 the same of bank B |
| 1 | interrupt controller | U9 | `SEL_INTERRUPTS` | 9 | 9 PENDING, 10 ENABLE, 11 CURRENT |
| 2 | timer | U10 | `SEL_TIMER` | 18 | 18 COUNT, 19 RELOAD, 20 CONTROL |
| 3 | keyboard | U11 | `SEL_KEYBOARD` | 27 | 27 DATA, 28 STATUS, 29 MODS |
| 4 | mouse | U11 | `SEL_MOUSE` | 36 | 36 COL, 37 ROW, 38 BUTTONS, 39 WHEEL, 40 EVENTS, 35 PX, 34 PY |
| 5 | video | U8 | `SEL_VIDEO` | 45 | 45 MODE, 46 START, 47 CURSOR, 48 SHAPE, 49 FRAME, 44 PALINDEX, 43 PALDATA, 42 BORDER |
| 6 | disk | U12 | `SEL_DISK` | 54 | 54 COMMAND (1 read, 2 write, 3 copy on the disk), 55 SECTOR, 56 ADDRESS, 57 COUNT, 58 STATUS, 53 SIZE |
| 7 | host bridge | U13 | `SEL_HOST` | 63 | 63 command, 64 REQUEST |
| 8 | clock (time of day) | U23 | `SEL_CLOCK` | 72 | 72 MILLIS, 73 SECOND, 74 MINUTE, 75 HOUR, 76 DAY, 71 MONTH, 70 YEAR, 69 WEEKDAY, 68 CONTROL |
| 9 | sound | U14 | `SEL_SOUND` | 81 | 81 VOICE, 82 FREQUENCY, 83 VOLUME, 84 WAVE |
| 10 | serial port | U15 | `SEL_SERIAL` | 90 | 90 DATA, 91 STATUS, 92 RATE, 93 CONTROL, 94 ERRORS (ports 86 to 94 belong to the device) |
| 11 | system | U14 | `SEL_SYSTEM` | 99 | 97 SECRET, 99 DEBUG, 100 POST, 101 RANDOM, 102 POWER, 103 CLOCK, 98 EVENT |
| 12 | network controller | U16 | `SEL_NETWORK` | 108 | 106 CONTROL, 107 STATION, 108 COMMAND, 109 ADDRESS, 110 LENGTH, 111 STATUS, 112 ERRORS |
| 13 | counters | U17 | `SEL_COUNTERS` | 117 | 116 ENDED, 117 CHANNEL, 118 COUNT, 119 RELOAD, 120 COMPARE, 121 MODE |
| 14 | second interrupt controller | U24 | `SEL_INTERRUPTS2` | 126 | 126 PENDING, 127 ENABLE, 128 CURRENT |
| 16 | math chip | U25 | `SEL_MATH` | 144 | 144 COMMAND and STATUS, 145 A, 146 B, 147 RESULT, 148 always 14 |
| 15 | binary coprocessor | U27 | `SEL_BINARY` | 135 | 131 always 32, 132 UPPER and 133 LOW (bits), 134 BYTES, 135 ORDER and STATUS, 136 NUMBER, 137 SECOND, 138 HALF, 139 SECOND HALF |
| 17 | bus watcher | U26 | `SEL_WATCH` | 153 | 149 CONTROL, 150 SELECT, 151 FROM, 152 TO, 153 KIND, 154 HIT, 155 ADDRESS, 156 COUNT |

Every k from -1 to 17 has a device. From 14 on the number needs a fourth trit, which `PortActive` looks at (`HIGH`). The keyboard, the mouse and the host have no socket in the drawing: what they send comes from the simulator straight into U11 and U13. The select table is `SystemController.Devices`. Port 99 is the DEBUG port that the trace above wrote to. The full meaning of every register (event words, key codes, text cells, disk commands, host-bridge request blocks) is in `docs/spec/02-machine.md`; I did not verify the behaviour of U8 beyond its pins here: in the quick build its inside is a macro.

A device with a **port chip** (U9 to U19 and U23 to U27, all on gates) has the same four pins besides its select: `REG` (a copy of the two low address trits, from U2), `RW`, `READY` and the data bus `D` of 9 or 18 trits. `PortAccess` (`u9/access`, `u10/access`, `u24/access`) decodes registers 0, 1 and 2 (the other port chips have an `access` of their own): a read holds the bus while the transaction lasts; a write takes effect only once, in the cycle in which READY is +. Ports are never cached: reading the keyboard DATA port takes an event out of the queue, so reading twice gives two different answers.

## The interrupt controllers (U9 and U24)

U24 is the same cell as U9 and stands behind it: its IRQ and VEC lead into the pins IRQ_IN and VEC_IN of U9. U9 shows its own vector while one of its lines is active, and otherwise what U24 says. The pin SECOND tells the chip which of the two it is; `InterruptVector` then counts from 9. The line 9 is the alarm of the clock (level, while RANG is on), 10 the block mover (a pulse at the end of a transfer that asked for it), 11 the math chip (a pulse at the end of an order that asked for it), and 12 to 17 are tied to -. What follows is true for both chips.

Nine lines fit one tryte exactly: trit i of a port belongs to line i.

| Line | 0 | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 |
|---|---|---|---|---|---|---|---|---|---|
| Source | U10 timer, pin `TICK` | U11 keyboard | U12 disk | U11 mouse | U13 host bridge | U15 serial port (`IRQ`) | U16 network (`IRQ`) | U17 counters (`IRQ`) | U18 pins (`IRQ`) |
| Kind | pulse | level | pulse | level | pulse | level (while interrupts are on and a tryte waits) | level (while a frame waits or the sender rests, as chosen in CONTROL) | level (until ENDED is acknowledged) | level (until CHANGED is acknowledged) |

The vector of line n is −10 − n: line 0 is vector −10, line 4 is −14, line 5 (serial) is −15, line 6 (network) is −16. The lowest number wins.

Per line (`u9/line0` … `u9/line8`, module `InterruptLine`): a latch PENDING and a flip-flop ENABLED. The latch takes `next = request OR (pending AND NOT acknowledge)`; the request comes last in the formula, so it **wins against an acknowledge in the same cycle**. A pulse is never lost, and a device that still holds its line (keyboard, mouse) is latched again at once. A program acknowledges by writing + to the line's trit in PENDING; ENABLE masks lines without forgetting them. ACTIVE = pending AND enabled.

| Port | Register | Read | Write |
|---|---|---|---|
| 9 | PENDING | trit i is + when line i is latched | every + trit acknowledges its line |
| 10 | ENABLE | trit i is + when line i is enabled | trit i + enables line i (reset 0) |
| 11 | CURRENT | the winning line (0 to 8), or −1 | |

U24 has the same registers at 126, 127 and 128; its CURRENT gives 9 to 17. CURRENT of U9 speaks of its own lines only.

Inside the chip yes is + and no is −, but a program reads + and 0 (`pending_word = MAX(pending, 0)`). The nine ACTIVE flags go to the priority encoder (`u9/priority`): three groups of three; each group names its first active line with one trit (`FirstOfThree`), the same circuit names the first group that has any, and a selector passes that group's answer. The two trits together are the line number, −4 to 4, "two trits for nine lines leave no code unused; binary needs four bits". `InterruptVector` is a synthesised table: line → VECTOR (−10 − line) and CURRENT. IRQ = any active; VEC goes to U1 on four wires while IRQ is +.

U1 accepts the interrupt between two instructions when its I flag is + (`processor.md`).

## The timer (U10)

An 18-trit counter that runs down once per clock cycle. Registers: COUNT (port 18, read), RELOAD (port 19), CONTROL (port 20). When the next value would no longer be positive, RELOAD is loaded instead and TICK is + for exactly one cycle: the period is RELOAD cycles with no drift. Counting down needs no comparison: the end is where the sign changes, and the sign finder (`period_sign`, `left_sign`) sees it. Writing + to CONTROL loads COUNT from RELOAD and starts it; 0 stops it. With RELOAD 0 or less it stands still. It counts clock cycles of the board, which are CPU cycles.

Measured, with the program `OUT 19` (RELOAD = 6), `OUT 10` (ENABLE = line 0), `OUT 20` (CONTROL = 1), then NOPs, with interrupts left disabled in the processor (columns: after each clock edge):

```
cyc | port access | reload count running | TICK pending(0) enabled(0) IRQ VEC
  4 | write port 19    |    0     0 - | -    -    -    -   -18
  5 |                  |    6     0 - | -    -    -    -   -18
  6 | write port 10    |    6     0 - | -    -    -    -   -18
  7 |                  |    6     0 - | -    -    +    -   -18
  8 | write port 20    |    6     0 - | -    -    +    -   -18
  9 |                  |    6     6 + | -    -    +    -   -18
 10 |                  |    6     5 + | -    -    +    -   -18
 11 |                  |    6     4 + | -    -    +    -   -18
 12 |                  |    6     3 + | -    -    +    -   -18
 13 |                  |    6     2 + | -    -    +    -   -18
 14 |                  |    6     1 + | +    -    +    -   -18
 15 |                  |    6     6 + | -    +    +    +   -10
 ...
 20 |                  |    6     1 + | +    +    +    +   -10
 21 |                  |    6     6 + | -    +    +    +   -10
 26 |                  |    6     1 + | +    +    +    +   -10
```

Reading it: the three writes land in cycles 4, 6 and 8. After the CONTROL write COUNT is loaded with 6 (cycle 9). It counts 6, 5, 4, 3, 2, 1, and in the cycle with COUNT = 1 TICK is + (cycles 14, 20, 26): a period of 6 cycles. The cycle after TICK, line 0 is latched (`pending` +) and IRQ goes + with vector −10 (the vector of line 0). Because the processor's I flag is off in this program, no trap follows and the line stays latched.

## Clock and reset (U2)

**The clock.** The crystal x1 (5.000 MHz) and the inverter `u2/oscillator/amplifier` (an STI) push each other back and forth; the voltage at XI is a sine wave. A ternary buffer has two thresholds, half a unit above and below zero, so the same wave comes out as −, 0, +, 0 (`u2/oscillator/squarer`, a BUF). The sine spends a third of its time above the upper threshold, a third below the lower one and a sixth on each passage between; the passages are the gap in which both latches of every flip-flop are closed. A binary design builds a special circuit for such a gap; here the shape of the wave gives it. In the simulation the wave is not computed: the simulator steps XI through the four levels. The master latch of every flip-flop is open at −, the slave at +, both closed at 0, and state changes on the way into +.

**The clock rate the analysis allows.** The analysis computes the voltages inside every kind of cell and adds up the slowest path: 189.1<!--=board.ns--> ns (5.29<!--=board.mhz--> MHz) with ripple adders and 152.5<!--=fast.ns--> ns (6.56<!--=fast.mhz--> MHz) with carry-select adders. So the 5 MHz crystal leaves a margin of 8 % even for the slower board, and 2.5 % with every chip in gates. It took many rounds of changes to get there (`timing.md`). The way of the clock itself is in these figures: `squarer` drives buffers in the chips, those drive buffers in the parts of the processor, and each of the last ones drives up to 27 flip-flops (`near_clock`, "The clock tree" in `timing.md`). The gate-level simulation does not model delays, so a clock that is too fast breaks nothing; the Hardware panel shows a note instead.

**Reset.** The button sw3 drives RST to + while pressed; r2 holds it at − otherwise and c3 debounces it. U2 contains two flip-flops in a row (`u2/reset/first`, `u2/reset/second`): both are held at + while the button is pressed; D of the first is the constant −. After the button is released, the first flop goes − at the next edge and the second at the edge after: **RESET stays + for two more clock cycles**, and every chip sees it end in the same cycle. (In the first version `u2/reset/second` limited the clock of the whole board, because it drove 383 inputs. Now each chip has its own reset buffer, so the flip-flop drives a few buffers only: `timing.md`.) RESET also empties the caches: `CFLUSH = OR(FLUSH_DISK, FLUSH_HOST, FLUSH_NETWORK, FLUSH_BLOCKS, RESET)`; U1 additionally ORs its own reset into the cache clear. The disk, the host bridge, the network controller and the block mover raise their flush lines when they write RAM behind the processor's back.

On reset the processor sets: PC = −1,594,323, FLAGS = S 0, C 0, I −, M −, all registers 0, IVEC = 0, CFG from sw1 (its sixth trit, GUARD, has no switch and is 0).

## Testing the board

| Test | What it covers |
|---|---|
| `BoardLockstepTests` with `Board/Lockstep.cs` | 600 random programs (seeds 1000 to 1599): the whole board at gate level against the fast engine, step by step |
| the planted fault `A_wrong_trit_in_the_circuit_is_noticed` | flips one trit of `u1/core/registers/c` or `u1/core/special/epc` and requires the lock-step test to fail |
| `StructureTests` | every module has at most 40 parts and 2 to 6 sentences of documentation |

These tests were **not run** while this page was written. What was run: the board itself, with the three traces above (bus, timer, film of the pipeline) and the size and timing numbers.

## Differences between spec and code

| Item | Spec | Code |
|---|---|---|
| ILL instruction forms | "any" | no legal form at all (`Forms` is empty); every ILL encoding is illegal, so the effect is the same |

I found no other difference between `docs/spec/02-machine.md` and the Board sources in the parts read for this page (memory map, ports of U9 and U10, interrupt lines and vectors, bus signals, 1 + W cycles per transaction). The code is what this page documents.
