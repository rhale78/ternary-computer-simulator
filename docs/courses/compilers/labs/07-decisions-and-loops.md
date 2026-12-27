# Lab 7: Decisions and loops

**Kind:** Worksheet
**Level:** College.
**Time:** 90 minutes

Files: `code/mini.c`, `code/cond.mini`, `code/pick.c`, `code/pickcost.c`.

## 1. The code of `while` and `if`

Compile `cond.mini` with `-R` to a file and read it.

1. Mark in it: the label of the top of the loop, the jump out of the loop, the jump back. ______
2. Which jump does the compiler use for `n > 1` (the condition is false when...)? ______ Why that one? ______
3. How many jumps does one round of the loop make when `n > 1`? ______ when `n <= 1`? ______

## 2. A number as a condition

4. `while (n)` makes `CMP A, 0` and `JEQ`. What does the loop do for `n` = -5? ______ Try it with a program that starts with `n = -2` and counts up to zero. ______

## 3. Three-way

Run `tern cc pick.c -S` and read both functions.

5. How many `CMP` has `pick_if`? ______ `pick_branch`? ______
6. Run `pickcost` on the machine (`cc pickcost.c pick.c`, then `pickcost`). Run it three times and take the smallest figure of each place. Fill in: ______

| | less | equal | greater |
|---|---|---|---|
| `pick_if` | | | |
| `pick_branch` | | | |

7. In which cases is `pick_branch` cheaper? ______ In which not? ______
8. Add a third function `pick_qq` to `pick.c`: `return (a <=> b) ?? -1 : 0 : 1;` (declare it in `pickcost.c` and measure it the same way). Its code (`-S`): ______ Its cycles: ______ ______ ______

## 4. Think

9. The real compiler did not turn the two `if`s of `pick_if` into one `BR3`. Say in two sentences what it would have to know to do it. ______
10. Why does a `branch` with the zero case last or first matter (see the page on optimising by hand)? ______

## Hand in

The sheet.
