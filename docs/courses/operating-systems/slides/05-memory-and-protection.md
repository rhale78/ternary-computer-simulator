# Week 5: Memory and protection

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

A program must have memory, and must not have anyone else's. Today: how the kernel hands memory out, and how the machine stops a program that reaches for what is not its own.

> **Notes.** Reading: [Memory and protection](../../../book/5-inside/04-memory-and-protection.md), and [the kernel page](../../../os/kernel.md), Memory management and Memory protection. Lab: [Lab 5](../labs/05-memory-and-protection.md).

## Try it first

Run `MEM` and look at the map of the memory.

```text
Memory for programs, in trytes
  all of it                5579766  ███████████████████████████
  in use                    192456  █░░░░░░░░░░░░░░░░░░░░░░░░░░
  free                     5387310  ███████████████████████████
  free in the RAM           604341  ███░░░░░░░░░░░░░░░░░░░░░░░░
  free in the upper RAM    4782969  ████████████████████████░░░
  largest free block       4782961  ████████████████████████░░░
  the kernel uses           274728

  Pid  Name              Address      Size
    2  COMMAND            741766     54756
    3  COMMAND            686362     54751
    4  COMMAND            630958     54751
    5  MEM                618565     11807

Map of the memory: digits are the last digit of the pid, dots are free or data
······························································55444443333322222
The upper RAM
···············································································
H:\>
```

Where is the kernel? Where is your shell? Where is free memory?

> **Notes.** The map shows the digits of the pids. Free memory is far larger in the upper RAM (4.78 million trytes) than in the RAM (about 600,000 after the kernel). Programs fill the RAM first.

## Two arenas

| Arena | Size | Notes |
|---|---|---|
| RAM | 1,594,323 trytes | the kernel (about 275,000) and programs |
| upper RAM | 4,782,969 trytes | programs only; slower with the small caches (1.8 times for the compiler, 2.7 times for loops) |

A program gets one block for code, data and stack. The block table keeps who owns what; when a program ends its block is freed.

> **Compare with binary.** Allocating blocks from a free list is the same on every machine. What is odd here is that memory had two speeds until the large caches became the standard: the small ones do not cover the upper RAM. A real chip would pay for large caches with a slower array. The numbers are the machine's own (see the book).

## The page guard

Memory is divided in **pages of 729 trytes**. For a program in ordinary mode, the guard looks every access up in a small table of pages the program may use (27 entries, 3 places each). **No entry: trap -4.** A store to a read-only page: trap -5.

The kernel fills the guard when the program starts and after every switch to another program. When the guard has no entry, `page_missing` looks in the block table: the page is the program's? then it is entered and the access is tried again. If not, the program is stopped.

> **Notes.** Draw a program's block: code and constants (read-only), data and stack (read and write). The point of read-only code is that a stray pointer cannot change the program itself.

## What a stopped program looks like

```text
H:\>rec
start
REC was stopped: stack overflow at offset 6
H:\>
```

The kernel names the cause: **stack overflow**, **null pointer**, **forbidden instruction**, **illegal instruction**, **jump out of its memory**. The program ends, the rest of the system goes on.

Try a null pointer or a wild pointer in the lab.

> **Notes.** On the machine, page 0 has no entry, so a null pointer plus a small offset (up to 364 either way) hits the guard. That is the answer to "what happens when I write `*p` with `p` = 0".

## Memory protection is not security

A program that says "I am trusted" (`asm(".equ __trusted, 1")`) is believed. Then it may use `OUT`, `DI`, anything. The guard protects against **accidents**. It does not protect against a program that lies.

A real system would check who runs the program, and not let a user make one that is trusted. TernDOS has no users.

> **Notes.** The chapter on memory and protection says the same. Students who want to claim protection need to read it.

## Bounds checks in the compiler

The compiler can add checks to indexes of arrays (`CC /B`), so that `a[10]` on an array of 10 stops the program with a message that names the line. These checks cost time and can be turned off by the program itself.

```text
H:\>cc /B overrun.c
overrun.EXE: 4650 trytes
H:\>overrun
overrun.c(11): index 10 is outside of the array: it has 10 elements, 0 to 9
H:\>
```

> **Notes.** `overrun.c` is in the code folder of this course; it is a small version of `OVERRUN.C` of the samples. Careful: pointers and array parameters are not checked (the book says so).

## What you can do now

- read the map of `MEM`, and say why there are two arenas
- say what a page is, what the guard stores, and what traps -4 and -5 mean
- say what protection TernDOS gives and what it does not
- say what a bounds check costs and finds

Next week: more memory than there is, with a map in between.
