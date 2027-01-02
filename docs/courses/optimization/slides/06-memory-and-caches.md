# Week 6: Memory and caches

**Kind:** Slides
**Level:** College and Advanced.
**Time:** 90 minutes

Memory is slower than the processor. A **cache** is a small, fast store close to the processor that keeps what was used lately. This week: what it does for your loops, and why some famous advice about it helps less here.

> **Notes.** Lab: [Lab 6](../labs/06-memory-and-caches.md). Reading: [The T18 processor](../../../hardware/processor.md), "Caches and bus unit".

## Try it first

A table of 90 by 90 numbers. You add them all up. One program goes row by row, one column by column. On a PC, which is faster? How much?

## Two caches

The T18 has one cache for instructions and one for data, each of 2,187 trytes. (A **tryte** is nine trits. A number takes two.)

When the processor needs something that is not there, it fetches **three trytes** at once and keeps them. Next time, if they are still there, no trip to memory.

## The measurement

Our table is 16,200 trytes, far more than the data cache. Cycles for each number ([memory.c](../code/memory.c)):

| Order | `tern cc` | `CC` |
|---|---|---|
| row by row | 7.5 | 33.7 |
| column by column | 8.2 | 33.8 |
| the same row, 90 times | 5.0 | 9.2 |

Rows and columns differ very little. One row, which stays in the cache, is much cheaper.

> **Notes.** `CC` multiplies for every index, which hides the memory effect completely. A slow compiler can make the cache look unimportant.

## Why so little difference

On a PC the difference between rows and columns is often 5 to 20 times. A cache line there has 64 bytes: you pay for one trip and get many neighbours.

Here a line has three trytes: one number and a half. There are few neighbours to get for free.

The advice "walk through memory in order" is true. How much it gives depends on the machine. Measure on yours.

> **Stop here if you like.** Keep what you use often small and together, and measure before you rearrange a program. The rest is about caches as a whole, and about luck.

## A second memory that is too small

We made the same table a little larger, and expected nothing new. Cycles for each number:

| Table | row by row | column by column |
|---|---|---|
| 90 by 90 | 7.5 | 8.2 |
| 100 by 100 | 7.4 | 8.9 |
| 110 by 110 | 7.4 | 12.1 |
| 120 by 120 | 7.2 | 13.9 |

The cache is not the reason: it was too small before, too. But before a program may touch memory, the **page guard** looks whether the page belongs to it. A page has 729 trytes, and the guard remembers 27 pages. For one it does not know, the kernel has to help, and that takes long.

Going down one column of the 90-table touches 22 pages. Going down one of the 120-table touches 40. So every page is forgotten before its turn comes again.

A PC has the same thing. There it is called the TLB, and it is a common reason why a program suddenly becomes slow when its data grows.

> **Notes.** The first guess for this table, written down before the measurement, was "about as with 90". Let the students find the limit: 27 pages of 729 trytes are 19,683 trytes, and 100 by 100 numbers need 20,000.

## A bigger cache

In this project the caches grew from 729 to 2,187 trytes each.

| Program | times as fast |
|---|---|
| `CC`, compiling a program | 1.20 |
| `SORT` | 1.04 |
| a sieve for prime numbers | 1.06 |

The price: memory cells, and only 21 gates.

Programs with much code gain most. A small loop was already inside.

> **Notes.** The [processor page](../../../hardware/processor.md) has the hit rates, and the case of programs in the upper RAM, where the gains are much larger.

## Hot code that fits

The instructions need a cache too. A loop that fits in it runs fast; one that does not fit fetches again and again.

The `printf` of this system had this problem. The general code did not fit into the instruction cache. The first step was to handle `%d` and `%s` in one place, small enough to stay there.

This is also why more inlining is not always better.

## Luck of the position

The diagonal line from week 1: 22,800 cycles in nine programs, 31,200 in the tenth. Only the place of the program in memory differed. Entries in the cache, and in the table that guards memory pages, pushed each other out.

You cannot see this in the source code. So try several layouts before you believe a small gain.

## An idea that worked, and was not built

Another rule for filling the instruction cache: start at the first missing tryte. Measured:

| Program | faster by |
|---|---|
| `TREE` | 13 % |
| `CC` | 9 % |
| most others | 1 to 7 % |

It would cost only about 20 flip-flops. It was **not built**: nearly every cycle count in the book, the labs and the answer keys would have changed.

The price of a change is not only gates.

> **Notes.** Good for a discussion: would you have built it? There is no single right answer. Week 8 returns to it.

## The checksum and its table

The table of level 3 has 3281 places of four trytes. That is more than the data cache holds. It works well anyway, because only 256 places are ever read.

## What you can do now

- say what a cache keeps and for how long
- say why rows and columns differ little here and much on a PC, and why that changes for a larger table
- explain why a program can become slower without any change to its code

Next week: down to assembly.
