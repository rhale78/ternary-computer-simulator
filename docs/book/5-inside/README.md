# Part 5: Inside the system

**Level:** College, Advanced and Research. Every chapter says its own level at the top.
**You need:** [Part 3, Programming](../3-programming/README.md), most of all [Tern C](../3-programming/c-1-first-programs.md) and [Assembly 1 to 3](../3-programming/asm-1-first-instructions.md). A first course on operating systems helps; the chapters explain every word they use, but they do not repeat a textbook.

Parts 2 and 3 used the computer and wrote programs for it. This part opens the box. It follows the machine from the moment of power-on, through the kernel and the file system, to the compiler that made the programs, and then out to the simulator that runs the whole thing and the web page that shows it.

The reference pages in `docs/os`, `docs/toolchain` and `docs/simulator` are exact and complete. These chapters do something else: they follow one path at a time, show what really happens when you run it, say why the design is the way it is, and then point at the reference page for every detail. Where a chapter shows output, the output was printed by the machine, and the text says how to get it again.

## The chapters

| # | Chapter | Level | What it covers |
|---|---|---|---|
| 1 | [Power on: BIOS and boot](01-power-on.md) | College | the self-test, the boot sector, the kernel start, the `POST` codes |
| 2 | [Processes and the scheduler](02-processes-and-scheduling.md) | College | the process table, states, `spawn`, round robin, why the kernel is not preempted |
| 3 | [Traps and system calls](03-traps-and-system-calls.md) | College | the vector table, the trap frame, a system call step by step, the timer |
| 4 | [Memory and protection](04-memory-and-protection.md) | Advanced | arenas, the page guard, `page_missing`, the loader, what happens when a program crashes |
| 5 | [Threads and locks](05-threads-and-locks.md) | Advanced | threads as processes, the restartable swap, mutexes, deadlock |
| 6 | [Consoles, windows, pins and the network](06-consoles-windows-pins-network.md) | Advanced | the devices as the kernel sees them |
| 7 | [The file system, sector by sector](07-file-system.md) | Advanced | TFS: boot sector, FAT, directories, replacing a file, the power cut, undelete |
| 8 | [WIN from the inside](08-win-inside.md) | Advanced | the window manager, drawing, the path of a click |
| 9 | [The compiler](09-compiler.md) | Advanced | eleven phases, the optimiser, one function before and after |
| 10 | [The assembler and the file formats](10-assembler-and-formats.md) | Advanced | two passes, relocation, `.EXE` and `.SYM` |
| 11 | [The simulator: three engines](11-the-simulator.md) | Research | fast, gates, transistors; hand-over; how they are kept equal |
| 12 | [The server and the web client](12-server-and-web.md) | Research | one machine thread, REST, WebSocket and frames, the safety rules |
| 13 | [Testing](13-testing.md) | Research | what each kind of test proves, and what it cannot |
| 14 | [Glossary](14-glossary.md) | all | every term, in one or two sentences |
| 15 | [Index of ports, system calls and vectors](15-index.md) | reference | every number in one place |

## Reading paths

- **Operating systems course:** chapters 1 to 7, with 15 beside you.
- **Compilers course:** chapters 9 and 10, then 3 of Part 3 to see what the compiler's output looks like to the person who has to read it.
- **Computer architecture:** chapter 3 (traps), 4 (page guard), then 11 (how three models of one processor are made to agree).
- **Simulation and tools:** chapters 11 to 13.

## How these chapters were checked

- The sources are in the repository: `os/` (the system, in Tern C and assembly), `src/` (the tools and the simulator, in C#), `web/` (the page, in TypeScript). Every file name in a chapter exists.
- Output was produced by running things: `tern run`, `tern cc -S`, `tern asm`, `tern run --bare --engine gates`, `tern bench`, and the programs of the system itself (`PS`, `MEM`, `OUTSIDE`, `SPEED`). A program that this book had to write to look at the machine, `SECDUMP.C`, is in [code/](code/).
- Statements that come from a reference page and were **not** reproduced here say so ("the reference page states").
- The web client and the server were read, not started. The server chapter marks what comes from its reference page.

## Part 6 and the reference

The next step is the research of Part 6 ([../README.md](../README.md) has the map of the whole book).
