# Making programs fast

**Level:** School, College and Advanced.
**Time:** 8 weeks, one lesson of 90 minutes and one lab of 90 to 120 minutes each week

A program gives the right answer. It is too slow. What now? This course is about that question. You learn to measure first, then to look for a better way, then to change the form of the data, and only much later to write assembly or to think about a chip. Every number comes from the TERN-1, a small ternary computer that counts its own clock cycles, so you can check each one.

One job runs through all eight weeks: the CRC-32 checksum of 2,000 bytes. You will see it on six levels, from the way a textbook explains it to a special chip. Between the first and the last there is a factor of 246.

> **For teachers.** Everything you need is in this folder. The answer keys are in a file that opens only with a password: [how teachers get it](../README.md#how-a-teacher-gets-the-keys). The programs of the course are in [code](code/); you can run them with the `tern` tool or inside TernDOS.

## For whom

- people who can program a little, in any language, and want to know why programs are slow
- students of computer science who have heard of caches and pipelines and have not yet measured one
- programmers who want to know when assembly or hardware is worth the trouble

## Prerequisites

The course gets harder as it goes. Each lesson says where a beginner may stop.

| Weeks | What you need |
|---|---|
| 1 to 3 | some programming in any language: loops, arrays, functions. The programs are in C and are explained |
| 4 to 6 | you can read a few lines of assembly. What you need is explained when it comes up |
| 7 and 8 | you are ready for hand-written assembly and a look at gates |

You also need a computer. For the command line you need the .NET SDK to build `tern` ([the guide](../../guide/start.md)).

## What you will be able to do (tested by the quizzes, the exam and the project)

1. measure the cycles of a piece of code, and say how far you can trust the number
2. use Amdahl's law to say what a change can gain before you make it
3. choose a better algorithm before you tune a worse one
4. choose the form of the data so that the common steps are cheap, and say when a table pays
5. say what a compiler does for you and what it does not
6. find the cost of the way: calls, system calls, buffers, batches
7. say what a cache does for a loop, and when it does nothing
8. decide when assembly is worth it
9. decide when hardware is worth it, and count its price
10. write down a guess before a measurement, and report the ideas that did not help

## Calendar

| Week | Topic | Slides | Lab |
|---|---|---|---|
| 1 | Measure first | [1](slides/01-measure-first.md) | [1](labs/01-measure-first.md) |
| 2 | The way to do it first | [2](slides/02-the-way-to-do-it.md) | [2](labs/02-the-way-to-do-it.md), quiz 1 |
| 3 | The form of the data | [3](slides/03-the-form-of-the-data.md) | [3](labs/03-the-form-of-the-data.md) |
| 4 | What the compiler does for you | [4](slides/04-what-the-compiler-does.md) | [4](labs/04-what-the-compiler-does.md) |
| 5 | The way costs more than the work | [5](slides/05-the-way-costs-more.md) | [5](labs/05-the-way-costs-more.md), quiz 2, project starts |
| 6 | Memory and caches | [6](slides/06-memory-and-caches.md) | [6](labs/06-memory-and-caches.md) |
| 7 | Down to assembly, and when | [7](slides/07-down-to-assembly.md) | [7](labs/07-down-to-assembly.md), quiz 3 |
| 8 | Down to the gates, and when not | [8](slides/08-down-to-the-gates.md) | [8](labs/08-down-to-the-gates.md), project due |

An extra lab, [more pages](labs/09-more-pages.md), fits after week 6: what the page guard costs, and what one with 81 entries brings.

The [week plan](week-plan.md) says what to read and do. The quizzes are [1](quizzes/quiz-1.md), [2](quizzes/quiz-2.md) and [3](quizzes/quiz-3.md). The [final exam](exams/final-exam.md) is in the week after week 8. The [project](project/project.md) has its own [rubric](project/rubric.md).

## Grading (a proposal, change it as you like)

| Part | Share |
|---|---|
| three quizzes | 15 % |
| labs (done or not done) | 20 % |
| project | 30 % |
| final exam | 35 % |

## The programs

| File | Used in weeks | What it is |
|---|---|---|
| [measure.h](code/measure.h) | all | `MEASURE` and `report`: how many cycles does a statement take? |
| [crc.c](code/crc.c), [crcfast.asm](code/crcfast.asm) | 1, 3, 7, 8 | one checksum on six levels |
| [loops.c](code/loops.c) | 1, 4 | one sum written in six ways |
| [algorithm.c](code/algorithm.c) | 2 | finding words in three ways |
| [arithmetic.c](code/arithmetic.c) | 4 | what each operator costs |
| [calls.c](code/calls.c) | 5, 8 | system calls, buffers, and a chip that is slower than the program |
| [memory.c](code/memory.c) | 6 | rows, columns and one row |
| [pages.c](code/pages.c) | extra lab | many pages in two orders |

## What to install

For the command line, `tern` (built as the book says) and a folder for the course programs. Copy the folder `code/` of this course into it and give it to the machine with `--share folder`: inside, it is drive `H:`. The programs run under TernDOS, because they use its kernel; `tern run --bare` is not enough for them.

| Where | How to compile | Notes |
|---|---|---|
| on your computer | `tern cc X.c [more.asm] -o X.EXE` | the ordinary level |
| on your computer | `tern cc -O0 X.c -o X.EXE` | no optimisation, line by line |
| on your computer | `tern cc -O2 X.c -o X.EXE` | more optimisation |
| inside TernDOS | `CC X.C [MORE.ASM]` | a smaller compiler with fewer optimisations; it has no `-O2` |

All numbers in this course are for a clock of 5 MHz, two wait states and large caches. Your numbers can differ by a little, and after a change to the compiler or the system by more. The way to think about them stays the same.

## What this course does not teach

- **Parallel programs.** One processor, one program.
- **The tools of a PC.** Profilers and benchmark libraries on other systems look different. The habits are the same.
- **Theory of algorithms.** Week 2 uses three ways to search; a course on algorithms has many more.
- **Every trick of the T18.** The page [Optimising by hand](../../toolchain/optimising-by-hand.md) has the rest.

## Tried and not tried

- **Tried:** every program on all three levels (`tern cc`, `tern cc -O2`, `CC`), and the changes that the labs ask for, with `tern cc`. The answer keys have the numbers.
- **Not tried:** the course with a class. The times for lessons and labs are estimates.
- **Measured once, in this project:** the true stories (`printf`, `atoi`, `WC`, the ideas that were not built). You cannot run the old versions any more.

## Binary and ternary, side by side

Almost everything here is true on any computer. Some details are not.

| Idea | Same as on a binary machine | Different on the TERN-1 |
|---|---|---|
| measure, Amdahl, better algorithm | all of it | nothing |
| tables, buffers, batches | all of it | nothing |
| cheap multiplication | a shift is cheap | the cheap numbers are powers of 3, not of 2 |
| caches | same idea | a line holds three trytes, so neighbours help much less than on a PC |
| bit operations | same idea | a bit can live in a trit, and then shift and exclusive or are cheap |

## Licence

The programs are MIT, the texts CC BY-SA 4.0. Use and change them for your teaching, and keep the name of the licence.
