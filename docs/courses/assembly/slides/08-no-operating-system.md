# Week 8: A program without an operating system

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

Everything so far had a helper: `tern run --bare` set up the stack, or TernDOS did. Today the helper goes. You write the first thing the machine runs after the reset.

> **Notes.** Reading: [Programs without an operating system](../../../book/3-programming/bare.md). Lab: [Lab 8](../labs/08-no-operating-system.md). The project is due at the end of this week or the next; see [the project](../project/project.md).

## Try it first

You press the power button of a computer. There is no program in memory yet. What must exist already, and where, so that the first instruction can be fetched?

> **Notes.** Something that does not forget when the power goes: a ROM. At power-on `PC` is the middle of the ROM, -1,594,323. In the machine of this course the ROM holds the BIOS.

## The map of the machine

| Region | Centre | What it holds |
|---|---|---|
| RAM | 0 | 1,594,323 trytes: your program and its data |
| ROM | -1,594,323 | 19,683 trytes: the BIOS, the first program that runs |
| video memory | +1,594,323 | 177,147 trytes: the screen |
| upper RAM | +4,782,969 | 4,782,969 trytes for programs |

Reads from nowhere return 0. Writes to ROM or to nowhere are ignored. The text screen is 80 × 25 places of two trytes: the character and its colours.

## Three ways to start a program

| Way | Command | What starts first |
|---|---|---|
| directly | `tern run --bare prog.asm` | your program, on an empty machine |
| a boot disk | `tern bootable prog.asm -o prog.tfs` then `tern run prog.tfs` | the BIOS, then the boot sector, then your program |
| a ROM | `tern bootable prog.asm --rom -o prog.trytes` then `tern run --rom prog.trytes` | your program in place of the BIOS |

```text
$ tern bootable counter.asm -o counter.tfs
counter.tfs: starts counter.asm, 370 trytes from address 1000
```

> **Compare with binary.** A PC does the same: firmware in ROM, a boot sector at the first sector of the disk, a loader after it. The ternary machine has no old history to carry (no real-mode, no legacy boot), which is why this chain is so short.

> **Notes.** Do not claim a short chain is better; it is what you get from a design made for teaching.

## The program of the project: a counter

```asm
; counter.asm - a program without an operating system: the timer ticks, the screen shows the count
        .equ SCREEN, 1594323            ; the upper left corner of the text screen
        .equ ROW,    80 * 2             ; trytes in one line of the screen
        .equ PERIOD, 50000              ; cycles between two ticks: 100 ticks a second at 5 MHz
        .equ PENDING, 9
        .equ ENABLE, 10
        .equ RELOAD, 19
        .equ CONTROL, 20
        .equ VECTORS, 1458              ; a multiple of 729
        .equ WHITE,  13 + 27 * -13      ; white letters on black

_start:
        MOV   X, SCREEN                 ; blank the whole screen first
        MOV   A, ' ' + 19683 * WHITE
        MOV   B, 80 * 25
clear:
        ST    [X]+, A
        DJNZ  B, clear
        MOV   A, VECTORS
        MTS   IVEC, A
        MOV   A, 1
        OUT   ENABLE, A                 ; the timer (line 0) may interrupt
        MOV   B, PERIOD
        OUT   RELOAD, B
        OUT   CONTROL, A                ; the timer runs
        EI
main:
        HLT                             ; sleep until a tick comes
        LD    A, [ticks]
        MOV   Y, SCREEN + ROW * 5 + 2 * 20 + 2 * 5     ; last digit of the number: line 5, column 25
        MOV   C, 6                      ; six digits
digit:
        MOV   B, A
        MOD   B, 10                     ; B = the last decimal digit
        ADD   B, '0'
        STT   [Y], B
        SUB   Y, 2
        DIV   A, 10
        DJNZ  C, digit
        JMP   main

tick:
        PUSH  A
        LD    A, [ticks]
        ADD   A, 1
        ST    [ticks], A
        MOV   A, 1
        OUT   PENDING, A                ; line 0 is dealt with
        POP   A
        RETI

ticks:  .word 0

        .org  VECTORS - 90              ; line 0 is vector -10, nine trytes each
        JMP   tick
```

A screen that clears itself, a timer that ticks a hundred times a second, a handler that counts, a main loop that sleeps and writes the number in decimal.

## Running it three ways

```text
$ tern run --bare counter.asm --seconds 1
Screen:
                    000099
```

From a disk: after the BIOS has finished (about a second of machine time), the number runs on:

```text
$ tern bootable counter.asm -o counter.tfs
$ tern run counter.tfs --seconds 8
                    000673
```

The count is less than 800: the BIOS used the first part of the time, and the number is the ticks since your program started.

> **Notes.** The number 673 comes from our own run of 8 seconds; the BIOS test takes about 1.3 s. Your number will be near that, not equal.

## Writing a number as digits

The screen takes characters, not numbers. To write 673 you divide by ten, again and again, and keep the remainders:

```asm
digit:
        MOV   B, A
        MOD   B, 10             ; the last decimal digit
        ADD   B, '0'            ; as a character
        STT   [Y], B            ; written on the screen
        SUB   Y, 2              ; one place to the left
        DIV   A, 10
        DJNZ  C, digit
```

`MOD` and `DIV` cost 20 cycles each; for six digits, 240 cycles per update. That is a reason a real system keeps decimal in a table.

> **Compare with binary.** The same division by 10 is the same loop in binary. The only ternary part is that `MOD 10` has nothing to do with the base, so there is no saving from the number system: a ternary machine makes decimal output as costly as any other. The chapter on decimal digits (week 5) is the way to avoid it.

## What the operating system was doing for you

| You wrote | An OS does it by calls |
|---|---|
| a table of vectors | the kernel sets it, once, for everybody |
| the timer and its handler | the kernel owns the timer and gives out slices of time |
| the screen as memory | `WRITE` and windows |
| the end of the program | `EXIT` |
| nothing else on the machine | many programs, protected from each other |

In the next course, operating systems, you build that table from the other side.

## What you can do now

- write a program that starts on an empty machine, or on a boot disk
- set up the vectors, the timer and the screen yourself
- write a number on the screen without a library
- say what an operating system adds, and what it costs

> **Notes.** Hand out the project and its rubric. The exam covers weeks 1 to 8.
