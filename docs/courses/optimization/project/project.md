# Project: make a slow program faster

**Kind:** Worksheet
**Level:** College and Advanced.
**Time:** about 12 hours, over weeks 5 to 8

Take a program that is too slow. Make it faster in at least **three steps**. Write down each step, with a guess before every measurement. Report at least one idea that did **not** help.

## Choose a program

| Theme | What it does | Where to look |
|---|---|---|
| **Word count** | counts how often each word occurs in a text file | methods to search (week 2), reading (week 5) |
| **Prime numbers** | finds all primes up to a limit by trying divisors | method (week 2), operators (week 4) |
| **Picture** | changes every pixel of a picture in memory | way to each pixel (week 5), memory (week 6) |
| **Your own** | a program you wrote, with a running time you can measure | ask first and write the agreement in the log |

The first version must be simple and correct. Do not make it slow on purpose with silly code: write it as you would on a first day.

## Rules for the steps

- Keep every version, `v0`, `v1`, `v2`, `v3`.
- Every version must give the same answers. Show how you checked it.
- Before each measurement, write your guess in the log book.
- Change one thing in each step.
- Measure with `measure.h`, at least three times, and say which compiler and level.
- One step at least is a change of method or of the form of data. Assembly is allowed, not required.

## The log book

One entry for each try, also the failed ones:

| Field | Example of what to write |
|---|---|
| what I change | one sentence |
| my guess | a number of cycles, and why |
| measured | the numbers, pasted |
| answer still right? | how you checked |
| what I learned | one or two sentences |

## What to hand in

1. **The program**, all versions.
2. **The log book.**
3. **A report** of two to four pages: where the time was at the start, the steps in order, a table of cycles for each version, the idea that did not help and why, and what you would try next.

## Grading

See the [rubric](rubric.md).
