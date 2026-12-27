# Lab 8: find the fault, and two quick designs

**Kind:** Worksheet
**Level:** College.
**Time:** 60 minutes
**You need:** the simulator running, and lesson 8.
**You will have:** practice for the midterm.

## Part A. Find the fault (20 minutes)

1. In the Lab, open the side panel tab **Exercises** and choose **Find the fault**. The bench has a full adder with one wrong wire.
2. Press **Check**. The message names the first row that fails. Write it: ______
3. Follow the routine of lesson 8: from the output of that row go backwards. Which gate gives a wrong answer? ______
4. Which wire is wrong, and where should it go? ______
5. Move the wire and press **Check**. Write the answer of the check: ______

## Part B. A two-trit zero test (15 minutes)

6. Build `ZERO = MIN(ISZ(A1), ISZ(A0))` with two three-way switches, two **ISZ**, one **MIN** and a lamp. Test all nine positions. In which positions does the lamp show `+`? ______
7. Count the transistors: ______ (ISZ 6, MIN 16)

## Part C. The sign of a two-trit number (15 minutes)

8. Build `SIGN = LEAD(A1, A0)` with two three-way switches, one **LEAD** (pins `HI` and `LO`) and a lamp. Fill in the table for the numbers it represents.

| A1 | A0 | Number (3·A1 + A0) | Lamp |
|---|---|---|---|
| `+` | `-` | | |
| `0` | `+` | | |
| `0` | `0` | | |
| `-` | `+` | | |
| `-` | `0` | | |

9. In how many of the nine positions does the lamp not show the sign of the number? ______ (Look at `+ -`: is its number positive?)
10. Why can LEAD give the sign of the number? Think of the weights 3 and 1. ______

## Part D. Practice questions (10 minutes)

11. Write the number 58 in balanced ternary, and the number −58. ______
12. Evaluate `MAX(MIN(+, 0), STI(-))` and `ANY(+, -)`. ______
13. A circuit has 2 SUM, 2 CONS and 1 ANY. How many transistors? ______ And 2 XOR2, 2 AND2, 1 OR2? ______

## Hand in

Parts A to D.
