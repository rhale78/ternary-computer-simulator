# The TERN-1 book

**A complete computer that counts in threes, from a balance scale to the transistors and back.**

The TERN-1 is a computer built on **balanced ternary**: every wire, every memory cell and every number uses three values, *minus*, *nothing* and *plus*, instead of the two of an ordinary computer. It has a processor with a five-stage pipeline (the T18), a board of twenty-seven chips, an operating system (TernDOS), a desktop, four programming languages (BASIC, Tern C, assembly and Tercet) and a simulator that runs all of it, from a program on the screen down to every transistor.

This book teaches the whole machine. It is written for readers of **very different ages and backgrounds**, from a child with a pencil to a researcher, and it is built so that each of them can start at the right place, stop when they like, and still take something *true* away.

**New here?** The short pages in [docs/start](../start/what-it-is.md) come first: [what it is](../start/what-it-is.md), [install](../start/install.md), [the first hour](../start/first-hour.md) and [why ternary?](../start/why-ternary.md).

**As a web book.** While TernarySim runs, this book is also at `/book/` (for example `http://localhost:5117/book/`): with a contents list, a search, exercises whose answers open on a click, and slides and worksheets for the printer. `node tools/book/build.mjs <folder>` makes it without the server. [How the pages are written](../simulator/book-format.md).

## The levels

Every chapter begins with its level, and with what you need to know before you start it.

| Level | Who | What it asks of you |
|---|---|---|
| **Start** | Age 8 to 11 | To count, add and subtract. A pencil, paper and some coins. No computer needed |
| **School** | Age 12 to 17 | Basic algebra; patience. The first chapters of the other parts are written for this level |
| **College** | First years at a university | Some programming, logic, a little electronics; you are comfortable with proofs and with reading a table |
| **Advanced** | Late undergraduate, graduate, working engineers | Proofs, models, measurement; the exact statement of what the machine does |
| **Research** | Beyond | Open questions, what was *not* found, how to go on |

An idea is told **simply first and exactly later**. Inside a chapter the simple story comes first and stands on its own; boxes and sections marked with a higher level go deeper. You can stop halfway through a chapter and have something true in your hands.

## How to read it

| If you are | Start with | Then |
|---|---|---|
| 8 to 11 years old | Part 1, chapter 1 (the balance scale) | Part 1 in order. Then Part 2, with a grown-up, to use the real computer |
| 12 to 17 | Part 1 (skim), then Part 2 | Part 3 (write programs), then the first halves of the chapters of Part 4 |
| A student of computing | Part 4 (the machine) and Part 3 (the languages) | Part 5 (the system inside), then Part 6 |
| An engineer or a researcher | Part 4, chapters 6 to 12, and Part 5 | Part 6, with its proofs, measurements and open problems |
| Only curious about the idea | Part 1, chapter 1; Part 6, chapter 1; Part 6, chapter 12 | Whatever you enjoyed |

## What you will see in a chapter

- **Chapter header:** the level, what you need to know, and what you will have at the end.
- **Marks on statements.** A number or a claim in this book is one of: read in the repository and linked; **computed** by a program that is named (`tools/book-models/`, `tools/book-schematics/`); **measured** by running the machine (the command is given); or, in the few places where only the literature can tell, marked **recalled**. Where something is not known, it says so.
- **Exercises and answers.** Every chapter ends with exercises, each with its level, and the worked answers in the last section. Try first.
- **Links to the reference pages.** This book teaches; the pages under `docs/spec`, `docs/hardware`, `docs/simulator`, `docs/os` and `docs/toolchain` are the reference, written to be looked things up in. The book links to them instead of copying them.

## Notation

A trit is written **1** (plus), **0** (nothing) or **T** (minus; the letter T looks like a minus sign, and fits in a row of digits). Where a picture needs it, `+`, `0`, `-` are used. `1T0` is three trits. Part 1, chapter 1 explains why it means 6.

## Contents

### Part 1. Counting with three · *Start, School* · [folder](1-counting/README.md)

