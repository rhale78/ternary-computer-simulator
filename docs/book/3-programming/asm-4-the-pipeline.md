# Assembly 4: reading the pipeline, and making a loop faster

**Level:** College to Advanced.
**You need:** [Assembly 2](asm-2-control-and-memory.md) (loops with `DJNZ`, `LD` with `[X]+`).

A processor that finished each instruction before it began the next would waste most of its circuits most of the time. The T18, like every modern processor, works on several instructions at once, in stages. This chapter shows what that does to your loop, with numbers you can reproduce, and how to look at it in the web page.

## 1. The idea, told simply

Think of washing clothes. You wash, then dry, then fold. If you wait for the whole job on one basket before you start the next, the washer sits idle while you dry. A smarter way: put basket 2 in the washer as soon as basket 1 moves to the dryer. After a short wait at the start, **one basket finishes at every step**, though each basket still takes three steps.

The T18 does this with instructions. An instruction is *fetched*, *decoded*, *executed*, *reads or writes memory* and *writes its result back*. While one instruction executes, the next is being decoded and the one after is being fetched. At best, **one instruction ends per cycle**.

The trouble comes when one instruction needs a result that the one before has not finished. Then the pipeline must wait: a **stall**.

## 2. The switches

The special register `CFG` holds switches for the features of the processor, one trit each. A bare program can set it with `MTS CFG, A`:

| Trit | Value | Feature |
|---|---|---|
| 0 | 1 | pipelining |
| 1 | 3 | forwarding (hand a result straight to the next instruction) |
| 2 | 9 | branch prediction (guess where a jump goes) |
| 3 | 27 | instruction cache |
| 4 | 81 | data cache |

The default of the machine is all five: 1 + 3 + 9 + 27 + 81 = **121**. The same loop, run with different switches, tells what each is worth. The program asks the processor's cycle counter, `CYC`, before and after:

```asm
; TIMING.ASM - how many cycles does a loop need with CFG = 121
        .equ CFG_VALUE, 121
_start:
        MOV   A, CFG_VALUE
        MTS   CFG, A                    ; the switches of the processor
        MOV   X, table
        MOV   C, 100
        MOV   A, 0
        MFS   D, CYC                    ; the cycle counter before
loop:   LD    B, [X]+
        ADD   A, B
        DJNZ  C, loop
        MFS   E, CYC                    ; and after
        SUB   E, D
        HLT
table:  .space 200
```

Changing only the number in the first line and running each with `tern run --bare`, the value in `E` after the run (cycles for 100 rounds) was:

| `CFG` | Switches on | Cycles for 100 rounds |
|---|---|---|
| 0 | none | 2,307 |
| 1 | pipelining | 1,500 |
| 4 | + forwarding | 1,500 |
| 13 | + branch prediction | 1,503 |
| 40 | + instruction cache | 710 |
| 121 | + data cache | 710 |

Without any switch the machine needs 23 cycles for one round of three instructions. With them all, 7. Two things to see:

