# Worksheet 10: Three ways

**Kind:** Worksheet
**Level:** School (11 to 14).
**Time:** 20 minutes

Here is a function from the unit:

```basic
FUNCTION Word$ (n)
  BRANCH n
    NEGATIVE: Word$ = "below zero"
    ZERO: Word$ = "zero"
    POSITIVE: Word$ = "above zero"
  END BRANCH
END FUNCTION
```

1. What does `Word$(-7)` give? ______  And `Word$(0)`? ______  And `Word$(100)`? ______

2. A number is "negative", "zero" or "positive". How many ways does `BRANCH` have? ______

3. Write the same with `IF`, `ELSEIF` and `ELSE`.

   *Room to write: 5 cm*

4. For the numbers −4, −2, 0, 2, 4, write what the unit's program prints.

   ______

5. A friend says "the sign of a number is one trit". Is that right? Explain, using the numbers 5 and −5 in trits.

   ______

## Check-up

6. What does `BRANCH` look at? ______

7. How do you give back the answer in a function? ______

8. Name one thing `IF` can do that `BRANCH` cannot. ______

## Answers

1. `below zero`, `zero`, `above zero`.
2. Three.
3. `IF n < 0 THEN Word$ = "below zero" ELSEIF n = 0 THEN Word$ = "zero" ELSE Word$ = "above zero"`, written on several lines and closed with `END IF`.
4. `-4 is below zero`, `-2 is below zero`, `0 is zero`, `2 is above zero`, `4 is above zero`.
5. Yes. The sign is plus, zero or minus, which is one trit. 5 is `1TT` and its sign is `1`, the top trit. −5 is `T11` and its sign is `T`, the top trit. (The sign of a number is its highest non-zero trit.)
6. The sign of a number.
7. By assigning to the name of the function.
8. Test any condition, such as `n > 10 AND n < 20`.
