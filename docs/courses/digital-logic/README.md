# Digital logic, from the voltage to the register

**Level:** College, first or second year.
**Time:** 14 weeks, one lecture of 90 minutes and one lab of 60 to 90 minutes in each
**You need:** a computer with the simulator running (see [What to install](#what-to-install)), and about 4 hours a week outside class.
**You will have:** a working knowledge of logic from the transistor up to a state machine, in binary and in balanced ternary side by side, and a project that compares the two with measured numbers.

This course teaches what a first digital logic course teaches: boolean algebra, simplifying, gates, adders, latches, flip-flops, registers, state machines and timing. The difference is that every topic is done **twice**, with two-level (binary) logic and three-level (ternary) logic next to each other, on a machine whose every transistor can be looked at. Ternary is not the aim. It is a second way of doing the same things, which makes you see what is a law of logic and what is a habit of binary.

The course is honest about where ternary is worse. In this machine's model its gates have more transistors, its adders are larger and slower, and its noise margin is half. You will measure these numbers yourself.

## For whom

| You are | This course |
|---|---|
| a student in a first digital logic or computer engineering course | fits as the course, or as a lab to go with it |
| a student who knows binary logic already | skim weeks 1 to 3 and spend the time on 4, 6, 9 and the project |
| a teacher | all slides have notes for the speaker; keys are separate (see [For teachers](#for-teachers)) |

## What you should know

- Basic algebra and the idea of a function. No electronics is needed; week 1 explains what is used.
- Some programming. The labs run short programs in C# and read their output; you do not have to write C#, except for a few lines in lab 14 and in the project.
- You do **not** need to know ternary or this machine. Week 1 and 2 start from zero.

## What you will be able to do

Each aim can be tested; the tests are in the quizzes and exams.

| After week | You can |
|---|---|
| 2 | write a number in binary, two's complement and balanced ternary, and negate it in each |
| 4 | prove a law of Boolean algebra by a table, build any binary function from NAND, and say which laws of binary logic fail in three-valued logic |
| 6 | simplify a function with a Karnaugh map and don't-cares, and say which transistors of NAND2 and MIN conduct for a given input |
| 9 | build and test an adder and a subtractor, and compare the ternary and binary versions by gates, transistors and delay |
| 11 | build a latch, a register, a counter and a shift register, and say what the clock does |
| 13 | read a critical path, compute a clock period, and tell a setup problem from a hold problem |
| 14 | write a small circuit in C# with `ModuleBuilder`, count it, time it and export it as Verilog |
| the project | measure two circuits that do the same job, and write down where ternary lost |

## Calendar

The full plan with reading and links is in the [week plan](week-plan.md).

| Week | Topic | Lab | Quiz |
|---|---|---|---|
| 1 | Signals, levels, noise margin | [1](labs/01-three-levels-in-the-lab.md) | |
| 2 | Numbers and codes | [2](labs/02-numbers-on-the-machine.md) | 1 |
| 3 | Boolean algebra | [3](labs/03-xor-from-nand.md) | |
| 4 | Three-valued logic | [4](labs/04-three-valued-lab.md) | 2 |
| 5 | Simplifying | [5](labs/05-small-circuits.md) | |
| 6 | Gates from transistors | [6](labs/06-look-inside.md) | 3 |
| 7 | Decoders, selectors, half adder | [7](labs/07-small-blocks.md) | |
| 8 | Review, midterm | [8](labs/08-find-the-fault.md) | |
| 9 | Adders and the arithmetic unit | [9](labs/09-adders-in-the-lab.md) | 4 |
| 10 | Latches and flip-flops | [10](labs/10-latches-in-the-lab.md) | |
| 11 | Registers, counters, shifters | [11](labs/11-registers-and-counters.md) | 5 |
| 12 | State machines | [12](labs/12-traffic-light.md) | |
| 13 | Timing | [13](labs/13-critical-path.md) | 6 |
| 14 | Describing circuits, Verilog, review | [14](labs/14-from-c-sharp-to-verilog.md) | |

## Grading

A proposal. Change it to fit your institute.

| Part | Share | What |
|---|---|---|
| Labs | 20 % | fourteen worksheets, each marked pass or fail |
| Quizzes | 10 % | six quizzes in weeks 2, 4, 6, 9, 11 and 13; the best five count |
| Midterm | 20 % | [exam](exams/midterm.md), week 8, 50 points |
| Project | 20 % | [project](project/project.md) with its [rubric](project/rubric.md), 18 points |
| Final | 30 % | [exam](exams/final.md), after week 14, 100 points |

The quizzes are written as short **exams** in the book system, with points at each question, so that they print like an exam and their answers stay in the teachers' folder. Students do not see the keys of the quizzes, the midterm, the final, the lab worksheets and the project rubric.

## What to install

Do this once, before week 1.

| Needs | Version | Where |
|---|---|---|
| .NET SDK | 11.0 | <https://dotnet.microsoft.com/download> |
| Node.js | 24 (22.12 or newer works, too) | <https://nodejs.org> |
| the files | | the [main page](../../../README.md) says how to get them and how to start the simulator |

Then:

1. Start the simulator as the main page says (`.\start.cmd` on Windows, `./start.sh` on Linux). The first start needs the internet and takes some minutes. The page opens at `http://localhost:5117` (or the port you chose).
2. In the page choose **Lab**. The Lab is where most of the labs happen.
3. Open a terminal in the folder of the repository and try the course's programs:

```text
dotnet run --project docs/courses/digital-logic/code -- tables NAND2
```

The programs in [code](code/) print truth tables, adders, timing and Verilog; the labs say which one to run. The machine's own command line tool is `tern`. If your copy has no `tern` on the path, `dotnet run --project src/TernarySim.Cli -- <command>` does the same.

> **For teachers.** In a class, every student should start the simulator on their own computer, and you can start it with `-NoInternet`; see [Teaching](../../guide/teaching.md). No lab needs the internet after the first start.

## A note on the name of the language

The course's first plan called the circuit language "TernHDL". The project has no component of that name. What it has, and what the course uses, is a circuit description language written in C#: `ModuleBuilder` and friends, described in [Describing circuits in C#](../../hardware/describing-circuits.md). Week 14 teaches it. If you see "TernHDL" in an older note, read it as that.

## How it fits common curricula

| If your curriculum has | This course covers |
|---|---|
| Digital logic or logic design (ACM/IEEE computer engineering, first year) | combinational logic, simplification, arithmetic circuits, sequential logic, state machines, timing, a hardware description language |
| Number systems | week 2 and the adders |
| Computer organisation | weeks 9 to 13 prepare the [computer architecture course](../computer-architecture/README.md) of this series |

[Teaching with TernarySim](../../guide/teaching.md) says which lessons of the simulator fit which course. This course uses the Lab and the code folder, not the lessons of the page.

## For teachers

- **Slides.** Each lesson is a deck of 8 to 12 slides with notes for the speaker. In the book system the notes are shown under the slides; the button "Show the slides" shows them full screen and `N` shows the notes.
- **Keys.** The hidden answers of the ordinary exercises are in the slides. The keys of the quizzes, the midterm, the final, the labs and the project rubric are not in the public book. See [the page of all courses](../README.md) for how to get them.
- **Tried and not tried.** The programs in the course's code folder were run and their output is in the slides. The circuits of the labs were checked in the Lab's simulator. In a browser, the circuits of labs 1, 3, 7, 10 and 11 were built or opened and compared with the sheets, the example of lab 4 was not clicked through, and **Check** was tried on two exercises. What was **not** tried: compiling the exported Verilog with an outside simulator. The slides say so where it matters.
- **Local changes.** All texts are CC BY-SA 4.0 and the code is MIT; change anything.

## Reading

The course links to the book instead of repeating it. The chapters used most: [Part 4, the machine](../../book/4-machine/01-electricity-and-three-levels.md), [Part 6, the deep dive](../../book/6-deep/README.md) and the pages of [the hardware](../../hardware/README.md).
