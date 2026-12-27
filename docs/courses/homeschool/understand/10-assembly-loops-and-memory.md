# Unit 10: Assembly 2: loops, memory and the three-way jump

**Level:** School (14 to 18).
**Time:** about 70 minutes, then 25 minutes for the worksheet.
**You need:** unit 9.
**You will have:** a student who reads a loop over a table in memory, and uses the instruction that makes the ternary machine different: the jump that goes three ways.

```mermaid
flowchart TD
    S[take the next number] --> T[TST: sets the sign flag]
    T --> B{BR3}
    B -- below zero --> Y[add 1 to the count]
    B -- above zero --> N[again]
    B -- zero --> J[JMP again]
    Y --> N
    J --> N
    N --> D{DJNZ: count down, 0?}
    D -- not 0 --> S
    D -- 0 --> E[write the count]
```

*Figure 1: The program `SIGNS.ASM`. It counts how many of ten numbers are below zero.*

## The aim

A loop, a table in memory, and a decision with three ways, in one small program.

## What to say and do

**1.** Type `SIGNS.ASM`:

```text
; SIGNS.ASM - how many numbers in a table are below zero?
        .equ  EXIT, 1
        .equ  WRITE, 15
        .equ  SCREEN, 1

        .text
_start:
        MOV   X, table
        MOV   B, 10             ; ten numbers
        MOV   A, 0              ; A counts the numbers below zero
next:   LD    E, [X]+           ; take one, move on
        TST   E                 ; S becomes -, 0 or +
        BR3   below, again      ; - goes to below, + to again, 0 falls through
        JMP   again
below:  ADD   A, 1
again:  DJNZ  B, next           ; count B down, go round while it is not 0
        ADD   A, 48             ; 48 is the character 0: make a digit of the count
        ST    [digit], A

        MOV   A, WRITE
        MOV   B, SCREEN
        MOV   C, digit
        MOV   D, 2              ; the digit and the line end
        INT   33
        MOV   A, EXIT
        MOV   B, 0
        INT   33

        .data
table:  .word 5, -3, 0, 12, -7, 0, 0, 9, -1, -20
digit:  .tryte 0, 10
```

**2.** Assemble and run it:

```text
H:\>ASM SIGNS.ASM
SIGNS.EXE: 62 trytes
H:\>SIGNS
4
```

The answer is `4`: the numbers −3, −7, −1 and −20 are below zero.
3. Read it line by line with your student.

   | Line | What it does |
   |---|---|
   | `MOV X, table` | `X` holds the address of the first number |
   | `LD E, [X]+` | load the number at the address in `X` into `E`, then move `X` on to the next word |
   | `TST E` | set the sign flag `S` to `-`, `0` or `+` for `E` |
   | `BR3 below, again` | jump to `below` when the flag is `-`, to `again` when `+`; when `0`, go on with the next line |
   | `DJNZ B, next` | count `B` down by one; if it is not zero, jump to `next` |
   | `ADD A, 48` | 48 is the character `0`, so a count of 4 becomes the character `4` |

4. **The point.** A binary processor needs two compares and two jumps for three ways. Here one instruction does it. On the processor of unit 6 the sign is one flag trit. Ask your student to write the same loop with only two-way jumps (compare, then jump if less, compare again, then jump if greater) and to count the lines.
5. Swap the two labels (`BR3 again, below`), assemble and run again. It prints `3`: now it counts the numbers above zero (5, 12, 9). Ask why.
6. Ask: "What would change if the table had twenty numbers?" The count in `B` and the table. The loop stays.

> **Compare with binary.** The `DJNZ` loop and the table are the same in every assembly. `BR3` has no direct counterpart; a binary machine builds three ways from two compares. It is a small saving: how often does a program need three ways? That question has no answer on paper, and the compiler of unit 11 uses `BR3` only where a three-way compare is written.

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| The count is wrong by one | `DJNZ` counts first, then tests | Count `B` in your head: ten times round |
| The wrong number is printed | `A` counts from 0 and the digit needs 48 added | Look at `ADD A, 48` |
| The loop does not stop | `B` was not set | Check `MOV B, 10` |

## How to see that it was understood

Change the table and the count, run again, and say before running what will be printed.

**Next:** [worksheet 10](10-assembly-loops-and-memory-worksheet.md), then [unit 11](11-tern-c.md).
