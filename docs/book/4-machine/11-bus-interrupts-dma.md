# 11. The bus: cycles, ports, interrupts and DMA

**Level:** College (the simple story is School).
**You need:** chapters 7 and 10.
**You will have:** a timing diagram of a real bus transaction that you can read, the port map, the way a device gets the processor's attention, and the way a chip takes over the bus and copies memory by itself.

## The simple story

Imagine a one-lane road with a traffic light. The processor wants to read memory: it puts the address on the road (the address bus), shouts "read" and waits until the memory answers "ready". Then it takes what is on the data road. That whole exchange is a **bus transaction**.

The TERN-1 uses **one trit for each question**:

| Wire | Trits | Driven by | Says |
|---|---|---|---|
| `A` | 18 | U1, or the chip that has borrowed the bus (U12, U16 or U19) | address (memory) or port number |
| `D` | 27 | whoever speaks | data, three trytes at once (lanes 0, 1, 2) |
| `RW` | 1 | the same | + read, 0 nothing, − write |
| `SIZE` | 1 | the same | − one tryte, 0 one word (two trytes), + three trytes |
| `SPACE` | 1 | U1 | + memory, − ports |
| `READY` | 1 | the chip that answers | + in the last cycle of the transaction |
| `HOLD`, `HLDA` | 1 each | the chip that wants the bus / U1 | "may I have the bus?" / "yes, it is yours" |

A binary bus needs separate wires or codes for read, write and idle. Here one wire says all three. Likewise one trit says tryte, word or triple, and one says memory or port.

> **Stop here** if you like: a transaction is address, direction, size, space, and a wait for READY.

## A bus transaction in time

A transaction takes **1 + W cycles**, where W is the number of **wait states**: extra cycles that you set with the two switches sw2 (default 2). `READY` is − in all but the last cycle and + in the last; the processor keeps address, RW and SIZE steady until it sees it.

![A transaction at two wait states](schematics/wave-bus-cycle.svg)

(The drawing follows the rules just stated; it was not captured from a run.)