Elementary school first: a balance scale with the weights 1, 3, 9 and 27; games and puzzles on paper; reading and writing trits; adding, subtracting and multiplying by hand; the three-valued *yes, maybe, no*; and what a computer is.

| # | Chapter | Level |
|---|---|---|
| 1 | [The balance scale](1-counting/01-the-balance-scale.md) | Start |
| 2 | [Games and puzzles on paper](1-counting/02-games-and-puzzles.md) | Start |
| 3 | [Adding, subtracting and multiplying by hand](1-counting/03-arithmetic-by-hand.md) | Start, School |
| 4 | [Yes, maybe, no](1-counting/04-yes-maybe-no.md) | Start, School |
| 5 | [What a computer is](1-counting/05-what-a-computer-is.md) | Start, School |

### Part 2. Using the computer · *Start, School* · [folder](2-using/README.md)

The user manual: starting the computer, the views of the page, the prompt, files, the editor, the desktop, and every program that comes with the system.

| # | Chapter | Level | You will |
|---|---|---|---|
| 1 | [Start the machine](2-using/01-start-the-machine.md) | Start | start the simulator, type a first command, write a first program |
| 2 | [The web page and its views](2-using/02-the-web-page.md) | Start, School | find your way in the page and its fifteen views |
| 3 | [Run, step, stop](2-using/03-run-step-stop.md) | School | control the clock, step, set breakpoints, save a moment, load a program with no system |
| 4 | [The prompt](2-using/04-the-prompt.md) | Start, School | use the commands, folders, drives C and H, wildcards, variables |
| 5 | [Pipes, redirection, batch files](2-using/05-batch-and-redirection.md) | School | make the machine do many things with one line |
| 6 | [EDIT](2-using/06-edit.md) | Start, School | write, translate and repair programs |
| 7 | [Files and text programs](2-using/programs/files-and-text.md) | School | `TREE FIND SORT FC DUMP MORE FILES UNDELETE` |
| 8 | [System programs](2-using/programs/system-tools.md) | School | `PS KILL MEM MUTEX CHKDSK DIAG NET PING LINK` |
| 9 | [Number and language programs](2-using/programs/languages-and-tools.md) | Start, School | `CALC CC ASM DEBUG BASIC` |
| 9b | [More programs for files and text](2-using/programs/text-tools.md) | Start, School | `HEAD TAIL WC GREP TEE WHICH CAL ATTRIB TOUCH XCOPY MOVE DU PACK` |
| 9c | [Programs with a screen of their own](2-using/programs/screens-and-puzzles.md) | Start, School | `TOP TERNARY SHEET WEAVE DRIFT BENCH` |
| 9d | [TB, BASIC with windows](2-using/programs/tb.md) | Start, School | edit, run and debug a BASIC program |
| 9d2 | [TIDE, the editor for Tercet](2-using/programs/tide.md) | Start, School | write, run and debug a Tercet program, with help at every word |
| 9e | [The programs of the group Extras](2-using/programs/win-extras.md) | Start, School | `CALENDAR CARDS CHARMAP CHART LOGIC MUSIC TASKS VIEW`, and `IMAGE` |
| 9f | [BROWSE, pages of the web](2-using/programs/browse.md) | Start to School | read web pages with pictures, follow links, send forms |
| 10 | [WIN and DESK](2-using/10-win.md) | Start, School | work with windows and the mouse |
| 11 | [When something goes wrong](2-using/11-troubleshooting.md) | all | look up a message and a remedy |
| 12 | [Quick reference card](2-using/12-quick-reference.md) | all | find a key or a switch fast |

### Part 3. Programming · *Start to Advanced* · [folder](3-programming/README.md)

BASIC, Tern C, assembly, and programs without an operating system. **Tercet**, the new language of the machine, has [a book of its own](3-programming/tercet/README.md) inside this part (eleven chapters, with Python beside it).

