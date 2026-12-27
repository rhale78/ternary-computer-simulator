# Lab 2: decisions

**Kind:** Worksheet
**Level:** College.
**Time:** 75 minutes
**You need:** lesson 2, and the programs `max.asm`, `signs.asm`, `signs2.asm` and `count.asm` from `docs/courses/assembly/code/`.
**You will have:** a loop that you guarded, a program with three ways, and a measured comparison of `BR3` with two jumps.

## Part A. Read and run (15 minutes)

1. Run `max.asm` with `--trace`. Which instruction does **not** jump, and why? ______

2. Change the first number to 99 and run again. How many instructions now? ______ Which line of the trace is missing? ______

3. Run `count.asm`. What is `A`? ______ Change `MOV B, 5` to `MOV B, 0` and run it with `--seconds 2`. What do you see? ______ Why? ______

## Part B. Write (35 minutes)

4. Write `min3.asm`: the smallest of three numbers in memory, in `A`. Use `CMP` and `JLE` or `JGE`. Test with three different orders of 8, -4 and 15. Paste your program:

   ```text
   ______
   ______
   ______
   ______
   ```

5. Write `sum_pos.asm`: the sum of the positive numbers only, in a table of ten words (take the table of `signs.asm`). Which jump do you use to skip a number? ______ What is the answer for that table? ______

6. Write `sign_of.asm`: puts -1, 0 or +1 into `A`, depending on the sign of `B`, using only `TST`, `BR3` and `MOV`. (There is an instruction `SGN` that does it in one step. Do you need it?) ______

7. Write a loop that counts from 10 down to 1 and adds the numbers. `A` should be 55. Which register do you use as the counter? ______ How many times does `DJNZ` jump? ______

## Part C. Measure (15 minutes)

8. Run `signs.asm` and `signs2.asm` and write the lines "The program has ended after ..." here:

   `signs.asm`: ______
   `signs2.asm`: ______

9. Change the table so that all ten numbers are zero. Run both again. Which program is now faster, and by how much? ______

10. Change the table so that all ten numbers are negative. Which is faster now, and by how many cycles? ______ Make a guess why, then test your guess (with `--trace`, or by changing a program). Your guess and your test: ______

## Part D. Think (10 minutes)

11. In `signs.asm` the lines `ADD A, 1`, `ADD C, 1` and `ADD D, 1` change `S`. Why does that not hurt? ______

12. In binary there is a "zero flag". Why does the T18 not need one? ______

## Hand in

The filled sheet and the programs of 4 to 7.
