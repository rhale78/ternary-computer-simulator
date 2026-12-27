# The block mover (U19)

U19 copies, fills, searches and compares memory without the processor. Such a chip is known as **DMA**, direct memory access. A program writes down what to do, and U19 asks for the bus, puts out the addresses itself and gives the bus back from time to time.

The contract is in [02-machine.md](../spec/02-machine.md), section k=-1. The sources are `src/TernarySim.Hardware/Board/BlockMoverChip.cs` (the circuit) and `src/TernarySim.Machine/Devices/DmaDevice.cs` (the same for the fast engine). The lesson **Moving blocks without the processor** goes through it with the sample `DMA.ASM`.

## Summary

| | U19 |
|---|---|
| Port base | -9, ports -13 to -5 |
| Moves | up to three trytes at a time, over all 27 data wires |
| Can do | copy upwards or downwards, fill, look for a tryte, compare two blocks, and all of it for a rectangle of many rows |
| Interrupt | line 10, a pulse at the end, only when trit 3 of CONTROL is +; otherwise a program reads STATUS |
| Gates / flip-flops / transistors | 828 / 158 / 21,342 |
| Highest rate at two wait states | 2 cycles per tryte for a copy or a comparison, 1 for a fill or a search; with the pauses 2.4 and 1.4 |

Counted on 2026-12-25 with `TransistorTotals.Under(design.Find("u19"))`. Bus drivers are counted as gates.

## Registers

| Port | Name | |
|---|---|---|
| -9 | CONTROL, STATUS | write 1: copy upwards, -1: copy downwards, 4: fill, 13: look for VALUE, -5: look for anything else, -8: compare. Read: + busy, 0 ready, - refused because COUNT or ROWS was not positive, or because it should look downwards |
| -8, -7 | SOURCE, DESTINATION | first tryte; for a copy downwards the address behind the last one |
| -6 | COUNT | trytes in a row |
| -5 | ROWS | 1 after a reset and after every transfer |
| -10 | VALUE | what a fill writes and a search looks for. A copy uses the same register for the trytes on their way |
| -11, -12 | steps | from the end of a row to the beginning of the next, for source and destination |
| -13 | FOUND | read only. 0: nothing was found. 1, 2 or 3: it stands so many trytes before SOURCE |

