# Worksheet 5: Adders

**Kind:** Worksheet
**Level:** School (14 to 18).
**Time:** 25 minutes

1. Half adder: a SUM b is the sum trit, a CONS b the carry. Fill in.

   | a | b | sum | carry |
   |---|---|---|---|
   | 1 | 1 |  |  |
   | 1 | T |  |  |
   | T | T |  |  |
   | 0 | 1 |  |  |

2. A full adder has 2 SUM gates, 2 CONS gates and 1 ANY gate. How many gates has a 6-trit ripple adder? An 18-trit one? ______

3. Each carry passes through 2 gates. How many gate delays does the longest path of an 18-trit ripple adder have, roughly? ______

4. Add `1T1` and `11T` (7 and 11) with the full adder, place by place. Write carries.

   ______

5. The `ADDER 25 38` table of the unit gives a carry out at place 27 and a carry in at place 81. Say in your own words why.

   ______

## Check-up

6. What does the ANY gate do in a full adder? ______

7. What makes a ripple adder slow? ______

8. What can a designer buy with more gates? ______

## Answers

1. (1,1): sum T, carry 1. (1,T): sum 0, carry 0. (T,T): sum 1, carry T. (0,1): sum 1, carry 0.
2. 30 and 90.
3. About 36 (2 × 18).
4. Place 0: 1 + T = 0, carry 0. Place 1: T + 1 = 0, carry 0. Place 2: 1 + 1 = 2, written as T, carry 1. Place 3: 0 + 0 + 1 = 1. The result is `1T00`: 27 − 9 = 18, and 7 + 11 = 18.
5. At place 27 both trits are 1, so 1 + 1 = 2, written as T with a carry of 1. That carry goes in at the next place (81), where it is the only thing to add: the sum there is 1.
6. It joins the two carries of the two half adders into one carry. At most one of them is not zero.
7. Each carry waits for the one before it.
8. Shorter carry paths: look-ahead of carries. The price is more gates.