| Chapter | Level | What it teaches |
|---|---|---|
| [BASIC 1: first steps](3-programming/basic-1-first-steps.md) | Start | `PRINT`, `INPUT`, loops, `IF`; true is 1 and false is -1 |
| [BASIC 2: going deeper](3-programming/basic-2-deeper.md) | School | `SUB`, `FUNCTION`, arrays, files, the three-way `BRANCH`, pictures, sound |
| [Tern C 1: first programs](3-programming/c-1-first-programs.md) | School | from `CC` to a running program; what the compiler makes |
| [Tern C 2: the ternary parts](3-programming/c-2-ternary-c.md) | School to College | `<=>`, `branch`, `??`, `trit`, tritwise operators, pointers, structs |
| [Tern C 3: files, programs and threads](3-programming/c-3-files-and-the-system.md) | College | arguments, files, exit codes, `spawnl`, pipes, threads and mutexes |
| [Tern C 4: the hardware from C](3-programming/c-4-hardware.md) | College | pins, graphics, ports, trusted programs, the block mover |
| [Assembly 1: the first instructions](3-programming/asm-1-first-instructions.md) | School | registers, `LD`, `ST`, `ADD`, `BR3`, a program for TernDOS |
| [Assembly 2: memory, the stack, functions](3-programming/asm-2-control-and-memory.md) | College | addressing, text, recursion, calling assembly from C |
| [Assembly 3: interrupts and big numbers](3-programming/asm-3-interrupts-and-big-numbers.md) | College to Advanced | traps, the timer, numbers of many words, decimal sums |
| [Assembly 4: the pipeline](3-programming/asm-4-the-pipeline.md) | College to Advanced | what slows a loop, and how to speed it up |
| [The binary world](3-programming/binary.md) | School to College | bytes and trytes, texts of other computers, `.TRB` files, `binary.h`, check sums |
| [The Internet](3-programming/internet.md) | Start to Advanced | addresses, names, UDP, TCP, the web by hand, congestion; `inet.h` |
| [Programs without an operating system](3-programming/bare.md) | Advanced | `tern run --bare`, bootable disks and ROMs, the block mover, interrupts |
| [Tercet 1: first steps](3-programming/tercet/1-first-steps.md) | Start | `say`, `ask`, `if`, `maybe`, a first game |
| [Tercet 2: values, text and numbers](3-programming/tercet/2-values-text-numbers.md) | Start to School | trits, `int`, `real`, exact `decimal`, `truth`, text, `nothing` |
| [Tercet 3: choices and loops](3-programming/tercet/3-choices-and-loops.md) | School | `if`, `match`, `<=>`, `while`, `for`, `defer` |
| [Tercet 4: lists, maps, comprehensions](3-programming/tercet/4-lists-maps-comprehensions.md) | School | lists, maps, tuples, `table`, `packed`, `for` inside a list |
| [Tercet 5: functions and errors](3-programming/tercet/5-functions-and-errors.md) | School to College | functions, `try`, `fail`, `assert`, `on error` |
| [Tercet 6: classes, roles, choices](3-programming/tercet/6-classes-roles-choices.md) | College | classes, `super`, roles, choices and exhaustive `match`, the collector |
| [Tercet 7: programs that watch](3-programming/tercet/7-programs-that-watch.md) | College to Advanced | `live`, `on change`, `when`, `once`, `together`, `on data`, lifetimes, kinds of events, `interruptible` |
| [Tercet 8: the machine](3-programming/tercet/8-the-machine.md) | College | files, keys, pins, timers, network, errors as events |
| [Tercet 9: windows and graphics](3-programming/tercet/9-windows-and-graphics.md) | College | windows, buttons, canvas, a game |
| [Tercet 10: how it works inside](3-programming/tercet/10-inside.md) | Advanced to Research | Tern C output, collector, cost of watches, three-valued laws, open questions |
| [Tercet 11: cheat sheet](3-programming/tercet/11-cheat-sheet.md) | all | Tercet, Python, C# and BASIC side by side |
| [A tour of the samples](3-programming/samples.md) | all | all 72 programs of `C:\SAMPLES`, with a recipe to add more |

### Part 4. The machine · *School, College, Advanced* · [schematics](4-machine/schematics/README.md)

