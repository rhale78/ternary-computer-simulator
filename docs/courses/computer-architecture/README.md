# Computer architecture, with a ternary machine you can measure

**Level:** College, second or third year.
**Time:** 14 weeks, one lecture of 90 minutes and one lab of 60 to 90 minutes in each
**You need:** a computer with the .NET SDK and the files of this repository (see [What to install](#what-to-install)), and about 4 hours a week outside class.
**You will have:** a working knowledge of what a processor does and why it is fast or slow: the instruction set, the pipeline, hazards, prediction, caches, the bus and DMA, interrupts, virtual memory, floating point and the measurement of all of it, with real cycle counts from a simulated machine.

This course teaches what a first computer architecture course teaches, on a machine small enough to read completely: the **TERN-1** with its **T18** processor (balanced ternary: the digits are −1, 0 and +1). Its processor has the textbook five stages, forwarding, a branch predictor, two caches, a bus, interrupts and a page guard. Every claim about speed in the course comes with a number that you can reproduce with one command.

The course is honest about what ternary changes and what it does not. The **ideas** of architecture are those of every processor. Where the base makes something neater (the sign of an exact result, rounding by cutting digits, one trit for read, write or none) the course says so, and where it makes something worse (a half is not exact, the three-way branch was slower in our test, adders are larger) it says that too.

## For whom

| You are | This course |
|---|---|
| a student in a computer architecture or computer organisation course | fits as the course, or as the lab part next to a textbook |
| a student who has had the [digital logic course](../digital-logic/README.md) of this series | weeks 4 and 5 build on its adder, ALU and register lessons |
| a student who knows a binary processor already | skim weeks 1 to 3 and spend the time on 5 to 9 and the project |
| a teacher | all slides have notes for the speaker; keys are separate (see [For teachers](#for-teachers)) |

## What you should know

- Some programming (C or similar) and an idea of what a loop, a function and an array are. Assembly is taught from the start; no earlier experience is assumed.
- Digital logic at the level of gates, adders and registers. The [digital logic course](../digital-logic/README.md) of this series is a good preparation but not required: the lessons say what they use.
- You do **not** need to know ternary or this machine. Lessons 1 and 2 start from zero; the numbers you meet are written in decimal.

## What you will be able to do

Each aim can be tested; the tests are in the quizzes and exams.

| After week | You can |
|---|---|
| 2 | apply the iron law (time = instructions × CPI × cycle time), compute a speed-up with Amdahl's law, and decode the first tryte of a TERN-1 instruction |
| 4 | read the compiler's output for a loop, say which stage and which part of the control a given instruction uses, and compare a one-at-a-time design with a pipeline by cycles per instruction |
| 6 | explain why a pipeline is limited by its slowest stage, measure the worth of each switch, and find and remove a load-use stall by reordering |
| 9 | predict the cost of a loop with jumps, say what a predictor does and does not help, and tell a conflict miss from a capacity miss in a cache |
| 11 | compute the cost of a transfer by the processor and by DMA, say which port a register is, and write and run a trap handler |
| 13 | trap a program in the ordinary mode with the page guard, count the traps of a paging pattern, and time a piece of code with the cycle counter and with the counter chip |
| 14 | state what the guard promises and where it does not, and compare the T18 with the processors of a textbook |
| the project | answer one question about the machine with a prediction, a measurement and an honest explanation |

## Calendar

The full plan with reading and links is in the [week plan](week-plan.md).

| Week | Topic | Lab | Quiz |
|---|---|---|---|
| 1 | Measuring a computer | [1](labs/01-first-measurements.md) | |
| 2 | The instruction set | [2](labs/02-encode-and-decode.md) | 1 |
| 3 | Memory, control flow and compiled code | [3](labs/03-flow-and-compiled-code.md) | |
| 4 | Datapath and control | [4](labs/04-one-at-a-time.md) | 2 |
| 5 | The pipeline, switch by switch | [5](labs/05-switch-by-switch.md) | |
| 6 | Hazards and forwarding | [6](labs/06-hazards.md) | 3 |
| 7 | Control hazards and branch prediction | [7](labs/07-branch-prediction.md) | |
| 8 | Review, a method; midterm | [8](labs/08-performance-detective.md) | |
| 9 | Caches | [9](labs/09-caches.md) | 4 |
| 10 | The bus, ports and DMA | [10](labs/10-bus-and-dma.md) | |
| 11 | Interrupts, traps and I/O | [11](labs/11-interrupts.md) | 5 |
| 12 | Protection and virtual memory | [12](labs/12-the-page-guard.md) | |
| 13 | Floating point and counters | [13](labs/13-floats-and-counters.md) | 6 |
| 14 | Security, real processors, review | [14](labs/14-attempts-and-leaks.md) | |
| after 10 | Extra: binary and ternary side by side | [extra](labs/15-two-worlds.md) | |
| after 12 | Extra: a page guard with 81 entries | [extra](labs/16-81-pages.md) | |

## Grading

A proposal. Change it to fit your institute.

| Part | Share | What |
|---|---|---|
| Labs | 20 % | fourteen worksheets, each marked pass or fail |
| Quizzes | 10 % | six quizzes in weeks 2, 4, 6, 9, 11 and 13; the best five count |
| Midterm | 20 % | [exam](exams/midterm.md), week 8, 50 points |
| Project | 20 % | [project](project/project.md) with its [rubric](project/rubric.md), 18 points |
| Final | 30 % | [exam](exams/final.md), after week 14, 100 points |

The quizzes are written as short **exams** in the book system, with points at each question, so that they print like an exam and their answers stay in the teachers' folder. Students do not see the keys of the quizzes, the midterm, the final, the labs and the project rubric samples.

## What to install

Do this once, before week 1. The **digital logic course** has the same list; if you did it, you are ready.

| Needs | Version | Where |
|---|---|---|
| .NET SDK | 11.0 | <https://dotnet.microsoft.com/download> |
| Node.js | 24 (22.12 or newer works, too) | <https://nodejs.org> |
| the files | | the [main page](../../../README.md) says how to get them and how to start the simulator |

Then, in a terminal in the folder of the repository, try the machine's own tool. If your copy has no `tern` on the path, `dotnet run --project src/TernarySim.Cli -- <command>` does the same (the labs write `tern`):

```text
tern run --bare docs/courses/computer-architecture/code/sum10.asm
```

The last lines of the output must read `The program has ended after 23 instructions and 46 cycles.` If they do, the machine and the course agree. Every lab says which file to run.

> **For teachers.** `tern run --bare` needs no browser and no internet. Two labs (13 and the lesson 13 demonstration) start the whole system with `tern run --type "FLOATS /T"`; it builds the system in memory and takes about half a minute. The browser page is not needed for any lab of this course.

## A note on engines

`tern run --bare` has three engines: `fast` (the default, exact timing from a model), `gates` and `transistors`. All three count the same cycles while a program runs. Only the last line differs: the gate and transistor engines print **2 cycles more** than the fast engine for every bare program. The reason is where the count is read. The fast engine reads it when the final `HLT` has left Execute; the other two when it has left Writeback, two stages later ([engines](../../simulator/engines.md)). The course uses the fast engine for every number and says so; if students use another engine, all end counts are higher by 2.

## How it fits common curricula

| If your curriculum has | This course covers |
|---|---|
| Computer organisation and architecture (ACM/IEEE computer engineering, second or third year) | performance, instruction sets, datapath, pipelining and hazards, caches, I/O and DMA, interrupts, virtual memory and protection |
| Operating systems (first part) | interrupts, traps, modes and the page table, in weeks 11 and 12 |
| A course with a performance-measurement project | the project and weeks 5 to 9 |
| Digital logic as a prerequisite | the [digital logic course](../digital-logic/README.md) of this series |

[Teaching with TernarySim](../../guide/teaching.md) says which lessons of the simulator fit which course. This course uses the command-line tool and the code folder, not the lessons of the page.

## For teachers

- **Slides.** Each lesson is a deck of 8 to 12 slides with notes for the speaker. In the book system the notes are shown under the slides; the button "Show the slides" shows them full screen and `N` shows the notes.
- **Keys.** The hidden answers of the ordinary exercises are in the slides. The keys of the quizzes, the midterm, the final, the labs and the project rubric samples are not in the public book. See [the page of all courses](../README.md) for how to get them.
- **Tried and not tried.** Every program in the code folder was assembled and run with `tern run --bare` (fast engine, 2 wait states) and every number in the slides and labs comes from such a run, from the `FLOATS /T` run of the system, or from the pages of the book that the slide names. What was **not** tried: the gate and transistor engines on the longer programs (we compared the cycle counts of a handful: always 2 more on the gate engine); any program in front of a class; the page of the simulator in a browser (no lab needs it). Results that surprise at first are marked **Careful** in the slides, each with its reason from the timing model of the simulator (`src/TernarySim.Machine/Engine/TimingModel.cs`): the cost of a store right behind a load (lesson 6), the alternating jump with the predictor (lesson 7), the gap of 727 trytes in the cache test (lesson 9) and the share of the processor while the block mover works (lesson 10).
- **Local changes.** All texts are CC BY-SA 4.0 and the code is MIT; change anything.

## Reading

The course links to the book instead of repeating it. The chapters used most: [Part 4, the machine](../../book/4-machine/06-the-t18-step-by-step.md), [Part 6, the deep dive](../../book/6-deep/README.md) and the pages of [the hardware](../../hardware/README.md) (the instruction set, the processor, the block mover, virtual memory, timing). The week plan names the chapter for each week. A standard textbook on computer architecture is a good companion; none is required, and nothing here is copied from one.
