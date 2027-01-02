# Ternary Computer Simulator

A whole computer that counts in threes instead of twos, simulated down to its transistors, in your browser. You can use it like an old home computer, write programs on it, and then look inside while they run: from the letter on the screen to the line of C, the instruction, the chips, one gate and the three-way switches in it. Every level shows the same moment of the same machine.

![The page with the screen of the computer on the left and its circuit board on the right. The screen shows the answer of a calculation in ternary digits.](docs/pictures/watch.png)

The computer is called **TERN-1**. It has its own processor (the T18, 18 ternary digits wide, five-stage pipeline, two caches) on a board of 27 chips with about 450,000 simulated transistors, and its own operating system, **TernDOS**, with an editor, a C compiler, an assembler, BASIC, a language of its own named Tercet, network programs and a graphical desktop. The program that simulates all this is called **TernarySim**.

It is made for learning: for a school class that has never seen a truth table, for a student who wants to watch a branch misprediction, and for everybody who likes to know how things work. It is free, needs no account, and runs on your own computer.

| One instruction on its way through the processor | The desktop of TernDOS |
|---|---|
| ![The five stages of the processor. Each shows the instruction in it and the numbers on its wires.](docs/pictures/processor.png) | ![A desktop with a window of programs: files, notes, calculator, paint, clock and others.](docs/pictures/desktop.png) |

## Start in three steps

**1. Install two free programs**, if you do not have them yet:

| Needs | Version | Where |
|---|---|---|
| .NET SDK | 11.0 | <https://dotnet.microsoft.com/download> |
| Node.js | 24 (22.12 or newer works, too) | <https://nodejs.org> |

**2. Get the files.** With git:

```
git clone https://github.com/rhale78/ternary-computer-simulator.git
cd ternary-computer-simulator
```

Without git: on the GitHub page click **Code**, then **Download ZIP**, unpack it and open the folder.

**3. Start it.**

| System | In the folder, type | Good to know |
|---|---|---|
| Windows | `.\start.cmd` | or double-click `start.cmd` |
| Linux | `./start.sh` | from a ZIP that lost the right to run: `bash start.sh`. In WSL install Node.js inside Linux, too |
| macOS | `./start.sh` | **not tested**: nobody has tried it on a Mac yet. Please [tell us](../../issues/new/choose) how it goes |

**For a computer without these tools,** for example in a classroom: `node tools/package.mjs <new folder>` makes a ZIP for Windows and an archive for Linux, about 60 MB each, that only have to be unpacked and started.

The first start fetches the web packages and builds everything, which takes some minutes and needs the internet. Then the page opens at `http://localhost:5117`. Later starts are quick. To stop, press Ctrl+C in the window where it runs.