From the transistor to the board: electricity and three levels; gates; adders, memory and the clock; registers and the ALU; the T18 stage by stage; hazards, prediction, caches, the page guard and traps; every instruction with its purpose, flags, cycles and an example; the board chip by chip; the bus, interrupts and DMA; video, serial line, network frame, pins and counters. With many pictures, most of them **generated from the design**.

| # | Chapter | Level |
|---|---|---|
| 1 | [Electricity and three levels](4-machine/01-electricity-and-three-levels.md) | School |
| 2 | [Gates: the whole library](4-machine/02-gates.md) | School, College |
| 3 | [How every gate conducts](4-machine/03-how-every-gate-conducts.md) | College |
| 4 | [Adders, memory and the three-phase clock](4-machine/04-adders-memory-clock.md) | School, College |
| 5 | [The registers and the ALU](4-machine/05-registers-and-alu.md) | School, College |
| 6 | [The T18, step by step](4-machine/06-the-t18-step-by-step.md) | School, College |
| 7 | [Hazards, prediction, caches, the page guard and traps](4-machine/07-hazards-caches-guard-traps.md) | College |
| 8 | [The instructions that compute](4-machine/08-instructions-compute.md) | School, College |
| 9 | [The instructions that decide, remember and talk](4-machine/09-instructions-flow-memory-ports.md) | School, College |
| 10 | [The board, chip by chip](4-machine/10-the-board-chip-by-chip.md) | College |
| 11 | [The bus: cycles, ports, interrupts and DMA](4-machine/11-bus-interrupts-dma.md) | College |
| 12 | [Video, serial, network, pins and counters](4-machine/12-video-serial-network-pins.md) | College |
| 13 | [Pin tables of the chips](4-machine/13-pin-tables.md) | College (reference) |
| | [The schematics: which pictures are generated and which are drawn by hand](4-machine/schematics/README.md) | |

### Part 5. Inside the system · *College to Research* · [folder](5-inside/README.md)

From power-on through the kernel, the file system, the windows and the compilers to the simulator itself.

| # | Chapter | Level | What it covers |
|---|---|---|---|
| 1 | [Power on: BIOS and boot](5-inside/01-power-on.md) | College | the self-test, the boot sector, the kernel start, the `POST` codes |
| 2 | [Processes and the scheduler](5-inside/02-processes-and-scheduling.md) | College | the process table, states, `spawn`, round robin, why the kernel is not preempted |
| 3 | [Traps and system calls](5-inside/03-traps-and-system-calls.md) | College | the vector table, the trap frame, a system call step by step, the timer |
| 4 | [Memory and protection](5-inside/04-memory-and-protection.md) | Advanced | arenas, the page guard, `page_missing`, the loader, what happens when a program crashes |
| 5 | [Threads and locks](5-inside/05-threads-and-locks.md) | Advanced | threads as processes, the restartable swap, mutexes, deadlock |
| 6 | [Consoles, windows, pins and the network](5-inside/06-consoles-windows-pins-network.md) | Advanced | the devices as the kernel sees them |
| 7 | [The file system, sector by sector](5-inside/07-file-system.md) | Advanced | TFS: boot sector, FAT, directories, replacing a file, the power cut, undelete |
| 8 | [WIN from the inside](5-inside/08-win-inside.md) | Advanced | the window manager, drawing, the path of a click |
| 9 | [The compiler](5-inside/09-compiler.md) | Advanced | eleven phases, the optimiser, one function before and after |
| 10 | [The assembler and the file formats](5-inside/10-assembler-and-formats.md) | Advanced | two passes, relocation, `.EXE` and `.SYM` |
| 11 | [The simulator: three engines](5-inside/11-the-simulator.md) | Research | fast, gates, transistors; hand-over; how they are kept equal |
| 12 | [The server and the web client](5-inside/12-server-and-web.md) | Research | one machine thread, REST, WebSocket and frames, the safety rules |
| 13 | [Testing](5-inside/13-testing.md) | Research | what each kind of test proves, and what it cannot |
| 14 | [Glossary](5-inside/14-glossary.md) | all | every term, in one or two sentences |
| 15 | [Index of ports, system calls and vectors](5-inside/15-index.md) | reference | every number in one place |

