# The bus watcher U26

Every other chip on the board does something with the bus. This one only looks. It counts what goes by, and it calls the processor when a transfer touches a place in memory that somebody wants to know about.

It is there since 2026-12-31. Module `BusWatcher` (`src/TernarySim.Hardware/Board/WatchChip.cs`), path `u26`, 1,424 gates, 18 bus drivers and 325 flip-flops. The contract is in [02-machine.md](../spec/02-machine.md) (k=17).

## Why a chip and not a part of the processor?

Today's processors have such registers inside. Both places have a price:

| | On the bus (this machine) | Inside the processor |
|---|---|---|
| Who is noticed | everybody: the processor, the block mover, the disk and the network controller | only the processor |
| When the program stops | a few instructions later | right behind the instruction |
| A load that the data cache answers | is not seen, because it never reaches the bus | is seen |
| Hits and wrong guesses of caches and branch prediction | cannot be counted | can be counted |

Writes always go to the memory, also with the data cache on. So the usual question, *who has written there?*, always gets an answer.

## What it hears

All of these wires are on the board for other reasons. Only `CODE` is new.

| Wire | What it tells |
|---|---|
| `A`, `SIZE` | where, and how many trytes |
| `RW` | + read, - write, 0 the bus rests |
| `SPACE` | memory or port |
| `READY` | this is the last cycle of the transfer |
| `LENT` | another chip than the processor has the bus |
| `CODE` | the processor reads an instruction |
| `RETIRE`, `HALTED` | an instruction finishes; the processor sleeps |

**Why `CODE`?** Fetch reads three trytes at a time, and a load reads one or two. It looked as if SIZE could tell them apart. But a load that the data cache does not have also brings three trytes, to fill the cache. From outside the two look the same. The Z80 had the same question in 1976 and the same answer: its pin M1 says "this is an instruction".

## Inside

| Part | Work |
|---|---|
| `access` | finds the register that a port access means |
| `listener` | says in each cycle what kind of transfer is on the bus, and keeps those that move data for one more cycle |
| `place_minus`, `place_zero`, `place_plus` | the three places. Each has FROM, TO and KIND, and two sign finders |
| `hit` | the first touch, until somebody has seen it |
| `counters` | nine counters of 18 trits |

**One cycle later.** READY comes late in the cycle. Nothing would be left of it to compare an address with three places. So the listener puts the address into a register, and the comparison has the whole next cycle. The interrupt line goes up one cycle after that.

**Two stretches of memory touch** when each begins before the other one ends. That takes two comparisons for each place: the first address of the transfer with TO, and its last address with FROM. Nobody has to subtract for that. A sign finder looks for the highest trit in which two numbers differ.

**One trit for the kind.** KIND is + for reads, - for writes and 0 for both, like the wire RW. The product of the two trits is - only when one is a read and the other a write. So one `MUL` gate decides, and 0 needs no case of its own. In binary that takes two bits, and one of the four patterns means nothing.

**The first touch counts.** It is the instruction that should not have written there. Later ones only set a mark. A touch in the same cycle as the acknowledge is kept as a new one.

## The counters

| Number | Counts |
|---|---|
| -4 | instructions that finished |
| -3 | fetches over the bus, also those behind a jump that were useless |
| -2 | loads over the bus |
| -1 | stores |
| 0 | touches |
| 1 | IN and OUT |
| 2 | cycles in which the processor held the bus and the memory was not ready |
| 3 | cycles of sleep |
| 4 | cycles in which another chip had the bus |

The numbers -3 to 2 are for the processor only. Cycles are not among them, because the processor counts them itself (CYC).

`PERF` shows them for a program ([shell.md](../os/shell.md)):

```
C:\>PERF CC H:READER.C
C:\BIN\CC.EXE  1.721 s, exit code 1
  Cycles                         8,599,251
  Instructions                   2,894,729     2.85 cycles each
  Asleep                           354,552    4.1 %
  Waiting for memory             3,827,086   44.5 %
```

So with two wait states and small caches a compiler spends almost half of its time waiting for memory.

## For programs

`#include <watch.h>`: `watch_place`, `watch_wait`, `bus_start`, `bus_stop`, `bus_count` ([c-library.md](../os/c-library.md)). The sample `CULPRIT.C` finds the thread that writes behind the end of a table. In Tercet: `on write(p[0..9])` ([Places in memory](../toolchain/tercet.md#places-in-memory)) and `use bus`. The driver is `os/kernel/watch.c`. The chip belongs to one program at a time.

## The two engines

In the circuit the chip simply sees each cycle. The fast engine works out whole instructions, and some of their transfers become known only when later instructions have been fetched. So it tells the model of the chip (`WatchDevice`) spans of cycles, in any order. A load or store that touches a place is looked ahead at, so that the interrupt comes in the right cycle.

While the chip runs, the fast engine gives up its shortcuts and is slower. So the driver lets it run only while a program watches or counts.

## Tests

| Test | What it compares |
|---|---|
| `WatchChipTests` (Machine) | the rules, one by one; both ways of telling them |
| `WatchChipTests` (Hardware) | gates and rules, every register in every cycle, also on transistors |
| `WatchBoardTests` | both engines, with random programs of all kinds: interrupts, page guard, virtual addresses, borrowed bus |
| `WatchTests` (SystemImage) | the driver, `watch.h`, `PERF`, `CULPRIT.C` |

## Try it

1. Run `PERF WHICH WHICH`. Switch the data cache off (panel **Hardware**) and run it again. Which lines change?
2. Open U26 in the circuit explorer and follow the wire `A` into `listener/seen`. Which gate decides whether a transfer is kept?
3. (College) A place is one address long. A program copies a block over it with the block mover. How many touches does the counter show, and why not one for each tryte? (Answer: one. The block mover moves three trytes in one transfer.)
4. (College) Which bugs does a stop inside the processor find that this chip does not?
