# The video chip and the memory chips, gate by gate

The board comes in two builds. In the **quick** one (the default) the video controller U8 and the memory chips are macros: parts that the simulation computes as a whole. With **every gate** they are circuits, and only the arrays in them stay numbers. Programs notice no difference. This page explains the circuits, says what they cost, and answers how well the video memory is packed.

| Where | How to choose |
|---|---|
| Page | **Hardware**, "Video: quick" or "Video: every gate". The machine goes on while the new circuit is built |
| `tern run --bare` | `--every-gate` with `--engine gates` or `transistors` |
| `tern export verilog` | `--every-gate`, for one cell such as `VideoChip` |
| C# | `new CpuOptions(EveryGate: true)`; the board is then called `TERN1EveryGate` |

The code is in `src/TernarySim.Hardware/Board`: `VideoChip.cs` (the chip and its registers), `VideoCounters.cs`, `VideoFetch.cs`, `VideoDots.cs`, `VideoMemory.cs`, and `MemoryGates.cs` for the memory chips.

## What it costs

| | Quick | Every gate |
|---|---|---|
| gates (without bus drivers) | 17,349<!--=board.gates--> | 20,235<!--=all.gates--> |
| flip-flops | 3,360<!--=board.flops--> | 3,549<!--=all.flops--> |
| transistors | 449,615<!--=board.transistors--> | 493,083<!--=all.transistors--> |
| minimum clock period | 189.1<!--=board.ns--> ns (5.29<!--=board.mhz--> MHz) | 198.4<!--=all.ns--> ns (5.04<!--=all.mhz--> MHz) |
| gate engine | 70,889 cycles/s | 64,493 cycles/s (9 % slower) |
| transistor engine | 45,843 cycles/s | 38,377 cycles/s (16 % slower) |

Ripple-carry adders in both; the speeds were measured with the small caches, which were the standard then. Speeds: `tern bench --seconds 3` (release build) on 2026-12-27, the middle one of three runs on a computer with other work; single runs differ by up to 10 %. The fast engine computes no circuits, so its speed stays the same.

The board has to work with a crystal of 5 MHz, that is 200 ns. With every gate about 2.5 % is left. The time goes into the gates in front of the memories: the longest path runs from the page guard through the data cache and the memory controller into the selecting gates of U4, and back through the instruction cache into Fetch. That is why all of this is an option and not the default.

## Two clocks in one

The beam draws 720 dots of text while the processor makes 127 steps: 5.7 dots in each clock cycle, 5.1 in fine graphics and 1.9 in graphics. A real chip has a second, faster clock for this. The simulated board has only one, so the chip is split:

| Part | Works | What it does |
|---|---|---|
| Slow part | once per clock cycle | counters, address, three trytes out of the memory, shape of the letter |
| Fast part | once per dot, without registers | takes one dot out of the window, looks up its colours, mixes them |

The pin **SLOT** tells the fast part which dot of the cycle is meant, 0 to 5. On a real board a counter with a clock of about 28 MHz would drive it. On ours it is tied to 0 V, so the wires RED, GREEN, BLUE and SYNC show the first dot of each cycle, just as `VideoBeam` computes it for the quick build. The tests drive SLOT through all dots, so the others are not idle promises.

A classic video chip has a **shift register** here, which moves on by one dot with each tick of the fast clock. In a chip that makes five or six dots per tick that would need six shift registers side by side. Instead the dots stand still in a **window**, and the place that is looked at moves over it.

## The way of a dot

```mermaid
flowchart LR
    C["beam counters"] --> A["address: three adders"] --> M["video memory<br/>three trytes"] --> F["registers"]
    F --> G["character memory<br/>and style"] --> W["window"] --> D["dot picker"] --> P["palette"] --> X["mixer"] --> O["RED GREEN BLUE"]
    C --> S["SYNC, two registers later"]
```

1. **Counters** (406 gates, 58 flip-flops). They hold line and dot for each of the three modes, and run two cycles ahead of the monitor. A line lasts 158.76 cycles, so the counters also carry the remainder from cycle to cycle.
2. **Address** (211 gates). Graphics has 243 trytes in a row, and 243 is 100000 in ternary: line and place are simply written side by side. Fine graphics has 216 = 243 − 27 trytes and text has 80 = 81 − 1 characters. So one subtraction corrects both. Three adders do it for all modes and add START.
3. **Fetch.** Three neighbouring trytes always lie in three different banks, as in the main memory. In the text mode they are a character, its colours and the next character.
4. **Letter.** The character memory gives nine dots. The style gates underline, embolden, dim, invert or hide them, and draw the cursor.
5. **Window** (27 flip-flops). Here everything waits until the beam is there.
6. **Dot, palette, mixer.** The dot picker takes one of the nine dots, or one of three pixels, or a whole tryte. A half dot becomes the middle of its two colours, the darker one of a tie.

### Small differences to the quick chip

- **A write shows a little later.** The trytes are fetched ahead, so a change of the memory or of a register reaches the monitor wires up to five cycles, a microsecond, later. After a change of MODE the wires carry up to three cycles of dots that were fetched in the old format. Real chips do the same.
- **START wraps around.** The chip has eleven address trits, just enough for its memory. A picture that begins too late goes on at the other end of the video memory. The quick chip reads whatever has that address in the whole machine.
- **FRAME (port 49) still counts real time**, so programs keep their pace when the simulation is slow. The part `PictureCount` brings the number in.

What the browser paints as the screen does not come from these wires; it comes from the video memory itself, in both builds.

### How it is tested

`VideoChipTests` compares whole lines of each mode with `VideoBeam`, dot by dot, with all values of SLOT that a cycle has. It also follows the counters through a whole picture, and tests ports and memory against the device. `BeamTests` and `BoardLockstepTests` run the whole board with every gate next to the fast engine.

