# The command line: `tern`

`tern.exe` (project `src/TernarySim.Cli`, assembly name `tern`) does without a browser everything that does not need one: assemble, compile, disassemble, build the system, run the machine, look into disks, measure the engines. The built tool is in `artifacts/main/bin/TernarySim.Cli/release/tern.exe` after `dotnet build` (see [development.md](development.md#building)); all examples below use it as `tern`.

| Command | Does |
|---|---|
| `tern asm` | assembles one or more sources into a program |
| `tern cc` | compiles Tern C |
| `tern dis` | disassembles a program |
| `tern build` | builds the ROM and the system disk from the `os` folder |
| `tern run` | starts the machine without a browser and prints its screen |
| `tern disk` | looks into a disk image or changes it |
| `tern bench` | measures how fast the engines run |
| `tern help [command]` | shows the details of a command; `-h`, `--help` and `/?` do the same |

**Exit codes** for every command: 0 done, 1 the work failed (a compile error, a missing file, a text that did not appear), 2 the command line was wrong (the usage is printed). Error messages begin with `tern:`, except compiler and assembler diagnostics, which begin with `file(line): error:`.

`tern` with no arguments prints the overview to the error stream and exits with 2. An unknown command does the same and names it first:

```text
$ tern bogus
Unknown command 'bogus'.

tern: tools for the TERN-1 balanced ternary computer

  tern asm    assemble a program
  tern cc     compile Tern C
  tern dis    disassemble a program
  tern build  build the ROM and the system disk from the os folder
  tern run    start the machine without a browser and print its screen
  tern disk   look into a disk image or change it
  tern bench  measure how fast the engines run

'tern help <command>' shows the details.
exit 2
```

**Where the library is.** `tern asm --runtime`, `tern cc` and `tern build` need the sources of the C library and the system (`os/lib`, `os/`). Without `--lib`, the tool looks upward from the current folder and from the folder of `tern.exe` for a folder named `os` that contains `lib`. Run the examples from inside the repository, or pass the folders.

## tern asm

```text
tern asm in.asm [more.asm ...] [-o out.exe] [--runtime] [--lib folder]

  -o         the program; its symbols go beside it as .sym. Default: the first source with .exe
  --runtime  add crt0 and the C library, for a program that starts at main
  --lib      the library folder, default os/lib
```

A program is an `.exe` (a header, the code and data trytes, and the relocations) plus a `.sym` file with the labels and source lines for the debugger. Example, with `count.asm`:

```asm
_start: MOV A, 0
loop:   ADD A, 1
        CMP A, 5
        JLT loop
        HLT
```

```text
$ tern asm count.asm -o count.exe
count.exe: 36 trytes, text 9, data 0, bss 0
```

The output file holds 36 trytes in all, 9 of them code. Errors are reported with the source line and a hint; the exit code is 1:

```text
$ tern asm bad.asm
bad.asm(1): error: MOV: an operand is missing. Write MOV A, B or MOV A, 5.
bad.asm(2): error: Unknown instruction BOGUS. If it is a label, put a colon after it.
```

## tern cc

```text
tern cc in.c [more.c more.asm ...] [-o out.exe] [-S] [-B] [-O0 | -O2] [--shared] [--lib folder] [--time seconds]

  -o     the program; its symbols go beside it as .sym. Default: the first source with .exe
  -S     stop at the assembly of one source: to -o, or to the screen
  -B     check indexes and the heap while the program runs, as CC /B does on the machine
  -O0    no optimisation, code that follows the source line by line
  -O2    faster: tiny functions are written where they are called, last calls become jumps
  --shared  use the shared libraries of C:\STORE: the program is smaller and needs exactly
         the versions that it was built with. Not with -B
  --lib  the library folder, default os/lib
  --time give up after so many seconds, default 60
```

The compiler is `src/TernarySim.Toolchain/C`; the C library is linked automatically. The language and its limits are described in `docs/spec/03-toolchain.md`.

```text
$ tern cc hello.c -o hello.exe
hello.exe: 2283 trytes, text 1954, data 196, bss 88

$ tern cc bad.c -o bad.exe
bad.c(1): error: 'x' is not declared
```

With `-S` the assembly of one source goes to the screen (shortened here):

```text
$ tern cc hello.c -S
; compiled from hello.c

        .func main
        .text
        .line 3 "hello.c"
main:
        PUSH  FP
        MOV   FP, SP
        .line 5 "hello.c"
        MOV   A, __str_hello_1
        PUSH  A
        CALL  printf
        ADD   SP, SP, 2
        .line 6 "hello.c"
        MOV   A, 0
        .line 7 "hello.c"
        POP   FP
        RET
        .endfunc

        .func __str_hello_1
        .data
__str_hello_1:
        .tryte "Hello from TERN-1", 10, 0
```

## tern dis

```text
tern dis file.exe

  Prints the header and the code. Names come from file.sym beside it. For a program of the system
  they come from the folder symbols that tern build and the server write.
  Offsets count from the start of the image; trytes are shown in base 27.
```

Each line is the offset, the first tryte of the instruction in base 27 (and its immediates), and the text. Labels and the source lines (from the `.sym` file) are interleaved:

```text
$ tern dis count.exe
; count.exe: entry 0, text 9, data 0, bss 0, stack 6561, relocations 0
_start:
; count.asm:1
      0  1N0 000      MOV A, 0
loop:
; count.asm:2
      2  1R0 001      ADD A, 1
; count.asm:3
      4  130 005      CMP A, 5
; count.asm:4
      6  ZC2 00U      JLT loop
; count.asm:5
      8  R60          HLT
```

A file that does not exist gives `tern: Could not find file '<full path>'.` and exit 1.

## tern build

```text
tern build [os folder] [-o folder]

  Writes disk.tfs, rom.trytes, kernel.sym, rom.sym and the folder symbols with the names
  of the programs in \BIN and of COMMAND. Default folder: artifacts/system
```

Compiles the BIOS, the kernel, the shell, the command programs, the library and the samples and puts them on a fresh disk image.

```text
$ tern build os -o build-out
build-out: ROM 10810 trytes, 11702 sectors free on the disk
$ ls -l build-out
28697814 disk.tfs
198299 kernel.sym
4317 rom.sym
21620 rom.trytes
0 symbols
```

`disk.tfs` is the drive C: image (19,683 sectors, 28,697,814 bytes), `rom.trytes` the ROM at two bytes per tryte (10,810 trytes = 21,620 bytes), `kernel.sym` and `rom.sym` the symbols. The folder `symbols` has one file for each program of the system. `tern dis` looks for it beside the program, in `artifacts/system` and in `data/system`, and compares the content of the program, not its name. The free-sector count changes as the system grows. The command exits with 1 and prints the diagnostics when the system cannot be built.

## tern run

```text
tern run [disk.tfs] [--type text]... [--until text] [--seconds n] [--share folder] [--write] [--rom file]
                     [--small-cache] [--large-guard]

  Starts the machine, types, waits, and prints the text screen.
  --type     a line to type at the prompt, Enter included; may be repeated
  --until    stop once this text is on the screen, also if it already was; exit code 1 when it never is
  --seconds  give up after this much time on the machine's 5 MHz clock, default 20
  --share    a folder on this computer to use as drive H:
  --write    keep changes to the disk image; otherwise the machine works on a copy
  --rom      the ROM; default rom.trytes beside the image, or built from the os folder
  --small-cache  caches of 729 trytes each, for the RAM only, instead of 2,187
  --large-guard  the page guard with 81 entries instead of 27
  Without an image the system is built in memory first.
```

`tern run` uses `HeadlessSession` (`src/TernarySim.SystemImage/HeadlessSession.cs`): the same `Computer` and `FastEngine` as the server, with no browser and no timing against the wall clock. The machine runs as fast as the computer allows until the cycle budget (`--seconds` × 5,000,000) is spent or `--until` matches. A typed line is entered **only after the prompt `>` has appeared**, one line at a time. When it ends, the screen is printed and a footer with the number of instructions, cycles and real time goes to the error stream.

```text
$ tern run disk.tfs --type "calc 42 + 0t1T0" --seconds 3
TernDOS 1.0  for the TERN-1
5579766 trytes of memory free, 5856 of 19683 disk sectors free

TernDOS 1.0 on a TERN-1: T18 processor, 18-trit words, balanced ternary

Welcome! This computer thinks in three states: minus, zero and plus.
Four things to try:

   CALC 42 + 0t1T0      a sum in decimal and in balanced ternary
   DIR C:\SAMPLES       small programs, with their source code
   WIN                  a desktop with windows, icons and the mouse
   HELP                 all commands, and what they do

C:\>calc 42 + 0t1T0
  decimal  48
  trits    000000000 00001TT10     0t1TT10
  base 27  00002U                  0z2U
  trytes   high 0, low 48
  letter   0
C:\>
[5,514,697 instructions, 15,000,000 cycles, 0.57 s]
```

The run used the whole budget (15,000,000 cycles = 3 s of machine time) in 0.57 s of real time, so a short wait costs little. `--until` ends the run sooner and makes the exit code useful in scripts:

```text
$ tern run disk.tfs --share share --type "type h:\note.txt" --until "hello from the host" --seconds 5
...
C:\>type h:\note.txt
hello from the host
[5,384,753 instructions, 7,520,492 cycles, 0.73 s]
```

When the text never appears, the tool prints the screen anyway, says so, and exits with 1:

```text
$ tern run disk.tfs --until NEVER --seconds 1
tern: 'NEVER' did not appear.
...
             Drive C:        19,683 sectors
[3,924,387 instructions, 5,000,000 cycles, 0.58 s]
```

Things to know:

- `--until` is also true when the text is on the screen already (for example from the start banner). To wait for the result of a typed line, choose a text that only that line produces.
- Without `--write` the machine runs on a copy of the image in memory; with it, changes go to the file. With `--write` the tool waits three more seconds of machine time at the end so that the operating system's disk cache is written (`--write` needs an image).
- `--share folder` makes the folder drive H: through `HostFolder` with all its safety rules ([storage.md](storage.md#host-folder-bridge)).
- A missing image gives `tern: Could not find file '...'.` and exit 1.

### A program without TernDOS

```text
tern run --bare file [--address n] [--start n] [--trace] [--engine fast|gates|transistors] [--every-gate] [--small-cache] [--large-guard] [--seconds n]
```

Puts one program (assembly, numbers or an `.exe`) into an empty machine, runs it until `HLT` with interrupts held off, and prints the registers, and the screen if anything is on it. What may be in the file and how the machine looks at the start is described in [../guide/bare.md](../guide/bare.md). `--trace` prints each instruction with what it changed. `--engine gates` and `transistors` compute it with the circuits; the trace is the same. `--small-cache` takes the processor with caches of 729 trytes instead of 2,187; the cache lessons of the courses use it. `--large-guard` takes the one whose page guard has 81 entries and not 27. Exit code 1 when the program has mistakes, traps without a handler, or does not end within `--seconds` (20 seconds of machine time, on the circuits 0.02).

```text
$ tern run --bare os/bare/ADD.ASM --trace
    1000  _start        LD A, [first]            A 0 to 12
    1003  _start+3      LD B, [second]           B 0 to 30
    1006  _start+6      ADD A, B                 A 12 to 42, S 0 to +
    1007  _start+7      ST [sum], A              [1015] = 42
    1010  _start+10     HLT
The program has ended after 5 instructions and 27 cycles.

A                42  000 000 000 000 0+- --0  00002N
B                30  000 000 000 000 00+ 0+0  000013
...
```

## tern bootable

```text
tern bootable file [-o target] [--rom] [--address n] [--start n]
```

Makes a disk image whose boot sector loads this program and not TernDOS, or with `--rom` a ROM that takes the place of the BIOS. The file is assembly, numbers or an `.exe`, as for `tern run --bare`. A few instructions in front of the program empty the caches, set all registers to 0 and SP to the load address, and memory that the program only reserves is 0. Without `-o` the image gets the name of the program with `.tfs` or `.trytes`.

```text
$ tern bootable os/bare/HELLO.ASM -o hello.tfs
hello.tfs: starts HELLO.ASM, 55 trytes from address 1000
$ tern run hello.tfs --until "Hello from"
$ tern bootable os/bare/HELLO.ASM --rom -o hello.trytes
$ tern run --rom hello.trytes --until "Hello from"
```

The image is an ordinary disk otherwise: `tern disk` reads and writes files on it, though a program without TernDOS has to find them itself.

## tern disk

```text
tern disk ls     image [path]
tern disk get    image path [file] [--binary]     prints text when no file is given
tern disk put    image file [path] [--binary]
tern disk rm     image path [-r]
tern disk mkdir  image path
tern disk check  image
tern disk format image [--label name] [--force]   makes an empty disk

Files are UTF-8 text, except .EXE (two bytes per tryte) and .BIN .DAT .BMP .PNG .WAV
.ZIP .GZ .TAR .JPG .GIF .PDF or --binary (one byte per tryte).
Changing an image needs the machine that uses it to be off.
```

`ls` can be written `dir`. Paths are TFS paths with backslashes (quote them in a shell); the root is `\`. The conversion rules are in [storage.md](storage.md#files-text-and-programs). **Do not change an image while the server or another `tern run --write` has it open**: commands that change an image open it read-write with `FileShare.Read`, so while another program holds it open for writing, the open fails and `tern` prints the operating system's message after `tern:` and exits with 1.

```text
$ tern disk ls work.tfs
BIN                   <DIR>  2026-12-26 21:02:12
HELP                  <DIR>  2026-12-26 20:44:49
LIB                   <DIR>  2026-12-26 20:44:49
SAMPLES               <DIR>  2026-12-26 20:44:49
AUTOEXEC.BAT            524  2026-12-26 20:44:49
COMMAND.EXE           34508  2026-12-26 21:02:12
README.TXT             2001  2026-12-26 20:44:49
7 entries, 11702 of 19683 sectors free, volume TERNDOS

$ tern disk ls work.tfs \BIN | head -4
ASM.EXE               43991  2026-12-26 21:02:12
AT.EXE                 6324  2026-12-26 21:02:12
ATTRIB.EXE             7820  2026-12-26 21:02:12
BASIC.EXE             99677  2026-12-26 21:02:12
```

Sizes are in trytes. Reading, writing and removing:

```text
$ tern disk get work.tfs \AUTOEXEC.BAT
@ECHO OFF
REM  This file runs when the machine starts. Change it with:  EDIT C:\AUTOEXEC.BAT
PATH C:\BIN;C:\SAMPLES;C:\
...
$ tern disk put work.tfs hello.exe '\BIN'
\BIN\hello.exe: 2283 trytes
$ tern disk put work.tfs hello.c '\SRC\'
\SRC\hello.c: 88 trytes
$ tern disk get work.tfs '\BIN\HELLO.EXE' out.exe        # the program comes back identical
$ tern disk mkdir work.tfs '\GAMES\OLD'
$ tern disk rm work.tfs '\GAMES'
tern: \GAMES is not empty.                                # exit 1
$ tern disk rm work.tfs '\GAMES' -r                       # exit 0
```

`put` takes the file's last-write time as the date of the new entry. The target path defaults to `\`; a path that ends in `\` or names an existing folder gets the file under its own name inside it, any other path is the new name of the file. `ls` lists folders first, then files, each group sorted by name without regard to case. `rm` refuses a folder that is not empty unless `-r`, and refuses the root.

`check` runs `TfsVolume.Check` and prints the problems or:

```text
$ tern disk check work.tfs
No problems found.
```

`format` makes an empty TFS disk of 19,683 sectors (the default size of `MemoryDisk`) and will not overwrite a file without `--force`:

```text
$ tern disk format blank.tfs --label DEMO
blank.tfs: 19384 free sectors
$ tern disk ls blank.tfs
0 entries, 19384 of 19683 sectors free, volume DEMO
$ tern disk format blank.tfs
tern: blank.tfs exists; --force replaces it.             # exit 1
```

`tern disk bogus x` prints `Unknown disk command 'bogus'.` and the usage, exit code 2.

## tern bench

```text
tern bench [--seconds n]
tern bench --sizes [--texts docs/numbers.json]

  Runs a loop of arithmetic, memory, branches and calls on every engine for n seconds each (default 2)
  and prints instructions and clock cycles per second of real time.
  --sizes  counts gates and transistors of the eight boards instead, and how fast their clock may be
  --texts  writes the numbers that the texts mention into this file; node tools/numbers.mjs
           puts them into the texts
```

`n` is at most 600. All rows run one after the other:

```text
$ tern bench --seconds 1
engine                         instructions/s         cycles/s  cycles/instr
fast, exact timing                 78,017,559      248,837,706          3.19
fast, simple timing               343,423,872      343,423,872          1.00
gates, ripple-carry adder              31,110           99,628          3.20
gates, carry-select adder              44,596          142,748          3.20
transistors                            17,488           56,336          3.22
```

The numbers depend on the computer and on what else it is doing: this run was made while other builds and tests ran, so the fast engine was slower than in the figures in [engines.md](engines.md#what-each-engine-costs). It is from before the last hardware changes (faster reset and enable buffers, serial chip U15) and was not repeated. Since 2026-12-26 there are two more rows, `gates, video and memory too` and `transistors, video and memory too`, for the board with [every gate](../hardware/video.md). In runs of one or two seconds the first of the circuits comes off badly, because .NET is still compiling the simulator; compare circuits with `--seconds 10`. The column `cycles/instr` is the interesting part: the model and the circuits agree to within a few hundredths.
