# Week 5: The way costs more than the work

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

Sometimes the work itself is tiny, and getting to it is expensive. A call, a request to the system, a trip to a chip. This week you learn to see the way and to travel it less often.

> **Notes.** Lab: [Lab 5](../labs/05-the-way-costs-more.md). Quiz 2 is this week. The project starts.

## Try it first

A program counts the lines of a file with 3,000 characters. Version A asks the system for one character at a time. Version B asks once for all of them. How much faster is B: two times, ten times, more?

## A system call

A program in TernDOS may not touch the disk itself. It asks the **kernel**, the core of the system. Asking is a **system call**. The processor changes into another mode, the kernel checks the request, does the work, and comes back.

That is a long way for one character.

## Three ways to read

Cycles for each character ([calls.c](../code/calls.c)):

| Way | `tern cc` | `CC` |
|---|---|---|
| a system call for each character | 1,105.9 | 1,083.9 |
| `getc`, with a buffer in the library | 45.1 | 48.0 |
| one call, and a loop over the buffer | 17.4 | 20.5 |

> **Notes.** The first row is the whole point: the compiler hardly matters there, because nearly all the time is on the way.

## A buffer

`getc` reads a whole block at once and keeps it. The next calls take from the block. One long way for many characters: that is a **batch**.

```mermaid
flowchart LR
    P[program] -->|getc| B[buffer in the library]
    B -->|now and then: one system call| K[kernel]
    K --> D[disk]
```

`getc` is still a function call for each character. The loop over your own buffer is not.

> **Stop here if you like.** Read in blocks, write in blocks. The next slides show the same rule in real commands and then in hardware.

## WC counts words

The command `WC` of TernDOS, cycles for each character:

| What changed | cycles |
|---|---|
| at the start | 144 |
| after `getc` became faster | 94 |
| reading blocks, and looking first for a letter, the most frequent case | 50 |

The command `FIND` went from 102 to 85 to 59 in a similar way.

> **Notes.** Two different ideas are in the last row: a shorter way (blocks) and an order of tests that fits the data (letters are common).

## Drawing: a call for each pixel

In the normal graphics mode, each pixel was one function call. Now loops in assembly only add to an address.

| Drawing | before | after |
|---|---|---|
| a line of 150 pixels | 21,500 | 3,000 |
| a circle of radius 60 | 41,000 | 3,800 |
| 25 letters | 59,600 | 9,200 |

The pixels are the same. The way to each one is shorter.

## A chip that is slower than the program

The board has a chip that calculates with 32 bits. Is it faster than a program? One operation:

| Operation | program | chip |
|---|---|---|
| turn by 7 bits | 282 | 282 |
| add | 41 | 271 |

The chip itself adds in **2 cycles**. The other 269 are the way: the call, the trap into the kernel, turning two numbers into binary and one back.

## When the chip is worth it

Multiplying with the chip takes 456 cycles. The older version in software took 860, measured as an average over a loop, so do not compare to the cycle.

And the checksum of a whole block: many bytes go in, one number comes back. There the way is paid once for a long piece of work. The library uses the chip only for products, quotients and checksums.

**A helper is worth the way only if the work is longer than the way.**

> **Notes.** Advanced part: students can work out for their own cases how much work must be in one request. Lab 8 measures it for the checksum.

## Where do you find a long way?

- one request per item: files, network, database, screen
- a function call inside the innermost loop
- translating data into another form and back for a tiny step

The cure is nearly always the same: gather, send once, take the answer once.

## The checksum, a preview

Levels 1 to 4 stay in the program. Level 6 will send a whole block to the chip through the kernel. From this lesson you can already guess: for a few bytes the way will be too long.

| Level | cycles for each byte (`tern cc`) |
|---|---|
| 1 textbook | 3717.5 |
| 2 one bit in each trit | 210.5 |
| 3 a table | 31.2 |
| 4 tidied | 29.2 |

## What you can do now

- count how often your program travels a long way, and make it fewer
- use a buffer, and say what it saves
- say why a fast chip can be slower than a slow program

Next week: the way to the memory.