- **The instruction cache matters most here**, because the loop is tiny and runs 100 times: after the first round its three instructions come from a small fast memory instead of the main one. Pipelining alone saves a third.
- **The data cache did nothing in this run** (710 and 710). The loop reads each of the 100 words only once. A data cache pays when you read the same data again. With a table that is walked repeatedly it would. [Optimising by hand](../../toolchain/optimising-by-hand.md#auto-increment) measures this.

Forwarding (value 4) and branch prediction (value 13) show nothing special in this one loop: 1,500, 1,500 and 1,503. They do their work in other programs. The sample `SPEED` runs five small jobs six times, switching one more feature on each time, and prints the cycles for one round. This is its real output on TernDOS:

```text
C:\>SPEED
Clock cycles for one round. Each column switches one more feature on.

                      nothing  I-cache  D-cache pipeline  forward  predict
an empty loop            21.4     15.4     15.3      7.2      5.1      4.1
a chain of sums          49.5     35.4     35.4     17.2      9.1      8.1
adding up memory         37.5     27.5     25.4     11.2      8.2      7.2
an if, always true       42.5     30.4     30.4     10.2      8.1      7.1
an if, by chance         40.8     29.8     27.8     10.7      9.7      8.8
```

(The columns are added in this order: instruction cache, data cache, pipeline, forwarding, branch prediction. They are not the order of the `CFG` trits.) Read the row "a chain of sums": every step needs the result of the step before, and forwarding, which hands the result on without waiting, takes it from 17.2 to 9.1 cycles. The row "an if, by chance" gains least from prediction, 9.7 to 8.8: a guess that is right half the time is worth little. `SPEED` is a trusted program that sets `CFG` itself; its source is `C:\SAMPLES\SPEED.C`.

## 3. The load-use stall

Load a register, then use it in the very next instruction. The value is not there yet: memory answers one cycle too late. The pipeline waits one cycle. Compare two loops that do the same work with two instructions swapped, run with all switches on, 1,000 rounds each:

```asm
loop:   LD    B, [X]            ; loop:   LD    B, [X]
        ADD   A, B              ;         NOP
        NOP                     ;         ADD   A, B
        DJNZ  C, loop           ;         DJNZ  C, loop
```

The left uses `B` at once. The right puts an independent instruction (a `NOP`) between. The measured cycles with `CYC`:

| Order | Cycles for 1,000 rounds |
|---|---|
| `LD`, `ADD`, `NOP`, `DJNZ` | 6,014 |
| `LD`, `NOP`, `ADD`, `DJNZ` | 5,015 |

One cycle per round is gone: **999 cycles of 6,014 were stall**. The `NOP` does no work, but it is free: it sits in the slot that the stall would have wasted. A real program puts a **useful** instruction there. That is the whole art of scheduling by hand:

> Find an instruction that does not need the loaded value, and move it between the load and its first use.

The next program does it properly. Both add 100 words from a table:

```asm
; SLOW.ASM - add up 100 words; the add needs B right after the load
_start:
        MOV   X, table
        MOV   C, 100
        MOV   A, 0
loop:   LD    B, [X]+
        ADD   A, B
        DJNZ  C, loop
        HLT
table:  .space 200
```

```asm
; FAST.ASM - the same sum, two words per round; the second load fills the gap after the first
_start:
        MOV   X, table
        MOV   C, 50
        MOV   A, 0
        MOV   E, 0
loop:   LD    B, [X]+
        LD    D, [X]+
        ADD   A, B
        ADD   E, D
        DJNZ  C, loop
        ADD   A, E
        HLT
table:  .space 200
```

```text
$ tern run --bare SLOW.ASM
The program has ended after 304 instructions and 721 cycles.
$ tern run --bare FAST.ASM
The program has ended after 256 instructions and 533 cycles.
```

`FAST` does the same work (it adds the same 100 words) with **fewer instructions** (256 against 304) **and** fewer cycles (533 against 721, a quarter less). Two ideas helped: the second `LD` sits between the first `LD` and its `ADD`, so there is no load-use stall; and **unrolling** (two words per round) halves the number of times the loop jumps back, and each jump costs a cycle or two.

## 4. What costs what

From the measurements in [the optimising page](../../toolchain/optimising-by-hand.md#what-one-instruction-costs), with all switches on:

| Instruction | Cycles |
|---|---|
| ordinary instruction, any length | 1 |
| `LD` that hits the data cache | 1 |
| `ST`, `PUSH`, `IN`, `OUT` | 3 |
| `MUL`, `MULH`, `DIV`, `MOD`, `MULW`, `DIVM` | 20 |
| a jump that is taken | 2 |
| a jump that was guessed wrong | 2 more |
| `BR3` that leaves the fall-through | 2 more |
| `RET` | 3 more |

Reading it:

- A **multiplication or division is 20 times** an addition. `SHL` is one cycle. Because the number system is ternary, a shift by *n* trits multiplies by 3^*n*: `SHL A, 2` is `A * 9`. The Tern C compiler does this for you when it multiplies by a constant (you saw `x * 2` become `ADD A, A` in [Tern C 1](c-1-first-programs.md)).
- **Stores are slower than loads**: a store always goes to memory. Keep values in registers inside a loop.
- The **predictor** only knows "taken" and "not taken". A loop's closing jump is guessed taken, and right, every round but the last. `BR3` is not predicted at all: it costs nothing only when `S` is 0 and it falls through. A `BR3` that goes another way each time pays two cycles every time.

A quick checklist: use `DJNZ` for loops; unroll small loops; fill the slot after a load; use shifts for constants that are powers of 3 and sums of two or three of them; read memory with `[X]+` rather than `ADD X, 2`; keep the working set inside the data cache (729 trytes; the large one, if it is switched on, has 2,187).

## 5. Watching it live

The web page ([chapter 2](../2-using/02-the-web-page.md)) has a **pipeline view** that shows the five stages and which instruction is in each. It needs the circuits, so when only the fast engine runs the page offers **Compute the circuits too** ([chapter 3](../2-using/03-run-step-stop.md)). The sample `C:\SAMPLES\STALLS.ASM` was written for it:

1. Start `STALLS` in the machine.
2. Open the pipeline view and slow the clock to 10 Hz with the clock slider.
3. The program runs three loops in turn: one with a load-use stall, one with the slot filled, and one with a `BR3` that goes a different way each time.
4. Watch where the empty stages ("bubbles") appear. In the first loop one bubble sits behind each load. In the second it is gone. In the third two bubbles follow each `BR3`.

The view says in words what you see. In the first loop: *'ADD A, B' had to wait in decode: it needs B, and 'LD B, [number]' was still getting it from memory.* The waiting cycle is a pale `D` in the grid. At a wrong guess for the `BR3` the instruction that was fetched in vain is struck out, with *thrown away* beside it.

## Exercises

1. Which `CFG` value turns on only pipelining and the data cache?
2. In `FAST.ASM`, why is there an `ADD A, E` at the end?
3. Roughly how many cycles per round does `SLOW.ASM` need? And `FAST.ASM`, per word?
4. The multiply `MUL A, B` needs 20 cycles. How would you multiply `A` by 10 with only cheap instructions? (10 = 9 + 1.)
5. What does `JLE` after `TST B` protect, in `SUMW.ASM`?

**Answers**

1. 1 + 81 = 82. (Trit 0 is pipelining, trit 4 the data cache.)
2. `FAST` keeps two partial sums, `A` and `E`, so that two loads and two adds can overlap. At the end the two partial sums must be added together.
3. `SLOW`: 721 cycles / 100 rounds, about 7 per round (with the setup counted). `FAST`: 533 cycles for 100 words, about 5.3 per word.
4. `SHL B, A, 2` gives 9 times `A` (shift by two trits multiplies by 9); then `ADD A, B` adds `A` once more. Two instructions of one cycle each instead of one of 20.
5. A `DJNZ` loop entered with `B` equal to 0 or less would run on and on: `B` would count down through the whole 18 trits before it reached 0. The test makes the function return 0 for an empty or negative count.

Next: [Programs without an operating system](bare.md).
