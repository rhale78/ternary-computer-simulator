# Worksheet 13: Tercet

**Kind:** Worksheet
**Level:** School (14 to 18).
**Time:** 25 minutes

The list is `5, -3, 0, 12, -7, 0, 0, 9, -1, -20` (as in `SIGNS.TCT`).

1. How many numbers are below zero? ______ What is the sum? ______ What is the largest? ______

2. What does `match n <=> 0` do for `n` = −4? ______

3. What does `"twelve".to_int() ?? -1` print, and why?

   ______

4. Write a `fun` that gives `"cold"` below 0, `"zero"` at 0 and `"warm"` above.

   *Room to write: 6 cm*

5. Name one use where a `maybe` is good and one where it is dangerous.

   ______

## Check-up

6. What is the difference between `let` and `var`? ______

7. What does `say` do? ______

8. What does `??` give? ______

## Answers

1. 4; −5; 12.
2. It takes the branch for `-`: it returns `"below zero"` in the program of the unit.
3. `-1`: the text `twelve` is not a number, so the default is used.
4. `fun feel(n: int) -> text`, then `match n <=> 0` with the three branches `- return "cold"`, `0 return "zero"`, `+ return "warm"`, then `end match` and `end fun`.
5. Good: an uncertain forecast, a sensor that has no reading yet. Dangerous: a door lock, a payment, a medicine dose.
6. `let` names a value that does not change; `var` names one that can change.
7. It prints.
8. The value on the left, or the default on the right if the left side fails.
