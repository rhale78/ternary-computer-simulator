# Stage 3: Understand

**Level:** School (14 to 18); some boxes are College.
**Time:** 20 units, about 60 to 70 minutes each, plus a worksheet; 36 weeks.
**You need:** [Stage 2](../build/README.md) or its equivalent: gates, an adder, programs in BASIC and one in assembly, the board. The machine, started by a grown-up (see [the README of the course](../README.md#safety)).
**You will have:** a student who understands the whole computer from the trit to the system, can program it in assembly, C and Tercet, has done a project, and can answer "is ternary better?" with reasons.

This is the third of three stages of [the homeschool course](../README.md). It asks more than the others: it asks "why?" and "what does it cost?". It is meant to be read by the parent with the student, and the questions in the pages are for talking.

## The units

| # | Unit | Where | Worksheet |
|---|---|---|---|
| 1 | [Why three? An honest comparison](01-why-three.md) | paper, `CALC` | [1](01-why-three-worksheet.md) |
| 2 | [Balanced arithmetic, and why it works](02-balanced-arithmetic.md) | `CALC` | [2](02-balanced-arithmetic-worksheet.md) |
| 3 | [Three-valued logic](03-three-valued-logic.md) | `CALC`, Tercet | [3](03-three-valued-logic-worksheet.md) |
| 4 | [Review 1](04-review-1.md), [test 1](04-review-1-test.md) | | |
| 5 | [From gates to an adder](05-from-gates-to-adder.md) | `ADDER`, the Lab | [5](05-from-gates-to-adder-worksheet.md) |
| 6 | [Memory, the clock and the registers](06-memory-clock-and-alu.md) | the Lab | [6](06-memory-clock-and-alu-worksheet.md) |
| 7 | [The pipeline](07-the-pipeline.md) | `SPEED` | [7](07-the-pipeline-worksheet.md) |
| 8 | [Review 2](08-review-2.md), [test 2](08-review-2-test.md) | | |
| 9 | [Assembly 1: the first programs](09-assembly-first-programs.md) | `ASM` | [9](09-assembly-first-programs-worksheet.md) |
| 10 | [Assembly 2: loops, memory and BR3](10-assembly-loops-and-memory.md) | `ASM` | [10](10-assembly-loops-and-memory-worksheet.md) |
| 11 | [Tern C](11-tern-c.md) | `CC` | [11](11-tern-c-worksheet.md) |
| 12 | [Review 3](12-review-3.md), [test 3](12-review-3-test.md) | | |
| 13 | [Tercet](13-tercet.md) | `TCT` | [13](13-tercet-worksheet.md) |
| 14 | [Processes, sharing and locks](14-processes-and-locks.md) | `PS`, `LOCKS` | [14](14-processes-and-locks-worksheet.md) |
| 15 | [Protection](15-protection.md) | `OUTSIDE`, `OVERRUN` | [15](15-protection-worksheet.md) |
| 16 | [Review 4](16-review-4.md), [test 4](16-review-4-test.md), choose the project | | |
| 17 | [The disk](17-the-disk.md) | `CHKDSK` | [17](17-the-disk-worksheet.md) |
| 18 | [Compilers](18-compilers.md) | `CC -S` | [18](18-compilers-worksheet.md) |
| 19 | [Project work](19-project-work.md) | everything | |
| 20 | [Final review and the honest answer](20-review-5-and-final.md), [final test](20-final-test.md) | | |

At the end: [the rubric](project-rubric.md), [the diploma](diploma.md) and [the week plan](week-plan.md).

## What the student will be able to do

- Compute the cost of a number system, and say what the model leaves out.
- Calculate in balanced ternary, and explain why each number has one writing.
- Use three-valued logic, and say which laws of logic are lost.
- Derive adders from gates, and name the stages of the pipeline.
- Write programs in assembly, in Tern C and in Tercet, and read what the compiler made of a line.
- Explain a lost count in two processes, and what the memory guard checks and does not check.
- Say how a disk is divided into sectors, and why a chip moves the data.
- Give an honest answer to "is ternary better?".

## Honest notes

- All programs and all output in these pages come from runs of the machine; the output was pasted, not typed. `LOCKS` gives different numbers in each run.
- The pipeline table of unit 7 was measured by the program `SPEED`; we do not explain the numbers further than the pages say.
- The claim that three is the best whole base is a result of a simple model, and the pages say so. Whether real ternary hardware could compete is open; the book says what would have to be measured ([Open problems](../../../book/6-deep/13-open-problems.md)).
- The disk and the compiler are described only as far as the runs show them. The book has the details.
