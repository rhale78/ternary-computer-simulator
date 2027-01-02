# TernDOS

TernDOS is the operating system of the TERN-1, the balanced-ternary computer that TernarySim simulates. It is small on purpose: one kernel, one shell, a handful of tools, a C library, and a file system, all written for a machine that counts in threes. A student can read all of it. A developer can change any part and rebuild the whole system in a few seconds.

This page says what the parts are, how a machine gets from the reset button to the `C:\>` prompt, and where to read more. Every number and message in these pages comes from the source code in `os/` or from a run of the system; where the older specification in `docs/spec/04-os.md` says something different, the code is right.

## The machine in one paragraph

The TERN-1 has a processor called the T18. Its smallest piece of information is a **trit**, which is -1, 0 or +1 (written `T`, `0`, `1` in text). A **tryte** is 9 trits and holds -9841 to +9841. A **word** is 18 trits (two trytes, low tryte first) and holds -193,710,244 to +193,710,244. Memory is addressed by tryte. The C `char` is a tryte and the C `int` is a word. Every range is symmetric around zero; there is no unsigned type. `docs/spec/01-isa.md` and `02-machine.md` describe the processor and the devices.

## The parts

| Part | Source | Written in | What it does | Page |
|---|---|---|---|---|
| BIOS | `os/bios/` | assembly and Tern C | Lives in ROM. Tests memory, finds the disk, loads the boot sector. Start menu, settings, monitor, and services for programs without TernDOS. | [bios.md](bios.md) |
| Boot sector | `os/boot/boot.asm` | assembly | Loads the kernel from the sectors named in the disk's parameter block and jumps to it. | below |
| Kernel | `os/kernel/` | Tern C and assembly | Processes, interrupts, system calls, memory, files, consoles, pipes. | [kernel.md](kernel.md), [system-calls.md](system-calls.md) |
| File system | `os/kernel/tfs.c`, `disk.c`, `host.c` | Tern C | TFS on drive C, a write-back sector cache, and drive H (a folder of the host computer). | [file-system.md](file-system.md) |
| Shell | `os/command/` | Tern C | `COMMAND.EXE`: the prompt, built-in commands, batch files, pipes. | [shell.md](shell.md) |
| Tools | `os/bin/` | Tern C | The C compiler, the assembler, the editor, `TB`, and some forty programs from `ATTRIB` to `XCOPY`. | [shell.md](shell.md), the self test in [diag.md](diag.md) |
| C library | `os/lib/` | Tern C and assembly | Headers and functions that programs link against. | [c-library.md](c-library.md) |
| Samples | `os/samples/` | Tern C and assembly | Twenty small programs with source. | [writing-programs.md](writing-programs.md) |
| Disk content | `os/disk/` | text | `AUTOEXEC.BAT`, `README.TXT`, and the `HELP` directory. | [shell.md](shell.md) |
| System builder | `src/TernarySim.SystemImage/` | C# | Compiles all of the above and writes a bootable disk image. | below |

The host command `tern cc` compiles the same language as the native `CC.EXE` and is used for most of the examples in these pages; `tern build` puts `CC.EXE` on the disk, and `CC C:\SAMPLES\HELLO.C` was run on the machine to check it.

## Building and starting a system

```
tern build os -o artifacts/docs/sys     # compile the kernel, shell, tools, library, samples; write disk.tfs
tern run artifacts/docs/sys/disk.tfs    # start the machine (the web page does the same in a browser)
```

