# Timing: how fast can the clock run

The processor can only run as fast as its slowest path allows. This page explains the delay model of the simulator, shows the longest path of the TERN-1 board and of the T18 alone, and explains how to find and shorten such a path. All numbers come from running `TimingAnalysis.Run` (`src/TernarySim.Circuits/Transistors/TimingAnalysis.cs`) on the elaborated designs. The numbers belong to a **model** with round process values, not to a real chip: they set the scale of all delays, and the comparison between two circuits hardly depends on them.

## Why there is a limit

Between two clock edges a signal starts at a flip-flop output, runs through gates and reaches the input of the next flip-flop. The next edge may come only when the signal has arrived and has been steady for a short time (the **setup time**). The longest such path, from a register to a register, sets the shortest possible **clock period**. Its inverse is the highest clock rate.

A ternary clock has four levels per cycle (−, 0, +, 0; see `transistors.md` for flip-flops). The analysis counts the period "from the rise to + until the clock leaves − again; the short stop at 0 between the two is not included" (`TimingReport.MinimumPeriodNs`).

## The delay model

All round process values are in `Process` (`TimingAnalysis.cs`):

| Constant | Value | Meaning |
|---|---|---|
| `ChannelKiloOhms` | 10 | resistance of one conducting channel (P devices are drawn wider to match) |
| `GateFemtoFarads` | 4 | capacitance of one gate electrode |
| `ChannelFemtoFarads` | 2 | capacitance of one channel end |
| `WireFemtoFarads` | 6 | wiring to one reader in another cell |
| `Arrival` | 1.39 | time constants until a node has arrived: from − to + it has 10 V to go and counts as + once 2.5 V are left, and ln 4 = 1.39. Half way would be 0 V, which is a level of its own |
| `MacroAccessNs` | 5 | time a macro (a memory array) needs from address to data |

A cell's delay has the usual linear form (`CellTiming.cs`):

> delay = fixed time of the input pin + slope × C(load)

Both numbers are **read off the voltages inside the cell**. `VoltageSimulator` computes them: every node is a capacitor, and every channel is closed up to its threshold, opens evenly over the next volt and is a resistor of 10 kΩ from there on. For each input pin `CellTiming` tries every way in which this one input can change while the others stay, once with a sudden and once with a slow edge, with a small load (30 fF) and a large one (300 fF). The slowest change counts. Makers of real cell libraries do the same and call it **characterisation**.

- **Arrived** means: the node stays within half a level (2.5 V) of where it ends. A short pulse on the way counts, because a flip-flop could store it.
- **A transmission gate has no supply of its own**, so its current comes through whatever drives its data side, and resistances add up along a row of them (an Elmore delay). `PassDelayNs` adds the cost of a driver that is weaker than one channel.
- **Flip-flops** have two figures: CLK to Q, and the setup time, which ends when the master latch holds the trit all the way round its loop.

Some values, at a load of one STI input (30 fF including wire; all cells are in `gates.md`):

| Cell | Drive (kΩ) | Delay at 30 fF, slowest pin |
|---|---|---|
| INV | 10 | 0.396 ns |
| NTI, PTI | 10 | 0.705 ns |
| CONS | 20 | 0.960 ns |
| MIN, MAX | 30 | 1.648 ns |
| ANY | 40 | 2.985 ns |
| SUM | 40 | 4.087 ns |

The load matters more than the cell. One flip-flop that drives 256 gate inputs sees about 256 × (gate capacitance + wire) and charges all of it through its own drive resistance. The section with the experiment below shows the effect with numbers.

### Is the table right?

`VoltageTests` builds small circuits twice: as cells with their table, and as one large network of transistors in which every voltage is computed. Rows of SUM, SAME, MIN, ANY and STI, a 6-trit ripple adder and four selectors in a row get random inputs; every output must have arrived by the time the table promises. A flip-flop must store a trit that comes exactly one setup time before the clock.

