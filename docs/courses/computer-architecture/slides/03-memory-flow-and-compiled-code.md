# Lesson 3: memory, control flow and compiled code

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

Last week you read the format. This week the instructions that make a program: loads and stores, jumps and calls, the stack, the three-way branch, and what a compiler makes of a C loop. You will count instructions in the compiler's output, because the first factor of the iron law is the instruction count.

> **Notes.** Reading: [the instruction set page](../../../hardware/instruction-set.md), tables "Control flow" and "Memory"; [Part 4, chapters 8 and 9](../../../book/4-machine/09-instructions-flow-memory-ports.md). Lab: [Lab 3](../labs/03-flow-and-compiled-code.md).

## Try it first

```text
tern run --bare docs/courses/computer-architecture/code/call-ret.asm --trace
```

Look at the lines of `CALL square` and `RET`. What happens to SP?

> **Notes.** The trace is on a later slide. The point: CALL **pushes** the return address and moves SP down by 2, RET pops it. SP counts trytes; a word is two.

## Memory instructions

| Instruction | Does |
|---|---|
| `LD A, [X+4]` | A = the word at X + 4 |
| `ST [X+4], A` | the word at X + 4 = A |
| `LDT`, `STT` | the same for one tryte; `LDT` clears the upper nine trits |
| `LD A, [1000]`, `ST [1000], A` | absolute address, 18 trits, form L only |
| `LD A, [X]+`, `ST [X]+, A` | use the address, then add 2 to X |
| `LD A, -[X]`, `ST -[X], A` | subtract 2 from X, then use it |
| `PUSH A` / `POP A` | `ST -[SP], A` and `LD A, [SP]+` |
| `SWP A, [X]` | swap, one step that nothing can split: for locks |

There are **no other addressing modes**: a register plus a constant. A word is 18 trits (two trytes), an address is 18 trits, so memory has 387 million trytes in principle (3¹⁸), of which the board has a part.

> **Notes.** The pre- and post-forms are what make `STT [X]+, A` a fill loop in one instruction (the lab fill programs). Compare x86 or ARM, which have more modes (scaled index, shifted register): here the compiler computes the address in a register. This is the RISC style.

## Control flow

| Instruction | Does |
|---|---|
| `JMP label` | PC = next + constant (relative) |
| `JLT`, `JEQ`, `JGT`, ... | the same, if the condition holds |
| `CALL label` | push the next PC on the stack, then jump |
| `RET` | pop the PC |
| `DJNZ C, label` | C = C − 1; jump if C ≠ 0 |
| `BR3 less, greater` | S = −: first label; S = +: second; S = 0: go on |
| `SETLT A` | A = 1 if the condition holds, else 0 |

The conditions are `GE NE LE CC AL CS LT EQ GT` (nine, one per value of a two-trit field), and they test S and C. A conditional jump needs **no flag-setting instruction of its own**: any ALU instruction sets S, and `CMP` sets it without a result.

> **Notes.** The nine condition codes fill a two-trit field exactly (instruction set page, "Condition codes"). A binary field of 3 bits has eight codes; ARM has 15. The count is again a property of the number system.

## The three-way branch

A comparison has three outcomes, and S has three values. `BR3` uses them:

```text
        CMP   A, B
        BR3   less, greater
        MOV   D, 0              ; equal
```

```text
$ tern run --bare three-way.asm      (A = 7, B = 12)
...
D                -1  000 000 000 000 000 00-  00000Z
```

One compare, one branch, three destinations. A binary machine needs two conditional jumps for the same decision (or `JLT`, then `JEQ`). The price: the taken BR3 costs **2 empty slots**, a plain taken jump 1 (lesson 7).

> **Notes.** The program is in the code folder. Ask what is saved: instructions (1 instead of 2), and what is lost: a longer instruction (form L, three trytes) and an extra slot when taken.

## A call, step by step

```text
$ tern run --bare call-ret.asm --trace
    1000  1000          MOV A, 6                 A 0 to 6
    1002  1002          CALL square              SP 1000 to 998, [998] = 1004
    1010  square        MUL A, A                 A 6 to 36, S 0 to +
    1011  square+1      RET                      SP 998 to 1000
    1004  1004          MOV B, A                 B 0 to 36
    ...
The program has ended after 10 instructions and 79 cycles.
```

