# Programs without an operating system

**Level:** Advanced (college and up). Readable after [Assembly 3](asm-3-interrupts-and-big-numbers.md).
**You need:** assembly ([Assembly 1](asm-1-first-instructions.md) to [3](asm-3-interrupts-and-big-numbers.md)) and the ports ([Tern C 4](c-4-hardware.md)).

TernDOS is a program like any other. Underneath it, the machine is a processor, memory and devices, and a program may be written to run on that and nothing else. That is what this chapter is about: you write all of it, down to the letters on the screen. It is also the best way to see what an operating system is *for*.

The folder `os/bare/` of the repository holds six such programs: `ADD`, `SUM`, `HELLO`, `DMA`, `BLINK` and `PAGES`. This chapter runs them.

Since 2026-12-31 there is a middle way, too: the ROM has services for text, keys, sectors, time and sound, and starts programs in C from `C:\BOOT` without TernDOS. See [the BIOS](../../os/bios.md). This chapter does without even that. In TernDOS, [`BOOTABLE`](../../os/bios.md#a-disk-of-its-own) makes the disks and ROMs of this chapter from an `.EXE`.

## 1. Three ways to run a bare program

| Command | What happens |
|---|---|
| `tern run --bare prog.asm` | The simulator puts the program at address 1000 on an empty machine, with no interrupts and `SP` just below the program, and runs it until `HLT` with interrupts off. It prints the registers, and the screen if anything is on it. |
| `tern bootable prog.asm -o prog.tfs`, then `tern run prog.tfs` | Makes a disk whose boot sector loads *your* program instead of TernDOS. The machine goes through the normal start (the BIOS tests the memory), then starts your program. |
| `tern bootable prog.asm --rom -o prog.trytes`, then `tern run --rom prog.trytes` | Makes a ROM that *replaces* the BIOS. The program is copied to RAM and started at once. |

The same program in all three ways. This is `os/bare/HELLO.ASM`:

```asm
; Writes a greeting on the screen
; Without a system there is nobody to print for you. Each place of the screen is
; two trytes of video memory: the character, then its colours.
        .equ SCREEN, 1594323            ; the upper left corner after a reset
        .equ WHITE,  13 + 27 * -13      ; white letters on black
        .equ CELLS,  80 * 25

_start:
        MOV   X, SCREEN                 ; blanks everywhere
        MOV   A, ' ' + 19683 * WHITE    ; both trytes of a place in one word
        MOV   B, CELLS
clear:
        ST    [X]+, A
        DJNZ  B, clear

        MOV   X, greeting
        MOV   Y, SCREEN + 2 * (80 * 12 + 27)    ; line 12, column 27
letter:
        LDT   A, [X]+
        CMP   A, 0                      ; a 0 ends the text
        JEQ   done
        STT   [Y], A                    ; only the character, the colours stay
        ADD   Y, 2
        JMP   letter
done:
        HLT

greeting:
        .asciz "Hello from a bare machine!"
```

Directly:

```text
$ tern run --bare os/bare/HELLO.ASM
The program has ended after 4,165 instructions and 8,324 cycles.

A                 0  000 000 000 000 000 000  000000
...
Screen:
                           Hello from a bare machine!
```

As a boot disk (the program is 55 trytes):

```text
$ tern bootable os/bare/HELLO.ASM -o hello.tfs
hello.tfs: starts HELLO.ASM, 55 trytes from address 1000
$ tern run hello.tfs --seconds 4
                           Hello from a bare machine!
[4,784,681 instructions, 6,318,741 cycles, 1.19 s]
```

The numbers in brackets include the whole start and the rest of the four seconds, so they cannot be compared with the direct run. What the boot does before your program starts can be seen by stopping the machine early: after one second of machine time the screen still shows the BIOS test (*Processor 5,000 kHz*, *Memory 6,377,292 trytes OK*, *Drive C: 19,683 sectors*). Then the BIOS finds the disk, reads sector 0 and jumps to it. That is the boot, and it is the subject of [Part 5](../5-inside/README.md).

As a ROM:

```text
$ tern bootable os/bare/HELLO.ASM --rom -o hello.trytes
hello.trytes: starts HELLO.ASM, 55 trytes from address 1000
$ tern run --rom hello.trytes --seconds 1
                           Hello from a bare machine!
[4,346 instructions, 8,753 cycles, 0.03 s]
```

With the ROM the first instruction of the BIOS is already yours: 4,346 instructions, almost as few as in the direct run.

## 2. What is where

An address is a word. The address space has four parts (from [the instruction set page](../../toolchain/instruction-set.md#memory-and-addressing)):

| Region | Centre | Range | Size |
|---|---|---|---|
| RAM | 0 | -797,161 to +797,161 | 1,594,323 trytes |
| ROM | -1,594,323 | centre ± 9,841 | 19,683 trytes |
| Video memory | +1,594,323 | centre ± 88,573 | 177,147 trytes |
| Upper RAM | +4,782,969 | 2,391,485 to 7,174,453 | 4,782,969 trytes |

Reads from nowhere return 0. Writes to ROM or to nowhere are ignored. At power-on, `PC` is the middle of the ROM, -1,594,323: the first instruction the processor runs is the first of the BIOS. A bare program may be loaded into the upper RAM as well; it is slower there only with the small caches, which do not keep it. By habit negative RAM belongs to the system and positive RAM to programs. TernDOS never hands out address 0, so a null pointer is always an error.

The screen in text mode is 80 × 25 places of **two trytes**: the character and the colours. HELLO calculates `SCREEN + 2 * (80 * 12 + 27)` for line 12, column 27, and writes only the character tryte with `STT`. The colours are a number from -13 to 13 for foreground and for background (here `13 + 27 * -13`: white letters, black background).

## 3. Talking to a chip: the block mover

The most direct way to see ports at work is `os/bare/DMA.ASM`. It switches to graphics, fills the picture with a colour, draws a rectangle (50 rows of 80 pixels), gives the top 8 rows another colour, **copies** the rectangle to another place and finally **looks for** the first pixel that is not background. All of it is done by the block mover chip, which takes the bus and moves 3 trytes at a time. The program only writes orders to ports and asks `STATUS` whether the chip is ready:

```asm
        MOV   A, BACK                   ; the whole picture is one long row
        OUT   VALUE, A
        MOV   A, SCREEN
        OUT   TO, A
        MOV   A, 243 * 162
        OUT   COUNT, A
        MOV   A, 4
        OUT   MOVER, A                  ; 4: fill
wait1:  IN    A, STATUS
        CMP   A, 0
        JGT   wait1                     ; + while it works, then 0
```

The orders: `1` copies, `4` fills, `-5` looks for a tryte that is not `VALUE`. A rectangle is `COUNT` trytes in a row, `ROWS` rows, and `TO_STEP` / `FROM_STEP` the extra distance from the end of one row to the start of the next (the picture is 243 trytes wide, a rectangle 80 wide, so 243 - 80). In C the same chip is `dos_blockmove` ([Tern C 4](c-4-hardware.md)).

The picture is graphics, so a run prints `Screen: (graphics)` and the registers. The last instructions of the program do the search, and `A` is the position of the first pixel that is not background, which is the corner of the rectangle:

```text
$ tern run --bare os/bare/DMA.ASM
The program has ended after 6,109 instructions and 79,079 cycles.

A         1,599,213  000 0+0 000 +-+ -0+ 0+0  0307S3
...
Screen:
(graphics)
```

`1,599,213` is `SCREEN + 243 * 20 + 30`: line 20, column 30, which is exactly where the program drew the rectangle (`FIRST` in its source). 6,109 instructions and 79,079 cycles filled 39,366 pixels, copied a 4,000-pixel rectangle, and searched. In the web page, open the **Video** view while it runs to see the rectangles.

## 4. A device that interrupts: BLINK

`os/bare/BLINK.ASM` makes pin 0 change level every tenth of a second:

```text
$ tern run --bare os/bare/BLINK.ASM --seconds 0.5
The program still runs after 0.5 seconds of machine time. --seconds gives it more.
```

It never ends, so the run is cut off after half a second of machine time. The program sets `IVEC`, enables line 0 of the interrupt controller, starts the timer with a period of 500,000 cycles (a tenth of a second at 5 MHz), executes `EI`, and then sleeps in a loop of `HLT` and `JMP`. Everything else happens in the handler: it writes the next level to the pin, negates it and acknowledges the interrupt. It is the program of [Assembly 3](asm-3-interrupts-and-big-numbers.md) with a real job. Open the **Pins** view to see pin A0 blink. (Not checked in the browser for this book; the register B of the cut-off run holds 500,000, the period.)

## 5. Eight pages in three frames: PAGES

A program may think that it has more memory than the machine has. `os/bare/PAGES.ASM` is a very small kernel and a program in one file. The program uses **virtual addresses**: it writes 72 numbers into eight pages of 729 trytes and adds them up. The kernel has only three frames of real memory for these eight pages. Every time the program touches a page that is not in a frame, the processor traps (vector −4, −5 or −6), the kernel puts a page into a frame, and writes the old one back to the "disk" if it changed. The upper RAM plays the disk. The program then runs the same instruction again, and does not know what has happened.

```text
$ tern run --bare os/bare/PAGES.ASM
The program has ended after 55,461 instructions and 125,447 cycles.
...
Screen:
A  D  G  B  E  H
 B  E  H  C  F
  C  F  A  D  G
```

The screen has one row for each frame and one letter for each page that came into it. Read it column by column: A, B and C find empty frames, D takes the place of A, E the place of B, and so on. The program itself is 678 instructions. All the others, 54,783 of them, are the kernel bringing pages: 16 pages in, 8 written back, 41 traps. That is the price of having more memory than there is, and it is why a real computer keeps the pages that a program needs often, and why a **better rule** than "first in, first out" helps: here the next page needed is always the one that has just left.

To use it, the program sets bit **MAP** of the register `CFG` (value 729), and the kernel enters pages into the guard with `MTS CYC` (the frame) and `MTS CAUSE` (page and right). [Part 5, chapter 4](../5-inside/04-memory-and-protection.md#virtual-memory-the-same-guard-but-it-changes-the-address) explains what the hardware does, and [the hardware page](../../hardware/virtual-memory.md) has the circuit. TernDOS does not use any of this: a mapped program runs one instruction at a time, and nearly four times slower.

## 6. Why TernDOS exists

Everything in this chapter was in one process, with every device at your disposal, and nobody else on the machine. What does an operating system add?

| Without a system | With TernDOS |
|---|---|
| you write the letters into video memory | `printf`, windows, three consoles |
| you talk to the disk by sectors | files and folders |
| your program owns the processor | many programs take turns, and can be stopped |
| a stray write ruins everything | the page guard stops a program that touches foreign memory |
| one program at a time | pipes, threads, mutexes |

It is an *economy*: each of these things costs processor time, and TernDOS pays it so that you can write `fopen`. [Part 5](../5-inside/README.md) shows how.

## Exercises

1. How many trytes of video memory does one text line need?
2. In `HELLO.ASM`, which instruction writes the 'H'? How does it avoid disturbing the colours?
3. Why can the 4,784,681 instructions of the disk run not be compared with the 4,165 of the direct run?
4. `DMA.ASM` waits with `JGT wait1`. What does `STATUS` hold while the chip works, and afterwards?
5. A program for `tern bootable` ends with `HLT`. What would a TernDOS program have to call instead?

**Answers**

1. 160: 80 places of two trytes.
2. `STT [Y], A` stores one tryte, the character; the colour tryte next to it is not written, so it stays white-on-black from the clear before.
3. They cannot be compared: the first counts the whole start (BIOS, memory test, boot sector) and everything until the run was cut off after four seconds; the second starts at your first instruction on an empty machine and ends at `HLT`.
4. While it works `STATUS` is positive; when it has finished it is 0. The loop `IN`, `CMP A, 0`, `JGT` repeats while it is positive.
5. The system call `EXIT` (number 1) with the exit code in `B`, as in `HI.ASM` ([Assembly 1](asm-1-first-instructions.md)).

Next: [The samples tour](samples.md).
