# Lesson 4: datapath and control

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

A processor is two things: a **datapath** that holds and moves numbers, and a **control** that says what happens now. This lesson shows both in the T18, then compares three ways to run the same program: one instruction at a time, overlapped in five stages, and overlapped with caches. Quiz 2 is this week.

> **Notes.** Reading: [Part 4, chapter 6](../../../book/4-machine/06-the-t18-step-by-step.md), [Part 4, chapter 5](../../../book/4-machine/05-registers-and-alu.md), and [datapath](../../../hardware/datapath.md). Lab: [Lab 4](../labs/04-one-at-a-time.md). The logic course (lessons 9 and 11) gave the parts: adder, ALU, register, counter. Here we connect them.

## Try it first

Run the same four lines twice, with the number after `MOV E,` set to 0 and then 121. `MTS CFG, E` writes the switches of the machine.

```text
        MOV   E, 121
        MTS   CFG, E
        MOV   A, 0
        MOV   C, 10
again:  ADD   A, C
        DJNZ  C, again
        HLT
```

What do you expect for the cycles? Write down a number before you run it.

> **Notes.** The numbers are on slide 6. The aim is a guess, then a surprise: the ratio is 3.2, not the 5 that "five stages" suggests.

## The parts

| Part | What it is in the T18 | Size |
|---|---|---|
| PC | the address of the next instruction; 5 possible sources | in Fetch |
| Instruction cache | three trytes at once | 729 trytes |
| Register file | 9 registers × 18 trits, two read ports, two write ports | |
| ALU | adder, logic, shifter, condition check; beside it the multiplier and divider | 835 gates (the multiplier and divider another 346) |
| Data cache and bus unit | loads, stores, ports | |
| Flags | S, C, I, M | 4 trits |

By stage, from the elaborated design: Fetch 254 gates, Decode 254, Execute 1,702<!--=u1/core/execute.gates-->, Memory 162, Writeback 19. **Execute is the large part.** The whole chip has 5,078 gates, 1,506 flip-flops and 159,520 transistors; 47,034<!--=u1/core/guard.transistors--> of the transistors belong to the page guard (lesson 12).

> **Notes.** The numbers are in Part 4 chapter 6, "Exactly". Execute is large because the multiplier and the divider are in it; this is why MUL takes 20 cycles (lesson 5).

## Control: a table that became gates

The first tryte of an instruction goes to the **control table**. It has the form (op, form) → 27 signals: "write rd", "this is a load", "this is a jump", "ALU operation", and so on. A table with three-valued entries is a function of a few trits, and the logic course shows what happens to such a table: it becomes gates (`Logic.Synthesize`, [datapath](../../../hardware/datapath.md)).

```text
first tryte ──► [ control table ] ──► 27 signals ──► ALU, register file, memory, PC
    form, op         231 gates in Decode
```

*Figure 1: control is a function from the instruction to signals. It has no memory.*

Two styles exist for real processors: **hardwired** control (the table is gates, as here) and **microcode** (the table is a ROM that steps through small operations). The T18 is hardwired. A microcoded design gets complex instructions cheaply and runs them slowly.

> **Notes.** Be exact: we do not say which style real processors of today use. Most use hardwired control for the common instructions and microcode for rare ones; we have not checked this against a source, so say it as a general remark only.

## Three ways to run the same program

| Style | One instruction takes | Clock must fit |
|---|---|---|
| Single cycle | 1 cycle | the sum of all five stages |
| Several cycles, one instruction at a time | 5 cycles or more | the longest stage |
| Pipeline | 1 cycle, **five** instructions in flight | the longest stage |

The T18 has no single-cycle mode. With `CFG = 0` it runs **one instruction at a time** in the second style, and with PIPE on (CFG trit 0) in the third.

Made-up example: five stages of 20, 40, 60, 30 and 20 ns. Single cycle: the clock needs 170 ns, CPI 1 → 170 ns per instruction. Several cycles: clock 60 ns, 5 cycles → 300 ns per instruction. Pipeline: clock 60 ns, CPI 1 → **60 ns** per instruction at best.

> **Notes.** The delays are made up for practice; they are not the T18's. The point: the pipeline does not make one instruction faster (it needs 300 ns from start to end, longer than in the single-cycle design), it makes **more instructions per second**.

## What the machine says

```text
CFG   Cycles for sum10 (25 instructions)   Cycles per instruction
  0   169                                   6.8
  1   107                                   4.3
121    53                                   2.1
```

(Measured with `tern run --bare`, fast engine, 2 wait states. Program as on slide 1. The 25 instructions include the two that set CFG.)

- Without overlap: 6.8 cycles per instruction. Five stages would give 5; the memory takes the rest (a bus transaction costs 1 + W = 3 cycles).
- With the pipeline only: 4.3. The instruction fetch from the bus costs 3 cycles, and **the pipeline cannot be faster than its slowest stage**.
- With everything on: 2.1. Most of the 53 cycles are the first round: every instruction is fetched from memory once.

