# Lesson 10: the bus, ports and DMA

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

Everything on the board talks over one bus. This lesson follows a single transaction, shows how devices are numbered, and measures what happens when a second chip, the block mover, takes the bus and does the work of a loop.

> **Notes.** Reading: [Part 4, chapter 11](../../../book/4-machine/11-bus-interrupts-dma.md) and [block-mover](../../../hardware/block-mover.md). Lab: [Lab 10](../labs/10-bus-and-dma.md).

## Try it first

`fill-cpu.asm` fills 1000 trytes with a loop. `fill-mover.asm` asks the block mover to do it. Run both. Compare instructions and cycles.

> **Notes.** 2,004 instructions and 4,021 cycles against 122 instructions and 1,454 cycles. The CPU needs 33 times the instructions, 2.8 times the cycles.

## One bus, one transaction

| Wire group | What it carries |
|---|---|
| address A | 18 trits: memory address, or a port number |
| data D | three lanes of a tryte each: a word or three trytes in one go |
| RW | read, write or idle |
| SIZE | tryte, word or three trytes |
| SPACE | memory or port |
| READY | the other side is done |

A transaction costs **1 + W cycles**, W the wait states (2 on the board): 3 cycles. The processor starts it; memory or a chip answers with READY. During the wait the processor does nothing with the bus; with the caches on, it may not need it at all.

> **Notes.** The film of a real transaction with signal values is in Part 4 chapter 11, "A bus transaction in time". Show it on the projector.

## Ports

A port is an address that is not memory. **Port = 9k + r**: k is the device number, r from −4 to +4 the register. `IN` reads a port, `OUT` writes one. The instructions need mode − or 0 (lesson 12).

| k | Device | Chip | Example ports |
|---|---|---|---|
| −1 | block mover | U19 | −13 to −5 |
| 2 | timer | U10 | 18 count, 19 reload, 20 control |
| 3 | keyboard | U11 | 27 data, 28 status |
| 6 | disk | U12 | 53 to 58 |
| 13 | counters | U17 | 116 to 121 |

Ports are **never cached**: reading the keyboard's data port takes an event out of the queue, so a second read must reach the device again. That is the reason that `IN` and `OUT` exist as separate instructions and not as ordinary loads.

> **Notes.** Compare "memory-mapped I/O" (devices at memory addresses, as in many binary designs) with "port-mapped" (separate instructions, as on x86). The T18 is port-mapped. We make no claim about which is better.

## DMA: a second master

A loop of `LDT`/`STT` keeps the processor busy for every tryte. **Direct memory access** gives the work to a chip. The block mover U19 asks for the bus (`HOLD`), the processor finishes its transaction and answers (`HLDA`), and U19 drives the address and data wires itself.

```mermaid
sequenceDiagram
    participant P as Processor
    participant M as Block mover
    participant R as Memory
    P->>M: OUT: from, to, count, order
    M->>P: HOLD (give me the bus)
    P->>M: HLDA (it is yours)
    M->>R: read, write, read, write ...
    M->>P: bus released
    P->>M: IN status: ready
```

*Figure 1: one block move. The processor sets up with a few `OUT`, waits, and reads the status.*

The orders: `1` copy up, `−1` copy down, `4` fill, `13` search for a value, `−5` search for anything else, `−8` compare. The same bus-master part is used by the disk controller (U12) and the network chip (U16).

> **Notes.** Port numbers for the setup: VALUE −10, SOURCE −8, DESTINATION −7, COUNT −6, CONTROL/STATUS −9. The programs in the code folder use them.

## Measured: the processor against the mover

Fill N trytes with the value 7 at address 20000:

| N | Processor: instructions | cycles | Mover: instructions | cycles |
|---|---|---|---|---|
| 100 | 204 | 421 | 22 | 196 |
| 1,000 | 2,004 | 4,021 | 122 | 1,454 |
| 4,000 | 8,004 | 16,021 | 454 | 5,644 |

- The processor needs 4 cycles per tryte (`STT` and `DJNZ`). The mover needs about 1.4 per tryte once it runs ((5,644 − 196) / 3,900).
- The mover's **setup** costs about 55 cycles ((196 − 1.4 × 100); the same from N = 1000), the processor loop has about 20 of its own. The mover loses for 10 trytes (77 against 61 cycles), wins by a factor 1.9 for 50 and 2.1 for 100, and by 2.8 for 1,000 and 4,000.
- A fill and a copy of 1000 trytes: the processor 10,715 cycles, 5,009 instructions; the mover 3,937 cycles, 247 instructions (`copy-cpu.asm`, `copy-mover.asm`).
- The mover's instructions are the setup and the polling loop; the number of polls (register B in `fill-mover.asm`) is 3, 28 and 111 for N = 100, 1000, 4000.

