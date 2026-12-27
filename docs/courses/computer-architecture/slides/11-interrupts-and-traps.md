# Lesson 11: interrupts, traps and I/O

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

A processor that only runs instructions in order cannot react: to a timer, a key, a division by zero. This lesson shows the mechanism that lets the world interrupt the program, the cost of one interrupt, and a small handler that you can run. Quiz 5 is this week.

> **Notes.** Reading: [Part 4, chapter 7](../../../book/4-machine/07-hazards-caches-guard-traps.md), "Traps and interrupts", and [Part 4, chapter 11](../../../book/4-machine/11-bus-interrupts-dma.md), "Interrupts". Lab: [Lab 11](../labs/11-interrupts.md).

## Try it first

`traps.asm` executes `INT 5` and later a divide by zero. Run it and read the registers B, C, D, X, Y.

```text
tern run --bare docs/courses/computer-architecture/code/traps.asm
```

The program ends normally, although it divided by zero. Why? Where did the program continue?

> **Notes.** Output: 20 instructions, 72 cycles; B = 5, C = 1, D = 1, X = 5, Y = −2. The `ADD C` and `ADD D` after the two traps ran.

## Three kinds of event

| Kind | Cause | Example | Vector |
|---|---|---|---|
| Trap (exception) | the instruction itself | divide by zero, illegal op, forbidden instruction, page not granted | −1 illegal, −2 divide by zero, −3 forbidden, −4/−5/−6 page guard and map |
| Software interrupt | `INT n` | a system call | 1 to 40 |
| Hardware interrupt | a device | timer, keyboard, disk | −10 − line (timer −10, keyboard −11, disk −12 ...) |

All three do the same: save where we were, set the mode to − (kernel), and jump to the **vector slot** of that event.

> **Notes.** The T18 calls all three "traps" in the manual (every trap sets M to −). Hardware interrupts are taken between two instructions and only when the I flag is +.

## What the hardware does

1. Save PC (or the next PC) in **EPC**, FLAGS in **EFL**, and the cause in **CAUSE**.
2. Set the mode M to − and clear I (no more interrupts).
3. Jump to the slot: **IVEC + 9 × vector**. Each slot is nine trytes: room for a `JMP`.
4. The handler works. `RETI` restores FLAGS and jumps to EPC.

The vector table starts at IVEC, a multiple of 729 (the low six trits are forced to 0). A program sets it with `MTS IVEC, A`.

| Register | Holds |
|---|---|
| EPC | where to go back to |
| EFL | the FLAGS at the event |
| CAUSE | trits 0 to 3: the vector; trits 6 to 17: the page of a refused access |
| IVEC | the table |

A trap saves **one** return address, so a handler that takes a second trap loses the first EPC. A real kernel saves EPC on the stack first.

> **Notes.** EPC is the faulting instruction for a trap such as a divide by zero (so the instruction can be retried or skipped) and the next instruction for `INT n`. The program in the code folder shows both.

## The two handlers of `traps.asm`

```text
handler5:                  ; INT 5: EPC is the next instruction
        MFS   X, CAUSE     ; X = 5
        RETI

handler_div:               ; divide by zero: EPC is the DIV itself
        MFS   Y, CAUSE     ; Y = -2
        MFS   E, EPC
        ADD   E, E, 1      ; DIV in form R is one tryte: skip it
        MTS   EPC, E
        RETI
```

After the second `RETI` the program goes on at the instruction **after** the `DIV`, with `D` incremented. If the handler had not moved EPC, `RETI` would run `DIV` again and trap forever.

> **Careful.** Skipping the faulting instruction is a decision of this example, not a rule. A real kernel may kill the program, retry the instruction after fixing the cause (as for a page fault, lesson 12) or deliver a signal.

> **Notes.** The `DIV` is in form R (one tryte). With a constant it would be longer, and the skip would be 2 or 3.

## What an interrupt costs

`trap-cost.asm`: 100 rounds, with `INT 5` and a handler that only does `RETI`, against 100 rounds of `NOP`:

| Program | Instructions | Cycles |
|---|---|---|
| with `NOP` | 204 | 319 |
| with `INT 5` (slot `JMP handler`, `RETI`) | 404 | 1,025 |

About **7 cycles more per round** (706 / 100): the trap, the `JMP` in the slot, and `RETI`, which also empties the pipeline. A real handler does more; this is the entry and exit cost only.

