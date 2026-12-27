# Week 1: The first instructions

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

A processor knows only a few dozen things to do. Assembly is those things, written with names. Today you write four of them and watch each one change a register.

> **Notes.** Reading: [Assembly 1](../../../book/3-programming/asm-1-first-instructions.md), sections 1 and 2. Lab: [Lab 1](../labs/01-first-instructions.md). Students who know a binary assembly language will want to compare at once. Let them, but keep to the machine on the screen: every number in this deck was printed by it.

## Try it first

Open the web page, press the processor button beside Reset and choose **Your own, without TernDOS**. Type this and press Load, then step with the Step button:

```asm
_start:
        MOV   A, 7
        MOV   B, 6
        ADD   A, B
        HLT
```

What is in `A` at the end? Which instruction changed it? Did anything else change?

> **Notes.** Answer: 13, the `ADD`. The flag `S` changed too (to +, the result is positive) and `PC` moved on with every step. Ask the question before they step: most guess right, and the point is that nothing here is hidden.

## The nine registers

| Name | What it is |
|---|---|
| `A` | where results come out |
| `B` `C` `D` `E` | free for you |
| `X` `Y` | free for you; by habit they hold addresses |
| `FP` `SP` | frame pointer and stack pointer (week 4) |

Each holds **18 trits**: a *word*, from -193,710,244 to +193,710,244. There is as much room below zero as above it.

> **Compare with binary.** An 18-bit register holds 262,144 values. An 18-trit register holds 387,420,489. A trit carries log₂3 = 1.58 bits, so 18 trits are worth about 28.5 bits. The price is a circuit that tells three levels apart, and that is harder to make than one that tells two.

> **Notes.** The 28.5 bits are the honest comparison: 18 × 1.585. A real binary machine of the same "width in digits" is the 32-bit one. Say that the T18 is not faster for it; the course never claims so.

## One line, one instruction

```asm
loop:   ADD   A, B      ; A = A + B
```

| Part | Meaning |
|---|---|
| `loop:` | a **label**, a name for this place. Optional |
| `ADD` | the operation |
| `A, B` | the operands: the first is where the answer goes |
| `; ...` | a comment, for people only |

The assembler turns each line into 1, 2 or 3 **trytes** (9 trits each). `ADD A, B` is one tryte. `MOV A, 7` is two.

```text
$ tern asm first.asm -o first.exe
first.exe: 36 trytes, text 9, data 0, bss 0
$ tern dis first.exe
; first.exe: entry 0, text 9, data 0, bss 0, stack 6561, relocations 0
_start:
; first.asm:3
      0  1N0 007      MOV A, 7
; first.asm:4
      2  1N9 006      MOV B, 6
; first.asm:5
      4  SR1          ADD A, B
; first.asm:6
      5  1U0 01T      SUB A, 20
; first.asm:7
      7  S7R          NEG C, A
; first.asm:8
      8  R60          HLT
```

> **Notes.** The listing above comes from `tern asm` and `tern dis`. Point at the first column (the offset in trytes): 0, 2, 4, 5, 7, 8. A tryte is the smallest piece of memory with an address.

## The program of today

```asm
; first.asm - registers, a sum, a difference, a number written three ways
_start:
        MOV   A, 7              ; A = 7
        MOV   B, 0t1T0          ; B = 6, written in balanced ternary
        ADD   A, B              ; A = 13
        SUB   A, 20             ; A = -7: a negative number needs no sign bit
        NEG   C, A              ; C = 7: every trit turned over
        HLT
```

Predict `A`, `B` and `C` before you run it.

> **Notes.** Give them two minutes with paper. The tricky one is `NEG C, A`: A is -7, so C is +7.

## The trace shows every step

```text
$ tern run --bare first.asm --trace
    1000  _start        MOV A, 7                 A 0 to 7
    1002  _start+2      MOV B, 6                 B 0 to 6
    1004  _start+4      ADD A, B                 A 7 to 13, S 0 to +
    1005  _start+5      SUB A, 20                A 13 to -7, S + to -
    1007  _start+7      NEG C, A                 C 0 to 7, S - to +
    1008  _start+8      HLT
The program has ended after 6 instructions and 20 cycles.
```

The column on the right says which register changed, from what, to what. `S` is the sign of the last result.

And then the registers after the run:

```text
$ tern run --bare first.asm
A                -7  000 000 000 000 000 -+-  00000T
B                 6  000 000 000 000 000 +-0  000006
C                 7  000 000 000 000 000 +-+  000007
```

> **Notes.** `6 instructions and 20 cycles`: 5 MHz means 4 microseconds. Cycles are not instructions; week 5 comes back to that.

## One number, three ways

| Written | Value | Use |
|---|---|---|
| `42` | 42 | people |
| `0t1T0` | 9 - 3 = 6 | the trits themselves: `1` is +, `T` is -1, `0` is 0 |
| `0z01M` | 27 - 13 = 14 | base 27: three trits to a digit, so a word is six digits |
| `'A'` | 65 | a character |

The registers table of the machine shows each value as 6 groups of 3 trits and as 6 digits of base 27:

```text
$ tern run --bare first.asm
A                -7  000 000 000 000 000 -+-  00000T
```

`-7` is `000 000 000 000 000 -+-`: the trits are -1·9 + 1·3 - 1·1 = -7.

> **Notes.** Base 27 is to ternary what hexadecimal is to binary: a group of digits is a digit. Do `-+-` on the board. Then show that `NEG` is just "turn every trit over": `-+-` becomes `+-+`, which is 7.

## No sign bit

In binary a negative number needs a convention (two's complement), and one value has no partner: -128 in 8 bits. In balanced ternary:

- the sign is the sign of the leading non-zero trit
- `NEG` turns every trit over, with no carry
- there is no "unsigned" at all
- rounding to the nearest whole number is just cutting off trits

> **Compare with binary.** Advantages: negating is free, the range is symmetric, `SHR` rounds correctly. Disadvantage: a program that wants a number from 0 to 2ⁿ - 1 has no type for it, and hardware for three levels costs more transistors than for two. The book's own count (Part 6, chapter 1) finds ternary 5.4 % cheaper than binary in a model of digits times states, and finds the machine's inverter costing 2.5 times as many transistors per bit as a binary one.

> **Notes.** Do not argue the last claim to the end; the book has the numbers (Part 6, chapter 1, radix economy). The honest statement is that ternary is nearest to the best possible digit size (e = 2.718), and that every real chip industry chose binary for other reasons: the transistor is a switch with two states.

## What you can do now

- `MOV`, `ADD`, `SUB`, `NEG` on registers and small numbers
- run a program bare with `tern run --bare`, and with `--trace`
- read a register in decimal, in trits, in base 27

Next week: choosing. Compare, jump, and an instruction that jumps three ways.

> **Notes.** Hand out Lab 1 and the reading. If somebody has no .NET SDK, the web page does everything in the lab.
