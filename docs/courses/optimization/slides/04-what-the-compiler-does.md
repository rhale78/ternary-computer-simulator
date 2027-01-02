# Week 4: What the compiler does for you

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

The compiler turns your C into instructions of the processor. A good one also changes the code so that it runs faster and gives the same answer. This week you find out what it does, so that you do not waste time doing it yourself, and do not make things worse.

> **Notes.** Lab: [Lab 4](../labs/04-what-the-compiler-does.md). Students now see a little assembly. Explain on the board: `LD` loads from memory into a register, `ST` stores, `ADD` adds, `CALL` calls a function, `RET` returns, `DJNZ` counts a register down by one and jumps back while it is not zero.

## Try it first

Which of these sums 400 numbers fastest?

- an ordinary loop with an index, `numbers[i]`
- a loop with a pointer that counts down, `*p++`

Many programmers learned that the pointer is faster. Guess, and say why.

## Four compilers, more or less

| Command | What you get |
|---|---|
| `tern cc -O0` | no optimisation, line by line |
| `tern cc` | the ordinary level |
| `tern cc -O2` | small functions written where they are called (**inlining**), a call at the end of a function becomes a jump (**tail call**), useful work in the cycle after a load (**scheduling**) |
| `CC` in TernDOS | a smaller compiler with fewer optimisations |

`tern cc -S` shows the assembly, so you can check.

## One sum, six ways

Cycles for each number ([loops.c](../code/loops.c)):

| Loop | `tern cc` | `-O2` | `CC` |
|---|---|---|---|
| a function for each number | 29.0 | 17.0 | 33.0 |
| no function, the sum in a global | 8.0 | 8.0 | 13.0 |
| the sum in a local variable | 5.0 | 5.0 | 9.0 |
| a pointer that counts down | 7.0 | 7.0 | 7.0 |
| four in a round | 4.2 | 4.2 | 4.3 |
| four in a round, loads first | 3.0 | 3.0 | 7.5 |

## The clever loop that was slower

With `tern cc` the plain index loop takes 5.0 and the pointer loop 7.0.

The compiler turns the plain loop into a `DJNZ` loop with a stepping pointer by itself. The hand-made version keeps a separate comparison that the compiler does not remove.

With `CC` it is the other way round: 9.0 for the index, 7.0 for the pointer. The same trick helps with one compiler and hurts with the other.

> **Notes.** This is the most useful slide of the week. Ask: what would you have done in a code review? The right answer: measure, with the compiler you ship with.

> **Stop here if you like.** Take this with you: write the clear version first, measure, and only then try the clever one. The rest explains what is behind the rows.

## Loads first, and too few registers

A value that has just been loaded is not ready for the next instruction. The processor waits one cycle. Loading four numbers first and adding them after fills those waits: 3.0 instead of 4.2.

With `CC` the same code takes 7.5, worse than 4.3. Four loaded values need four registers, and `CC` has too few left for them.

## What an operator costs

Cycles for each round ([arithmetic.c](../code/arithmetic.c)); the empty loop alone is 5.0.

| Expression | `tern cc` | `CC` |
|---|---|---|
| `i * 9` | 6.0 | 6.1 |
| `i * 10` | 7.0 | 8.1 |
| `i * d`, `d` unknown | 26.0 | 28.1 |
| `i / 9` | 11.0 | 25.1 |
| `i / e`, `e` unknown | 26.0 | 28.1 |
| `i / 10 + i % 10` | 30.0 | 46.1 |
| `i / d + i % d` | 48.0 | 53.1 |

`MUL` and `DIV` take 20 cycles. Everything else in the table is shifts and additions.

> **Compare with binary.** On a binary machine powers of 2 are shifts. Here powers of **3** are: `i * 9` is one shift. This is the one part of the lesson that you cannot take to your PC as it is.

## The dose of inlining

How long may a function be and still be written where it is called? Measured on 20 everyday commands:

| Inline functions of up to | faster than without | note |
|---|---|---|
| 8 instructions | 3.0 % | |
| 14 instructions | 6.3 % | chosen |
| 20 instructions | 6.2 % | |
| 28 instructions | 6.8 % | `CC.EXE` grew by 18 % |

More is not simply better. Longer code fills the instruction cache.

## A guess that was wrong

Before the first measurement of `-O2`, the guess was 7 to 10 % faster. The first version, which left the kernel alone, gave 1.3 %.

The guess was far off, and it was useful: it showed that something was missing. A guess that you do not write down cannot teach you anything.

> **Notes.** The advanced part: let students compare `tern cc -S` with and without `-O2` on `loops.c` and find where `CALL get` disappears.

## The checksum again

| Level | `tern cc` | `-O2` | `CC` |
|---|---|---|---|
| 1 textbook | 3717.5 | 3717.8 | 3745.7 |
| 2 one bit in each trit | 210.5 | 204.5 | 348.6 |
| 3 a table | 31.2 | 29.1 | 59.7 |
| 4 tidied: pointers, two bytes a round | 29.2 | 27.2 | 58.2 |

The compiler takes a few percent at levels 3 and 4. It cannot turn level 1 into level 3.

## What you can do now

- name three things `-O2` does
- look at `tern cc -S` to check whether a change reached the machine code
- say why a hand trick must be measured with each compiler

Next week: when the work is small and the way to it is long.
