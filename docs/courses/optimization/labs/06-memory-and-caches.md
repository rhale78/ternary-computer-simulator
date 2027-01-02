# Lab 6: Memory and caches

**Kind:** Worksheet
**Level:** College and Advanced.
**Time:** 120 minutes

Files: `code/memory.c`, `code/measure.h`. Work in copies. The data cache holds 2,187 trytes and a number takes 2.

## 1. Rows and columns

1. Guess the cycles for each number for the three loops: ______

`CC MEMORY.C`, or `tern cc memory.c -o MEMORY.EXE`.

2. Results: ______
3. Why is the difference between rows and columns small on this machine? ______

## 2. A table that fits

4. Change `SIDE` to 30. How many trytes is the table now? ______ Guess the three results: ______
5. Measure: ______
6. Explain. Remember that `MEASURE` keeps the best of five runs. ______
7. Guess the three results for `SIDE` 120. Then measure: ______ What is different from `SIDE` 90? How many pages of 729 trytes does one column reach over? ______

## 3. Small caches

The machine can also be built with small caches: `tern run --small-cache` starts it so. In the web page, panel **Hardware**, switch **Large caches** off.

8. With `SIDE` 30, guess what changes with small caches: ______
9. Measure: ______

## 4. Place in memory

10. Move `one_row` above `by_rows` in the source, change nothing else, and run. Did a number change? ______
11. The diagonal line took 22,800 cycles in nine programs and 31,200 in the tenth. How could a team find out that this is luck and not a fault in the code? ______

## 5. To decide

12. The other fill rule for the instruction cache gave 13 % on `TREE` and 9 % on `CC`, for about 20 flip-flops, and was not built. Give one argument for building it and one against: ______

## Hand in

The sheet.