- `CALL` stores the address of the **next** instruction (1004) at [998] and moves SP from 1000 to 998.
- `RET` takes it back: SP is 1000 again.
- The 79 cycles for 10 instructions: each `MUL` takes 20 cycles in Execute, each `RET` loses 3 slots.

> **Notes.** SP starts at 1000 on the bare machine (just below the program). 79 cycles: 10 instructions, the 2 MULs add 19 each (38), the 2 RETs 3 each (6), plus the fill and the cache misses. We did not break it down further.

## What a C compiler makes of a loop

```c
int sum(int n)
{
    int total = 0;
    int i;
    for (i = 1; i <= n; i++) { total = total + i; }
    return total;
}
```

```text
sum:
        LD    B, [SP+2]        ; n, passed on the stack
        MOV   A, 0             ; total
        MOV   C, 1             ; i
        JMP   .L2
.L1:    ADD   A, C
        ADD   C, C, 1
.L2:    CMP   C, B
        JLE   .L1
        RET
```

The result is in A. The argument was pushed by the caller at [SP+2] (above the return address at [SP]). `tern cc sum.c -S` prints the full output with source lines; the lab does it.

> **Notes.** The listing has the `.line` markers removed and the main function left out here. The optimiser keeps total and i in registers (A and C). Lesson 6 uses the fact that registers are faster than memory.

## What the optimiser buys

Assembled with a small start (`CALL main`, `HLT`) and run on the bare machine for `sum(10)`:

| Compiler | Text | Instructions run | Cycles | CPI |
|---|---|---|---|---|
| default (optimised) | 29 trytes | 57 | 132 | 2.32 |
| `-O0` (line by line) | 53 trytes | 145 | 324 | 2.23 |

Both give A = 55. The optimised code runs **2.5 times fewer instructions and 2.5 times fewer cycles**. The CPI hardly changed: here the gain is in the instruction count, the first factor of the iron law.

> **Careful.** One program is not a benchmark. The table says what this compiler does on this loop; it does not give a general speed-up.

> **Notes.** `-O0` keeps `total` and `i` in memory, so every use is a load and a store: that is where the 145 comes from. The cycle numbers are from the fast engine. The code folder has `sum.c` and `start.asm`.

## Summary

- Memory instructions use a register plus a constant; there are pre- and post-step forms and a swap.
- Jumps are relative; `CALL` pushes the return address; conditions test S and C.
- `BR3` branches three ways on S: one compare, one branch.
- A compiler can cut the instruction count by keeping variables in registers: 145 to 57 here.
- The first factor of the iron law is often the easiest to change.

> **Notes.** Hand out Lab 3. Next week: the datapath, and quiz 2.

## Exercises

1. What does `ST -[SP], A` do, and what is its short name?
2. A word is 18 trits. How many trytes does `LD A, [X]+` add to X?
3. How many jumps does a binary machine need to branch three ways on a compare, and how many does the T18 need?
4. `sum(10)` runs 57 instructions optimised, counting the start (`CALL main`, `HLT`) and `main`. Explain the 57.
5. (Harder) Why is a relative jump good for a program that is loaded at different addresses?
6. (Harder) A function has the argument at [SP+2] when it begins. After `PUSH FP; MOV FP, SP` where is the argument relative to FP?

## Answers

1. It subtracts 2 from SP and stores A there: `PUSH A`.
2. 2.
3. Two (for example `JLT` and `JEQ` after the compare); one `BR3` on the T18.
4. `CALL main` (1); in main `PUSH FP`, `MOV FP, SP`, `MOV A, 10`, `PUSH A`, `CALL sum` (5); in sum `LD B`, `MOV A`, `MOV C`, `JMP` (4); then `CMP` and `JLE` run 11 times and the two `ADD`s 10 times (42); `RET` (1); in main `ADD SP`, `POP FP`, `RET` (3); `HLT` (1). 1 + 5 + 4 + 42 + 1 + 3 + 1 = 57.
5. The jump says "so many trytes forward or back", not "to address 1,004": the code is the same wherever it lies.
6. At [FP+4]: the push of FP lowers SP by 2, so the argument is two trytes further up than before: 2 + 2.