### Part 6. Going deeper · *College, Advanced, Research* · [folder](6-deep/README.md)

Proofs, models and measurements: why base three, why balanced numerals work, which gates build everything, the algebra of the adder, the error of the float formats, the pipeline and the caches as models checked against runs, the memory guard as a security argument (with a measured hole), check codes and the ternary Golay code, noise margins, a careful history, and nine open problems.

| # | Chapter | Level |
|---|---|---|
| 1 | [Radix economy and its honest limits](6-deep/01-radix-economy.md) | College |
| 2 | [Balanced ternary: the proofs](6-deep/02-balanced-ternary-proofs.md) | College |
| 3 | [Three-valued logics and functional completeness](6-deep/03-three-valued-logics.md) | College, Advanced |
| 4 | [Median and consensus](6-deep/04-median-and-consensus.md) | Advanced |
| 5 | [Carry-free addition and adder depth](6-deep/05-carry-free-addition.md) | College, Advanced |
| 6 | [Floating point: the two formats and their error bounds](6-deep/06-floating-point.md) | College, Advanced |
| 7 | [A performance model of the pipeline](6-deep/07-pipeline-performance-model.md) | College |
| 8 | [A model of the caches](6-deep/08-cache-model.md) | College, Advanced |
| 9 | [The memory guard: a security argument](6-deep/09-memory-guard-security.md) | Advanced |
| 10 | [Check codes and error-correcting codes](6-deep/10-codes.md) | College to Research |
| 11 | [Noise margins of three levels](6-deep/11-noise-margins.md) | College |
| 12 | [Ternary computing, then and now](6-deep/12-ternary-history-and-today.md) | College |
| 13 | [Open problems and things to try](6-deep/13-open-problems.md) | Research |
| 14 | [One job on six levels](6-deep/14-one-job-on-six-levels.md) | College, Advanced |

## Where the truth comes from

The book is written from the repository, not from memory.

| What | Where |
|---|---|
| The specification of the machine | [`docs/spec`](../spec/01-isa.md) |
| The hardware: gates, datapath, processor, board, timing | [`docs/hardware`](../hardware/README.md) |
| The simulator: engines, devices, command line | [`docs/simulator`](../simulator/README.md) |
| The system software and the languages | [`docs/os`](../os/README.md), [`docs/toolchain`](../toolchain/README.md) |
| The hardware description in code | `src/TernarySim.Hardware` |

Every number, name and example was checked there or by running the machine (`tern run`, `tern run --bare --trace`).

## Tools that belong to the book

| Tool | What it does |
|---|---|
| [`tools/book-schematics/`](../../tools/book-schematics/) | Generates the schematics of Part 4 from the design (Node, no packages, SVG output). `tern export verilog` and `tern export transistors` feed it |
| [`tools/book-models/`](../../tools/book-models/README.md) | The small programs behind the computed numbers of Part 6 |
| [`tools/book/`](../../tools/book/build.mjs) | Makes the web edition of the book and the courses: `node tools/book/build.mjs <folder>`. The forms it knows are in [book-format.md](../simulator/book-format.md) |
| [`tools/book-links.mjs`](../../tools/book-links.mjs) | Checks every relative link and heading anchor of the book: `node tools/book-links.mjs docs/book` |

## Known limits of this edition

- Every program of `C:\BIN` has a section in Part 2 ([the index](2-using/programs/README.md)); `HELP name` in the machine is always the newest word. Tercet has its own book in Part 3, but it describes only what works now.
- Some pictures in Part 4 are drawn by hand or from rules, not generated; [the schematics page](4-machine/schematics/README.md) says which.
- Part 6, chapter 13 lists what the book did not solve, and chapter 8 reports a data-cache fill rule that never hits on word walks, which the machine still has. Chapter 9 tells of a hole in the page guard that was found while the book was written, and closed.
