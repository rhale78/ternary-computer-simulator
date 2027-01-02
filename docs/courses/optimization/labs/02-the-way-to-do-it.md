# Lab 2: The way to do it first

**Kind:** Worksheet
**Level:** School and College.
**Time:** 100 minutes

Files: `code/algorithm.c`, `code/measure.h`. Work in copies. Write your guess **before** each run.

## 1. Three ways

1. Read the three functions. How many comparisons does each need to find one word among 500, roughly? ______

Compile and run: `CC ALGORITHM.C` in TernDOS (or `tern cc algorithm.c -o ALGO.EXE` on your computer, then run it in TernDOS).

2. Cycles for each word, the three ways: ______
3. Divide the slowest by the fastest: ______

## 2. Half as many words

4. Guess what happens to each way if the list has 250 words and you ask for 50: ______

Change `WORDS` to 250 and `ASKED` to 50. Keep `ASKED` at a fifth of `WORDS`, because the program takes the word number `k * 5`.

5. Results: ______
6. Which way changed most, and which hardly at all? Explain with the number of comparisons. ______

Put `WORDS` and `ASKED` back.

## 3. A fuller table

`PLACES` must always be larger than `WORDS`, or the program never ends.

7. Change `PLACES` to 503. Guess the third way's result, then run: ______
8. Why does a fuller table cost more? ______

Put 1459 back.

## 4. A worse number

9. In `place_of`, change `h * 31` to `h`. Now the number is only the sum of the letters. Guess, then run. Results: ______
10. Why are so many words now sent to the same places? ______
11. The program still says `found 100`. What does that tell you about testing speed and testing answers? ______

## 5. Work you do not do

12. The text screen of the TERN-1 scrolls without copying. Think of a program of yours that does the same work again and again. What could it skip? ______

## Hand in

The sheet.