`tern build` is `SystemBuilder` in `src/TernarySim.SystemImage/`. It builds the ROM (BIOS) at `-1,604,164`, the boot sector, and the kernel (`trap.asm` first and `zend.asm` last, so that the kernel's image starts with the trap entry and ends at a known label). It writes a TFS volume labelled `TERNDOS`. It copies `os/lib` to `C:\LIB`, `os/samples` to `C:\SAMPLES`, `os/alone` to `C:\BOOT` (names in capitals) and `os/disk` to `C:\` (names keep their case), and compiles every program in `os/bin`, `os/command` and `os/samples` into an `.EXE`. The samples have a `.SYM` file of names beside them; the names of the other programs stay on the host, in the folder `symbols` beside the image, where the debugger finds them. Library sources are also packed into `LIBC.ASM` and `LIBC.IDX` for the native tools.

To type into a machine without a window, `tern run` takes `--type "line"` (repeatable; each line is followed by Enter), `--seconds n` of machine time, and `--share folder` for drive H:. It prints the text screen at the end. Every example in these pages that shows a `C:\>` prompt came from such a run.

```
tern run artifacts/docs/sys/disk.tfs --type "cls" --type "DIR" --seconds 6
```

Output (the last line is the simulator's own statistics):

```
C:\>DIR
 Volume in drive C is TERNDOS
 Directory of C:\

BIN              <DIR>           2026-12-26  21:02
HELP             <DIR>           2026-12-26  20:44
LIB              <DIR>           2026-12-26  20:44
SAMPLES          <DIR>           2026-12-26  20:44
AUTOEXEC.BAT               524   2026-12-26  20:44
COMMAND.EXE             34,508   2026-12-26  21:02
README.TXT               2,001   2026-12-26  20:44
               3 file(s)       37,033 trytes
               4 dir(s)     8,530,758 trytes free
C:\>
[5,714,819 instructions, 30,000,000 cycles, 0.85 s]
```

## Memory map

Addresses are signed. RAM runs from -797,161 to +797,161 (1,594,323 trytes, which is 3^13). The ROM and the video memory sit far outside RAM. The upper RAM, 4,782,969 trytes more, lies above them.

```
 address            what
 -1,604,164 ...     ROM: the BIOS (centre -1,594,323, +-9,841 trytes)

   -797,161         bottom of RAM
   -790,000         boot sector, loaded here by the BIOS
   -780,000         BIOS stack
   -729,360         kernel image: the first 729 trytes hold the vector table
                    (81 slots of nine trytes, slot 0 at -729,000), then code, data, bss
      ...           kernel heap (kalloc): grows up from the end of the kernel
          0         (page 0, addresses 0 .. 364, is never given to programs)
        365         first address a program may be given (USER_LOW), the start of page 1
      ...           user heap: programs sit at the HIGH end, alloc() blocks at the low end
   +797,161         top of RAM (USER_HIGH)

 +1,505,750 ...     video memory: fine picture, 104,976 trytes,
 +1,610,726         59,049 trytes of room (the graphics picture at +1,614,006 is in it),
 +1,669,775         text pages (4,374 trytes each: 3 consoles)

 +2,391,485         bottom of the upper RAM (UPPER_LOW): programs and blocks that do not fit
                    into the user heap, in the same order. The caches do not keep it
 +7,174,453         top of the upper RAM (UPPER_HIGH)
```

The kernel protects memory with the page guard of the processor. Memory is given to programs in whole pages of 729 trytes. An ordinary program may read and write its own pages, pages that everybody may use and video memory, and may read the memory of the system. It is stopped if it reaches anywhere else, or if it uses an instruction that belongs to the kernel. A trusted program may do everything; a program says so with `asm(".equ __trusted, 1");` and nobody checks the claim, so the protection is against mistakes. The system calls refuse buffers that the program may not use itself. See [kernel.md](kernel.md), "Memory protection".

## From reset to prompt

```mermaid
flowchart TD
    A[Reset: processor starts in ROM] --> B[BIOS: POST, memory test]
    B --> C[BIOS reads sector 0 of the disk to -790000]
    C --> D{signature TF at offset 9?}
    D -- no --> X[BIOS shows a message, waits for a key, tries again]
    D -- yes --> E[boot.asm: read kernel sectors named in the parameter block, flush caches]
    E --> F[jump to the kernel entry in trap.asm: _start]
    F --> G[zero bss, set vector table, boot stack becomes idle stack]
    G --> H[kmain: mem_init, sched_init, con_init, disk_init, irq_init]
    H --> I[create process 1, SYSTEM]
    I --> J[system_process: mount C:, print banner]
    J --> K[start COMMAND.EXE on each of 3 consoles]
    K --> L[first shell runs AUTOEXEC.BAT, prints prompt]
```

1. **BIOS** (`os/bios/bios.asm`; what else the ROM can do is on [its own page](bios.md)). The processor starts at the centre of the ROM with interrupts off. The BIOS runs a power-on self-test and writes its progress to the POST port: 1 processor (checks that adding 1 to the largest word wraps), 2 enough memory for a stack, 3 screen, 4 all memory (one word in every 729 trytes gets a pattern and its inverse; the upper RAM comes last, and is left out when it is not there), 5 disk, 6 boot sector, 7 jump. A negative code means that test failed. It draws a title, the memory count and the drive size on the screen, reads sector 0 into `-790000`, checks that the trytes at offsets 9 and 10 are `TF` and that the first tryte is not zero, empties the instruction cache and jumps to `-790000`. With no disk, an unreadable disk or no signature it shows "There is no disk in the drive.", "The disk cannot be read." or "This disk holds no system.", waits for a key and tries again. TernDOS never calls back into the BIOS.
2. **Boot sector** (`os/boot/boot.asm`). Sector 0 holds the TFS parameter block (see [file-system.md](file-system.md)). The boot code reads the kernel's sectors, whose first sector number, count, load address and entry address are in that block, in one transfer, flushes the processor's caches (it has just written code as data), and jumps to the entry. It writes POST codes 20 and 21 around the read.
3. **Kernel start** (`_start` in `os/kernel/trap.asm`). POST code 30. It zeroes the kernel's bss, points the interrupt vector register at the table, makes the boot stack the idle stack, and calls `kmain` (`os/kernel/main.c`).
4. **`kmain`** sets up memory (`mem_init`), the scheduler (`sched_init`), the consoles (`con_init`), then POST 31, the disk (`disk_init`), the interrupt controller and timer (`irq_init`), POST 32. It creates the first real process, `SYSTEM` (pid 1), then becomes process 0, `IDLE`.
5. **`SYSTEM`** (`system_process` in `main.c`) is a kernel process, not a program from disk. POST 33, it mounts drive C, prints the banner (`TernDOS 1.0  for the TERN-1`, memory and disk figures), POST 34. Then it loops every quarter of a second: for each of the three consoles it checks whether that console has a shell and starts `C:\COMMAND.EXE` if not (`look_after_shell`); it flushes the disk cache when it is due (`look_after_disk`).
6. **The shells** are started by the kernel without any environment (the very first one on console 0 with the argument `/P`). A shell that finds no `COMSPEC` in its environment knows it was started by the kernel: it sets `COMSPEC`, `PATH` and `PROMPT`, and the one with `/P` runs `C:\AUTOEXEC.BAT`. A shell that ends is replaced within a quarter of a second, without `/P`, so `EXIT` on screen 1 does not show the welcome text again. If `COMMAND.EXE` cannot be started, the console shows `C:\COMMAND.EXE could not be started, error n. Press a key to try again.` The shells on consoles 1 and 2 print a one-line greeting (`TernDOS, screen 2 of 3. Alt+F1, Alt+F2 and Alt+F3 switch between them.`) and wait.

What a boot looks like (`tern run ... --seconds 2`):

```
TernDOS 1.0  for the TERN-1
5579766 trytes of memory free, 5856 of 19683 disk sectors free

TernDOS 1.0 on a TERN-1: T18 processor, 18-trit words, balanced ternary

Welcome! This computer thinks in three states: minus, zero and plus.
Four things to try:

   CALC 42 + 0t1T0      a sum in decimal and in balanced ternary
   DIR C:\SAMPLES       small programs, with their source code
   WIN                  a desktop with windows, icons and the mouse
   HELP                 all commands, and what they do

C:\>
```

The processes after boot, from `PS` (see [shell.md](shell.md)):

```
  Pid Parent Screen State      Address     Size   CPU time  Name
    0      0      1 ready            0        0       0.00  IDLE
    1      0      1 sleeping         0        0       0.28  SYSTEM
    2      1      1 waiting     743953    52738       0.13  COMMAND
    3      1      2 sleeping    690736    52733       0.00  COMMAND
    4      1      3 sleeping    637519    52733       0.01  COMMAND
    6      2      1 running     626584    10403       0.03  PS
```

Three shells, one for each console (Alt+F1, Alt+F2 and Alt+F3 switch between them). The shell on console 0 is `waiting` because it is waiting for `PS` to end. Addresses are high because programs are placed from the top of RAM downwards.

## Where to read next

| You want to... | Read |
|---|---|
| Use the system: commands, pipes, batch files, wildcards | [shell.md](shell.md) |
| Program in BASIC: the prompt, the language, the number format, how it works | [basic.md](basic.md) |
| Use windows and the file manager (`DESK`, `FILES`), or write a program that runs in a window | [desk.md](desk.md) |
| Use the graphical desktop `WIN`, or see how a window system works, from the mouse to a button | [win.md](win.md) |
| Write a program | [writing-programs.md](writing-programs.md), then [c-library.md](c-library.md) |
| Look up a function or header | [c-library.md](c-library.md) |
| Look up a system call, its numbers and errors | [system-calls.md](system-calls.md) |
| Understand or change the kernel | [kernel.md](kernel.md) |
| Understand the disk format, or repair a disk by hand | [file-system.md](file-system.md) |
| Look up the processor, the devices, the compiler | `docs/spec/01-isa.md`, `02-machine.md`, `03-toolchain.md` |

## Conventions in these pages

- Spelling is British ("colour"), as in the source comments.
- A trit is written `T` for -1, `0`, `1`. `0t1T0` is a balanced-ternary literal (1·9 - 1·3 + 0 = 6); `0z...` is base 27 with digits `M..Z 0..9 A..D` for -13..13; `0x...` is hexadecimal.
- "Sector" and "cluster" are the same size on TFS: 729 trytes.
- Errors are negative numbers named `E_...`; the full table is in [system-calls.md](system-calls.md).
- Output blocks are pasted from real runs. A line saying "(shortened)" marks where long output was cut.
