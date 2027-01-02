# The BIOS

The ROM of the TERN-1 checks the machine and starts TernDOS. Since 2026-12-31 it can do more: it has services for programs, a start menu, a page of settings and a monitor. With it a program runs without any operating system, as on an early personal computer.

Press a key while the computer counts its memory (about a second), or type `RESTART /M` or `RESTART /S` in TernDOS:

| Key | Goes to |
|---|---|
| **Esc** | the start menu |
| **F2** | the settings |

## The start menu

It lists TernDOS, the programs in `C:\BOOT`, the monitor and the settings. Arrows and Enter choose, or the first letter. When a program ends, its exit code is shown, and then the menu comes back.

`C:\BOOT` has two programs to begin with, each with its source: `CLOCK`, and the game `BALANCE`.

## A program of your own

1. Write it in TernDOS, for example `HELLO.C`:

   ```c
   #include <stdio.h>
   #include <bios.h>

   int main(void)
   {
       printf("Nobody is here but me. %d trytes of RAM\n", bios_info(BIOS_RAM));
       bios_sound(0, 440, 9);
       bios_key(1);
       return 0;
   }
   ```

2. `CC HELLO.C -o C:\BOOT\HELLO.EXE`
3. `RESTART /M`, then choose `HELLO`.

The same in assembly, with `ASM HELLO.ASM -o C:\BOOT\HELLO.EXE`:

```asm
_start: MOV   A, 2              ; text
        MOV   B, hello
        MOV   C, 0              ; in the last colour
        INT   16
        MOV   A, 16             ; back to the menu
        MOV   B, 0              ; with this exit code
        INT   16
hello:  .asciz "Nobody is here but me.\n"
```

It is an ordinary `.EXE`. The ROM reads it from the disk, puts it at address 1094, and starts it with its stack behind it. Most of the C library works: `printf`, `gets_s`, `malloc`, strings, floats, `conio.h`, `dos_readkey`, `dos_sleep`, `dos_gettime`. For that the ROM answers the few [system calls](system-calls.md) that they need (`INT 33`, numbers 1, 4, 6 to 9, 14, 15, 30 to 35, 40 to 42, 44, 45, 109). What needs files, other programs or the network gets `E_INVALID`.

**Nothing protects the machine.** The program runs in kernel mode: all ports, all memory and all interrupts are open to it. A wrong instruction ends in the monitor. A wrong `bios_write` can destroy the files on the disk.

Under TernDOS such a program is stopped at its first call of the ROM: `a call of the ROM (RESTART /M)`.

## A disk of its own

`BOOTABLE` makes a disk that starts one program when the computer is switched on. TernDOS is not on it.

| Command | Makes | What the program has |
|---|---|---|
| `BOOTABLE HELLO.EXE` | `HELLO.TFS`: the program in `C:\BOOT`, and settings that start it | the services of the ROM, and so most of the C library |
| `BOOTABLE HELLO.EXE /B` | `HELLO.TFS`: the boot sector loads the program to address 1000 | nothing. For assembly that does everything itself |
| `BOOTABLE HELLO.EXE /R` | `HELLO.TRYTES`: a ROM in place of the BIOS, with room for 9,842 trytes | nothing |

`/A address` chooses another address with `/B` and `/R`. The disk has just the sectors it needs, some 300. This computer has one drive, and its disk stays as it is, so the new one is started on the host. With a shared folder as drive H:

1. `BOOTABLE HELLO.EXE H:\HELLO.TFS`
2. on the host, in that folder: `tern run HELLO.TFS`, or `tern run --rom HELLO.TRYTES`

`tern bootable` makes the kinds `/B` and `/R` on the host, also from assembly directly ([programs without an operating system](../book/3-programming/bare.md)).

## The services

`INT 16`, with the number in A and the arguments in B, C and D; the answer comes back in A, and all other registers stay. In C there is a function for each, in `bios.h`.

