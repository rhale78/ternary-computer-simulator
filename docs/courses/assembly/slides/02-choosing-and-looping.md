# Week 2: Choosing and looping

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

A computer that cannot choose is a calculator. Today the processor learns to look at a number and decide: this way, or that way, or a third way.

> **Notes.** Reading: [Assembly 1](../../../book/3-programming/asm-1-first-instructions.md), sections 4 and 5. Lab: [Lab 2](../labs/02-choosing-and-looping.md). Quiz 1 is today or next week, on weeks 1 and 2.

## Try it first

How would you find the larger of two numbers, if you only had `SUB` and a way to look at the sign of the answer?

Write it on paper in plain words. Then compare with the next slide.

> **Notes.** Two minutes. Most say "subtract and look whether it is negative". That is exactly what `CMP` does.

## The flags

After most instructions the processor keeps two small facts:

| Flag | Meaning |
|---|---|
| `S` | the **sign** of the exact result: -, 0 or + |
| `C` | the **carry**: non-zero when the result did not fit into 18 trits |

`CMP A, B` computes `A - B`, keeps the flags and throws the number away. After it, `S` says: `A` is less (-), equal (0) or greater (+).

```asm
        CMP   A, B
        JGE   done      ; jump if A >= B
```

> **Compare with binary.** A binary processor needs a sign flag, a zero flag, a carry flag and an overflow flag, and the signed and unsigned compares read different combinations of them. Here `S` is the sign of the *exact* result even when the subtraction overflowed, so one flag answers every signed compare. There is no unsigned compare, because there are no unsigned numbers.

> **Notes.** Do not go into the binary flags at length. The point is that three states in one flag replace the zero flag, and the exact sign replaces the overflow flag.

## The jumps

| Jump | Goes when | Jump | Goes when |
|---|---|---|---|
| `JEQ` | `S` is 0 | `JNE` | `S` is not 0 |
| `JLT` | `S` is - | `JGE` | `S` is 0 or + |
| `JGT` | `S` is + | `JLE` | `S` is 0 or - |
| `JMP` | always | | |

`JMP` and the others reach a label. A jump that does not go does nothing: the next instruction runs.

```asm
; max.asm - the larger of two numbers, with CMP and a jump
_start:
        LD    A, [first]
        LD    B, [second]
        CMP   A, B              ; flags of A - B, nothing else changes
        JGE   done              ; A is at least B: A is the answer
        MOV   A, B
done:
        ST    [biggest], A
        HLT

first:   .word 17
second:  .word 42
biggest: .word 0
```

```text
$ tern run --bare max.asm --trace
    1000  _start        LD A, [first]            A 0 to 17
    1003  _start+3      LD B, [second]           B 0 to 42
    1006  _start+6      CMP A, B                 S 0 to -
    1007  _start+7      JGE done
    1009  _start+9      MOV A, B                 A 17 to 42
    1010  done          ST [biggest], A          [1018] = 42
    1013  done+3        HLT
The program has ended after 7 instructions and 31 cycles.
```

> **Notes.** The trace shows `JGE done` at 1007 not going: 17 is less than 42, so the next line `MOV A, B` runs. Change `first` to 99 and run again: the `MOV` is skipped, and the program is one instruction shorter.

## A loop is a jump backward

```asm
; count.asm - how many times does the loop run? DJNZ counts B down and jumps while B is not 0
_start:
        MOV   B, 5
        MOV   A, 0
loop:
        ADD   A, 10
        DJNZ  B, loop
        HLT
```

```text
$ tern run --bare count.asm
The program has ended after 13 instructions and 31 cycles.

A                50  000 000 000 000 0+- 0--  00002W
B                 0  000 000 000 000 000 000  000000
```

`DJNZ B, loop` means: `B = B - 1`, and jump if `B` is not 0. It does not touch the flags. Five rounds, `A` is 50.

A loop that is entered with `B` = 0 does not run zero times: it runs 3¹⁸ times around. Test first (`TST B`, `JLE`).

> **Notes.** This is the best bug of the course. `DJNZ` first subtracts, then tests. Ask: how many rounds with `B` = 0? Wait for the wrong answer "none", then say: 387,420,489.

## Three ways in one instruction

`TST E` sets `S` from `E`: -, 0 or +. Then:

```asm
        TST   E
        BR3   negative, positive   ; S is -: first label. S is +: second label. S is 0: next line
```

```asm
; signs.asm - count the negative, zero and positive numbers of a table
; A counts the negative, C the zero and D the positive ones. B counts the table down. X walks through it.
_start:
        MOV   X, table
        MOV   B, (table_end - table) / 2
        MOV   A, 0
        MOV   C, 0
        MOV   D, 0
next:
        LD    E, [X]+
        TST   E                         ; S becomes -, 0 or +
        BR3   negative, positive        ; one instruction, three ways: 0 falls through
        ADD   C, 1
        JMP   again
negative:
        ADD   A, 1
        JMP   again
positive:
        ADD   D, 1
again:
        DJNZ  B, next
        HLT

table:  .word 5, -3, 0, 12, -7, 0, 0, 9, -1, -20
table_end:
```

```text
$ tern run --bare signs.asm
The program has ended after 63 instructions and 156 cycles.

A                 4  000 000 000 000 000 0++  000004
B                 0  000 000 000 000 000 000  000000
C                 3  000 000 000 000 000 0+0  000003
D                 3  000 000 000 000 000 0+0  000003
E               -20  000 000 000 000 00- +-+  0000Z7
```

Four negative numbers in `A`, three zeros in `C`, three positive ones in `D`.

> **Notes.** The only thing new is `BR3`. Walk through two numbers by hand: 5 goes to `positive`, 0 falls through to `ADD C, 1`.

## Is BR3 worth it?

The same program with two ordinary jumps, `JLT` and then `JGT`:

```text
$ tern run --bare signs2.asm
The program has ended after 69 instructions and 168 cycles.
$ tern run --bare signs.asm
The program has ended after 63 instructions and 156 cycles.
```

`BR3`: 63 instructions, 156 cycles. Two jumps: 69 instructions, 168 cycles. For ten numbers, 12 cycles.

> **Compare with binary.** A binary machine has no instruction that jumps three ways, because a comparison has two flags to read, and the three-way answer is built from two jumps. `BR3` gives it in one. The saving is small and real. It is also a special instruction that only helps in programs that need exactly three outcomes.

> **Notes.** Be honest about the size: 12 cycles in 156. A `switch` on a comparison is the case where it helps. Students like to claim more.

## A comparison as a number

`SETLT A` puts 1 into `A` when the last compare said "less", otherwise 0. There is one such instruction for each condition.

```asm
; setcc.asm - a comparison as a number: SETLT puts 1 into A when the last compare said "less", else 0
_start:
        MOV   B, 3
        CMP   B, 8
        SETLT A                         ; 3 < 8: A = 1
        CMP   B, 3
        SETLT C                         ; 3 < 3 is false: C = 0
        HLT
```

Result: `A` = 1, `C` = 0. This is how a program turns a test into a value without a jump.

## What you can do now

- compare two numbers and choose with `CMP` and the six jumps
- write a counting loop with `DJNZ`, and guard it against 0
- use `BR3` where there are three outcomes
- say what `S` and `C` are

Next week: memory. A table of numbers, a pointer that walks through it, and letters.
