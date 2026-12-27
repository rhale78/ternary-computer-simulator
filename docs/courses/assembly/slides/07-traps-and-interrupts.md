# Week 7: Traps and interrupts

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

Something happens that the program did not plan: a division by zero, a call to the system, a timer that runs out. The processor stops what it does, runs a piece of code that somebody else wrote, and goes back as if nothing had happened.

> **Notes.** Reading: [Assembly 3](../../../book/3-programming/asm-3-interrupts-and-big-numbers.md), sections 1 and 2, and [the instruction set page](../../../toolchain/instruction-set.md#traps-and-interrupts). Lab: [Lab 7](../labs/07-traps-and-interrupts.md). Programs run bare: nobody else is there to set the table of handlers.

## Try it first

What should a processor do when your program divides by zero? Write three possible answers. Then think about which a real system would choose, and who should decide.

> **Notes.** Typical answers: stop, give 0, give an error code, call a function of the program. The last is what the T18 does, with a function that the *system* has chosen. Who decides is the rest of the lesson.

## The same steps every time

On a trap the processor does four things:

1. saves the address of the instruction to go back to in `EPC`, the flags in `EFL`, and the number of the trap in `CAUSE`
2. sets `I` (interrupts allowed) and `M` (mode) to -1: kernel mode, no more interrupts
3. jumps to `IVEC + 9 × n`, where `n` is the vector number and `IVEC` is the start of a table
4. the handler runs, and `RETI` puts `EPC` back into `PC` and `EFL` into the flags

| Vector | Cause |
|---|---|
| -1 | illegal instruction |
| -2 | division by zero |
| -3 | an instruction that an ordinary program may not use |
| -4, -5 | page guard |
| -10 - line | hardware interrupt on line 0 to 8 |
| 1 to 40 | `INT n` |

> **Compare with binary.** Every processor has this: a table of vectors and a return instruction. What differs is detail, such as the size of a slot (here 9 trytes) and the number of the vector. Nothing of this is ternary; it is the idea of an operating system.

> **Notes.** The `INT 33` of last week is vector 33. Say it twice.

## A handler of your own

```asm
; cause.asm - two mistakes on purpose, one handler that writes down what happened and goes on
        .equ VECTORS, 2187              ; a multiple of 729

_start:
        MOV   A, VECTORS
        MTS   IVEC, A
        MOV   B, 0                      ; B counts the traps
        MOV   X, 0                      ; X holds the CAUSE of the last one
        .tryte 0                        ; an illegal instruction: vector -1
        MOV   A, 10
        MOV   Y, 0
        DIV   A, Y                      ; division by zero: vector -2
        MOV   C, 1                      ; reached: both handlers skip the bad instruction
        HLT

        .org  VECTORS - 18              ; vector -2
        JMP   handler
        .org  VECTORS - 9               ; vector -1
        JMP   handler

        .org  3000                      ; the handler itself, away from the table
handler:
        MFS   X, CAUSE                  ; which trap was it?
        ADD   B, 1
        MFS   D, EPC                    ; EPC points at the bad instruction itself
        ADD   D, 1                      ; both are one tryte long: skip it
        MTS   EPC, D
        RETI
```

```text
$ tern run --bare cause.asm --trace
    1000  _start        MOV A, 2187              A 0 to 2187
    1002  _start+2      MTS IVEC, A
    1003  _start+3      MOV B, 0
    1005  _start+5      MOV X, 0
    1007  _start+7      ILL
    2178  _start+1178   JMP handler
    3000  handler       MFS X, CAUSE             X 0 to -1
    3001  handler+1     ADD B, 1                 B 0 to 1, S 0 to +
    3003  handler+3     MFS D, EPC               D 0 to 1007
    3004  handler+4     ADD D, 1                 D 1007 to 1008
    3006  handler+6     MTS EPC, D
    3007  handler+7     RETI                     S + to 0
    1008  _start+8      MOV A, 10                A 2187 to 10
```

The first trap is an illegal instruction (`ILL`), cause -1; the table sends it to `handler`; `EPC` points at the bad instruction itself, so the handler adds one and puts it back; `RETI` goes on after it.

> **Notes.** Notice the address 2178: the slot of vector -1 is 9 trytes below `VECTORS` (2187). Walk the arithmetic. The table must start at a multiple of 729.

## After the second trap

```text
$ tern run --bare cause.asm
A                10  000 000 000 000 000 +0+  00000A
B                 2  000 000 000 000 000 0+-  000002
C                 1  000 000 000 000 000 00+  000001
D             1,013  000 000 000 00+ ++- ---  0001BM
E                 0  000 000 000 000 000 000  000000
X                -2  000 000 000 000 000 0-+  00000Y
Y                 0  000 000 000 000 000 000  000000
```

`B` = 2 (two traps), `X` = -2 (the `CAUSE` of the last), `C` = 1 (the program went on), `D` = 1013 (the return address of the last).

A system that gets a mistake like that has a choice: end the program, or fix and continue. TernDOS ends it, and says so: `was stopped: illegal instruction`.

## Interrupts from a device

A device **raises a line**. The interrupt controller keeps which lines are waiting (`PENDING`) and which may interrupt (`ENABLE`). The processor takes an interrupt between two instructions if `I` is +1.

```asm
; ticks.asm - the timer interrupts five times; the handler counts, the main program sleeps
        .equ PERIOD, 1000               ; clock cycles between two ticks
        .equ PENDING, 9                 ; interrupt controller
        .equ ENABLE, 10
        .equ RELOAD, 19                 ; timer
        .equ CONTROL, 20
        .equ VECTORS, 1458              ; a multiple of 729

_start:
        MOV   A, VECTORS
        MTS   IVEC, A
        MOV   A, 0
        ST    [ticks], A
        MOV   A, 1
        OUT   ENABLE, A                 ; line 0 (the timer) may interrupt
        MOV   B, PERIOD
        OUT   RELOAD, B
        OUT   CONTROL, A                ; the timer runs
        EI
wait:
        HLT                             ; sleep until the next interrupt
        LD    C, [ticks]
        CMP   C, 5
        JLT   wait
        DI
        HLT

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

```text
$ tern run --bare ticks.asm
The program has ended after 77 instructions and 5,075 cycles.
```

5,075 cycles for five ticks of 1,000 cycles each. The loop sleeps with `HLT`, so the program ran only 77 instructions.

> **Notes.** Compare with the busy loop of the book (2,982 instructions): the same time, forty times as many instructions. `HLT` is how a real computer saves power.

## Three rules of a handler

1. **Save what you change.** The interrupted program does not know a handler ran (the handler above saves `A`).
2. **Tell the device you are done.** `OUT PENDING, A` clears the line. Without it, the same interrupt comes again at once.
3. **Be short.** While the handler runs, no more interrupts come.

What happens if rule 2 is broken? The tick is never cleared. Try it in the lab.

> **Notes.** The student answer for 3 is "so the machine does not get slow". The better answer: a long handler delays everything else, including a more urgent interrupt; real systems split the work in a short handler and a longer task.

## A real timer

With a tick of 50,000 cycles a program counts a hundred ticks a second at 5 MHz:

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

```text
$ tern run --bare counter.asm --seconds 1
Screen:
                    000099
```

One second of machine time, 99 ticks. This program is also the project of next week.

## What you can do now

- say the four steps of a trap
- put a table of handlers where the processor looks for it, and write a handler that returns
- tell a trap from an interrupt, and an interrupt from a system call
- write a handler that saves what it changes and clears its line
- sleep with `HLT` until something happens

Next week: no system at all. You write the first program that the machine runs.