`OUT` works in kernel mode only, and the chip looks at no address. Under TernDOS a program therefore asks the kernel, which checks every row first: [the kernel page](../os/kernel.md#block-moves) has that part, and the sizes from which the chip is worth its trouble.

## Three trits, six orders

Each trit of CONTROL answers one question:

| Trit | - | 0 | + |
|---|---|---|---|
| 0: which way? | downwards | do nothing | upwards |
| 1: what is on the other side? | | the block at DESTINATION | VALUE |
| 2: write or look? | look for the first tryte that is different | write | look for the first tryte that is equal |

| CONTROL | Trits 2, 1, 0 | Order |
|---|---|---|
| 1, -1 | 0 0 +, 0 0 - | copy |
| 4 | 0 + + | fill |
| 13 | + + + | search: the first tryte of SOURCE that is VALUE |
| -5 | - + + | the first tryte of SOURCE that is not VALUE: where does a run of blanks end? |
| -8 | - 0 + | compare: the first place where SOURCE and DESTINATION differ |
| 10 | + 0 + | the first place where they agree. Nobody asked for it, but it costs nothing |

Programs from the time when the chip could only move wrote 0 into the third trit, so they mean the same as before.

**Where was it?** A move carries up to three trytes, and the pointers go on when it ends. So SOURCE stands behind the last move, and FOUND counts back from there: the place is **SOURCE - FOUND**, and in a comparison also DESTINATION - FOUND. FOUND is 0 when nothing was found, so one register tells both, whether and where. VALUE stays as it was, and the next search need not write it again. In a rectangle ROWS says how many rows were left, the one with the hit included; write it before the next order, because only an order that comes to its end leaves 1 there.

To go on behind a hit, write SOURCE - FOUND + 1 to SOURCE, what is left to COUNT, and the order.

**Looking goes upwards only.** Downwards the pointers do not always stand in the same way at the end of a move, and FOUND would need another gate for that. The chip refuses such an order instead of giving a wrong answer.

## Asking for the bus

The processor had the wires HOLD and HLDA before U19 came, for the debug connector J2. U19 sits between the two: what comes from J2 goes into `HOLD_IN`, and U19 passes on both requests as one. The answer HLDA goes back only while U19 does not have the bus.

Since 2026-12-26 the disk controller [U12](disk.md) and the network controller [U16](network.md) take the bus in the same way, with the same part `master`. They stand between J2 and U19: J2, U12, U16, U19, U1. Whoever is nearer to J2 goes first, and a burst that has begun is never cut off. The pause (27 cycles, 162 in U12, whose transfers are long) counts only while the processor has the bus, so three busy chips still leave it its share.

This is the gate-level board with two wait states, copying seven trytes from 2,000 to 3,000. Each row is one cycle. OWNS is the flip-flop in `u19/master` that says "the bus is mine".

```text
cyc | HOLD HLDA OWNS | RW SIZE SPACE READY |    A
 36 |  -    -    -   | -   0    -     -    |   -9   the start signal, OUT -9
 37 |  -    -    -   | -   0    -     -    |   -9
 38 |  -    -    -   | -   0    -     +    |   -9
 39 |  +    -    -   | 0   +    +     -    | 1018   U19 asks
 40 |  +    -    -   | +   0    -     -    |   -9   the processor finishes: IN from STATUS
 41 |  +    -    -   | +   0    -     -    |   -9
 42 |  +    -    -   | +   0    -     +    |   -9
 43 |  +    -    -   | 0   +    +     -    | 1018
 44 |  +    +    -   | 0   0    +     -    |    0   it lets go; nobody drives A
 45 |  +    +    +   | 0   -    +     -    | 2000   U19 drives A, RW is still 0
 46 |  +    +    +   | +   -    +     -    | 2000   one tryte: 7 is two threes and one
 47 |  +    +    +   | +   -    +     -    | 2000
 48 |  +    +    +   | +   -    +     +    | 2000
 49 |  +    +    +   | -   -    +     -    | 3000   and there it goes
 50 |  +    +    +   | -   -    +     -    | 3000
 51 |  +    +    +   | -   -    +     +    | 3000
 52 |  +    +    +   | +   +    +     -    | 2001   three trytes
 ...
 63 |  +    +    +   | -   +    +     +    | 3004   the last write
 64 |  -    -    -   | +   +    +     -    | 1018   the processor goes on
```

- **Cycle 44 belongs to nobody.** One chip lets go in one cycle and the other begins in the next, so two drivers never meet on a wire. The tests look at `HasConflict` in every cycle.
- **SPACE stays with the processor.** It holds that wire at + (memory) while it has let go of the others, so U19 needs no driver for it.
- **The part that is over goes first.** 7 = 1 + 3 + 3. After that all moves carry three trytes, whatever the address: the memory controller finds three neighbours in three banks ([board.md](board.md#how-u3-finds-three-trytes-in-one-go)). There are no aligned addresses to look for.

## Taking turns

After 27 moves U19 lets go for 27 cycles, then it asks again. The processor goes on with its program in the pauses, and that is when it hears interrupts. The longest time without the bus is 217 cycles at two wait states, 43 microseconds. Without the pauses a copy of 20,000 trytes would block it for 8 milliseconds.

One counter of three trits does both jobs: it runs from -13 to 13 over the moves of a burst, then over the cycles of the pause. After 13 comes -13 by itself.

## Inside

```mermaid
flowchart LR
    P["access<br/>decodes the ports"] --> R["count, rows"]
    P --> O["orders<br/>busy, down, fill, refused"]
    O --> M["master<br/>HOLD, HLDA, burst and pause"]
    M --> S["steps<br/>read, write, next row"]
    X --> MA["matcher<br/>the same as the buffer?"]
    MA -->|"found: stop"| M
    R --> L["left<br/>COUNT divided by three"]
    L --> W["width<br/>1, 2 or 3 trytes"]
    S --> SRC["source"] & DST["destination"]
    W --> SRC & DST
    SRC & DST --> X["pins<br/>A, SIZE, RW, D"]
    B["buffer<br/>27 trits"] <--> X
```

| Part | Gates / flip-flops / transistors | What it does |
|---|---|---|
| `source`, `destination` | 128 / 36 / 4,802 each | an address and a step, with one adder for both. It adds 1, 2 or 3 after a move and the step after a row |
| `left` | 80 / 18 / 2,318 | how much of the row is to do. A third of COUNT is COUNT without its lowest trit, so nothing has to be divided |
| `buffer` | 0 / 27 / 1,701 | the three trytes between read and write; for a fill three times VALUE |
| `chosen_register` | 93 / 0 / 1,320 | picks the register for `IN` |
| `rows` | 41 / 9 / 1,171 | rows to go; it stops at 1, which is where the next order wants it |
| `orders`, `master`, `steps` | 101 / 11 / 1,665 | the control: eleven flip-flops in all |
| `matcher` | 61 / 2 / 1,177 | holds what comes in against the buffer, three trytes at once |

Downwards nothing changes but signs. The pointers stand behind the block at first, `width` gives -1, -2 or -3, and one cycle before the first move of a row takes them to its place. In balanced ternary the negative of a number is the same trits inverted, so there is no subtractor.

### How it looks for something

The matcher is small, because the rest was there already:

- **A search is a copy without the second half.** It reads SOURCE and never gets to the write. The buffer holds VALUE three times, as for a fill.
- **A comparison is a copy whose second half reads.** First three trytes of SOURCE go into the buffer, then three trytes of DESTINATION come in. The wire RW gets the yes or no of "this order looks" itself: + reads, - writes.
- **27 SAME gates** compare the data wires with the buffer. Each lane of nine says + for equal and - for different. The third trit of CONTROL is + when equal is wanted and - when different is. The product of the two is + for a hit, one MUL gate for each lane.
- **A move of one or two trytes** leaves lanes over. They read 0, and a search for 0 would find that. So the remainder of COUNT closes them.
- **FOUND** is the width of the move minus the lane. Its lower trit is one SUM gate of the remainder and the lane.

A hit ends the burst with the clock edge that ends the read. The chip never reads further than the three trytes among which it was.

## Caches

While U19 has the bus, the processor cannot see what is written. So every write raises FLUSH, and U2 empties both caches, as it does for the disk. Nothing is lost, because stores go to memory at once in this machine. The price is paid afterwards: the next instructions and data come over the bus again.

With the [large caches](processor.md#small-and-large-caches) there is more to lose. The limit of the kernel, 729 trytes, was looked at again with them on 2026-12-26: starting the system, `TYPE`, `COPY`, `CC`, `SORT` and `FC` take the same number of cycles with limits of 729, 1,458 and 2,916, because none of them copies a block of a size in between. With 8,748, so that the processor scrolls the screen itself, `TYPE` of 500 lines takes 1.43 million cycles instead of 1.39 million (small caches: 1.51 instead of 1.46). So the limit stays. A copy of 2,187 trytes by the processor would empty the large data cache just as well, since everything that is read goes through it. Between 729 and 2,187 trytes a program that needs its whole cache again could lose up to about 3,000 cycles; that is a calculation and was not seen in any program.

A search and a comparison write nothing. FLUSH stays at -, and the caches keep what they have.

## What it costs and what it gives

The chip has more transistors than U18 and fewer than U17. Searching and comparing are 1,306 of them, one in sixteen. On the way to the memory it is one more input on every wire of the bus. Round 10 in [timing.md](timing.md#five-rounds) tells how the clock got the lost time back.

| Two wait states | Processor | U19 |
|---|---|---|
| copy, cycles per tryte in a long block | 3.2 in the kernel, 3.7 with `memcpy` | 2.4 |
| fill, cycles per tryte in a long block | 1.7 | 1.4 |
| search | 10.9 with the loop of `memchr` | 1.4 |
| comparison | 14.7 with the loop of `memcmp` | 2.4 |
| scrolling the text screen by one line | 13,830 | 11,520 |
| moving the fine picture up by 8 rows | 426,690 | 269,767 |

## How it is tested

| Test | What it covers |
|---|---|
| `DmaTests` | the contract: every length, alignment and overlap, rectangles, searches with a hit in every place, refusals, longest burst, caches, interrupts, snapshots, stepping back |
| `BlockMoverTests` | the gates against the fast engine: random programs with the same memory, registers and cycles, changes from one engine to the other in the middle of a burst, the connector J2, the transistor level |
| `BlockMoveTests`, `BlockFindTests` | system calls 74 and 75: random rectangles and searches against simple loops, and requests that reach one tryte too far |
| `LargeBlockTests` | the functions of the C library that use them, and what they cost |

## Exercises

1. **Read.** In the trace the first move carries one tryte. Why not the last? (Hint: which trit of COUNT says how much is over?)
2. **Predict.** How many cycles does U19 have the bus for a copy of 81 trytes at two wait states? (Answer: 27 moves of 6 cycles, 1 for the change of drivers and 1 for the row: 164.)
3. **Think.** A copy upwards from 1,000 to 1,003 with COUNT 300 does not copy the block. What does it do, and what could that be good for?
4. **Decide.** What would change if the pause were 9 cycles, or 81? Who gains, and who waits?
5. **Compute.** A search with COUNT 8 finds its tryte in the fifth place, address 1,004. What do SOURCE and FOUND say? (Answer: the moves are 2, 3 and 3 trytes. The fifth is the last one of the second move, so SOURCE is 1,005 and FOUND 1.)
6. **Think.** How would you find out with a single order whether 1,000 trytes are all 0?
