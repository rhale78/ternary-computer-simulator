# Worksheet 2: Multiplying, counting and rounding

**Kind:** Worksheet
**Level:** School (14 to 18).
**Time:** 25 minutes

1. Multiply on paper, trit by trit: `11 × 1T` (that is 4 × 2). Write the partial products, then the sum, in `1`, `0`, `T`. ______

2. Multiply `1T1 × T1` (7 × −2). ______ Write the result also as an ordinary number. ______

3. With 4 trits, what is the biggest number? ______ The smallest? ______ How many whole numbers lie between them, counting both? ______ How many patterns of 4 trits are there? ______

4. Use the counting of question 3 to say why no number can have two writings.

   ______

5. Shorten by one trit (divide by 3 and round to the nearest): 25, 17, 100. ______ (Decimal cutting would give 8, 5 and 33.) Which ones differ?

   ______

## Check-up

6. What is `T × T`? ______

7. A binary byte holds −128 to 127. What is odd about that range, compared with 4 trits? ______

8. Name one thing balanced ternary does better than binary, and one reason it does not make a computer better by itself. ______

## Answers

1. `1T` is 3 − 1 = 2. Its place 0 is `T`: add the mirror of `11`, that is `TT` (−4). Its place 1 is `1`: add `11` shifted by one place, that is `110` (12). The sum 12 − 4 = 8 is `10T`. So `11 × 1T = 10T`.
2. `T111`, that is −14 (−27 + 9 + 3 + 1). The machine gives −14.
3. Biggest 40 (`1111`), smallest −40, 81 numbers, 81 patterns.
4. Every pattern gives a number in the range, and there are as many patterns as numbers. If two patterns gave the same number, some number would be left without a pattern. But every number has at least one (by the proof of the unit). So no number has two.
5. 25 gives 8, 17 gives 6, 100 gives 33 (the machine gives 8, 6 and 33). Decimal cutting gives 8, 5, 33. So only 17 differs: 17 ÷ 3 = 5.67, which is nearer to 6.
6. `1`.
7. It has one more negative number than positive. A range of trits is symmetric.
8. Better: symmetric range, one zero, rounding to nearest, sign in the number. Not enough alone: the parts are bigger and the margins smaller (unit 1).
