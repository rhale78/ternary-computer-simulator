# Lesson 1: how to measure a computer

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

Before you design a processor, you need a way to say what "faster" means. This lesson gives one equation, shows the machine of the course (the TERN-1 with its T18 processor), and measures the first program on it.

> **Notes.** Reading: [Part 4, chapter 6](../../../book/4-machine/06-the-t18-step-by-step.md) and [Part 6, chapter 7](../../../book/6-deep/07-pipeline-performance-model.md), only the first two sections. Lab: [Lab 1](../labs/01-first-measurements.md). The course follows one rule: **every claim about speed comes with a number measured on the machine**, and the page says how.

## Try it first

Save this as `sum10.asm` (it is in the [code folder](../code/sum10.asm)) and run it:

```text
tern run --bare sum10.asm
```

The machine tells you two numbers. Which two? What would you divide by what to get a feeling for the speed?

> **Notes.** The line is `The program has ended after 23 instructions and 46 cycles.` Students should propose "cycles per instruction". If `tern` is not on the path, `dotnet run --project src/TernarySim.Cli -- run --bare sum10.asm` does the same.

## The iron law

```text
time = instructions × (cycles per instruction) × (time of one cycle)
```

| Factor | Who sets it | Example of a change |
|---|---|---|
| instructions | the program, the compiler, the instruction set | a better algorithm; an instruction that does more |
| cycles per instruction (CPI) | the design of the processor and the memory | a pipeline; a cache |
| time of one cycle | the circuit and its clock | a faster adder; a better crystal |

A change in one factor often changes another. A faster clock may need a longer pipeline, which raises the CPI of the jumps. **A comparison is only fair when you say which factors you held still.**

> **Notes.** The three-way table is what a student should be able to write from memory. Exercise 1 uses it.

## The machine of the course

| | TERN-1 |
|---|---|
| Processor | T18: 18-trit words, nine registers, five stages, two caches |
| Clock | crystal 5 MHz: one cycle is 200 ns; the timing analysis says the circuit could do 189.1<!--=board.ns--> ns (5.29<!--=board.mhz--> MHz) |
| Memory | a bus shared by the processor and the chips; each access costs 1 + W cycles, W = wait states (2 on the board) |
| Chips | 27, from U1 (the processor) to U27 (a binary coprocessor) |
| Size | about 376,000 transistors |

You can run it three ways: the fast engine (computes one instruction at a time, with exact cycle counts from a timing model), the gate engine (every gate), and the transistor engine (every transistor). All of them count the same cycles.

> **Careful.** The last line of `tern run --bare` is 2 cycles **higher** with the gate engine than with the fast engine, for every program (48 against 46 for `sum10`). The counters agree; the place where the tool reads them does not. With the fast engine it reads when the final `HLT` has left Execute, and from there the processor sleeps. With the gates it reads when `HLT` has left Writeback, which is two stages and two cycles later. Use one engine for a comparison; the course uses the fast one unless it says otherwise.

> **Notes.** The numbers come from the runs of the lab. The documentation's own statement is in [engines](../../../simulator/engines.md).

## The first measurement

```text
$ tern run --bare sum10.asm --trace
    1000  1000          MOV A, 0
    1002  1002          MOV C, 10                C 0 to 10
    1004  again         ADD A, C                 A 0 to 10, S 0 to +
    1005  again+1       DJNZ C, again            C 10 to 9
    ...
    1007  again+3       HLT
The program has ended after 23 instructions and 46 cycles.
```

- Instructions: 23 (2 setup, 10 rounds of 2, and `HLT`).
- Cycles: 46. So **CPI = 46 / 23 = 2.0**.
- Time: 46 × 200 ns = **9.2 µs** at 5 MHz.

The program does 10 additions. Is that a lot? You cannot say from one program: **a benchmark is only useful next to another run.** The next lessons build the comparison.

> **Notes.** The `...` replaces the middle lines. Ask: where do the 23 come from? 2 + 10 × 2 + 1 = 23. And why is the CPI as high as 2.0? Two causes, both of later lessons: a taken jump costs an empty slot (lesson 7), and the first time through, every instruction is fetched from memory because the instruction cache is still empty (lesson 9). Ten rounds are too few to average that out.

## The ladder of speed-ups

