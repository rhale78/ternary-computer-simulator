# Week 1: Measure first

**Kind:** Slides
**Level:** School and College.
**Time:** 90 minutes

Your program is too slow. Before you change one line, you find out how slow it is and where the time goes. This lesson gives you the tools for that, and a warning about trusting them.

> **Notes.** Lab: [Lab 1](../labs/01-measure-first.md). The students need some programming in any language. C is explained where it is used.

## Try it first

Here are two ways to add up 400 numbers. Which one is faster? By how much?

```c
for (int i = 0; i < COUNT; i++) {
    result += numbers[i];          /* result is a global variable */
}
```

```c
int sum = 0;
for (int i = 0; i < COUNT; i++) {
    sum += numbers[i];             /* sum lives inside the function */
}
result = sum;
```

Write your guess on paper. A number, not only "the second".

> **Notes.** Collect the guesses. Do not give the answer yet. The measured values are 8.0 and 5.0 cycles for each number. Most people guess a smaller difference.

## The machine counts for you

The processor of the TERN-1 has a register called `CYC`. It goes up by one with every clock cycle. Read it before, read it after, subtract.

[measure.h](../code/measure.h) does this for you:

```c
MEASURE(into_a_local());
report("the sum in a local variable", COUNT);
```

`MEASURE` runs the statement five times and keeps the **smallest** number. It also measures nothing at all and takes that cost off. `report` divides by the number of pieces of work.

## Why the smallest of five

Your program is not alone. The clock of TernDOS interrupts it. The first run may find the caches empty. Both can only make a run **longer**. The smallest number is the one with the least of that in it.

The answer for our two loops, cycles for each number:

| Loop | cycles for each number |
|---|---|
| the sum in a global variable | 8.0 |
| the sum in a local variable | 5.0 |

A local variable can stay in a register. The global one is written to memory in every round.

> **Stop here if you like.** You can now measure a loop and compare two versions. The rest of the lesson is about when a measurement lies and what a change can gain at most.

## One measurement is no measurement

A true story from this machine. A program drew a diagonal line. In nine programs out of ten it took 22,800 cycles. In the tenth it took 31,200.

The drawing code was the same. Only the **place of the program in memory** was different. Some pieces of code and data fell into places where they push each other out of the cache.

A test had a limit on this time, and it failed, although nothing had become worse.

> **Notes.** Five runs of the same program would all have said 31,200. Repeating does not help against this. The cure is to try several layouts, or to allow a generous limit.

## What that means for you

- Measure more than once.
- Change **one** thing at a time.
- A small difference may be luck. Add a line somewhere else, measure again, and see if the difference stays.
- Write down the conditions: compiler, level, machine.

The numbers of this course: 5 MHz, two wait states, large caches.

## Where did the time go?

For a whole program, TernDOS has `PERF`:

```text
H:\> PERF CRC
```

It runs the program and shows cycles, instructions, how much of the time the processor slept, how long it waited for memory, and the transfers over the bus. The system is counted too. The page **Performance** in the web page shows the causes of lost cycles.

`PERF` does not name the slow function. For that you put `MEASURE` around the parts you suspect.

> **Notes.** On this project, profiling showed that nearly every program spends time in `printf`. Nobody had guessed that it was the first place to work on. The story comes back in week 7.

## Amdahl: what can a change gain?

A part `p` of the time becomes `s` times as fast. The whole program becomes this much faster:

**speed-up = 1 / ((1 - p) + p / s)**

Even with a huge `s`, the speed-up is never more than 1 / (1 - p). If the part you work on is a tenth of the time, nothing you do to it can make the program much faster.

> **Notes.** Advanced part of the lesson starts here. Let students work p = 0.5, s = 2 and p = 0.9, s = 2 on paper (made-up values, only for practice).

## An idea that was not built

Multiplying and dividing take 20 cycles, most instructions take one. One idea: skip the leading zeros of small numbers, so that a division takes 11 cycles instead of 20. Between 70 and 99 % of all dividends are small.

It sounds good. But multiplying and dividing is under 1 % of the time of most programs. The gain would be between 0 and 1.4 %. It was not built.

Which number in this story is `p`?

## The example of this course

The CRC-32 checksum of 2,000 bytes. Here is where we begin: the way a textbook explains it, with a library for numbers of 32 bits.

| Level | cycles for each byte (`tern cc`) |
|---|---|
| 1 textbook, a library for 32 bits | 3717.5 |

We will add five rows to this table. All versions give the same sum, `ff1135cc`. A faster program with a different answer does not count.

## What you can do now

- measure a statement with `MEASURE` and say why it takes the smallest of five
- give two reasons why a measurement can mislead you
- use `PERF` on a program
- calculate with Amdahl's law what a change can gain at most

Next week: the biggest gain often needs no tuning at all.