The first version of the table failed these tests. It took a channel as open or closed, and it called "half way" arrived. The curves on the page (**Voltages over time**, [tools.md](../guide/tools.md#voltages-over-time)) had already shown that SUM is 2.5 times slower than that. Two flip-flops even stored the wrong trit at the promised setup time.

### High thresholds in series

Why was SUM so slow? A device that the ternary input switches directly has only 2.5 V to spare: the input is at 10 V from the rail and the threshold is 7.5 V. It stays open as long as its own end is at the rail. Put another device between it and the rail, and that end moves away from the rail while current flows; the channel closes almost completely, and what is left trickles.

So `NetworkSynthesizer` has a rule now: **on every path, a device that the input itself switches may only be the one next to the rail.** All others are switched by a decoder, which swings the full 10 V, with an inverter behind it where the rail needs the opposite. It costs a few transistors:

| Cell | Transistors before | now | Slowest pin before | now |
|---|---|---|---|---|
| SUM | 32 | 36 | 7.56 ns | 4.09 ns |
| SAME | 24 | 28 | 6.13 ns | 4.03 ns |
| MUL | 20 | 22 | 2.31 ns | 1.77 ns |
| NMIN, NMAX | 16 | 18 | 1.97 ns | 1.40 ns |
| ISZ | 6 | 6 | 2.30 ns | 1.32 ns |

Both columns are measured the new way. ISZ needed no more devices: its network only had to be arranged differently.

### What the model leaves out

- Saturation (a real channel is a current source at first), the coupling of a gate to its own channel, leakage, and the differences from one transistor to the next.
- Two inputs that change at almost the same time. The table changes one input at a time.
- The clock pins of the memory blocks. The macros are not wired to the clock in this design; the analysis takes the flip-flop that is worst in each case for them (the last one at the start of a path, the first one at its end).

### The clock tree

Until 2026-12-24 one amplifier (`u2/oscillator/squarer`) drove all 1,056 flip-flops, and the analysis took the edge as arriving everywhere at once. It would have needed some 350 ns, almost two whole cycles. Now the clock has a tree of 195 buffers behind `squarer` (3,360<!--=board.flops--> flip-flops):

| Level | Buffers | Drives |
|---|---|---|
| 1 | `u2/oscillator/squarer` | one input for each chip, and the two flip-flops in U2 |
| 2 | `clock_input` in chips that need more than one buffer | the buffers of that chip |
| 3 | `clock_buffers` of the chips | the flip-flops, or the parts of the chip |
| 4 and 5 | `clock_buffers` in `u1/core` and its parts, and in the parts of other chips | up to 27 flip-flops each |

In a module one line does it: `b.ShareClock()`. From there on every flip-flop and part gets its clock from the net `near_clock`, and the builder adds a buffer whenever the last one would have to charge more than 27 inputs (a single register that is wider gets one of its own). A chip on the board says `b.ShareClock(oneInput: true)`: when it needs several buffers, one more in front of them is all that the wire outside has to charge.

The first flip-flop gets the edge 8.5 ns after the crystal's wave passed the threshold, the last one after 24.7 ns. That difference of 16.2 ns is the **clock skew**. It matters in two ways:

- **Setup.** What counts is the skew between the two ends of one path. If the clock comes late to the first register and early to the last, the path loses that time: `period = path + setup + launch − capture`. The longest path of the board starts at 21.1 ns and ends at a register that is clocked at 20.4 ns, so it loses 0.7 ns. The other way round, a path would gain time. Chip designers use that on purpose and call it useful skew.
- **Hold.** If a register gets the clock so late that the new trit of the register before it is already there, the trit runs through two registers on one edge. No slower clock helps against that in a binary chip. Here the shape of the wave does: a flip-flop stops listening when its clock *leaves* `-`, and the one before it does not speak until its clock *reaches* `+`. Between the two lies the passage through 0, a sixth of a cycle: 33 ns at 5 MHz, twice the skew. `CpuSpeedLimitTests` keeps the skew below 70 % of the gap at the highest clock rate, whatever logic lies between.

The tree is not balanced to the last nanosecond: a full group of 27 flip-flops gets the edge later than a single one behind the same kind of buffer. Real chips even that out with buffers of several strengths; exercise 8 asks what it would bring.

### Where a path starts and ends

| Point | Launch time / need |
|---|---|
| Input of the top design | 0 |
| Flip-flop output Q | when the clock edge gets to this flip-flop, plus its CLK to Q delay, which depends on its load |
| End: flip-flop D | arrival + setup time (+ pass delay) − when the edge gets to this flip-flop |
| End: macro read port, top output | arrival (needed 0) − when the edge gets to the first flip-flop |

`MaximumFrequencyHz = 1e9 / period`. `TimingReport` holds `CriticalPath` (a list of `TimingStep`: cell, input pin, output pin, delay, arrival), `SetupNs`, `EndsAt`, `LaunchNs` and `CaptureNs` (when the clock gets to the two ends of the path), `EarliestClockNs`, `LatestClockNs`, `ClockSkewNs`, and `ArrivalNs` for every net. The arrivals in the path count from the edge at its first register, the ones per net from the edge at the pin of the design.

## What limits TERN-1

The numbers on this page for the board as it is now come from `TimingAnalysis.Run` on the elaborated board, run on 2027-01-01 (`tern bench --sizes` prints them). The board has all 27 chips, the amplifiers of the rounds below, the clock tree and the page guard.

| Quantity | `TERN1` (ripple adders) | `TERN1Fast` (carry-select) |
|---|---|---|
| gates (bus drivers included), flip-flops, macros | 17,844<!--=board.drivers--> / 3,360<!--=board.flops--> / 30 | 18,684<!--=fast.drivers--> / 3,360<!--=fast.flops--> / 30 |
| transistors | 449,615<!--=board.transistors--> | 470,255<!--=fast.transistors--> |
| depth (longest chain of gates) | 83 | 61 |
| **minimum period** | **189.1<!--=board.ns--> ns** (5.29<!--=board.mhz--> MHz) | **152.5<!--=fast.ns--> ns** (6.56<!--=fast.mhz--> MHz) |
| longest path / setup at its end / lost to clock skew | 177.9 / 10.5 / 0.7 ns | 141.3 / 10.5 / 0.7 ns |
| ends at | `u1/core/fetch/pc/high/t3.D` | `u1/core/fetch/pc/low/t12.D` |

The other six of the [eight boards](board.md#size):

| Board | Ripple | Carry-select |
|---|---|---|
| small caches | 188.8<!--=small.ns--> ns | 152.2<!--=fastsmall.ns--> ns |
| video and memory in gates | 198.4<!--=all.ns--> ns | 161.8<!--=fastall.ns--> ns |
| small caches, video and memory in gates | 198.1 ns | 161.6 ns |

Both kinds of adder have the same longest path up to the adder of Fetch. It goes **out of the processor, through a chip and back**, and it is worth reading, because it shows what a shared bus costs. Arrival times are from the printed path (they start at 0 at the clock edge of the first register):

| Arrival (ns) | Where the path is | What happens |
|---|---|---|
| 0 to 4.2 | `u1/core/executeMemory/address/t8` | the flip-flop with the address of Memory (CLK to Q) |
| 4.2 to 21.0 | `u1/dcache/place` | the data cache adds 1 to the row number and picks the row |
| 21.0 to 28.2 | `u1/dcache/bank_minus` | the tags are compared: is it a hit? |
| 28.2 to 46.3 | `u1/dcache`, `u1/bus` | no hit for this access: the bus unit gives the bus to Memory, and the address goes out through the address pins (+7.3) |
| 46.3 to 57.0 | `u2/register_amplifier`, `u14/register_amplifier` | the two lowest address trits, copied for the port chips |
| 57.0 to 70.7 | `u14/sound` | U14 picks one of its registers |
| 70.7 to 89.7 | `u14/drive_data` | the chip drives the data bus, which every chip hangs on (+19.1) |
| 89.7 to 95.5 | `u1/icache/answer` | the data comes back through the instruction cache |

From here the two boards differ:

| | `TERN1` | `TERN1Fast` |
|---|---|---|
| `u1/core/fetch/adder` adds the length of the instruction to PC | 95.5 to 173.7: the carry runs through 17 full adders, about 4.4 ns each, then the last sum | 95.5 to 137.1: three full adders, then `pick_carry` twice (+11.1, +12.7) and `pick_sum` |
| the last selector for the next PC | to 177.9 | to 141.3 |

177.9 ns of arrival, 10.5 ns of setup and 0.7 ns of clock skew make 189.1<!--=board.ns--> ns; 141.3, 10.5 and 0.7 make 152.5<!--=fast.ns--> ns (rounded).

No running program takes this whole path, as far as the circuit shows. When the bus carries the answer of a port to Memory, Fetch does not take an instruction from the same wires. The analysis does not know that: it follows every wire that is there. Engineers call this a **false path** and tell their tools about it. This model has no way to say it, so its answer is on the safe side.

The longest path has moved before. Until 2026-12-25 the longest path of `TERN1Fast` was a branch (compare, sign, "was the guess wrong?", next PC), and until the port chips became gates it went through the page guard and the ROM.

How to read it:

1. **Cache, bus, a port chip and the instruction cache are in series in one cycle.** The page guard works beside the cache and is not on this path.
2. **The simple adder is almost half of the path**: 78 of the 175.6 ns. That is the price of the smallest adder. Alone, an 18-trit ripple adder needs 82.1 ns and a carry-select adder 45.4 ns.
3. **A faster part helps until another path is the longest.** The carry-select adder saves 36.7 ns by itself, and the board gains 36.5 ns.

The T18 alone (the chip without the board, so no bus to other chips):

| Variant | Period | Rate | Setup | Ends at |
|---|---|---|---|---|
| T18, ripple adders | 175.29 ns | 5.71 MHz | 9.77 ns | `core/fetch/pc/low/t9.D` |
| T18Fast | 146.38 ns | 6.83 MHz | 7.12 ns | `core/execute/muldiv/high/t3.D` |

The board needs 8.7 and 1.0 ns more than the T18 alone. The longest path of T18Fast ends in the multiplier and divider (`MulDiv`, `datapath.md`). Alone, without the selectors in front of it, that part needs 167.01 ns (ripple) and 143.85 ns (carry-select).

**Result:** the simulated clock of the machine is a 5 MHz crystal (`u2/oscillator`: "5 million times per second"), and the analysis says the ripple board could run at 5.29<!--=board.mhz--> MHz, the carry-select board at 6.56<!--=fast.mhz--> MHz. The crystal is 5 % below the ripple limit and 26 % below that of the board the server starts with. With every chip in gates the room shrinks to 2.5 %. This is a model result: nothing in the simulator checks the crystal against the analysis, and the gate-level simulation does not model delays (it settles every net in zero time).

### Five rounds

The first version of the board was slow. After an analysis of its longest path the board was made faster in four rounds, each time by looking at the longest path and doing something about its slowest cell. Then the table of delays itself turned out to be wrong, and the fifth round began. The computer still does exactly the same in every cycle. `CpuSpeedLimitTests` keeps the result: with both kinds of adder the limit must stay 5 % above the 5 MHz crystal, the longest way must lead through an adder, and carry-select must be worth at least 10 %.

Rows 0 to 3 are the measurements written down when each round was made; I did not build those old boards again to check them. **All rounds take the clock as arriving everywhere at once.** Rounds 0 to 4 are also in the old table of delays, which was too fast by about 1.8 times; compare them only with each other.

| Round | What was slow | What was done | `TERN1`, ripple | `TERN1Fast`, carry-select |
|---|---|---|---|---|
| 0 | the reset flip-flop drove 383 inputs (117 ns) | | 204.6 ns, 4.89 MHz | 204.9 ns, 4.88 MHz |
| 1 | the same, and the LOAD lines between the stages with up to 197 inputs | a reset buffer in every block with many flip-flops (`ModuleBuilder.BufferReset`), one buffer for each group of 27 flip-flops in `PipelineRegisters` | 175.9 ns, 5.68 MHz | 154.5 ns, 6.47 MHz |
| 2 | the lowest address trit, which steers every bank and lane selector (81 inputs in the CPU, 102 on the board, 95 ns together) | `ModuleBuilder.Amplify` in `CacheAddress`, `BankLocator` and the rotators: one buffer per user | 140.7 ns, 7.11 MHz | 125.1 ns, 8.00 MHz |
| 3 | PHASE and TIMES in the multiplier (57 ns together) | the same there | 135.9 ns, 7.36 MHz | 114.6 ns, 8.73 MHz |
| 4 | the reset flip-flop again, now with 154 inputs (47 ns) | one reset buffer per chip, which drives the buffers of round 1 | 129.1 ns, 7.75 MHz | 107.7 ns, 9.29 MHz |
| 4b | nothing new, but one more chip hangs on the address and data wires (U16, `network.md`), and every input makes them slower | | 130.7 ns, 7.65 MHz | 109.4 ns, 9.14 MHz |

The fifth round, all in the new table:

| Step | What was slow | What was done | `TERN1`, ripple | `TERN1Fast`, carry-select |
|---|---|---|---|---|
| 5.0 | the same board, measured properly: **slower than its own crystal** | | 240.4 ns, 4.16 MHz | 193.9 ns, 5.13 MHz |
| 5.1 | high thresholds in series in SUM, SAME, MUL | the rule above | 225.7 ns, 4.43 MHz | 182.5 ns, 5.48 MHz |
| 5.2 | two "add 1" chains in a row, 13 and 17 trits | the carry skips blocks (`Wiring.Incrementer`) | 209.4 ns, 4.77 MHz | 180.9 ns, 5.53 MHz |
| 5.3 | one trit of the ALU's decoder drove 54 selectors (103 ns), others drove 18 to 36; the lowest address pin had 23 readers (22 ns) | amplifiers in the ALU, at the address pins, behind `hit` and between the PC selectors | 190.1 ns, 5.26 MHz | 153.1 ns, 6.53 MHz |
| 5.4 | 17 full adders in a row | the late carry goes to input A of ANY and CONS, which is their faster pin; no transistor more | 181.5 ns, 5.51 MHz | 151.2 ns, 6.62 MHz |
| 6 | the clock itself, which had been left out: one amplifier for 1,056 flip-flops | the clock tree above; its skew is in the figures from here on | 184.6 ns, 5.42 MHz | 155.5 ns, 6.43 MHz |
| 7 | nothing: the page guard was built in, and Memory has to wait for its answer | amplifiers for the page number and for REFUSED | 187.9 ns, 5.32 MHz | 156.1 ns, 6.41 MHz |
| 8 | two more chips on the address and data wires (U17, U18) | amplifiers in the read path of U3 and behind the inputs of both chips | 187.1 ns, 5.35 MHz | 156.1 ns, 6.41 MHz |
| 9 | the branch, in the fast board only | the ALU was rebuilt for DAA and DAS, which was not done for the clock | 187.1 ns, 5.35 MHz | 151.0 ns, 6.62 MHz |
| 10 | a second chip that drives address and data (U19), and one more on the port wires: 4.76 MHz at first | see below | 185.6 ns, 5.39 MHz | 149.5 ns, 6.69 MHz |
| 11 | the page guard, first on both paths, though nobody was looking for speed there | three comparators side by side instead of a third selector in front of one | 183.3 ns, 5.46 MHz | 147.2 ns, 6.79 MHz |
| 12 | nothing: the upper RAM (U20 to U22) came, and U3 has to look at one trit more before it knows the region | | 183.8 ns, 5.44 MHz | 147.8 ns, 6.77 MHz |
| 13 | nothing: one more chip hangs on the data wires and on the clock (U23) | | 184.2 ns, 5.43 MHz | 148.1 ns, 6.75 MHz |
| 14 | nothing: U13 is made of gates now. Its amplifiers and drivers charge the data wires, which its macro did not | | 185.3 ns, 5.40 MHz | 149.3 ns, 6.70 MHz |
| 15 | nothing that was looked for: U11, U12 and U14 became gates, and U12 and U16 learned to take the bus | | 190.3 ns, 5.26 MHz | 154.2 ns, 6.48 MHz |
| 16 | the wires that every chip listens to: CLK, RW and the data bus | one clock input and one reader of RW for each chip, amplifiers behind the data pins | 185.9 ns, 5.38 MHz | 149.4 ns, 6.69 MHz |
| 17 | nothing: the math chip U25 came, and one more chip hangs on the data wires (188.0 and 151.5 ns at first) | the same medicine again: chips and cache rows read their wires behind amplifiers | 183.9 ns, 5.44 MHz | 147.4 ns, 6.78 MHz |
| 18 | nothing: new instructions (`MULW`, `DIVM`, `DOT`), a page guard that asks for both pages of a word, and envelopes and two sides for the sound | `DOT` adds up its products one stage later; in the ALU it had cost 5.50 MHz on the fast board | 184.9 ns, 5.41 MHz | 148.4 ns, 6.74 MHz |
| 19 | nothing: the bus watcher U26 came and listens to all wires of the bus (187.4 and 150.9 ns at first, when one wire had to clear nine counters) | an amplifier for each counter; every wire of the bus gets one reader more, not dozens | 186.8 ns, 5.35 MHz | 150.2 ns, 6.66 MHz |
| 20 | nothing: the caches read along what other chips write, and the processor lends the bus without emptying its pipeline | | 187.3 ns, 5.34 MHz | 150.7 ns, 6.63 MHz |
| 21 | nothing: the large caches became the standard | | 187.6 ns, 5.33 MHz | 151.0 ns, 6.62 MHz |
| 22 | nothing: the binary coprocessor U27 came, and one chip more listens to the data bus | | 189.1 ns, 5.29 MHz | 152.5 ns, 6.56 MHz |

**Round 10.** The cells that drive a shared wire (TBUF) have no strength of their own: whoever feeds them also charges the wire behind them. With U19 on the bus the ripple board fell to 4.76 MHz. Four changes brought it back: amplifiers in front of those drivers, amplifiers behind `grant_data`, a copy of the two lowest address trits from U2 for all chips with ports, which used to hang on the address wires themselves, and an "add 1" whose carry reaches the last block after two gates (`Wiring.Incrementer`; before, it went from block to block).

Later the same day U19 learned to search and to compare. That cost 1,306 transistors and no time: the period of both boards stayed the same to a hundredth of a nanosecond. The new gates stand behind the amplifiers that U19 has for the data wires anyway, and from there they lead only to its own flip-flops. The wire RW, which every chip on the board waits for, got no gate more: one MUX3 took the place of one SUM.

**Round 11.** The page guard was rebuilt so that a page may stand in three places ([processor.md](processor.md#page-guard-and-modes)). Before, three selectors in a row picked one entry, and one comparator followed. Now two selectors pick an entry in each of the three groups, three comparators work at the same time, and one AND gate joins their answers. The refusal (`REFUSED`) arrives 25.9 ns after the start of the path instead of 28.2. Everything behind it on the path moved by the same 2.3 ns. The price is 2,574 transistors.

**Rounds 15 to 17.** Every chip that is made of gates adds load to the shared wires. When U11, U12 and U14 became gates, the board with video and memory in gates needed 201.8 ns: more than the 200 ns of the crystal. `CpuSpeedLimitTests.EveryGate_LeavesRoomForTheCrystal` failed, and that is what a speed test is for. After round 16 it needed 195.4 ns, today 194.0. The rule that came out of it: a chip gives each shared wire **one** input to charge, and copies the trit inside with its own buffers. The numbers of rounds 15 and 16 are from building those states of the code again on 2026-12-27.

Step 5.4 is the cheapest one, and it is real practice: programs that lay out chips swap equal pins all the time. Not every idea helped. An amplifier behind `grant_data` made that signal later (8.1 instead of 6.5 ns), because 20 readers are not enough to pay for one more gate. It was taken out again. In round 10 the readers had become slower, and it came back: 2.1 and 2.6 ns instead of 6.5.

To go much further, a path has to be cut. A register between the bus unit and the address pins would take a whole cycle more for every bus access, but the first 45 ns of the longest path would no longer count. How much that brings depends on the path that would then be the longest, and it was not measured. That is the trade every designer of a processor makes (exercise 7).

## Finding the longest path

1. Elaborate the design: `Design.Elaborate(module)` (`describing-circuits.md`).
2. Run `TimingReport report = TimingAnalysis.Run(design);`.
3. Print `report.MinimumPeriodNs`, `report.SetupNs`, `report.EndsAt` and every `TimingStep` of `report.CriticalPath` (`step.Node.Path`, `step.Node.Cell.Name`, `step.Input`, `step.Output`, `step.DelayNs`, `step.ArrivalNs`).

The size of the [caches](processor.md#small-and-large-caches) changes next to nothing here (188.8<!--=small.ns--> and 152.2<!--=fastsmall.ns--> ns with the small ones), because the analysis gives every memory array 5 ns, however large it is.

The running web server shows the same numbers: `GET /api/design` returns the maximum clock rate and the critical path (5.29<!--=board.mhz--> MHz for the ripple board, 6.56<!--=fast.mhz--> MHz for the other). The route `/api/design/module?path=` does not exist; to look at one cell use `GET /api/find?q=<text>`, `GET /api/cells?names=<list>` and `GET /api/cells/{name}/transistors`.

Look at three things in the printed list:

| What to look for | What it means |
|---|---|
| a single cell with a large `+` | a **load** problem: one output drives too many inputs (+103 ns for one trit of the ALU's decoder in step 5.3) |
| a long run of cells with small `+` | a **logic depth** problem: too many gates in a row |
| the same cell family many times in a row | a **ripple** structure (a carry chain, the 18 `fa` cells of the adder) |

## Shortening a path: a worked experiment

The experiment is a small circuit built with `ModuleBuilder`, run through `TimingAnalysis` (`Examples.FanOut` in the throwaway program): one flip-flop `q` drives n AND gates (`Gates.Min`), either directly or through a layer of `BUF` cells, each driving n / groups gates. This is the same situation as the reset net, in miniature. The numbers are from 2026-12-24 with the table above:

```
n=256 buffers=0:   period 87.03 ns  11.5 MHz  q +83.61  g/t0 +0.95
n=256 buffers=4:   period 28.26 ns  35.4 MHz  q +2.94   buf0 +21.90  g0/t0 +0.95
n=256 buffers=16:  period 16.13 ns  62.0 MHz  q +6.78   buf0 +5.93   g0/t0 +0.95
n=256 buffers=64:  period 27.50 ns  36.4 MHz  q +22.15  buf0 +1.94   g0/t0 +0.95
n=1024 buffers=0:  period 332.88 ns  3.0 MHz  q +329.47 g/t0 +0.95
n=1024 buffers=32: period 26.57 ns  37.6 MHz  q +11.90  buf0 +11.25  g0/t0 +0.95
```

A setup time of 2.47 ns is in every period.

What it shows:

- Driving 256 inputs from one flip-flop costs 84 ns; driving 16 buffers costs 7 ns, and each buffer drives 16 gates in 6 ns. A buffer layer made the path **more than five times faster** although it added a whole cell to it.
- There is an optimum. Too few buffers leave each one overloaded (4 buffers: 28 ns); too many load the flip-flop again (64 buffers: 28 ns). A balanced tree has a fan-out of roughly the same size on each level (here 16 × 16 = 256).
- Quadrupling the load (1,024 gates) multiplies the unbuffered delay by 4 (333 ns), because the delay is proportional to the load.

The section "Five rounds" above shows the same recipe on the whole board.

## Exercises

1. **Read.** In the first measurement (round 0), the period of `TERN1` and `TERN1Fast` was the same to within 0.3 ns although the fast board has 840 more gates. Why? (Answer: both critical paths started at `u2/reset/second` and never went through an adder.) Now (round 17) the fast board is 36.6 ns faster, almost the 36.7 ns that a carry-select adder saves by itself. In round 8 it was only 31.0 ns. Why? (Answer: the longest path of the fast board was then a branch, which gained less than the way through the memory. Round 9 made the branch shorter, and now both boards are limited by the same path up to the adder.)
2. **Predict.** In the fan-out experiment, what is the best number of buffers for 1,024 gates: 16, 32 or 64? Compute the delay of the buffer layer (the buffer's drive is 20 kΩ, its load is 1,024 / buffers gate inputs of 16 fF plus wire), then run it and compare. (Input pin capacitances are in `gates.md`.)
3. **Find.** Print the critical path of `T18` alone. Which cell carries the largest single delay? Is it a load problem or a depth problem? What would you do about it?
4. **Shorten.** Make the 18-trit adder faster: build the T18 with `new CpuOptions(FastAdder: true)` instead of the ripple adder. Compare `TERN1` and `TERN1Fast` at the T18 level; the improvement is 175.29 ns to 146.38 ns. What limits it now?
5. **Trade-off.** The fast board has 18,684 gates against 17,844 and 470,255 transistors against 449,615. What does the faster clock cost in transistors? (Answer: 20,640 more transistors for 36.6 ns, 19 % of the period of the ripple board.)
6. **Think.** The simulation settles every net in zero time. Why can the analysis still be trusted to say whether a design is "too slow" for its clock? What does it not tell you? (Hint: it follows every structural path, including ones the real programs never switch.)

9. **Argue.** The longest path reads a register of U14 and ends in the PC of Fetch. Which signals would have to be true in the same cycle for a program to use all of it? Look at `grant_data` in the bus unit and at `u1/icache/answer`. (Answer: the bus would have to carry the data of Memory and an instruction for Fetch at once. The bus unit gives it to one of the two.)

7. **Decide.** Suppose a register is put between the bus unit and the address pins. Every bus access then takes one cycle more. With the caches on, most instructions find everything inside the processor; with the caches off, every one of them needs the bus. For which of the two would the faster clock pay off? (Hint: `SPEED` at the TernDOS prompt measures the cycles per instruction with every setting.)
8. **Balance.** Change the limit in `ModuleBuilder.ShareClock` from 27 to 18 and to 54 and print `ClockSkewNs`, `LaunchNs`, `CaptureNs` and the period. Which of them decides about the period? How would you load the buffer of `fetch/pc` to win the 0.7 ns back?

## How this page was checked

- All numbers for the board as it is now, the steps of round 5 and the fan-out experiment were printed by `TimingAnalysis.Run` on the elaborated designs: the steps of round 5 and the experiment on 2026-12-24, rounds 15 to 17, the board and the T18 as they are now on 2026-12-27. The path tables group its steps; the arrival times are the printed ones.
- Rows 0 to 4b of the rounds table are from earlier versions of this page and of the delay table. They were not run again.
- The statement that the crystal runs at 5 MHz is the documentation string of `Oscillator` in `src/TernarySim.Hardware/Board/SystemController.cs`. I did not measure the clock of a running machine.
