# Lab 3: Scheduling

**Kind:** Worksheet
**Level:** College.
**Time:** 90 minutes

Use `code/burn.c` (one run: `burn N` does N rounds of 100 additions and prints how long it took by the machine's clock).

## 1. One alone

Run `burn 3000` alone three times.

1. The times (ms): ______
2. Are they all the same? Why or why not? ______

## 2. Three together

Run `burn 3000 & burn 3000 & burn 3000`.

3. The three times: ______
4. The average, and the average divided by the time of one alone: ______
5. A perfect scheduler with no cost would give 3.0. How far are you from it? What could be the cause? Give two guesses, then say which you could test. ______

## 3. Six together

Run six at once (`burn 3000 & ...`).

6. The times: ______
7. The ratio to one alone: ______
8. Is the ratio about twice that of three? ______

## 4. Slice and switch: arithmetic

The tick is 10 ms, the slice 9 ticks, the processor 5,000,000 cycles per second, and a `yield` costs about 1,168 cycles (the kernel's own speed test).

9. A slice in cycles: ______
10. The cost of a switch as a part of a slice, in percent: ______
11. The same for a slice of 1 tick: ______
12. Which slice do you pick for a machine that is used by one person who types, and why? ______ For one that computes for hours? ______

## 5. Who runs first?

Type `burn 3000 &`, and while it runs press a key at the prompt; the shell answers at once.

13. Why does the shell answer at once, although `BURN` has not finished its slice? (Hint: the book says which process goes first when its event comes.) ______
14. What would a user of a system without that rule feel? ______

## Hand in

The sheet.