```mermaid
flowchart LR
    A[No overlap<br/>5 cycles per instruction] --> B[Pipeline<br/>1 per cycle at best]
    B --> C[Forwarding<br/>fewer stalls]
    C --> D[Prediction<br/>fewer lost slots]
    D --> E[Caches<br/>faster memory]
```

*Figure 1: The steps of the course, weeks 4 to 9. Each step is a switch of the machine (the CFG register) that you can turn on and off, so each step can be measured.*

| CFG | Switch |
|---|---|
| 1 | PIPE: overlap the stages |
| 3 | FWD: forwarding |
| 9 | BP: branch prediction |
| 27 | ICACHE: instruction cache |
| 81 | DCACHE: data cache |

All five on is 1 + 3 + 9 + 27 + 81 = 121, which is what the machine starts with.

> **Notes.** The switches exist on the real board as five three-position switches ([processor](../../../hardware/processor.md), "CFG switches"). Lab 5 measures each step on one program.

## Amdahl's law in one line

If a part of the program that takes the fraction *p* of the time is made *s* times faster, the whole run is faster by

```text
speed-up = 1 / ((1 − p) + p / s)
```

Example: a program spends 40 % of its time in multiplication. A multiplier twice as fast (s = 2) gives 1 / (0.6 + 0.2) = 1.25: only 25 % faster. **Make the common case fast.**

On this machine MUL takes 20 cycles in Execute, everything else about 1. A program with 10 % MULs spends 2.0 of its 3.13 cycles per instruction in them (exercise 5 of Part 6, chapter 7).

> **Notes.** Do the example on the board. The point: the part that is not improved decides the limit.

## How to report a result

1. Name the **program** and give the instruction count.
2. Name the **setting** (which CFG, which wait states, which engine).
3. Give **cycles** and the derived **CPI**.
4. Say how often you ran it and whether the number changed. (On this machine a bare run is **exactly repeatable**: the same program gives the same cycles each time. That is a property of the simulator, not of real chips.)

A result without the setting is a number without a meaning.

> **Notes.** Every lab sheet ends with a table in this form. The grade of a lab is for the setting being stated, not for the number being fast.

## Summary

- time = instructions × CPI × cycle time. Say which factor you changed.
- The course machine is the TERN-1: 5 MHz, a bus with wait states, a five-stage processor with five switches.
- `tern run --bare` gives instructions and cycles; CPI and time follow.
- The first program: 23 instructions, 46 cycles, CPI 2.0, 9.2 µs.
- Amdahl: the part you do not improve limits the gain.

> **Notes.** Hand out Lab 1. Next week: the instruction set.

## Exercises

1. A program runs 2,000,000 instructions at CPI 1.5 on a 5 MHz clock. How long does it take?
2. A change makes the clock 20 % faster but raises the CPI from 1.2 to 1.5. Is it a gain?
3. What is the CPI of `sum10`, and what are two reasons that it is not 1?
4. 60 % of a program's time is spent waiting for memory. A cache removes 90 % of that waiting. What is the speed-up?
5. (Harder) The gate engine says 48 cycles for `sum10` and the fast engine 46. Which one do you report, and what do you write next to it?
6. (Harder) You measure two designs: A runs a program in 6,000 cycles at 5.4 MHz and B in 5,000 cycles at 4.8 MHz. Which is faster?

## Answers

1. 2,000,000 × 1.5 × 200 ns = 0.6 s.
2. Time scales as CPI × cycle time. Before: 1.2 × T. After: 1.5 × T / 1.2 = 1.25 × T. The new design is slower by about 4 %: 1.25 against 1.2.
3. 46 / 23 = 2.0. A taken jump costs an empty slot (lesson 7), and the first time through every instruction comes from memory because the instruction cache is empty (lesson 9). Ten rounds are too few to average this out.
4. Time left = 0.4 + 0.6 × (1 − 0.9) = 0.46. Speed-up = 1 / 0.46 = 2.17.
5. Report one engine, name it, and say that the other differs by 2 cycles: the gate engine counts the final `HLT` through Memory and Writeback, the fast engine stops when it has left Execute. For a comparison between two programs the same engine is used for both.
6. A: 6,000 / 5.4 MHz = 1.11 ms. B: 5,000 / 4.8 MHz = 1.04 ms. B is faster, although its clock is slower.
