# Lab 5: Code through the stack

**Kind:** Worksheet
**Level:** College.
**Time:** 90 minutes

Files: `code/mini.c`, `code/rt.c`, `code/tiny.mini`, `code/bench.mini`.

## 1. By hand, then by machine

Write the assembly for `a = 2 + 3 * 4;` **with the stack method** (every value through `A`, every left value pushed).

1. Your code: ______
2. Run `mini -S tiny.mini > t.asm` and compare. Differences: ______
3. How many `PUSH`, how many `POP`? ______ How many instructions in all for this statement? ______

## 2. A bigger one

Write `x = (a + b) * (c - d);` by hand (stack method).

4. Your code: ______
5. Make a Mini program with `var a, b, c, d, x;` and the statement, and compile it with `mini -S`. Number of `PUSH`: ______ of `MOV X, A`: ______

## 3. The cost of the stack

Compile and run `bench.mini` with `-S`: `mini -S bench.mini > bs.asm`, `cc rt.c bs.asm -o bs.exe`, `bs time`.

6. The size of `bs.exe`: ______ The cycles, three runs: ______ ______ ______
7. The runs differ. By how much (percent)? ______ Why? ______
8. The output (the sum): ______ Check it with a calculator or a small program of your own: ______

## 4. What a statement costs

9. `print x;` makes how many instructions? ______ What does `ADD SP, 2` do and why is it there? ______
10. Assignment to an array element `t[i] = e;` makes how many instructions more than `a = e;`? ______ (Use `mini -S` on both and count.)

## Hand in

The sheet.
