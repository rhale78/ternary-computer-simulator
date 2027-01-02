# Lab 4: What the compiler does for you

**Kind:** Worksheet
**Level:** College.
**Time:** 120 minutes

Files: `code/loops.c`, `code/arithmetic.c`, `code/measure.h`. Work in copies.

## 1. Four ways to compile

Build `loops.c` with each of these and run it:

- `tern cc -O0 loops.c -o LOOP0.EXE`
- `tern cc loops.c -o LOOP1.EXE`
- `tern cc -O2 loops.c -o LOOP2.EXE`
- `CC LOOPS.C` in TernDOS

1. Guess first: which rows will `-O2` change? ______
2. Fill in the table, cycles for each number.

| Loop | `-O0` | `tern cc` | `-O2` | `CC` |
|---|---|---|---|---|
| a function for each number | | | | |
| sum in a global | | | | |
| sum in a local | | | | |
| a pointer | | | | |
| four in a round | | | | |
| loads first | | | | |

## 2. Look at the code

`tern cc loops.c -S` and `tern cc -O2 loops.c -S`.

3. In `with_a_function`, is there a `CALL get` in each of the two listings? ______
4. In `into_a_local`, which instruction counts the rounds? ______
5. In `with_a_pointer`, what is there in the loop that `into_a_local` does not have? ______

## 3. The dose

6. In a copy, make `get` longer with some work that does not change its result. Compile with `-O2 -S`. Is the function still written in its place? ______ Cycles now: ______

## 4. Operators

Run `arithmetic.c`.

7. Which rows cost about as much as the loop plus one instruction? ______
8. Change `i * 9` to `i * 27`. Guess, then measure: ______
9. `i / 10 + i % 10` is cheaper than `i / d + i % d`. Why? ______
10. The variables `ten` and `nine` are `volatile`. What would go wrong without that? ______

## Hand in

The sheet and the table.
