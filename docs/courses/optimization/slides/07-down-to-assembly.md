# Week 7: Down to assembly, and when

**Kind:** Slides
**Level:** College and Advanced.
**Time:** 90 minutes

Assembly is the instructions of the processor, written by you. It can be faster than what the compiler makes. It is also longer, harder to read and easier to get wrong. This lesson is about when the trade is good.

> **Notes.** Lab: [Lab 7](../labs/07-down-to-assembly.md). Quiz 3 is this week. Reading: [Optimising by hand](../../../toolchain/optimising-by-hand.md).

## Try it first

The compiler gives 29.2 cycles for each byte of the checksum at level 4. You will write the loop by hand. What do you expect: half the time? A tenth less?

## The five you need

| Instruction | Does |
|---|---|
| `LD A, [X]` | loads the number at the address in `X` |
| `ST [X], A` | stores it |
| `SHL A, B, 2` | `B` moved 2 trits left, that is `B * 9`, into `A` |
| `XOR A, C` | adds trit by trit and drops the carry. With `OR A, A, 0` behind it, bits that are 0 or 1 get an exclusive or |
| `DJNZ Y, .next` | `Y` minus 1, and jump while not 0 |

`[X]+` means: use `X`, then move it on.

## The cycle after a load

A loaded value arrives late. If the very next instruction needs it, the processor waits one cycle. If you put an instruction there that does not need it, nothing is lost.

From [crcfast.asm](../code/crcfast.asm):

```asm
.next:  LDT   C, [X]+          ; load a byte
        SHL   D, B, 10         ; does not need C: fills the gap
        ADD   C, C             ; now C is there
```

`tern cc -O2` does this too. It is the "scheduling" of week 4.

## The result

| Level | `tern cc` | `-O2` | `CC` |
|---|---|---|---|
| 1 textbook | 3717.5 | 3717.8 | 3745.7 |
| 2 one bit in each trit | 210.5 | 204.5 | 348.6 |
| 3 a table | 31.2 | 29.1 | 59.7 |
| 4 tidied | 29.2 | 27.2 | 58.2 |
| 5 in assembly | 28.3 | 28.3 | 28.2 |

> **Notes.** Let the class read the table for a minute before the next slide.

## The verdict depends on the compiler

Against the ordinary `tern cc`, hand-written assembly gains 3 %. Against `-O2` it **loses**: 27.2 against 28.3. Against `CC` it is twice as fast.

So "is assembly worth it?" has no answer without "compared to what?".

> **Stop here if you like.** You know now that assembly is a late step and often a small one. What follows shows where it did pay.

## printf

Nearly every program prints. So `printf` was worth the work.

| Call | before | after |
|---|---|---|
| `printf("%d")` | 815 | 482 |
| `%09t` | 1,520 | 540 |

First, `%d` and `%s` were handled in one place. Then that common part was written in assembly, writing straight into the buffer of the file. Rare conversions stayed in C.

One line of a directory listing went from 19 cycles for each character to 7.6.

## atoi: the common case first

`atoi` turns text into a number. The old C version checked every base and prefix for each digit.

The new one handles a plain decimal number, and hands everything else to the old code: 1,075 to 125 cycles.

**A fast way for the common case, the old way for the rest.** The old code stays correct for the rare cases, so there is less to get wrong.

> **Notes.** This needed no assembly idea at all: it is a method change. Ask where in the students' own programs one case is much more common than the others.

## Drawing, and another example

The loops that draw lines and letters are in assembly: they only add to an address (week 5). And SHA-256, a checksum, was ten times slower in C than in assembly. It now takes 33,000 cycles for 64 bytes.

## When to write assembly

Write it when all of these are true:

1. you measured, and this part takes much of the time
2. the method and the data are already good
3. the compiler's code (`tern cc -S`) shows something that you can do better
4. the part is small and will not change often
5. you keep the C version to compare the answers

## What you can do now

- read a short loop of T18 assembly
- fill the cycle after a load
- say what you compare assembly with before you call it faster

Next week: the last level, and the decisions to say no.
