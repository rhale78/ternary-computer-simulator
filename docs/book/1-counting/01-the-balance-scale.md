# 1. The balance scale

**Level:** Start (age 8 to 11).
**You need:** counting, adding and subtracting small numbers.
**You will have:** a way to write every whole number with three signs, and the knowledge that four weights are enough to weigh anything up to 40.

Can you weigh an apple of exactly 2 grams if you have only a weight of 1 gram and one of 3 grams? Think for a minute before you read on. There is a way, and it is the whole idea of this book.

## A scale with two pans

Here is a balance scale. It has two **pans**, a left one and a right one. If the pans hold the same weight, the scale is **balanced**. If not, the heavy side goes down.

![A balance scale. The apple and the 1-gram weight lie on the left pan, the 3-gram weight on the right pan, and the beam is level.](scale.svg)

*Figure 1: The apple weighs 2 grams: left side 2 + 1, right side 3.*

You have **four weights**: 1 gram, 3 grams, 9 grams and 27 grams. Notice: each is **three times** the one before.

Weigh an apple that is exactly 2 grams. You can't use 2, because you don't have a 2-gram weight. But look:

* Put the apple on the left pan.
* Put the **1** weight on the left pan next to the apple.
* Put the **3** weight on the right pan.

Left: 2 + 1 = 3 grams. Right: 3 grams. Balanced! So the apple is 2 grams, because 3 − 1 = 2.

So with this scale each weight can be in **one of three places**:

| Where the weight is | We write | It counts |
|---|---|---|
| on the right pan (opposite the apple) | **1** (plus) | adds its weight |
| on the shelf (not used) | **0** (nothing) | nothing |
| on the left pan (with the apple) | **T** (minus) | takes its weight away |

The apple weighing 2 grams: the 1-weight is on the left (T), the 3-weight is on the right (1). The 9 and 27 are on the shelf (0). We write the weights from the biggest to the smallest:

```
27  9  3  1
 0  0  1  T      this is the number 2, written 001T, or just 1T
```

`1T` means: one 3, minus one 1. 3 − 1 = 2.

> **Stop here if you like.** You know the whole idea: a number is a recipe for a scale. Each weight is plus, nothing or minus.

## Reading a number

To read a number, **add up** the weights, using minus for T.

| Written | The weights | Sum |
|---|---|---|
| `1T` | 3 − 1 | 2 |
| `10` | 3 | 3 |
| `11` | 3 + 1 | 4 |
| `1TT` | 9 − 3 − 1 | 5 |
| `1T0` | 9 − 3 | 6 |
| `1T1` | 9 − 3 + 1 | 7 |
| `10T` | 9 − 1 | 8 |
| `100` | 9 | 9 |
| `101` | 9 + 1 | 10 |
| `11T` | 9 + 3 − 1 | 11 |

The place a sign stands in tells you which weight it is. From the right: 1, 3, 9, 27, 81, ... Each place is **three times** the place on its right. Just as in your ordinary numbers each place is ten times the one on its right, and 345 means 3 hundreds, 4 tens and 5 ones.

## Writing a number

To write the number you have to find a recipe for the scale. There are two easy ways.

**Way 1: think.** Say you want 17. The 27-gram weight is a little too big, so use it on the right pan and balance the difference. 27 is 10 too much. The difference, 10, has to go on the left pan next to the apple: 10 = 9 + 1. So 27 = 17 + 9 + 1:

```
27  9  3  1
 1  T  0  T      = 27 − 9 − 1 = 17
```

**Way 2: count.** Start at 0 and go up by one each time. Here is the whole table from −13 to 13, written with three signs:

| Number | Written | Number | Written | Number | Written |
|---|---|---|---|---|---|
| -13 | `TTT` | -4 | `0TT` | 5 | `1TT` |
| -12 | `TT0` | -3 | `0T0` | 6 | `1T0` |
| -11 | `TT1` | -2 | `0T1` | 7 | `1T1` |
| -10 | `T0T` | -1 | `00T` | 8 | `10T` |
| -9 | `T00` | 0 | `000` | 9 | `100` |
| -8 | `T01` | 1 | `001` | 10 | `101` |
| -7 | `T1T` | 2 | `01T` | 11 | `11T` |
| -6 | `T10` | 3 | `010` | 12 | `110` |
| -5 | `T11` | 4 | `011` | 13 | `111` |

Look at the table and find these things:

1. **Negative numbers are free.** To write −5, take the sign of 5 (`1TT`) and turn every sign around: 1 becomes T and T becomes 1. You get `T11`. That is −5. No "minus sign" in front is needed: the T's already say it.
2. **0 is all zeros.** Nothing on the scale.
3. **The numbers up to 13 need only three signs.** With four signs you reach 40 (1 + 3 + 9 + 27), and with five signs 121.

Why 13 for three signs? 1 + 3 + 9 = 13. The biggest number is every sign a plus: `111`.

## Every number, only once

You can weigh any number from −13 to 13 with the weights 1, 3 and 9, and **each number has exactly one recipe.** There are 3 × 3 × 3 = 27 recipes (each of three weights has three places), and there are 27 numbers from −13 to 13. So no number is left out and none is written twice. A mathematician says: the way of writing is **unique**. A proof is in Part 6, chapter 2. You can check it yourself in exercise 5.

## Try it: weigh with real things

You don't need a real scale. Take a piece of paper and draw the pans and four little cards labeled 1, 3, 9, 27.

1. Ask a friend to name a number from 1 to 40. Lay the cards on the three places (right pan, shelf, left pan) so that the scale balances.
2. Swap roles.
3. Race: who finds the recipe for 38 first? (The answer is below.)

## Exercises

1. What numbers are `1T0`, `T10` and `11T`?
2. Write 8, 12 and 14 with the weights. (14 needs the 27.)
3. Write −8 and −12 without using any new thinking: use the "turn every sign around" rule on your answer to 2.
4. How many different numbers can you weigh with *two* weights, 1 and 3? Write them all.
5. Make a table with all 27 recipes of the weights 1, 3, 9. Check that two different recipes never give the same number.
6. (School) The weights go 1, 3, 9, 27, 81. What is the next one, and what are the biggest numbers with five signs?

## Answers

1. `1T0` = 9 − 3 = 6. `T10` = −9 + 3 = −6. `11T` = 9 + 3 − 1 = 11.
2. 8 = `10T` (9 − 1). 12 = `110` (9 + 3). 14 = `1TTT` (27 − 9 − 3 − 1 = 14).
3. −8 = `T01` (turn 10T around). −12 = `TT0`.
4. Two weights, three places each: 3 × 3 = 9 recipes. `00` = 0, `01` = 1, `0T` = −1, `10` = 3, `11` = 4, `1T` = 2, `T0` = −3, `T1` = −2, `TT` = −4. They are the numbers −4 to 4: nine numbers, all different.
5. The table above lists −13 to 13 with the three signs. Each number appears once. (Part 6, chapter 2 shows why.)
6. Next is 243 (81 × 3). With five signs the biggest number is 1 + 3 + 9 + 27 + 81 = 121, and the smallest is −121: 243 numbers in all.

Race: 38 = 27 + 9 + 3 − 1, so it is `111T`: the 27, the 9 and the 3 on the right pan, the 1 on the left pan with the apple.
