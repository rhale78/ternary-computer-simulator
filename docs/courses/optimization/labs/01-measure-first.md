# Lab 1: Measure first

**Kind:** Worksheet
**Level:** School and College.
**Time:** 90 minutes

Files: `code/loops.c`, `code/measure.h`, `code/crc.c`, `code/crcfast.asm`. The machine runs with `--share` of a folder that holds copies of them (drive `H:`). Work in copies.

## 1. Guess, then run

Read `loops.c`. Do not run it yet.

1. Put the six loops in order, fastest first, and guess the cycles for each number of the fastest and the slowest: ______

In TernDOS: `CC LOOPS.C`, then `LOOPS`. On your computer: `tern cc loops.c -o LOOPS.EXE`, and run `LOOPS` in TernDOS.

2. Write down the six results for the compiler you used: ______
3. Which of your guesses was furthest off? What did you expect that did not happen? ______

## 2. How much can you trust it?

4. Run `LOOPS` three times. Which numbers change? ______
5. In a copy of `measure.h`, change `round < 5` to `round < 1`. Compile and run three times. What do you see now? ______
6. Why is the smallest of several runs used and not the average? ______

Put `round < 5` back.

## 3. Move the code

7. In a copy of `loops.c`, add a second copy of `into_a_local` with another name, above `with_a_function`. Do not call it. Compile and run. Did any number change? ______
8. Somebody says: "my change saves 1 %". What would you do before you believe it? ______

## 4. Where did the time go?

`CC CRC.C CRCFAST.ASM`, then `PERF CRC`.

9. Write down the cycles, the instructions and the share of waiting for memory: ______
10. `PERF` counts the whole run. Which parts of `crc.c` are in that number? ______

## 5. Amdahl on paper

The numbers here are made up, for practice.

11. A part that takes half of the time (`p` = 0.5) becomes twice as fast. Speed-up of the whole program: ______
12. The same part becomes a thousand times as fast. Speed-up: about ______ . What is the limit? ______
13. A part takes under 1 % of the time. Is it worth a week of work? What would you need to know? ______

## Hand in

The sheet.
