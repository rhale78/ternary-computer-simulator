# Lab 6: Registers

**Kind:** Worksheet
**Level:** College.
**Time:** 120 minutes

Files: `code/mini.c`, `code/rt.c`, `code/deep.mini`, `code/bench.mini`. Work in a copy of `mini.c` for part 3.

## 1. Stack against registers

Compile `bench.mini` with `-S` and with `-R`, run both with the argument `time` three times each.

1. Cycles with `-S`: ______ ______ ______ . With `-R`: ______ ______ ______
2. The gain, in percent: ______ Is the gain larger or smaller than the noise of the measurement? ______
3. Sizes of the two programs: ______ ______

## 2. When they run out

Compile `deep.mini` with `-S` and with `-R` (to files), and use `wc` on both.

4. Lines with `-S`: ______ with `-R`: ______
5. The program prints two numbers. What are they? ______ Do both versions print the same? ______
6. Which of the two expressions in `deep.mini` needs a spill, and which does not? Say why. ______

## 3. Fewer registers

In `gen`, the test `use_registers && r < 4` decides when to fall back to the stack. Change `4` to `2`, recompile (as `mini2`), and compile `deep.mini` with `-R`.

7. Lines now: ______ (it was ______ )
8. Output still the same? ______
9. Change it to `1`. Lines now: ______ Output the same? ______
10. Change it to `0`. Lines: ______ How does that compare with `-S` (`fc`)? ______ In a program with `if` or `while`, what would still be different? ______

## 4. Variables in memory

11. In the code made by `mini -R` for `bench.mini`, how many times is `v_i` loaded in the second loop (look for `LD ... [v_i]`)? ______
12. The real compiler (week 6) loads `i` once in each round of the same loop when it is a global variable, and not at all when it is a local variable kept in a register. What would Mini need to do the same? ______ (a few lines in words)

## Hand in

The sheet.
