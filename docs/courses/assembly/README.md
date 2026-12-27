# Assembly language on the TERN-1

**Level:** College.
**Time:** 8 weeks, one lesson of 90 minutes and one lab of 90 minutes each week

A first course in assembly language, for students who can already program in some language. You start with one instruction and end with a program that owns the whole machine. The machine is the TERN-1, a simulated balanced ternary computer, and every number in the slides was printed by it.

> **For teachers.** Everything you need is in this folder. The answer keys are in a file that opens only with a password: [how teachers get it](../README.md#how-a-teacher-gets-the-keys). The programs of the course are in [code](code/); you can run them without the web page, with the `tern` tool.

## For whom

- computer science and engineering students in a course on computer organisation, assembly language or systems programming
- self-taught programmers who want to see what a processor really does

## Prerequisites

- one programming language: variables, loops, functions
- binary numbers are known; balanced ternary is taught in the first lesson as you need it ([Part 1 of the book](../../book/1-counting/README.md) is the long version)
- a computer with a web browser; for the command-line parts also the .NET SDK (to build `tern`); see [the guide](../../guide/start.md)

## What you will be able to do (tested by the quizzes, the exam and the project)

1. write, run and trace a program in the assembly language of the T18
2. use flags, compares and jumps to make decisions and loops, including the three-way `BR3`
3. address memory in all its forms; walk through tables; handle text
4. use the stack for calls and recursion, and follow the calling convention, also to call code that a compiler made
5. measure the cost of instructions with the cycle counter, and add numbers larger than a word
6. make system calls under TernDOS and say what an ordinary program may not do
7. write a trap handler and an interrupt handler with the timer
8. write a program that runs on an empty machine, and say what an operating system adds

## Calendar

| Week | Topic | Slides | Lab |
|---|---|---|---|
| 1 | The first instructions | [1](slides/01-first-instructions.md) | [1](labs/01-first-instructions.md) |
| 2 | Choosing and looping | [2](slides/02-choosing-and-looping.md) | [2](labs/02-choosing-and-looping.md), quiz 1 |
| 3 | Memory and text | [3](slides/03-memory-and-text.md) | [3](labs/03-memory-and-text.md) |
| 4 | The stack and calls | [4](slides/04-the-stack-and-calls.md) | [4](labs/04-the-stack-and-calls.md), quiz 2 |
| 5 | Arithmetic and its cost | [5](slides/05-arithmetic-and-its-cost.md) | [5](labs/05-arithmetic-and-its-cost.md) |
| 6 | Talking to the system | [6](slides/06-talking-to-the-system.md) | [6](labs/06-talking-to-the-system.md), quiz 3 |
| 7 | Traps and interrupts | [7](slides/07-traps-and-interrupts.md) | [7](labs/07-traps-and-interrupts.md), quiz 4 |
| 8 | No operating system | [8](slides/08-no-operating-system.md) | [8](labs/08-no-operating-system.md), project starts |

The [week plan](week-plan.md) says what to read and do. The quizzes are [1](quizzes/quiz-1.md), [2](quizzes/quiz-2.md), [3](quizzes/quiz-3.md) and [4](quizzes/quiz-4.md). The [final exam](exams/final-exam.md) is in the week after week 8. The [project](project/project.md) has its own [rubric](project/rubric.md).

## Grading (a proposal, change it as you like)

| Part | Share |
|---|---|
| four quizzes | 20 % |
| labs (done or not done) | 20 % |
| project | 25 % |
| final exam | 35 % |

## What to install

Nothing for the web page: start the simulator, open it in a browser, choose the bare machine (`Your own, without TernDOS`). For `tern` on the command line, build it as the book says. Drive H of the simulator is a folder on your computer; put `code/` there to run the TernDOS labs.

## Binary and ternary, side by side

Most of assembly is the same on every processor. The course says where it is not.

| Part | Same as binary | Different here | Better or worse |
|---|---|---|---|
| calls and the stack, traps, vectors, system calls | all of it | nothing | the same |
| registers and numbers | registers, words | 18 trits, no sign bit, no unsigned numbers | negation is free and the range is symmetric; but there is no unsigned type |
| flags and jumps | compare, jump | one three-valued sign `S`; `BR3` jumps three ways | one flag answers every compare; `BR3` saves a few cycles, and not always |
| multiply and shift | `MUL`, `DIV` are slow | shifts multiply by powers of 3; `SHR` rounds | good for powers of three, nothing for powers of two |
| decimal digits | needed for money | three trits per digit | wastes more room than binary-coded decimal |
| hardware | | a gate has three levels | about 2.5 times more transistors per bit for an inverter (Part 6, chapter 1 of the book), harder to make; the model of digits times states favours 3 by 5.4 % |

## How it fits other curricula

The topics follow the usual order of an assembly or computer-organisation course (ACM/IEEE computer science curricula list machine-level representation and assembly under architecture): data, control, procedures, then exceptions and I/O. Week 5 (cycles) can be dropped for a shorter course; weeks 6 and 7 can swap. For a course on 14 weeks use the course on computer architecture beside this one.

## Licence

The programs are MIT, the texts CC BY-SA 4.0. Use and change them for your teaching, and keep the name of the licence.
