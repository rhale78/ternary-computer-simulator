# Week plan: digital logic

**Kind:** Week plan
**Level:** College.
**Time:** 14 weeks, one lecture of 90 minutes and one lab of 60 to 90 minutes in each

Slides are in [slides](slides/), lab sheets in [labs](labs/). "Read" names the chapters of the book to read before the lecture; they are not repeated in the slides.

| Week | Topic | Read | Do |
|---|---|---|---|
| 1 | Signals, levels, noise margin, transistors as switches | [Part 4, chapter 1](../../book/4-machine/01-electricity-and-three-levels.md), [Part 6, chapter 11](../../book/6-deep/11-noise-margins.md) | [Lesson 1](slides/01-signals-and-levels.md), [Lab 1](labs/01-three-levels-in-the-lab.md) |
| 2 | Numbers and codes: binary, two's complement, balanced ternary | [Part 1, chapter 3](../../book/1-counting/03-arithmetic-by-hand.md), [Part 6, chapter 2](../../book/6-deep/02-balanced-ternary-proofs.md) | [Lesson 2](slides/02-numbers-and-codes.md), [Lab 2](labs/02-numbers-on-the-machine.md), [Quiz 1](quizzes/quiz-1.md) |
| 3 | Boolean algebra, truth tables, NAND | [Part 4, chapter 2](../../book/4-machine/02-gates.md) | [Lesson 3](slides/03-boolean-algebra.md), [Lab 3](labs/03-xor-from-nand.md) |
| 4 | Three-valued logic: STI, MIN, MAX, laws that fail | [Part 4, chapter 2](../../book/4-machine/02-gates.md), [Part 6, chapter 3](../../book/6-deep/03-three-valued-logics.md) | [Lesson 4](slides/04-three-valued-logic.md), [Lab 4](labs/04-three-valued-lab.md), [Quiz 2](quizzes/quiz-2.md) |
| 5 | Simplifying: Karnaugh maps, don't-cares, selectors | [gate library](../../hardware/gates.md) | [Lesson 5](slides/05-simplifying-logic.md), [Lab 5](labs/05-small-circuits.md) |
| 6 | Gates from transistors: NAND2 and MIN inside | [Part 4, chapter 3](../../book/4-machine/03-how-every-gate-conducts.md) | [Lesson 6](slides/06-gates-from-transistors.md), [Lab 6](labs/06-look-inside.md), [Quiz 3](quizzes/quiz-3.md) |
| 7 | Decoders, selectors, comparators, half adders | [Part 4, chapter 4](../../book/4-machine/04-adders-memory-clock.md) | [Lesson 7](slides/07-decoders-selectors-adders.md), [Lab 7](labs/07-small-blocks.md) |
| 8 | Review and the design routine; **midterm exam** | | [Lesson 8](slides/08-review-and-design-routine.md), [Lab 8](labs/08-find-the-fault.md), [Midterm](exams/midterm.md); the project is announced |
| 9 | Adders, subtraction, the arithmetic unit, carry-select | [Part 4, chapter 5](../../book/4-machine/05-registers-and-alu.md) | [Lesson 9](slides/09-adders-and-the-alu.md), [Lab 9](labs/09-adders-in-the-lab.md), [Quiz 4](quizzes/quiz-4.md) |
| 10 | Latches and flip-flops, the four-phase clock | [transistors](../../hardware/transistors.md), [clock](../../hardware/clock.md) | [Lesson 10](slides/10-latches-and-flip-flops.md), [Lab 10](labs/10-latches-in-the-lab.md) |
| 11 | Registers, counters, shift registers | [Part 4, chapter 5](../../book/4-machine/05-registers-and-alu.md) | [Lesson 11](slides/11-registers-counters-shifters.md), [Lab 11](labs/11-registers-and-counters.md), [Quiz 5](quizzes/quiz-5.md) |
| 12 | State machines | [Part 4, chapter 6](../../book/4-machine/06-the-t18-step-by-step.md) | [Lesson 12](slides/12-state-machines.md), [Lab 12](labs/12-traffic-light.md) |
| 13 | Timing: critical path, setup, hold, fan-out | [Timing](../../hardware/timing.md) | [Lesson 13](slides/13-timing.md), [Lab 13](labs/13-critical-path.md), [Quiz 6](quizzes/quiz-6.md) |
| 14 | Describing circuits in C#, Verilog export, review; project demo | [Describing circuits](../../hardware/describing-circuits.md), [The processor as Verilog](../../hardware/verilog.md) | [Lesson 14](slides/14-describing-circuits-and-review.md), [Lab 14](labs/14-from-c-sharp-to-verilog.md), [Project](project/project.md), [Final exam](exams/final.md) |
