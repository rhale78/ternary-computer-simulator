# Lab 1: What a compiler does

**Kind:** Worksheet
**Level:** College.
**Time:** 90 minutes

Files: `code/twice.c`, `code/scale.c`, `code/mini.c`, `code/rt.c`, `code/sum.mini`, `code/tiny.mini`. The machine runs with `--share` of a folder that holds them (drive `H:`).

## 1. Look at the real compiler

On the host: `tern cc twice.c -S -O0` and `tern cc twice.c -S`.

1. How many instructions (not comments, not `.line`) has `twice` without optimising? ______ and with the default? ______
2. Which instruction of the first version is gone in the second, and what replaced it? ______
3. Why does the first version have `PUSH FP` and `MOV FP, SP`, and the second not? ______

Now `tern cc scale.c -S` (default).

4. `times27`: the instruction for `* 27` is ______ . Which instruction would you have used? ______
5. `times10`: how does the compiler make `* 10` without `MUL`? ______ (Think: 10 = 9 + 1.)
6. `half`: what does it use for `/ 2`? ______ Why not a shift? (Guess now; week 8 answers it.) ______

## 2. Build Mini

At the prompt of TernDOS, in `H:`: `cc mini.c`, then `mini sum.mini > sum.asm`, `cc rt.c sum.asm -o sum.exe`, `sum`.

7. The size that `cc` prints for `mini.exe`: ______
8. The output of `sum`: ______
9. `wc sum.asm`: lines ______ words ______

## 3. The first three steps

Run `mini -t tiny.mini > t.txt`, `mini -p tiny.mini > p.txt`, `mini -c tiny.mini`.

10. How many tokens (`wc t.txt` gives lines; the last line is the end marker)? ______
11. How many nodes does `-c` say? ______
12. What does `-c` print? ______

## 4. The pipeline in your words

13. Name the five steps of Mini, and for each what it takes and what it gives: ______
14. Which step first finds the mistake in each? `a = 3 @ 4;` ______ `a = 3 print a;` ______ `b = 1;` (not declared) ______

## Hand in

The sheet.