> **Careful.** The book documents "highest rate 2 cycles per tryte for a copy and 1 for a fill". Our measured figure for a fill is 1.4 including the pauses where the processor takes its turn.

> **Notes.** Source for the documented rate: the block-mover page. Our numbers come from `tern run --bare` runs of the files in the code folder.

## Does the processor work meanwhile?

`fill-overlap.asm` starts a 4,000-tryte fill and lets the processor add numbers in a loop of its own (`WORK` rounds), then waits for the mover.

| | Cycles |
|---|---|
| mover alone | 5,685 |
| processor alone, 1,000 rounds | 3,073 |
| both | 7,562 |
| processor alone, 4,000 rounds | 12,073 |
| both | 16,562 |

If they ran fully in parallel, "both" would equal the larger of the two. It is far more: 7,562 against 5,685, and 16,562 against 12,073. The sum of the two separate times minus the "both" time is the same in both cases: **1,196 cycles**. So while the mover works (about 5,600 cycles) the processor gets about 1,200 cycles of its own work: **roughly a fifth**.

> **Careful.** The processor's loop keeps its instructions in the cache and touches no memory. Why does it still get only a fifth? Two reasons, both in the design. First, the processor does not run **beside** the mover at all: while HOLD is +, Fetch begins no new instruction, and HLDA is given only when the pipeline is empty ([processor](../../../hardware/processor.md), "Stalls spread backwards"). It works only in the pauses. Second, the turns are not equal. A burst is 27 **moves**, and a move of a fill is one bus transaction of 3 cycles that carries three trytes, so a burst holds the bus for about 81 cycles; the pause is 27 **cycles**. That is 27 of 108, a quarter. Emptying the pipeline before each burst and filling it again after takes a few cycles of every turn, and a fifth is left: 1,196 of 5,685 cycles.

> **Notes.** Do not tell students that DMA is "free". It frees instructions; on this board the processor stands still while the bus is lent, even when it would not need the bus. Ask what would be different with a processor that went on from its caches during a burst, or with a pause as long as a burst.

## Summary

- One bus; a transaction costs 1 + W cycles; ports are separate addresses reached by `IN` and `OUT`, never cached.
- DMA: another chip becomes master. Setup by a few `OUT`.
- The mover fills at about 1.4 cycles per tryte against 4 for the processor loop; it has a setup cost of about 55 cycles.
- While the mover runs, the processor advances at about a fifth of its speed on this board.
- The disk and network chips use the same mechanism.

> **Notes.** Hand out Lab 10. Next: interrupts and traps.

## Exercises

1. A transaction at W = 4: how many cycles? At W = 0?
2. Why can a port not be cached?
3. Using the measured data, estimate the cycles for the mover to fill 2,000 trytes.
4. At which N does the mover start to win against the processor loop? (Setup 55 cycles for the mover and none for the loop, 1.4 against 4 cycles per tryte.)
5. (Harder) The mover and the processor both want the bus in the same cycle. Who should win, and why does it matter for interrupts?
6. (Harder) What does the processor do while it waits on `IN A, MOVER` in a polling loop? What would a better design do?

## Answers

1. 5 cycles at W = 4, 1 at W = 0.
2. A read can have a side effect (the keyboard event is removed). A cached copy would give the same value twice and the device would not be asked.
3. About 55 + 1.4 × 2,000 = 2,855 cycles.
4. 55 + 1.4 N < 4 N gives N > 21. (Measured: 10 trytes 61 against 77 cycles, 50 trytes 221 against 116; the crossing lies between, near 15 to 20 because the loop has a few instructions of its own.)
5. In this design the mover owns the bus until it lets go and the processor gets a turn in the pauses (every 27 moves); the pauses are how it hears interrupts in time. A mover that never paused would delay every interrupt until the block ends.
6. It runs a loop of three instructions and spends the cycles on that. A better program lets the mover raise an interrupt when it is done, and works or sleeps (`HLT`) meanwhile. The block mover can do that: with trit 3 of CONTROL at + (the order plus 27) it gives a pulse on interrupt line 10 at the end ([block mover](../../../hardware/block-mover.md)). The programs of this lesson poll because that is shorter to read; study 4 of the project compares the two.