| A | In C | Does |
|---|---|---|
| 0 | `bios_info(what)` | 0 the version (1), 1 the clock in kHz, 2 trytes of RAM, 3 of upper RAM, 4 sectors of the disk, 5 where the free memory behind the program begins |
| 1 | `bios_char(c, color)` | writes a character at the cursor, which goes on. `\n \r \b \t` work; at the end of the screen it scrolls. A colour of 0 means the last one |
| 2 | `bios_text(text, color)` | the same with a text that ends with 0 |
| 3 | `bios_cursor(col, row)` | puts the cursor there; with -1 as column it gives 80 · row + column |
| 4 | `bios_clear(color)` | clears the screen |
| 5 | `bios_key(wait)` | a key as the keyboard sends it ([keyboard](../spec/02-machine.md#k3-keyboard-base-27)); with `wait` 0 it gives 0 when there is none |
| 6 | `bios_held(code)` | 1 while this key is down |
| 7, 8 | `bios_read(sector, to, count)`, `bios_write(...)` | sectors of 729 trytes. 0, or -1 when there is no such sector |
| 9, 10 | `bios_time(&t)`, `bios_settime(&t)` | date and time of the clock chip |
| 11 | `bios_wait(ms)` | waits |
| 12 | `bios_millis()` | milliseconds since the machine was switched on |
| 13 | `bios_sound(voice, hertz, volume)` | until 0 hertz |
| 14 | `bios_random()` | a random word |
| 15 | `bios_shape(shape)` | cursor: -1 hidden, 0 underline, 1 block |
| 16 | `bios_exit(code)` | back to the menu |
| 17 | `bios_power(what)` | 1 off, 2 start again |

A program that wants interrupts sets its own table with `MTS IVEC`; the services are gone then. `bios_exit` has to come before that, or `bios_power(2)` at the end.

## Settings

| Line | Values |
|---|---|
| Start with | TernDOS, the start menu, the monitor, or one of the programs |
| Memory test | all of it, or short: then the ROM only looks whether the upper RAM is there, and the start is about half a second faster |
| Tone when ready | on, off |
| Date, Time | typed as 2026-12-31 and 23:59. They go into the clock chip at once |

F10 saves, Esc does not. They stand in sector 0 of the disk from tryte 700 on, behind the boot code. An update of the system keeps them.

If a program starts at once and does not end: press Esc or F2 during the next start.

## The monitor

The monitor looks into the memory, as the ROMs of home computers did around 1980.

| Order | Does |
|---|---|
| `d address [count]` | shows trytes as numbers and letters; without an address it goes on |
| `t address [count]` | shows them as trits |
| `w address n n n ...` | writes trytes |
| `r` | the registers of the program that was stopped |
| `g address` | runs the code there until its `RET`, and shows A |
| `s sector address` | reads a sector of the disk to this address |
| `q` | the start menu |

Numbers are decimal or ternary: `72`, `-5`, `0t+0-`. To write a small program by hand, take its trytes from a listing of `ASM -l`.

## How it is made

| File | |
|---|---|
| `os/bios/bios.asm` | the start, the table of vectors, the way into the services |
| `service.c`, `screen.c`, `load.c`, `menu.c`, `monitor.c` | the rest, in Tern C; `rom.h` says what they share |
| `os/lib/bios.h`, `bios.c`, `biosint.asm` | the functions for programs |
| `os/alone/` | the programs in `C:\BOOT` |
| `os/bin/bootable/` | `BOOTABLE` |

A ROM cannot be written to, so the C files have no variables of their own, only constants. What changes is in one struct at the low end of the RAM (`VARS`, from -797,000 on), and the builder refuses a ROM with anything else. 

The ROM has two halves, because the processor starts at its centre, -1,594,323:

| From | What | Free |
|---|---|---|
| -1,604,164 | the part in C | 2,572 trytes behind it |
| -1,595,250 | the table of vectors; `IVEC` has to be a multiple of 729 | |
| -1,594,323 | the start code in assembly, the functions of the C library, all texts and constants | 7,317 trytes behind them |

When the lower half is full, the assembler says so (`.org ... goes back`). Then one of the C files goes behind `bios.asm` in `SystemBuilder.BuildRom`.

Keys other than Esc and F2 that are typed during the start are left in the memory (`TYPED`, from -797,160 on), and the kernel takes them from there, as the early PCs did it with the keyboard buffer of their BIOS.

TernDOS does not use the services: it has drivers of its own, with interrupts, for many programs at once. Before the ROM jumps to the boot sector it sets `IVEC` back to 0, as after a reset. A program that starts from a boot disk of its own (`tern bootable`) gets the services with `MOV A, -1595052` and `MTS IVEC, A`.