The same three settings on a longer program (`config-loop.asm`, 4,006 instructions, 1000 rounds of a loop):

```text
CFG   Cycles    Cycles per instruction
  0   30,036    7.50
  1   18,020    4.50
121    5,033    1.26
```

Here all-on is **6.0 times** faster than one-at-a-time: more than the five stages, because without overlap each instruction also waits alone for its own memory accesses. The ratio depends on the program: 3.2 for the short one, 6.0 for the long one.

> **Notes.** Do not claim "five stages, five times faster". Neither number is 5, and the reasons differ. Lesson 5 explains the second step.

## Pipeline registers

Between two stages a set of flip-flops holds everything the next stage needs. Decode to Execute: 159 flip-flops (the PC, the instruction, two operands of 18 trits each, the constant, and about 25 control signals). A stage that has to wait holds its registers; a stage that has been emptied gets a bubble (a VALID flip-flop set to 0).

```mermaid
flowchart LR
    F[Fetch] --> R1[(regs)] --> D[Decode] --> R2[(regs)] --> E[Execute] --> R3[(regs)] --> M[Memory] --> R4[(regs)] --> W[Writeback]
```

*Figure 2: five stages with registers between them. The register file is read in Decode and written in Writeback.*

The cost of a pipeline: flip-flops (each is 48 transistors, from the logic course), and logic that decides who waits.

> **Notes.** The 159 is from [processor.md](../../../hardware/processor.md), the table of pipeline registers. A flip-flop with its reset is 63 transistors (DFFERZ). We use 48 for a plain flip-flop as in lesson 10 of the logic course.

## The clock: what limits it

The clock cannot be faster than the slowest register-to-register path. The timing analysis of the board gives a minimum period of **189.1<!--=board.ns--> ns** with the ripple adder and **152.5<!--=fast.ns--> ns** with the carry-select adder. The board's crystal is 5 MHz (200 ns), so there is room, and the board does not run at its limit.

The logic course measured the adders: 18 trits take 88.80 ns as a ripple adder and 55.34 ns as carry-select, **in a registered circuit that includes the flip-flop**. A processor path does more than an adder.

> **Careful.** "Faster clock" and "faster computer" are different things. A longer pipeline allows a faster clock and a higher CPI for jumps (lesson 7). The fair question is always the iron law of lesson 1: time = instructions × CPI × cycle time.

> **Notes.** Source: [timing.md](../../../hardware/timing.md) and the logic course lesson 13.

## Summary

- Datapath = registers, ALU, memory ports. Control = a table from instruction to signals; here gates.
- Single cycle: 1 cycle, a long clock. Pipeline: five instructions at once, a short clock, still 1 per cycle at best.
- On the machine: 6.8, 4.3 and 2.1 cycles per instruction for the same short program.
- A pipeline raises throughput, not the speed of one instruction.
- Memory, not the ALU, sets the pace here.

> **Notes.** Hand out Lab 4. Next week: the pipeline stage by stage.

## Exercises

1. Five stages of 30, 50, 80, 40 and 30 ns. What is the clock of a single-cycle design and of a pipeline? What is the speed-up of the pipeline for 1,000 instructions without stalls?
2. One instruction takes how long from Fetch to Writeback in the pipeline of exercise 1?
3. The register file has two read ports. Which instruction needs both?
4. Why does the control table have no flip-flops?
5. (Harder) A designer adds a sixth stage and the longest stage gets 20 % shorter. A taken jump now loses 2 slots instead of 1 (it costs 3 cycles instead of 2). Under which condition is it a gain?
6. (Harder) Why can the pipeline of the course not reach CPI 1 on `sum10`?

## Answers

1. Single cycle: 30 + 50 + 80 + 40 + 30 = 230 ns. Pipeline: 80 ns. For 1,000 instructions: the pipeline needs about (1,000 + 4) × 80 = 80,320 ns, the single-cycle design 1,000 × 230 = 230,000 ns: a speed-up of 2.9, not 5, because the stages are not equal.
2. 5 × 80 = 400 ns (every stage takes a full clock). Longer than the 230 ns of the single-cycle design.
3. Any with two register operands: `ADD A, B`, `CMP A, B`, `ST [X+4], A` (the address register and the data register).
4. It is a function of the instruction only: the same instruction gives the same signals. State lives in the registers around it.
5. New time per instruction = 0.8 × T × (1 + f × 2) against T × (1 + f × 1) where f is the fraction of jumps. With f = 0.2: new 0.8 × 1.4 = 1.12, old 1.2: a gain of 7 %. With f = 0.5: new 0.8 × 2.0 = 1.6, old 1.5: a loss. The break-even is where 0.8 × (1 + 2f) = 1 + f, at f = 1/3: a gain as long as fewer than a third of the instructions are taken jumps.
6. Taken jumps cost empty slots (lesson 7), the first fetch of every instruction goes to the bus (lesson 9) and there are only 25 instructions to average over.
