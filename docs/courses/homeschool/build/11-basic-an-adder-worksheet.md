# Worksheet 11: Be the adder program

**Kind:** Worksheet
**Level:** School (11 to 14).
**Time:** 20 minutes

The program `ADD3.BAS` adds place by place. At each place: `x` = trit of A + trit of B + carry. If `x` is 2 or 3, write `x − 3` and carry 1. If `x` is −2 or −3, write `x + 3` and carry −1.

1. A is 7 (`1T1`) and B is 11 (`11T`). Fill the table (place 0 is the right-hand trit).

   | place | trit of A | trit of B | carry in | x | trit written | carry out |
   |---|---|---|---|---|---|---|
   | 0 |  |  | 0 |  |  |  |
   | 1 |  |  |  |  |  |  |
   | 2 |  |  |  |  |  |  |
   | 3 | 0 | 0 |  |  |  |  |

   The total is ______ .

2. A is −7, B is 4. The total is ______ . Check with ordinary adding.

   ______

3. The program only goes to place 5, which holds numbers up to 364 and down to −364. A friend adds 400 and 1 and the program prints −328. Why? (Hint: 729 = 3⁶.)

   ______

4. What must you change so that 400 + 1 works? Write the line.

   ______

## Check-up

5. What does `TRIT(a, 0)` give? ______

6. Why does the program need a `carry` box? ______

7. Hardware adds all places at once. How does this program add? ______

## Answers

1. Place 0: `1` and `T`, carry in 0, x = 0, write 0, carry 0. Place 1: `T` and `1`, x = 0, write 0, carry 0. Place 2: `1` and `1`, x = 2, write −1, carry 1. Place 3: x = 0 + 0 + 1 = 1, write 1, carry 0. Total: −1 × 9 + 1 × 27 = 18.
2. −3. −7 is `T1T` and 4 is `11`. Place 0: −1 + 1 = 0, write 0. Place 1: 1 + 1 = 2, write −1, carry 1. Place 2: −1 + 0 + 1 = 0, write 0. The total is −1 × 3 = −3. (The real run prints `Trit by trit:-3`.)
3. Six trits hold at most 364. 401 is above that, outside the window −364 to 364, so it wraps round: the program shows 401 − 729 = −328.
4. `FOR place = 0 TO 5` becomes `FOR place = 0 TO 7` (or any number from 6 up).
5. The last trit of `a`: −1, 0 or 1.
6. A place can make a number too big for one trit; the carry brings the rest to the next place.
7. One place after another, in a loop.
