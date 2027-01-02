# Extra lab: more pages

**Kind:** Worksheet
**Level:** College and Advanced.
**Time:** 90 minutes

This lab belongs to no week. It fits well after week 6.

Files: `code/pages.c`, `code/measure.h`. Work in copies.

Every load and every store asks the [page guard](../../../hardware/processor.md#usual-and-large-page-guard): may this program touch this page of 729 trytes? The guard remembers 27 pages. For any other page the kernel has to look into its table, and the load is done again. So a program can be slow although the cache is not the reason.

`PAGES` adds 27 numbers of each page, in two orders: all numbers of a page and then the next page, or one number of each page and then the next number of each.

## 1. Where is the edge?

1. The program tries 10, 20, 40, 60, 80, 120 and 160 pages. Guess from which size on the order makes a great difference: ______

`CC PAGES.C`, or `tern cc pages.c -o PAGES.EXE`.

2. Cycles for each number:

| Pages | page by page | across |
|---|---|---|
| 10 | | |
| 20 | | |
| 40 | | |
| 60 | | |
| 80 | | |
| 120 | | |
| 160 | | |

3. Both orders add the same numbers. How many times as many cycles does the slow one take with 80 pages? ______
4. Beyond the edge a number across costs about 30 cycles more than before it. What happens in them? ______

## 2. A better guard

The processor can be built with a guard of 81 entries: `tern run --large-guard`, or **Large page guard** in the panel **Hardware**.

5. Guess which rows of your table change, and how: ______
6. Measure again: ______
7. With 80 pages the order across is a little slower than with 60. There are 81 entries. Who needs the others? ______
8. What happens with 120 pages, and why is the large guard nearly no help there? ______

## 3. Hardware or order?

9. With 80 pages: how much faster does the large guard make the order across? ______ And how much faster does the better order make it on the usual guard? ______
10. Which of the two still helps with 160 pages? ______

## 4. Whole programs

Looking up pages takes 13.3 % of the time of `PACK`, 6.3 % of `SORT` and 2.6 % of `CC` with the usual guard.

11. What is the most that a perfect guard could save, for each of the three? ______ (Amdahl's law, lesson 1.)
12. Measured: `PACK` 11.8 %, `SORT` 3.6 %, `CC` 3.4 %, `GREP` 0 %. One of these numbers is larger than your answer to question 11. Give a possible reason: ______

## 5. To decide

13. The large guard is an option, and off. The lessons, labs and keys of several courses count with 27 pages. Would you switch it on for everybody? One argument for and one against: ______

## Hand in

The sheet.
