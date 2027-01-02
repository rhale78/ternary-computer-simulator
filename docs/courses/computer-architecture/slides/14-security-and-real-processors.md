# Lesson 14: what the guard promises, and how the T18 compares

**Kind:** Slides
**Level:** College, Advanced for the last part.
**Time:** 90 minutes

The last lesson has two jobs. First, state exactly what the page guard keeps out, and find the one hole that was measured. Second, put the T18 next to real processors: what is the same, what is smaller, what is missing. Then the project is due and the final exam follows.

> **Notes.** Reading: [Part 6, chapter 9](../../../book/6-deep/09-memory-guard-security.md) (the whole argument; this lesson follows it) and [virtual memory](../../../hardware/virtual-memory.md). Lab: [Lab 14](../labs/14-attempts-and-leaks.md). The final exam is [exams/final.md](../exams/final.md).

## Try it first

`attempts.asm` runs one instruction in the ordinary mode against a guard that grants only page 40, read only. Run it with the line `LD B, [29889]`, then with `OUT 9, A`, then with `ST [29000], A`. What does E show each time?

> **Notes.** E = CAUSE read by the handler: 29,885, −3 and 29,155. The next slide has the table.

## The claim

An **ordinary** program (mode +, GUARD on) cannot:

1. change the mode, the CFG switches, the interrupt vector or the guard;
2. use a port;
3. read or write a tryte except in a **granted** page, with the right needed.

| Attempt (mode +) | Result: CAUSE read by the handler |
|---|---|
| `LD B, [29889]` (page 41, no entry) | 29,885 = 729 × 41 − 4: vector −4, page 41 |
| `LD B, [29000]` (page 40, read only) | no trap |
| `ST [29000], A` (page 40, read only) | 29,155 = 729 × 40 − 5: vector −5 |
| `OUT 9, A` | −3: forbidden |
| `MTS CFG, A` | −3: forbidden |
| `INT 3` | 3: the way into the kernel |
| `MOV SP, 5` | no trap: ordinary registers are the program's |

(Measured with `attempts.asm`; the "no trap" rows end with the `HLT` of the program, which itself traps with −3.)

> **Notes.** The proof of parts 1 and 2 is that every instruction that could change them is on the list of privileged instructions, and mode + turns each into trap −3. The tests are `GuardTests` in the repository (named in the book chapter).

## Why part 3 holds

A load or store is checked in the Memory stage. A younger instruction cannot get past a refused one (the refusal empties Execute), a refused access never reaches a cache or the bus, and **the pipeline has no speculative loads**: a load acts in Memory, two stages after the jump that would make it a wrong-path load is settled.

The last point is an argument from the structure, not a test. Many real processors do run loads speculatively; a design with a deeper pipeline would have to check this again.

> **Careful.** "No speculative loads" is true of this five-stage pipeline because of how it is built. Do not carry it over to other processors.

## What the guard does not promise

| Not promised | Why it matters |
|---|---|
| **A word at the last tryte of a page touches one tryte of the next page** | measured: next slide |
| **Instruction fetches are not checked** | an ordinary program can jump anywhere; it cannot *read* the code, but there is no "no execute" right |
| **Mode 0 is trusted** | it may use `IN` and `OUT`, and a port can start the block mover, which writes any memory and bypasses the guard |
| **The guard is off after a reset** | until the kernel turns it on, nothing is checked |
| **Caches are shared state** | whether the kernel empties them at a context switch is not stated in the pages we read; if not, the fill pattern is a timing channel. Not tested |
| **The kernel is the policy** | the hardware enforces entries; whether an entry is right is the kernel's page table |

> **Notes.** Every row is in the book chapter. The point of the exercise: a security claim is only as good as its list of exceptions.

## The hole that was

`docs/book/6-deep/examples/guard-overhang.asm` grants only page 40, enters mode +, and loads and stores a **word** whose first tryte is the last tryte of page 40. Page 41 holds a marker (777) in its first tryte.

| | Until 2026-12-31 | Now |
|---|---|---|
| C, the loaded word | 15,293,691 = 777 × 3⁹: the marker arrived | 0: nothing was loaded |
| D, read from CAUSE | 29,885, but only for a later load of one tryte | 29,885 = 729 × 41 − 4, for the word itself |
| E, the marker afterwards | 1: overwritten | 777: untouched |

The guard took a word for part of the page of its first tryte. Now it is asked for both pages, one after the other, before the word goes out. A word on the border costs two cycles more; all others cost nothing.

**Other repairs** that were possible: something worthless in the first tryte of every block, as TernDOS does with the block label; a gap page above each block; no words at the last address of a page. Each of them needs a kernel or a compiler that knows the rule.

