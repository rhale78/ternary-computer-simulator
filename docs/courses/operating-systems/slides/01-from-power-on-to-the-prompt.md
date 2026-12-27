# Week 1: From power-on to the prompt

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

When you press the power button there is no operating system. There is a processor, a chip with a program in it, and a disk. This lesson follows what happens until the prompt `C:\>` is there, and says what an operating system is for.

> **Notes.** Reading: [Power on: BIOS and boot](../../../book/5-inside/01-power-on.md). Lab: [Lab 1](../labs/01-from-power-on-to-the-prompt.md). The course assumes the [assembly course](../../assembly/README.md) or the same knowledge: registers, the stack, traps, interrupts. Students who have no assembly can still follow, but the lab on the kernel source needs the idea of a system call.

## Try it first

Run the machine for a very short time and look at the screen. Then for longer. In the web page press Reset and watch; on the command line:

```text
$ tern run disk.tfs --seconds 0.3




                   █████  █████  ████   █   █         ██
                     █    █      █   █  ██  █          █
                     █    ████   ████   █ █ █  ████    █
                     █    █      █  █   █  ██          █
                     █    █████  █   █  █   █         ███

             ▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄


             Processor       5,000 kHz, T18, 18 balanced trits
```

What has the machine done at this point? What has it not done yet?

> **Notes.** The memory test is counting up: the BIOS is still running. Nothing of TernDOS exists yet. Let them guess how long the whole start takes, then show the next slide.

## What is an operating system for?

| Without | With |
|---|---|
| one program, owns everything | many programs take turns |
| a program writes into video memory | a program asks to print |
| a program talks to the disk by sectors | files and folders |
| a stray write ruins everything | a stray write stops that program |

Three jobs: **share** the machine, **hide** its details, **protect** programs from each other and the machine from programs.

> **Compare with binary.** The jobs are the same on every computer, and so are most of the ideas of this course. What is TERN-1's own is the machine under them, and in a few places (memory protection by one trit, the rounding of a shift) the machine makes a small thing simpler or longer. The course says where.

> **Notes.** This is a good place to say what the course is not: TernDOS is built to be understood, not to be fast or safe against bad people. The kernel is about 10,000 lines of Tern C and assembly; you will read parts of it.

## The chain

```mermaid
flowchart LR
    R[reset: PC is in the ROM] --> B[BIOS: tests, finds the disk]
    B --> S[boot sector: loads the kernel]
    S --> K[kernel: sets up, starts SYSTEM]
    K --> Y[SYSTEM: mounts C:, starts the shells]
    Y --> P[the shell: C:\> prompt]
```

Each link knows only the next one. The BIOS does not know what a file is; the boot sector does not know what a process is.

## The BIOS

Seven steps (the book has the full list): the processor adds and compares, the first memory is written and read back, the screen is cleared and the name drawn, **all** the memory is tested, the disk is asked, the boot sector is read, and the processor jumps to it.

```text
$ tern run disk.tfs --seconds 1




                   █████  █████  ████   █   █         ██
                     █    █      █   █  ██  █          █
                     █    ████   ████   █ █ █  ████    █
                     █    █      █  █   █  ██          █
                     █    █████  █   █  █   █         ███

             ▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄


             Processor       5,000 kHz, T18, 18 balanced trits
```

After one second the memory test is done (6,377,292 trytes, ok) and the drive is found. After three seconds of machine time the prompt `C:\>` is there.

> **Notes.** The BIOS lives in 10,810 trytes of ROM (`tern build` prints the number). It is the only code that the processor ever finds without help.

## The boot sector and the kernel

The disk starts with a block of numbers (sector 0): a jump, the letters `TF`, where the file system is, **where the kernel is** and how big (66 sectors in this build), where to load it, and where to start.

```text
$ tern disk ls disk.tfs
BIN                   <DIR>  2026-12-27 02:11:51
HELP                  <DIR>  2026-12-27 02:06:12
LIB                   <DIR>  2026-12-27 02:06:12
SAMPLES               <DIR>  2026-12-27 02:06:12
AUTOEXEC.BAT            524  2026-12-27 02:06:12
COMMAND.EXE           34554  2026-12-27 02:11:51
README.TXT             2001  2026-12-27 02:06:12
7 entries, 11451 of 19683 sectors free, volume TERNDOS
```

The kernel is not a file you can see: it sits in sectors 55 and up, outside the file system. That is why the boot sector can load it before any file system code exists.

> **Notes.** The `ls` shows files of the file system, which starts after. The kernel's place comes from the boot block. Ask: why is the kernel outside the file system? (Because the code that reads a file system is part of the kernel.)

## The kernel starts

| Step | Who | What |
|---|---|---|
| 1 | `_start` (assembly) | sets the vector table, the stack |
| 2 | `kmain` | memory, devices, interrupts on |
| 3 | `SYSTEM` | the first process: mounts C:, runs `AUTOEXEC.BAT`, starts a shell for each of three consoles |
| 4 | the shell | the prompt |

`IDLE` is process 0: what runs when nothing else wants to. `SYSTEM` is process 1. Everything else is started from a file.

```text
  Pid Parent Screen State      Address     Size   CPU time  Name
    0      0      1 ready            0        0       0.05  IDLE
    1      0      1 sleeping         0        0       0.30  SYSTEM
    2      1      1 waiting     741766    54756       0.14  COMMAND
    3      1      2 sleeping    686362    54751       0.00  COMMAND
    4      1      3 sleeping    630958    54751       0.01  COMMAND
    5      2      1 running     618565    12355       0.03  PS
H:\>
```

> **Notes.** The three `COMMAND` lines are the shells of three consoles; Alt+F1, F2, F3 switch between them. `PS` itself is the fifth.

## What you can do now

- name the links from reset to the prompt, and say what each knows
- say what `IDLE` and `SYSTEM` are
- say what an operating system shares, hides and protects
- find the kernel's place on the disk

Next week: the thing the kernel makes most of, the process.
