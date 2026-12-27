# Part 3: Programming

**Level:** Start (age 8 to 11) at the beginning, Advanced at the end. Each chapter says its own level at the top.
**You need:** [Part 2, Using the computer](../2-using/README.md). You should be able to start the machine, type at the prompt and edit a file.

This part teaches you to write programs for the TERN-1 in three languages. They are the same machine seen from three heights:

| Language | Height | Good for |
|---|---|---|
| **BASIC** | you type a line and it happens | learning to program; small tools, drawings, games |
| **Tern C** | you write functions; the compiler makes machine code | real programs: files, threads, graphics, devices |
| **Assembly** | you write the machine's own instructions | speed, devices, interrupts; understanding what C hides |

and a fourth place to stand: **no operating system at all**.

## The chapters

| Chapter | Level | What it teaches |
|---|---|---|
| [BASIC 1: first steps](basic-1-first-steps.md) | Start | `PRINT`, `INPUT`, loops, `IF`; true is 1 and false is -1 |
| [BASIC 2: going deeper](basic-2-deeper.md) | School | `SUB`, `FUNCTION`, arrays, files, the three-way `BRANCH`, pictures, sound |
| [Tern C 1: first programs](c-1-first-programs.md) | School | from `CC` to a running program; what the compiler makes |
| [Tern C 2: the ternary parts](c-2-ternary-c.md) | School to College | `<=>`, `branch`, `??`, `trit`, tritwise operators, pointers, structs |
| [Tern C 3: files, programs and threads](c-3-files-and-the-system.md) | College | arguments, files, exit codes, `spawnl`, pipes, threads and mutexes |
| [Tern C 4: the hardware from C](c-4-hardware.md) | College | pins, graphics, ports, trusted programs, the block mover |
| [Assembly 1: the first instructions](asm-1-first-instructions.md) | School | registers, `LD`, `ST`, `ADD`, `BR3`, a program for TernDOS |
| [Assembly 2: memory, the stack, functions](asm-2-control-and-memory.md) | College | addressing, text, recursion, calling assembly from C |
| [Assembly 3: interrupts and big numbers](asm-3-interrupts-and-big-numbers.md) | College to Advanced | traps, the timer, numbers of many words, decimal sums |
| [Assembly 4: the pipeline](asm-4-the-pipeline.md) | College to Advanced | what slows a loop, and how to speed it up |
| [The binary world](binary.md) | School to College | bytes and trytes, texts of other computers, `.TRB` files, `binary.h`, check sums |
| [The Internet](internet.md) | Start to Advanced | addresses, names, UDP, TCP, a web page by hand, the state machine, lost segments and congestion; `inet.h` |
| [Programs without an operating system](bare.md) | Advanced | `tern run --bare`, bootable disks and ROMs, the block mover, interrupts |
| [Tercet 1: first steps](tercet/1-first-steps.md) | Start | `say`, `ask`, `if`, `maybe`, a first game |
| [Tercet 2: values, text and numbers](tercet/2-values-text-numbers.md) | Start to School | trits, `int`, `real`, exact `decimal`, `truth`, text, `nothing` |
| [Tercet 3: choices and loops](tercet/3-choices-and-loops.md) | School | `if`, `match`, `<=>`, `while`, `for`, `defer` |
| [Tercet 4: lists, maps, comprehensions](tercet/4-lists-maps-comprehensions.md) | School | lists, maps, tuples, `table`, `packed`, `for` inside a list |
| [Tercet 5: functions and errors](tercet/5-functions-and-errors.md) | School to College | functions, `try`, `fail`, `assert`, `on error` |
| [Tercet 6: classes, roles, choices](tercet/6-classes-roles-choices.md) | College | classes, `super`, roles, choices and exhaustive `match`, the collector |
| [Tercet 7: programs that watch](tercet/7-programs-that-watch.md) | College to Advanced | `live`, `on change`, `when`, `once`, `together`, `on data`, lifetimes, kinds of events, `interruptible` |
| [Tercet 8: the machine](tercet/8-the-machine.md) | College | files, keys, pins, timers, network, errors as events |
| [Tercet 9: windows and graphics](tercet/9-windows-and-graphics.md) | College | windows, buttons, canvas, a game |
| [Tercet 10: how it works inside](tercet/10-inside.md) | Advanced to Research | Tern C output, collector, cost of watches, three-valued laws, open questions |
| [Tercet 11: cheat sheet](tercet/11-cheat-sheet.md) | all | Tercet, Python, C# and BASIC side by side |
| [A tour of the samples](samples.md) | all | all 62 programs of `C:\SAMPLES`, with a recipe to add more |

## Reading paths

- **A child (8 to 11):** BASIC 1, then the BASIC samples `GUESS`, `DRAW`, `TABLE`, `PRIMES` in [the tour](samples.md). Ask an adult for help with the first Part 2 chapters.
- **School (12 to 17):** BASIC 2, Tern C 1 and 2, Assembly 1.
- **College:** Tern C 1 to 4 fast, then Assembly 1 to 4, then [Part 5, Inside the system](../5-inside/README.md).
- **Tercet:** start with [the Tercet book](tercet/README.md); it has its own reading paths.
- **You know C already:** read the table of "the rules that are different here" in Tern C 1, then Tern C 2 and 4.

## How the programs in this part were made

Every program in this part was **really run**, and the output in the text was printed by the machine:

- The BASIC and C programs were typed into a TernDOS machine started by `tern run` (the same code as the web page, without the browser), compiled with `CC` and run on drive `H:`, which is a folder of the host computer.
- The assembly programs were run with `tern run --bare` (the registers it prints are the real ones) or with `ASM` inside TernDOS.
- Where a program draws or plays sound, this book cannot show it. The program then reads the picture back from the screen and prints a map of it; sound programs print only a word, and the text says so.
- Some outputs change from run to run: the number of lost additions in the thread race is different each time, and the time of a sort is different on every machine. The text says so where it matters.

The sources of all the test programs are in the folder [code](code/) next to this file, sorted by language. To try one on your own computer, put it in the shared folder of the web page or of `tern run --share` and open drive `H:`.

## Adding programs and chapters

New programs appear in `C:\SAMPLES` and in the utilities from time to time. [The tour](samples.md) is the place for them: one row in its table, and a short section if the program prints text. A chapter is for a new idea, not a new program.