> **Notes.** Under TernDOS the hole was harmless: the first tryte of a page that belongs to someone else is the first tryte of a label that says how big the block is and whose it is. The story is worth telling as it was: the claim was written down, somebody looked for exceptions, wrote ten lines to show one, and the machine was changed.

## The T18 next to real processors

| | T18 | A modern high-end processor (general remarks) |
|---|---|---|
| Pipeline | 5 stages, in order | many stages; often executes instructions out of order |
| Prediction | 27 one-trit counters | large tables with history |
| Caches | 2 × 729 trytes, direct mapped, one level | several levels, set associative |
| Translation | 27 entries, filled by software | tables walked by hardware |
| Floating point | software, or a separate chip | in the processor |
| Counters | cycle counter, a counter chip | many event counters |
| Protection | 3 modes, one guard | rings, many more features |

The **ideas** are the same: pipeline, hazards, forwarding, prediction, caches, a bus, traps, a page table, modes. What the T18 lacks is mostly **size and cleverness**, not a different principle. The textbook five-stage processor of many courses (Fetch, Decode, Execute, Memory, Writeback) is this one.

> **Careful.** The right-hand column is a general remark from standard architecture teaching; we have not checked it against a manual in this course and we give no numbers for it. A student who wants a figure must find it in a manual.

> **Notes.** What ternary gave and cost, one slide for the course: sign of the exact result, `BR3`, rounding by cutting, one trit for a right (gains); 20-cycle multiply and 3-trit costs in transistors, halves not exact, `BR3` slower than two jumps in our test (costs).

## Ternary: the bill of the course

| | What | Where in the course |
|---|---|---|
| Gain | the three-way compare and `BR3` as one instruction | lesson 3 |
| Gain | rounding is cutting trits | lesson 13 |
| Gain | one trit for read / write / none | lesson 12 |
| Cost | a full adder of 128 transistors against 42 | digital logic, lesson 9 |
| Cost | a half is not exact (3.5 rounds to 3) | lesson 13 |
| Cost | `BR3` was **slower** than two conditional jumps in our test: 9,038 against 8,546 cycles (`three-way-br3.asm`, `three-way-jumps.asm`). It is never guessed and loses 2 slots each time it jumps; a jump that is guessed right loses 1 | lab 7, part B; lesson 7, answer 6 |

**Honest summary:** the ideas of computer architecture do not change with the base. A few things get neater, a few get more expensive.

> **Notes.** The `BR3` result is from the test program of lab 7, part B (a distribution with long runs of one outcome); it does not show that `BR3` is bad in general.

## Summary

- The guard promises: no mode change, no ports, no loads or stores outside granted pages, except unchecked fetches and trusted mode.
- A word at the last tryte of page 40 needs page 41 as well. That was not always so, and a small program showed it.
- The five-stage T18 has no speculative loads; other processors do.
- The principles of architecture are those of every processor.
- Project due; the final exam covers weeks 1 to 14.

> **Notes.** Collect the project. Review with the list of the lessons' summaries.

## Exercises

1. Which part of the claim does `OUT 9, A` test, and which trap?
2. A program is granted pages 40 and 42. A word load at the last tryte of page 40: does it trap? And at the last tryte of 41?
3. Why is it not a problem for the guard that instruction fetches are not checked, as long as loads and stores are?
4. Name three instructions that mode 0 may use and mode + may not.
5. (Harder) A kernel gives page 41 to program P and page 40 to program Q. On the machine as it was until 2026-12-31, what could Q learn about P with a word at the end of page 40, and what could it change?
6. (Harder) Pick two entries of the table "T18 next to real processors" and say which measurement of the course supports the left column.

## Answers

1. Part 2 (no ports): trap −3.
2. At the last tryte of 40: yes, trap −4, and CAUSE names page 41. At the last tryte of 41: trap −4 as well, and CAUSE names page 41 again, because the first of the two pages is asked for first.
3. Code that is run in mode + still makes its loads and stores through the guard; it cannot read the bytes of someone else's code, only execute them, and it cannot use privileged instructions.
4. Any three of `IN`, `OUT`, `MTS`, `HLT`, `EI`, `DI`, `RETI`. In mode + each traps with −3.
5. Q could read and write exactly one tryte of P: the first tryte of page 41 (the label under TernDOS, which the kernel does not read from memory).
6. For example: pipeline (lesson 4: 6.8, 4.3, 2.1 cycles per instruction) and prediction (lesson 7: alternating jumps get nothing from 27 one-trit counters).
