# What is included

**Level:** all
**Time:** 10 minutes to read, a lifetime to try everything
**You will have:** a map: every program, chip, language and course in one line.

## The page (TernarySim)

| Part | What it does |
|---|---|
| **Computer** | the screen of TERN-1 with any of the views below, up to three side by side |
| **Lessons** | short lessons with tasks, and the live machine beside them |
| **Lab** | the circuit lab: build your own circuits from gates, flip-flops, switches and lamps |
| **Files** | drive C and drive H side by side: upload, download, edit |
| 8 levels | screen, C, assembly, machine, board, CPU, gates, transistors: the same moment at every depth |
| Views | Screen, Circuits, Processor, Code, Registers and memory, Pipeline, Caches, Operating system, Performance, Logic analyser, Video signals, Pins, Lessons, Circuit lab, Files |
| Hardware | the engine that computes (fast, gates, transistors), and the options **Video: quick** and **Video: every gate** |
| `tern` | the same machine without a browser: `asm`, `cc`, `dis`, `build`, `run`, `bootable`, `disk`, `convert`, `bench`, `export` (Verilog) |

## The chips of the board

27 chips. Each can be opened down to its gates, except where it says macro.

| Chip | What it is |
|---|---|
| U1 | **T18 processor**: five stages, two caches, 18-trit words |
| U2 | system controller: oscillator, reset, port decoder |
| U3 | memory controller |
| U4 to U6 | RAM, 1,594,323 trytes in three banks (macro) |
| U20 to U22 | upper RAM, 4,782,969 trytes in three banks (macro) |
| U7 | ROM, 19,683 trytes (macro) |
| U8 | video: 177,147 trytes of video memory (macro) |
| U9 | interrupt controller |
| U24 | second interrupt controller, for more lines |
| U10 | interval timer |
| U11 | keyboard and mouse (macro) |
| U12 | disk controller, with copying by itself (macro) |
| U13 | host bridge: files of your real computer as drive H |
| U14 | sound and system port (macro) |
| U15 | serial port |
| U16 | network controller |
| U17 | three counters |
| U18 | 18 general-purpose pins |
| U19 | block mover (DMA): copies, fills and searches memory by itself |
| U23 | clock and calendar, with an alarm |
| U25 | math chip: floating-point numbers |
| U26 | bus watcher: counts, and notices who touches a place in memory |
| U27 | binary coprocessor: 32 bits, and checksums of files |

"Macro" means the chip is computed as code. Its block diagram is drawn, but its inner wires are not simulated as gates. [Limits](limits.md) says more. The whole board has 17,349<!--=board.gates--> gates, 3,360<!--=board.flops--> flip-flops and 449,615<!--=board.transistors--> transistors with ripple adders (18,189<!--=fast.gates--> gates and 470,255<!--=fast.transistors--> transistors with the fast adders).

## The languages

| Language | What it is | Start |
|---|---|---|
| **BASIC** | in the style of the 1980s: line by line, `PRINT`, `FOR`, `IF` | `BASIC SUM.BAS`, or `TB` for an editor with windows and a debugger |
| **Tern C** | a C for 18-trit words, with three-way `<=>`, `branch`, `trit` and checks of array bounds | `EDIT HELLO.C`, then F5 |
| **Assembly** | the instructions of the T18, one line each | `ASM HI.ASM` |
| **Tercet** | a language made for this computer: objects, three-valued logic, code that watches data and events | `TIDE` |

## The programs of TernDOS

About 70. [TernDOS](terndos.md) gives each with an example.

| Group | Programs |
|---|---|
| Files | `DIR COPY XCOPY MOVE DEL REN TYPE ATTRIB TOUCH UNDELETE PACK HASH WHICH IMAGE FILES` |
| Directories | `CD MD RD TREE DU` |
| Text | `EDIT FIND GREP HEAD TAIL SORT WC FC DUMP CONVERT MORE TEE` |
| Languages and tools | `CC ASM TCT TERCET TB TIDE BASIC DEBUG CALC CHECK` |
| System | `PS TOP KILL MEM MUTEX BENCH PERF CHKDSK DIAG VER VOL DATE TIME CAL AT SET PATH PROMPT` |
| Network | `NET LINK PING FTP FTPD TELNET TELNETD HTTPD BROWSE WEB IPCONFIG NETSTAT NSLOOKUP TRACERT` |
| Desktop | `WIN DESK` and in WIN: `CALENDAR TASKS CARDS CHART LOGIC MUSIC CHARMAP VIEW SHEET`, Paint, Notes, a calculator, a clock, Files, Terminal |
| Games and toys | `TERNARY DRIFT WEAVE` and the samples |

## The samples

`C:\SAMPLES` has more than 60 files. Each is short, in a language of the machine, with a comment at the top that says what to learn from it. A few: `HELLO.C`, `PRIMES.BAS`, `GREET.TCT`, `HI.ASM`, `LIFE.C`, `MANDEL.C`, `MAZE.C`, `LOCKS.C` (two programs that need a lock), `OVERRUN.C` (a bug that the checks of `CC /B` catch). [The tour of the samples](../book/3-programming/samples.md) describes them all.

## The book

[The book](../book/README.md) has six parts: counting with three (for readers from nine), using the computer, programming, the machine, inside the system, going deeper. Many pictures are generated from the design of the board. It is also made into a readable web edition that the server shows at `/book/` while it runs.

## The courses

For teachers and for people who learn alone. Each has a syllabus, a plan for every week, slides, labs for the machine, quizzes, exams and rubrics. The answer keys are for teachers: [teaching](../guide/teaching.md) says how to ask for them.

| Course | Length |
|---|---|
| [Digital logic](../courses/digital-logic/README.md) | 14 weeks |
| [Computer architecture](../courses/computer-architecture/README.md) | 14 weeks |
| [Assembly](../courses/assembly/README.md) | 8 weeks |
| [Operating systems](../courses/operating-systems/README.md) | 10 weeks |
| [Compilers](../courses/compilers/README.md) | 10 weeks |
| [Networking](../courses/networking/README.md) | 8 weeks |
| [Making programs fast](../courses/optimization/README.md) | 8 weeks |
| [Homeschool path](../courses/homeschool/README.md), from no knowledge to understanding the whole computer | three stages |

[All courses](../courses/README.md) lists every page.

## The reference

| Where | What |
|---|---|
| [docs/guide](../guide/README.md) | how to use the page |
| [docs/hardware](../hardware/README.md) | gates, processor, board, timing |
| [docs/os](../os/README.md) | TernDOS |
| [docs/toolchain](../toolchain/README.md) | Tern C, assembler, file formats |
| [docs/simulator](../simulator/README.md) | the three engines, the server, `tern` |
| [docs/spec](../spec/01-isa.md) | the contracts |