Here is a real capture instead. It is the output of the gate-level board with W = 2, running this program from ROM (from [board.md](../../hardware/board.md), produced by a program that prints U1's pins after every clock edge):

```
_start:  MOV X, 1000
         MOV A, 5
         ST [X], A
         LD B, [X]
         OUT 99, A
         HLT
```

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
 ...
 24 |  -   0    -     -   |        99 | 5 / 0 / 0
 25 |  -   0    -     -   |        99 | 5 / 0 / 0
 26 |  -   0    -     +   |        99 | 5 / 0 / 0
```

| Cycles | What you see |
|---|---|
| 1 to 2 | the first instruction fetch: RW +, SIZE + (three trytes), SPACE + (memory), address −1,594,323, the reset address. The three lanes carry `396`, `1000`, `405`: `MOV X, 1000` (first tryte 396, constant 1000) and the first tryte of `MOV A, 5`. Row 1 is after the first clock edge, so the transaction had already begun. |
| 3 to 5 | the next fetch, at −1,594,321: three cycles at W = 2. |
| 12 to 14 | the store `ST [X], A`: RW −, SIZE 0 (one word), address 1000, lane 0 = 5. |
| 24 to 26 | the port write `OUT 99, A`: SPACE −, so address 99 is a **port number**; data 5. |

A port transaction costs the same as a memory transaction (U3 also answers READY for ports). Three cycles each at W = 2.

### Who drives the data wires

At any moment one chip drives D; the others "let go" with a **tri-state buffer** (TBUF: 4 transistors; chapter 2). During a read the memory drives, during a write U1 drives. The resistor networks rn1 to rn6 pull the wires to 0 V so that wires nobody drives read as 0.

## Ports: how devices are numbered

A device owns nine ports: **port = 9k + r**, k the device number, r from −4 to +4 the register. U2's decoder checks that the upper trits of the number are 0 (trit 5 tells the chips from k = 14 on from the others) and wakes the chip whose k matches (the `SEL_*` lines).

| k | Device | Chip | Interrupt line | Ports |
|---|---|---|---|---|
| −1 | block mover | U19 | 10 (only when asked) | −13 to −5 |
| 0 | pins | U18 | 8 | −4 to 3 |
| 1 | interrupt controller | U9 | | 9 PENDING, 10 ENABLE, 11 CURRENT |
| 2 | timer | U10 | 0 | 18 COUNT, 19 RELOAD, 20 CONTROL |
| 3 | keyboard | U11 | 1 | 27 DATA, 28 STATUS, 29 MODS |
| 4 | mouse | U11 | 3 | 34 to 40 |
| 5 | video | U8 | | 42 to 49 |
| 6 | disk | U12 | 2 | 53 to 58 |
| 7 | host bridge | U13 | 4 | 63, 64 |
| 8 | clock | U23 | 9 (while the alarm rings) | 68 to 76 |
| 9 | sound | U14 | | 81 to 84 |
| 10 | serial | U15 | 5 | 90 to 94 |
| 11 | system | U14 | | 97 to 103 (99 is DEBUG) |
| 12 | network | U16 | 6 | 106 to 112 |
| 13 | counters | U17 | 7 | 116 to 121 |
| 14 | second interrupt controller | U24 | | 126 PENDING, 127 ENABLE, 128 CURRENT |
| 15 | nobody yet | | | 131 to 139 |
| 16 | math chip | U25 | 11 | 144 to 148 |
| 15 | binary coprocessor | U27 | none | 131 to 139 |
| 17 | bus watcher | U26 | 12 | 149 to 156 |

Ports are never cached: reading the keyboard DATA port takes an event out of the queue, so reading twice gives two different answers. `IN` and `OUT` need mode − or 0 (chapter 7).

![The port decoder at gate level](schematics/gate-port-decoder.svg)

## Interrupts

A device cannot call the processor. It can only raise a flag, and the processor must look. An **interrupt** makes the processor look between two instructions.

The interrupt controller U9 has nine lines (one per source). Nine lines fit one tryte exactly: trit i of a port belongs to line i. When the nine were all taken, a second copy of the chip was added, **U24**, with nine more lines (9 to 17) and its own three ports. The two together are one controller for the processor: U9 wins where both ask, and the lowest line number wins within a chip. Two kinds of source:

* **pulse**: the device says "now" for one cycle (timer, disk, host, block mover, math chip). A latch remembers it.
* **level**: the device keeps the line while it has news (keyboard, mouse, serial, network, counters, pins, and the alarm of the clock while it rings). It is latched again at once, until the program has dealt with the device.

Per line (`InterruptLine`; picture: [gate-interrupt-line.svg](schematics/gate-interrupt-line.svg)) there is a latch PENDING and a flip-flop ENABLED. The latch takes

```
next = request OR (pending AND NOT acknowledge)
```

The request is in the formula last on purpose: **a request wins against an acknowledge in the same cycle**, so a pulse is never lost. A program acknowledges by writing + to the line's trit of PENDING. ENABLE masks lines without forgetting them. ACTIVE = PENDING and ENABLED.

The nine ACTIVE flags go to a **priority encoder**: three groups of three; each group names its first active line with one trit; the same circuit names the first group that has any; a selector passes the answer. Two trits for nine lines leave no code unused (binary needs four bits). The vector of line n is **−10 − n**, and the lowest number wins:

| Line | 0 | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 |
|---|---|---|---|---|---|---|---|---|---|
| Source | timer | keyboard | disk | mouse | host | serial | network | counters | pins |
| Vector | −10 | −11 | −12 | −13 | −14 | −15 | −16 | −17 | −18 |

| Line (U24) | 9 | 10 | 11 | 12 to 17 |
|---|---|---|---|---|
| Source | clock alarm | block mover is ready | math chip is ready | nothing, they read 0 |
| Vector | −19 | −20 | −21 | −22 to −27 |

The ports 126 to 128 of U24 mean the same as 9 to 11 of U9 (PENDING, ENABLE, CURRENT), and trit i of them belongs to line 9 + i. The lines 10 and 11 are pulses that a program has to ask for (the fourth trit of the CONTROL of the mover, an order of the math chip); the alarm is a level and stays until the program turns it off.

> **And in binary?** The IBM PC AT of 1984 needed the same trick: a second 8259A behind the first, for lines 8 to 15, so that two chips shared 15 usable lines. The AT's 8 lines fit 3 bits exactly, so for eight lines binary is just as tidy. The ternary gain is that nine lines fill two trits exactly, where nine need four bits in binary and leave seven codes unused; and that is small: one more wire in the vector. Where ternary is worse: a chip with 9 lines is a bad fit for 16 or 32 sources, and the world has settled on powers of two for such things.

IRQ goes to the processor with the 4-trit vector. U1 takes it between two instructions when its I flag is + (chapter 7).

### A measured timer

Program: `OUT 19` (RELOAD = 6), `OUT 10` (ENABLE = line 0), `OUT 20` (CONTROL = 1), then NOPs, with interrupts left disabled in the processor. The film is the output of the gate-level board ([board.md](../../hardware/board.md)):

```
cyc | port access | reload count running | TICK pending(0) enabled(0) IRQ VEC
  4 | write port 19    |    0     0 - | -    -    -    -   -18
  8 | write port 20    |    6     0 - | -    -    +    -   -18
  9 |                  |    6     6 + | -    -    +    -   -18
 10 |                  |    6     5 + | -    -    +    -   -18
 13 |                  |    6     2 + | -    -    +    -   -18
 14 |                  |    6     1 + | +    -    +    -   -18
 15 |                  |    6     6 + | -    +    +    +   -10
 20 |                  |    6     1 + | +    +    +    +   -10
```

COUNT runs 6, 5, 4, 3, 2, 1. In the cycle with COUNT = 1, TICK is + (cycles 14, 20, 26: period 6). In the cycle after TICK, line 0 is latched (PENDING +) and IRQ goes + with vector −10. The processor's I flag is off, so no trap follows and the line stays latched.

## DMA: the block mover U19

Copying 20,000 trytes with a loop of LD and ST is slow and keeps the processor busy. **DMA** (direct memory access) lets a chip do it alone. U19 asks for the bus (`HOLD`), the processor finishes the transaction that is under way and answers (`HLDA`), and U19 puts out addresses itself. The program does not stop for that: it goes on with what the caches hold, until it needs the bus.

U19 is not the only chip that does this. Three chips want the bus besides the processor: the disk controller U12, the network controller U16 and the block mover U19, and they stand in a chain in this order of priority. The disk is before the mover, because a disk cannot wait as easily as a copy in memory. Whoever stands farther from the processor goes first, and a burst that has begun is never cut off. All three chips use the same part, `master`, in their circuits.

![Hand-over of the bus (captured data)](schematics/wave-bus-handover.svg)

This is the gate-level board at two wait states copying seven trytes from 2,000 to 3,000, from [block-mover.md](../../hardware/block-mover.md). OWNS is the flip-flop that says "the bus is mine":

```
cyc | HOLD HLDA OWNS | RW SIZE SPACE READY |    A
 36 |  -    -    -   | -   0    -     -    |   -9   the start signal, OUT -9
 38 |  -    -    -   | -   0    -     +    |   -9   its last cycle
 39 |  +    +    -   | 0   0    +     -    |    0   U19 asks and gets it at once; nobody drives A
 40 |  +    +    +   | 0   -    +     -    | 2000   U19 drives A, RW is still 0
 41 |  +    +    +   | +   -    +     -    | 2000   one tryte: 7 is two threes and one
 44 |  +    +    +   | -   -    +     -    | 3000   and there it goes
 47 |  +    +    +   | +   +    +     -    | 2001   three trytes
 58 |  +    +    +   | -   +    +     +    | 3004   the last write
 59 |  -    -    -   | +   0    -     -    |   -9   the processor goes on: IN from STATUS
```

* **Cycle 39 belongs to nobody.** One chip lets go in one cycle and the other starts in the next, so two drivers never meet on a wire (the tests look at `HasConflict` in every cycle).
* **The part that is over goes first.** 7 = 1 + 3 + 3: one tryte first, then moves of three trytes, whatever the address: the memory controller finds three neighbours in three banks, so there are no aligned addresses to look for.
* **Taking turns.** After 27 moves U19 lets go for 27 cycles and then asks again (the disk lets go for 81, three times as long, because its transfers are long, and even a program without caches keeps half of its speed while the disk loads; when the processor sleeps, a sector goes in one piece). In the pauses the processor fetches and stores what it could not meanwhile. A loop that lies in the cache and works in registers does not even notice the bursts: beside a long copy it keeps 99.9 % of its speed. The longest time without the bus is 217 cycles at two wait states (43 µs). The pause counts only while the processor really has the bus, so three busy chips still leave it its share.

### Registers of U19 (port base −9)

| Port | Name | Meaning |
|---|---|---|
| −9 | CONTROL / STATUS | write 1: copy up, −1: copy down, 4: fill, 13: search for VALUE, −5: search for anything else, −8: compare. Read: + busy, 0 ready, − refused |
| −8, −7 | SOURCE, DESTINATION | first tryte |
| −6 | COUNT | trytes in a row |
| −5 | ROWS | rows (a rectangle copies many rows) |
| −10 | VALUE | what a fill writes or a search looks for |
| −11, −12 | steps | from the end of a row to the next |
| −13 | FOUND | 0: nothing found; 1, 2, 3: that many trytes before SOURCE |

The first three trits of CONTROL each answer one question (which way, what is on the other side, write or look), so six orders fit in three trits. A fourth trit, when it is +, makes U19 ring line 10 when it has finished; otherwise a program reads STATUS and waits. `OUT` needs mode − or 0; under the operating system a program asks the kernel, which checks every row first. Copying downwards uses the same circuit with signs changed: in balanced ternary the negative of a number is the same trits inverted, so there is no subtractor.

## Exercises

1. At W = 2, how many cycles do 4 transactions take? At W = 0?
2. In the table of the capture, which row proves that port numbers use the same bus as addresses? Which trit tells them apart?
3. A mouse click and a timer tick arrive in the same cycle. Which vector does the processor take first? Is the other one lost?
4. (College) Show that `next = request OR (pending AND NOT acknowledge)` never loses a pulse, by checking the four cases of (request, acknowledge) with pending = + and pending = −.
5. (College) The block mover copies upward with three-tryte moves. How many moves are needed for 20,000 trytes, and how many pauses of 27 cycles?
6. (College) Why do tri-state buffers and "cycle 39 belongs to nobody" go together?

## Answers

1. Each transaction is 1 + W cycles: 4 × 3 = 12 cycles at W = 2, 4 × 1 = 4 at W = 0.
2. Rows 24 to 26: SPACE is −, and the address 99 is the number of port 99 (DEBUG). SPACE is the trit that says memory (+) or ports (−).
3. The mouse is line 3 (vector −13), the timer line 0 (vector −10). The lowest line number wins: the timer first. The mouse is a level source, so it stays latched and is handled afterwards. Nothing is lost.
4. With request R, acknowledge A and old pending P: R = +: next = + whatever P and A are (the request wins). R = −: next = P and not A; so + stays + only if A is −. So a request always sets; only an acknowledge without a new request clears.
5. 20,000 / 3 = 6,666.7, so 6,667 moves (the last carries two trytes). A burst is 27 moves: 6,667 / 27 = 246.9, so 247 bursts and 246 pauses of 27 cycles.
6. Two drivers on one wire would short +5 V against −5 V. One chip must have let go (its TBUF is open) before the other drives; the one idle cycle makes sure that the first one's release has happened.
