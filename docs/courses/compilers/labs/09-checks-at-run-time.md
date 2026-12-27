# Lab 9: Checks at run time

**Kind:** Worksheet
**Level:** College.
**Time:** 90 minutes

Files: `code/mini.c`, `code/rt.c`, `code/oops.mini`, `code/bench.mini`, `code/divzero.mini`, `code/overrun.c`. Work in a copy of `mini.c` for part 3.

## 1. With and without

1. Compile `oops.mini` with `-R` and with `-R -B`. The output of each: ______ ______
2. In the unchecked run: what is wrong with the program, and why does it not say so? ______
3. Look at the code of the checked version (`mini -R -B oops.mini`): find the two compares. Write the two lines with `CMP`: ______

## 2. What it costs

Compile `bench.mini` with `-R -O` and with `-R -O -B`; run each three times with `time`.

4. Cycles: ______ ______ ______ and ______ ______ ______
5. Increase in percent: ______ Size increase in trytes: ______
6. The index in `bench.mini` is never wrong. Why pay? Give an argument for and one against. ______

## 3. Find it earlier

A constant index outside the array, `t[4] = 1;` with `var t[4];`, can be found by the **compiler**.

7. Add that check to `check_list` and `check_expr` (the index is a number, `nk == N_NUM`). Which two places? ______
8. A test with `t[4] = 1;` and one with `print t[7];`: the messages ______ ______
9. Does `t[i]` with a variable `i` still compile? ______

## 4. The hardware check

10. Compile and run `divzero.mini`. The message and the exit code (`echo %ERRORLEVEL%`): ______
11. What did the compiler do to make this happen? ______ (Nothing: say who did.)
12. Run `cc /B overrun.c` and `overrun`. Compare the message with Mini's: same, different? ______

## Hand in

The sheet and your changed lines.
