# Lab 10: The real compilers

**Kind:** Worksheet
**Level:** College.
**Time:** 120 minutes

Files: `code/sum.mini`, `code/sum.c`, `code/benchc.c`, `code/demo.tct`. The project is due this week.

## 1. The same program, three ways

`sum.c` is `sum.mini` written in Tern C. Compile it with `cc sum.c -o sumc.exe`, run it (`sum.exe` is the program from Mini).

1. The output of `sumc.exe` (from C) and of the program made by `mini -R -O sum.mini`. Are they equal? Use `fc` on two output files. ______
2. Sizes of the two programs: ______ ______ Why different? ______
3. Compile `sum.c` with `tern cc sum.c -S -O0` and the default. Count the instructions of `main` in each, and in the code of `mini -R -O`: ______ ______ ______

## 2. Read a phase

Open the page "How the compiler works" and read "Phase 5: the linear form".

4. What is a virtual register? ______
5. Why does the optimiser work on the linear form and not on the tree? ______ (Your guess, one sentence; then check the page.)
6. Which one thing of Mini's code generator does the page's "register allocator" do better? ______

## 3. Tercet

Compile `demo.tct` with `tct /S demo.tct`, and open `demo.C`.

7. How many lines? ______ What is `t_say`? ______ (a function of the Tercet library: where do you find it?)
8. Why does Tercet not make assembly itself? ______ What is the cost? ______

## 4. A test suite

9. Write three test programs for Mini and the output each must give: one for `while`, one for arrays, one for a mistake that must give a message. The three programs: ______
10. Write the commands that run all three, with and without `-O`, and compare the outputs (a `.BAT` file): ______

## 5. What was left out

11. Choose one thing from the list on the last slide, and say in six lines how you would add it: ______

## Hand in

The sheet and the batch file.