If something is missing, too old or in the way, the script says what and where to get it. Options, the same on all systems: `-Port 5200`, `-NoBrowser`, `-Rebuild`, `-Network` (others on your local network can watch, but not control), `-NoInternet` (for schools: locks the [internet gateway](docs/guide/internet.md#lock-it-off-for-a-school) off).

**What it does on your computer:** it answers only to your computer, sends nothing to anybody, and keeps its files in the folder `data/`. To remove it, delete the folder. Programs in the simulated machine can reach the internet only if you open the [internet gateway](docs/guide/internet.md) for them; it is off, and its list of addresses is empty. More in [SECURITY.md](SECURITY.md).

## Where to go

| You are | Begin with | Then |
|---|---|---|
| new to all this, or at school | [the first chapter of the book](docs/book/1-counting/01-the-balance-scale.md): a balance scale, a pencil and no computer | **Lessons** in the page, track "First steps" |
| a teacher | [Teaching with TernarySim](docs/guide/teaching.md): which lesson fits which course | the lines for teachers below |
| a student of computer science | [The first ten minutes](#the-first-ten-minutes) | the lessons "How the computer works" and [the book](docs/book/README.md) from part 3 |
| a programmer | `TIDE`, `TB` or `EDIT HELLO.C` in the machine | [Tern C](docs/toolchain/README.md) and [TernDOS](docs/os/README.md) |
| an engineer | [The hardware](docs/hardware/README.md) and the view **Processor** | [the contracts](docs/spec/01-isa.md), [the engines](docs/simulator/engines.md), the Verilog that `tern export` writes |
| someone who wants to change it | [CONTRIBUTING.md](CONTRIBUTING.md) | [the development guide](docs/simulator/development.md) |

**For teachers:** ask for the answer keys with the form [I teach with this](../../issues/new?template=teacher-access.yml) (if all is well, you get an invitation on GitHub), and tell us how it went, or ask, with [Question or feedback](../../issues/new?template=question.yml). Both are public: no private addresses, no names of students.

## Read next

| Page | What it says |
|---|---|
| [What it is](docs/start/what-it-is.md) | TERN-1 and TernarySim, in five minutes, and what they are not |
| [Install](docs/start/install.md) | Windows and Linux, the options, what to do when it does not start |
| [The first hour](docs/start/first-hour.md) | ten small steps: a command, a program, the instructions, the circuits, the desktop |
| [Why ternary?](docs/start/why-ternary.md) | what three states win, what they lose, and why the world is binary |
| [What is included](docs/start/what-is-included.md) | every chip, language, program and course in one line |
| [TernDOS: the commands](docs/start/terndos.md) | every command with an example, and a table against MS-DOS 5 |
| [Examples](docs/start/examples.md) | the same small task in five languages, and a larger program |
| [Words](docs/start/words.md) | a short glossary |
| [Limits](docs/start/limits.md) | what is simplified, what is not tested |
| [Questions](docs/start/questions.md) | quick answers, and where to ask |

[The book](docs/book/README.md) teaches all of it, from a balance scale for children to proofs and open problems. While TernarySim runs, it is also a readable web book at `http://localhost:5117/book/` (with search, exercises that open on a click, slides and worksheets); `node tools/book/build.mjs <folder>` makes it without the server. [The courses](docs/courses/README.md) are for schools, universities and families at home.

## Honest limits

- It is a simulation. There is no ternary chip behind it, and nobody has built this board.
- Transistors are switches with three voltages, not analog parts: no noise, no heat, no exact delays. RAM, ROM and, unless you choose otherwise, the video chip are computed as code, not as gates. [What is simulated, and how](#what-is-simulated-and-how) has the list.
- Programs run on a fast engine that computes instructions. The circuits you look at are computed gate by gate for real moments of the running program, not for every moment. The line at the bottom of the page says which.
- The web page is made for a computer screen with a keyboard. On a tablet or a telephone you can look, but hardly work.
- Pages and programs are in English only.
- It is tested on Windows, and in large part on Linux. It was not tested on macOS, and not with a real screen reader.
- One person's project, without a promise of support. Do not use it for anything that must not fail, and never give it a real password: there is no encryption in it.

## The first ten minutes

1. Start it. Answer the privacy question (Accept or Reject; the app works the same). TernDOS boots in the **Screen** pane and shows `C:\>`.
2. Click the screen and type `DIR`, then Enter. The three hints at the top of the page do the same with a button.
3. Type `EDIT COUNT.C` and Enter. The editor opens with an empty file.
4. Type these five lines:
   ```c
   #include <stdio.h>
   int main(void) {
       int n = 0;
       for (;;) { n = n + 1; printf("%d\n", n); }
   }
   ```
5. Press F2 to save, then F5. The editor compiles the program and runs it. Numbers scroll by.
6. Press Ctrl+Alt to give the keyboard back to the page, then click **Pause** (or F8). The machine stops between two instructions.
7. Press Alt+2. The **Code** view shows your line of C. Choose **Both** in its Language menu to see the assembly under each line. Press F9 and watch `PC`, the registers and the gold line move. If the pause fell inside the kernel, choose your program in the Program menu of the Code view.
8. Press Alt+6. The circuits open at the part that does the main work of the instruction. Alt+7 goes to one gate of it, Alt+8 to the transistors of that gate. Point at any wire to see its name and value.
9. Click **Processor** in the top bar, then **Follow this instruction**. Each click on **Next cycle** takes the instruction one stage further: you see `PC` count up, the control lines switch, the selectors open one way and the result appear. A click on a line opens the same wire in the circuits.

Two more things to try: type `WIN` for the desktop, and click the processor button beside Reset to run your own machine code without TernDOS ([docs/guide/bare.md](docs/guide/bare.md)).

Alt+1 to Alt+8 are the eight bands of the depth rail on the left. Click **Run** (F8) to go on. The guide has the long version: [docs/guide/start.md](docs/guide/start.md).

## Languages and programs in the machine

`HELP` lists all commands, and `C:\SAMPLES` has more than 60 small programs to read and change.

| What | Start with |
|---|---|
| Tern C and assembly | `EDIT HELLO.C`, then F5 |
| Tercet, a language made for this computer: objects, three-valued logic, code that watches data and events | `TIDE`, an editor with completion, help, a first lesson and a debugger ([first steps](docs/book/3-programming/tercet/1-first-steps.md)) |
| BASIC | `TB`, an editor with a debugger, or `BASIC PRIMES.BAS` |
| Desktop | `WIN`, with paint, notes, a calendar, charts, a small laboratory for ternary gates, a web browser and more |
| Network, between simulated machines or through the gateway | `PING`, `TELNET`, `FTP`, `BROWSE` and others: `HELP INTERNET` |
| Test of the whole machine | `DIAG` |

## The levels

| Level | Band | What you see |
|---|---|---|
| 1 | Screen | TernDOS, 80 by 25 text, 243 by 162 pixels, or fine graphics with 648 by 486 pixels in 27 colours |
| 2 | C | the line of C that runs now |
| 3 | Assembly | the instruction, with its address and name |
| 4 | Machine | registers and memory, each number in decimal, trits and base 27, memory also as text or by the types of the program |
| 5 | Board | chips U1 to U27, their buses and ports |
| 6 | CPU | the working unit of the instruction: adder, ALU, register file, hazard unit and others |
| 7 | Gates | one gate with its truth table and its present output |
| 8 | Transistors | the switches of that gate and which of them conduct |

## The views

Up to three panes side by side; each pane can show any view. The layouts **Use**, **Watch**, **Debug**, **Processor** and **Study** are in the top bar.

| View | What it is for |
|---|---|
| Screen | TernDOS itself, with keyboard, mouse, sound and copy and paste |
| Circuits | one zoomable drawing from the board to the transistors, with inspector, filters and search |
| Processor | the T18 block by block, five stages, every value of this clock cycle |
| Code | C and assembly on listing paper, breakpoints, stepping, and a card that explains the instruction with before and after |
| Registers and memory | registers; memory as numbers, as text (ASCII, Unicode, packed) or by type; strings, memory map, calls, watches, breakpoints |
| Pipeline | five stages now, and the cycle-by-stage diagram |
| Caches | every entry of both caches: 2,187 in each, or 729 with the small ones |
| Operating system | processes, locks, memory map, consoles, events |
| Performance | where the clock cycles go, and what each feature brings |
| Logic analyser | chosen wires over some clock cycles, as waves |
| Video signals | the picture as it leaves the video chip, line by line, with its sync wire |
| Pins | lamps, switches and pulses on the pins and counters of the board |
| Lessons | short lessons with the live machine beside them |
| Circuit lab | build your own circuits from gates, flip-flops, switches and lamps |
| Files | drive C and drive H side by side, upload, download, edit |

## The command line

`tern` works without a browser. Commands: `asm`, `cc`, `dis`, `build`, `run`, `bootable`, `disk`, `bench`, `export`, and `help [command]`. `run --bare` starts a program without TernDOS. In the examples `tern` stands for `dotnet run --project src/TernarySim.Cli -c Release --`, typed in the folder of TernarySim:

```
tern cc os/samples/HELLO.C -o hello.exe
tern build os -o artifacts/sys
tern run artifacts/sys/disk.tfs --type "DIR" --seconds 6
```

All options are in [docs/simulator/command-line.md](docs/simulator/command-line.md).

## Documentation

| Where | What |
|---|---|
| [docs/start/](docs/start/what-it-is.md) | first steps: what it is, install, the first hour, why ternary, limits |
| [docs/book/](docs/book/README.md) | the book: counting, using, programming, the machine, inside the processor, deep questions |
| [docs/guide/](docs/guide/README.md) | how to use the web app: start, watching, running, the bare machine, tools, teaching |
| [docs/hardware/](docs/hardware/README.md) | trits, transistors, gates, datapath, processor, board, timing |
| [docs/os/](docs/os/README.md) | TernDOS: kernel, shell, file system, C library, writing programs |
| [docs/toolchain/](docs/toolchain/README.md) | Tern C, assembler, compiler internals, file formats |
| [docs/simulator/](docs/simulator/README.md) | the C# projects, the three engines, the server, the `tern` tool |
| [docs/spec/](docs/spec/01-isa.md) | the contracts, 01 to 14. Where it differs from the code, the code is right |
| [docs/COMPLIANCE.md](docs/COMPLIANCE.md) | AI-law and consent determinations |

## Folders

| Folder | Content |
|---|---|
| `src/` | C# projects: Core, Isa, Circuits, Machine, Hardware, Toolchain, Storage, SystemImage, Cli (`tern`), Server |
| `tests/` | one test project per source project except Cli |
| `web/` | the web app (React, Vite, TypeScript); `web/src` has one folder per view |
| `os/` | TernDOS sources: BIOS, boot sector, kernel, shell, tools, C library, samples, disk files |
| `docs/` | documentation: `start/` for newcomers, `book/`, `guide/`, the reference folders, and the courses in `courses/` |
| `tools/` | `test.sh`, `verilog-check.sh`, `notices.mjs`, `book/` (makes the web edition of the book), `book-links.mjs` |
| `data/` | created at the first start: drive C, drive H (`data/share`), settings, logs. Not in git |
| `artifacts/` | build output. Not in git |

## What is simulated, and how

- **Switch level, not analog.** A transistor is a switch with thresholds on a -5 V, 0 V, +5 V supply. There is no analog circuit model and no noise. The simulation settles every net in zero time; delays are only analysed afterwards, with a simple model ([docs/hardware/timing.md](docs/hardware/timing.md)).
- **Some chips are macros.** RAM, ROM and the video chip behave as code, not as gates, unless you choose **Video: every gate** in **Hardware**; the memory cells themselves and the cache memories inside the processor always do. So does what stands outside the chips: the keys, the disk platter, the shared folder, the speaker, the sockets. The processor, the bus and all other chips are real circuits: interrupts, timer, keyboard and mouse, disk, host bridge, sound, serial port, network, counters, pins, block mover (DMA), clock and math chip. A macro opens into a live block diagram with decoders, selectors and control lines; its inner wires are worked out from the pins, not simulated as gates, and the drawing says so. [docs/hardware/board.md](docs/hardware/board.md) lists the macros. The clock crystal and the other passive parts are drawn and explained, not simulated: the simulator steps the clock wire through its four levels.
- **Three engines compute the same machine.** The fast engine runs instructions and counts cycles with an exact timing model. The gate engine computes every gate. The transistor engine computes every transistor. In the default mode **Automatic**, programs run on the fast engine and the circuit you look at is computed for real moments of the running program. The line at the bottom of the page says what was computed. At a slow clock, or when you step, everything on screen comes from the circuits.
- **Speeds** (`tern bench`, on 2026-12-27, the middle of three runs on a computer with other work), in clock cycles per second: about 457 million on the fast engine with its exact timing model; on the gates about 71,000 with ripple adders and 80,000 with carry-select adders; on the transistors about 46,000, and about 38,000 when the video and memory chips are gates, too. The real board would run at 5 million. See [docs/simulator/engines.md](docs/simulator/engines.md).
- **Size and speed of the board** (27 chips): 17,349<!--=board.gates--> gates, 3,360<!--=board.flops--> flip-flops and 449,615<!--=board.transistors--> transistors with ripple adders (18,189<!--=fast.gates--> gates and 470,255<!--=fast.transistors--> transistors with the fast adders). The shortest clock period is 189.1<!--=board.ns--> ns with ripple adders (152.5<!--=fast.ns--> ns with fast ones); with every gate it is 198.4<!--=all.ns--> ns, still below the 200 ns that the 5 MHz crystal allows.
- The size of the board depends on the adder: see [docs/hardware/board.md](docs/hardware/board.md).

## Tests

```
tools/test.sh <tag> <Project> [xunit filter]     # any bash, on Windows Git Bash; for example: tools/test.sh me Core "FullyQualifiedName~T3"
npm --prefix web run test                        # web unit tests
npm --prefix web run e2e                         # browser tests
```

`<Project>` is the name between `TernarySim.` and `.Tests`, for example `Core`, `Circuits`, `Hardware`, `Server`. The script builds into `artifacts/<tag>`, so parallel sessions do not lock each other's files.

## Licences

| What | Licence |
|---|---|
| The program, TernDOS, the samples, the documents, and the **code samples** in the book, the courses and the lessons | [MIT](LICENSE) |
| The texts and pictures of the book, the courses and the lessons | [CC BY-SA 4.0](LICENSE-DOCS.md): use and change them, name the source, pass changes on under the same terms |
| Packages of others | their own, see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) |

Security: [SECURITY.md](SECURITY.md). Behaviour: [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md). Law and privacy: [docs/COMPLIANCE.md](docs/COMPLIANCE.md).