> **Notes.** The 7 includes the three instructions INT, JMP, RETI replacing a NOP. Cycles are for the whole loop with its caches filled after the first round.

## Hardware interrupts: a timer

`timer-interrupt.asm` programs the timer (U10): RELOAD = 200 cycles, enable line 0, `EI`, run. Every 200 cycles the timer raises line 0; the handler counts it in D and acknowledges by writing + to PENDING (port 9); the main loop spins until D = 5.

```text
$ tern run --bare timer-interrupt.asm
The program has ended after 651 instructions and 1,060 cycles.
...
B             1,058   (the cycle counter at the end)
D                 5   (five ticks)
```

Five ticks of 200 cycles: 1,000, plus about 60 of setup. At 5 MHz one tick is 40 µs.

**Latency.** `timer-latency.asm` reads the cycle counter when it starts the timer and again in the first handler instruction:

| RELOAD | 50 | 100 | 200 | 400 |
|---|---|---|---|---|
| cycles from start to the handler | 70 | 118 | 220 | 418 |

The result is RELOAD + 18 to + 20. The fixed part is the start order, the entry into the handler and its first `MFS`. It is not one number, because an interrupt is taken **between** two instructions: the waiting loop (`NOP`, `JMP` and the empty slot of the jump) is 3 cycles long, and the interrupt waits for its next boundary. RELOAD = 50, 51 and 52 all give 70; 53, 54 and 55 all give 73.

> **Notes.** The ports: PENDING 9, ENABLE 10, timer COUNT 18, RELOAD 19, CONTROL 20. They are in the port table of lesson 10. The vector of line 0 is −10, so the slot is IVEC − 90.

## Polling or interrupts

| | Polling | Interrupts |
|---|---|---|
| The program | asks the device again and again | does its work; the device calls |
| Cost when nothing happens | all cycles of the loop | none |
| Cost of an event | small, at the next poll | about 7 cycles entry and exit, after a wait for the end of the running instruction |
| Fits | a fast device, a program with nothing else to do (the fill programs of lesson 10) | a slow or rare event |

The mover polling of lesson 10 spent its time in `IN` and `CMP`. An interrupt-driven version would ask the mover for its interrupt (line 10), sleep with `HLT` and wake at the interrupt.

> **Notes.** `HLT` sleeps until an enabled interrupt arrives (instruction set page). Ordinary programs trap on it.

## Summary

- Trap, software interrupt and hardware interrupt all save EPC, set mode −, and jump to IVEC + 9 × vector.
- `RETI` returns. A handler that skips an instruction changes EPC.
- Entry and exit cost about 7 cycles; from the start order to the handler the timer took RELOAD + 18 to 20 cycles, because an interrupt waits for the end of an instruction.
- The vectors: −1 illegal, −2 divide by zero, −3 forbidden, −4 to −6 memory; −10 − n for hardware line n; 1 to 40 for `INT`.
- Polling costs cycles all the time; an interrupt only when something happens.

> **Notes.** Hand out Lab 11. Quiz 5 follows.

## Exercises

1. Where is the slot for `INT 7` if IVEC = 2916?
2. Where does the program continue after `RETI` from a divide-by-zero handler that does not change EPC?
3. What does the hardware do with the I flag when it takes an interrupt, and why?
4. A timer interrupts every 200 cycles and the handler takes 20 cycles. What fraction of the time is spent in it?
5. (Harder) A handler for a timer interrupt wants to call a function. What must it save first?
6. (Harder) Why is `EPC` for a divide by zero the instruction itself but for `INT` the next one?

## Answers

1. 2916 + 9 × 7 = 2979.
2. At the same `DIV`: it traps again, forever.
3. It clears I, so no new interrupt comes in the middle of the entry code; the handler sets I again with `EI` when it is ready to be interrupted.
4. (20 + 7) / 200 = 13.5 %: the 20 cycles of the handler and about 7 for entry and exit (measured with `trap-cost.asm`). The wait for the end of the running instruction makes the handler start later; it adds nothing to the time spent in it.
5. Every register that the function or the handler changes (the interrupted program does not know), and EPC and EFL if it may be interrupted itself.
6. A fault means "the instruction could not be done": it is retried or skipped by a decision. `INT` is a request that is complete: the program continues behind it.
