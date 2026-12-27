# Lab 8: Making the code faster

**Kind:** Worksheet
**Level:** College.
**Time:** 120 minutes

Files: `code/mini.c`, `code/rt.c`, `code/bench.mini`, `code/tiny.mini`, `code/scale.c`. Work in copies of `mini.c`.

## 1. Folding

1. Compile `tiny.mini` with `-R` and with `-R -O`. What does the line `a = 2 + 3 * 4` become? ______
2. Write a Mini line where folding **cannot** be done and say why: ______
3. `print 7 / 0;` with `-O`: does the compiler stop? ______ Why not? (Look at `fold`.) ______

## 2. Switching off one at a time

Make three copies of `mini.c`, each with one optimisation switched off, by putting `0 &&` at the front of the test:

- no folding: remove the call `fold_list(na[program]);` in `generate`
- no number in the instruction: the two tests that read `optimise && nk[nb[n]] == N_NUM`
- no `SHL`: the test that reads `optimise && op == T_STAR && ...power_of_3`

For each, compile `bench.mini` with `-R -O` and run it three times with `time`; compare the smallest runs.

4. Fill in:

| Variant | Cycles (3 runs) | Size |
|---|---|---|
| full `-O` | | |
| no folding | | |
| no number in instruction | | |
| no `SHL` | | |
| `-R` only | | |

5. Which optimisation is worth most for this program? ______ Which least? ______ Why? ______
6. Is that true for all programs? Write a program where the answer would be different: ______

## 3. The real compiler

Compile `bench.mini`'s twin `benchc.c` with `cc` on the machine and with `tern cc -O0` on the host (`-o`), run both.

7. Cycles: optimised ______ , not optimised ______ . Mini `-R -O`: ______
8. `tern cc scale.c -S`: `times10` has no `MUL`. What does it have? ______ Could Mini do the same for `* 10`? Write the rule in one sentence: ______

## 4. A rule that is wrong

9. Somebody proposes: `x / 3` as `SHR x, 1`. Give a number for which this gives another answer than `DIV`. ______ (Try 5 on the machine with `tern run --bare`: `MOV A, 5`, `SHR A, 1`, and `MOV B, 5`, `DIV B, 3`.)

## Hand in

The sheet and the table.