## Inside a memory chip

A memory chip is a large array of cells and a small circuit that finds the right ones. The second half is made of gates now.

| Step | Circuit | In U4 |
|---|---|---|
| 1. Predecoders | Two address trits raise one of nine wires | six groups of nine wires |
| 2. Line and column gates | One gate per line. It is + when its wire in each group is + | inside the array: 729 lines, 729 columns |
| 3. Orders | `SELECT` and `READ` make `OPEN`; `SELECT` and `WRITE` make `STORE` | two gates |
| 4. Write amplifiers | Carry the tryte to the cells | nine |
| 5. Sense amplifiers and drivers | Make full levels, and drive the bus only while `OPEN` is + | nine and nine |

Why two steps? A gate for every one of 531,441 trytes that looks at all twelve address trits would be far larger than the cells. With lines, columns and predecoders 54 wires do most of the work.

The array gets those wires, so it has no address pins any more: the gates in front of it have already decided. The gates of step 2 still count as part of the array, because there are as many as lines and columns. They are not simulated one by one.

| Chip | Trytes in a bank | Lines × columns | Gates |
|---|---|---|---|
| U4, U5, U6 `RamChip` | 531,441 | 729 × 729 | 125 each |
| U20, U21, U22 `UpperRamChip` | 1,594,323 | 2,187 × 729 | 129 each |
| U7 `RomChip` | 6,561, three times | 81 × 81 | 237 |
| U8 `VideoBank` | 59,049, three times | 243 × 243 | 184 each |

The banks of the video memory have a second set of selecting gates for the beam, so processor and picture never wait for each other. The cache banks inside the processor are still quick parts in both builds.

## One memory cell

`one_cell` stands beside the array of each RAM and video bank. It is a real transistor circuit, `MEMCELL`, and it shows a real trit: the **lowest trit of the tryte that is addressed right now**. Double-click it in the explorer.

```
 D ──[write switch]──┬── KEPT ──▷o── inverse ──▷o── back ──┬──[read switch]── BIT
        STORE is +   │                                     │    OPEN is +
                     └────────────[loop switch]────────────┘
                                   STORE is −
```

| Part | Transistors | What it does |
|---|---|---|
| two inverters (STI) | 16 | The second one turns back what the first one has turned over. So −, 0 and + each hold themselves |
| write switch | 2 | Lets D in while STORE is + |
| loop switch | 2 | Opens the loop meanwhile, so that the old trit does not fight the new one |
| read switch | 2 | Connects the cell to the bit line while OPEN is + |

It is a **static** cell: it keeps its trit as long as there is power and needs no refresh. A binary static cell has six transistors for one bit. This one has 22 for one trit, which is worth 1.58 bits. A trit needs an inverter with a middle level, and that takes more devices.

**What is honest here, and what is not.** The cell is a window, not the storage. The simulation keeps the trytes as numbers and puts the addressed one into this cell in every cycle; the pin KEPT does that and would not exist in a real chip. While a write is going on, the cell already shows the new trit, and the array has it after the clock edge. All cells of one RAM chip as transistors would be 105 million devices.

## Is the video memory packed?

Yes. No mode leaves a trit unused, but not every pattern of the trits means something in the text mode.

| Mode | Unit | Trits | Trits without a use |
|---|---|---|---|
| 0, text 80 × 25 | a cell of two trytes | 9 character, 3 front, 3 back, 3 style | 0 |
| 1, graphics 243 × 162 | a pixel in one tryte | 3 red, 3 green, 3 blue | 0 |
| 2, fine graphics 648 × 486 | three pixels in one tryte | 3 + 3 + 3, each a colour of the palette | 0 |

There are no gaps between rows either: each row begins right behind the one before. In the text mode some patterns are spare. Character codes below 0 have no letters, and two of the three style trits use only two of their levels.

A binary machine works with bits in groups of eight. What would the same pictures need there?

| Mode | Ternary | Same content in bits | Usual binary format | Wasted there |
|---|---|---|---|---|
| 0 | 4,000 trytes = 36,000 trits | 29 bits per cell: 14 character, 10 for two of 27 colours, 5 for 27 styles | 4 bytes per cell, 8,000 bytes | 3 of 32 bits |
| 1 | 39,366 trytes | 19,683 colours are 14.3 bits | 2 bytes per pixel with 5 bits for each colour, 78,732 bytes | 1 of 16 bits, and colours that we do not have |
| 2 | 104,976 trytes | 27 colours are 4.75 bits | 1 byte per pixel, 314,928 bytes | 3.2 of 8 bits |

Compared by information, a tryte is worth 14.26 bits. The fine picture then takes 1,497,000 bits, and the usual binary one with a byte per pixel 2,519,000, two thirds more. A binary format with 4 bits per pixel would be smaller, 1,260,000 bits, but it has only 16 colours.

This is not magic of base three. It fits because the numbers were chosen to fit: 27 colours are exactly three trits, and three pixels exactly one tryte. A binary format with 32 colours in 5 bits is just as tight, only that three such pixels do not fill two bytes evenly.

The memory as a whole is larger than any picture. That is not waste: a program can keep a second picture there, or move START.

| Mode | Used of 177,147 trytes | Free |
|---|---|---|
| 0 | 4,000 (2 %) | 173,147 |
| 1 | 39,366 (22 %) | 137,781 |
| 2 | 104,976 (59 %) | 72,171 |

## Where to go next

[board.md](board.md) shows where these chips sit. [gates.md](gates.md) lists the cells they are made of, [timing.md](timing.md) explains the clock period, and [the spec](../spec/02-machine.md) defines ports and modes.
