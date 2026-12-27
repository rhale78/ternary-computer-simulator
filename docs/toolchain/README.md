# The programming tools

TERN-1 is a balanced ternary computer; its processor is the T18. These pages describe the tools that turn text into programs for it: the **assembler**, which turns T18 assembly into a program, and the **compiler** for **Tern C**, a C-like language. They are for two kinds of reader: a first-year student who writes a first ternary program, and an advanced student or developer who wants to know how the assembler and the compiler work inside.

If you are new, start here: [Your first program](#your-first-program), then [assembler.md](assembler.md) (its tutorial builds three programs step by step) or [tern-c.md](tern-c.md).

## The path from text to a running program

```mermaid
flowchart LR
    C["program.c<br>(Tern C)"] -->|"tern cc  /  CC.EXE"| S["assembly text"]
    A["program.asm<br>(assembly)"] -->|"tern asm  /  ASM.EXE"| X
    S -->|"assembler"| X["PROGRAM.EXE<br>+ PROGRAM.SYM"]
    X -->|"loader in TernDOS"| R["running program"]
    X -->|"tern dis"| D["disassembly"]
    X -.->|"debugger"| R
```

1. You write Tern C (`.c`) or assembly (`.asm`), or both.
2. The **compiler** turns each C file into assembly text. There is no separate linker step: `tern cc` compiles the C files, adds the start-up code and the parts of the C library the program uses, and gives everything to the assembler as one unit.
3. The **assembler** turns assembly text into trytes, works out every address, and writes the program, an `.EXE` file, and a `.SYM` file that maps addresses back to source lines and names.
4. The **loader** of TernDOS copies the program into memory, fixes the addresses listed in the file's relocation table, and starts it. Under the debugger, the `.SYM` file lets you see the source.

## Two sets of tools

Every tool exists twice, with the same input language. The host tools run on the computer you sit at; the TernDOS tools run **inside the simulated computer** and are themselves programs for the T18.

| | On the host (`tern.exe`) | Inside TernDOS |
|---|---|---|
| Assembler | `tern asm in.asm [more.asm ...] [-o out.exe] [--runtime]` | `ASM.EXE file.asm [more.asm ...] [-o name.exe] [-l name.lst] [-q]` |
| C compiler | `tern cc in.c [more.c more.asm ...] [-o out.exe] [-S] [-O0]` | `CC.EXE file.c [more.c ...] [-S] [-o name.exe] [-I folder] [-D name=value]` |
| Disassembler | `tern dis file.exe` | the debugger (`os/bin/debug`) |
| Written in | C# (`src/TernarySim.Toolchain`) | Tern C (`os/bin/asm`, `os/bin/cc`) |
| Builds | the ROM, the kernel and the shipped programs | programs, on the machine itself |
| Listing | none (`tern dis` and `tern cc -S` instead) | `ASM -l` |
| Optimisation | yes, 11 phases (switch off with `-O0`), described in [compiler-inside.md](compiler-inside.md) | not described on these pages |

A program that one tool accepts should be accepted by the other; `docs/spec/03-toolchain.md` is the shared contract, and where this documentation and that file differ, the code is the truth and these pages follow the code. `tern` has other commands too: `tern build` makes the system disk and the ROM, `tern run` starts the machine without a browser, `tern disk` looks into a disk image, and `tern bench` measures how fast the simulator runs.

## Your first program

Write `hello.asm`:

```asm
        .equ  EXIT, 1
        .equ  WRITE, 15
        .equ  SCREEN, 1

        .text
_start:
        MOV   A, WRITE                  ; write(SCREEN, message, length)
        MOV   B, SCREEN
        MOV   C, message
        MOV   D, end - message
        INT   33                        ; call the operating system

        MOV   A, EXIT                   ; exit(0)
        MOV   B, 0
        INT   33

        .data
message: .tryte "Hello, three-valued world!\n"
end:
```

Assemble it into a folder `share`, and let the machine see that folder as drive `H:`:

```text
$ tern asm hello.asm -o share/hello.exe
share/hello.exe: 74 trytes, text 18, data 27, bss 0
$ tern run --share share --type 'H:\HELLO'
...
C:\>H:\HELLO
Hello, three-valued world!
C:\>
```

The same thing in Tern C:

```c
#include <stdio.h>

int main(void)
{
    printf("Hello from a computer that counts in threes!\n");
    return 0;
}
```

```text
$ tern cc hello.c -o share/hello.exe
$ tern run --share share --type 'H:\HELLO'
```

## The pages

| Page | Read it to | Level |
|---|---|---|
| [instruction-set.md](instruction-set.md) | know the T18 as a programmer: numbers, registers, flags, addressing, all 55 instructions with examples, the encoding trit by trit, traps | first year and up |
| [assembler.md](assembler.md) | write assembly: lines, labels, expressions, directives, macros, messages; three tutorial programs | first year and up |
| [tern-c.md](tern-c.md) | write Tern C: types, operators, the ternary features (`branch`, `??`, `<=>`, `@`, `trit`), built-ins, inline assembly | first year and up |
| [tercet.md](tercet.md) | write Tercet: a language with classes, three-valued truth, windows, and reactions to what changes; its compiler runs only inside TernDOS (`TCT`) | everybody |
| [compiler-inside.md](compiler-inside.md) | see how the compiler works: eleven phases followed on one function, every optimisation with a before and after, and how it is tested | advanced |
| [file-formats.md](file-formats.md) | read or write the files: `.EXE`, `.SYM`, listings, ROM; a real file decoded by hand | advanced |
| [optimising-by-hand.md](optimising-by-hand.md) | make programs fast: what each instruction costs, what stalls the pipeline, `DJNZ`, `BR3`, auto-increment, powers of three | advanced |

## Related documentation

| Where | What |
|---|---|
| [../os/](../os/README.md) | TernDOS: the shell, the system calls ([system-calls.md](../os/system-calls.md)), the C library ([c-library.md](../os/c-library.md)), the file system, and how to write and run programs ([writing-programs.md](../os/writing-programs.md)) |
| [../hardware/](../hardware/README.md) | The circuits: gates, the datapath, the processor with its pipeline and caches, and timing |
| [../simulator/engines.md](../simulator/engines.md) | The simulation engines and the command line |
| `docs/spec/` | The contracts: [01-isa.md](../spec/01-isa.md) for the instruction set, [03-toolchain.md](../spec/03-toolchain.md) for the assembler, the `.EXE` format and Tern C |

## About these pages

Every example was assembled or compiled with the real tools and, where a result is shown, run on the simulated machine; the output printed is the output of that run. Paths in the examples are neutral (`share/`, `hello.asm`). Throwaway programs written to produce tables (the table of instructions, the intermediate forms of the compiler, the cycle counts) are not part of the project.
