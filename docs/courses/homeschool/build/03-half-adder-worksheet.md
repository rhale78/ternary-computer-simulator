# Worksheet 3: Half adders

**Kind:** Worksheet
**Level:** School (11 to 14).
**Time:** 20 minutes

S is the trit to write, C is the carry. S is the SUM gate; C is the CONS gate.

1. Fill the table.

   | A | B | S | C | A + B in decimal |
   |---|---|---|---|---|
   | `1` | `1` |  |  |  |
   | `1` | `0` |  |  |  |
   | `T` | `T` |  |  |  |
   | `T` | `1` |  |  |  |
   | `0` | `T` |  |  |  |

2. Write the carry and the sum as two trits (carry first) for each row: for the first row `C S` is ______ .

3. For which pairs is C not zero? ______

4. Draw the half adder: two inputs, two gates, two outputs.

   *Room to draw: 6 cm*

5. Why is it called "half"?

   ______

## Check-up

6. A + B = `T` + `T`. What do you write? What do you carry? ______

7. How many cases does the table of a half adder have? ______

8. In the Lab, which exercise is a half adder? ______

## Answers

1. `1`,`1`: S `T`, C `1`, 2. `1`,`0`: S `1`, C `0`, 1. `T`,`T`: S `1`, C `T`, −2. `T`,`1`: S `0`, C `0`, 0. `0`,`T`: S `T`, C `0`, −1.
2. `1T`, which is 2 (carry 1 above the place, S `T`).
3. Only for `1`,`1` (carry `1`) and `T`,`T` (carry `T`): the cases where the sum is 2 or −2.
4. Inputs A and B, each connected to both a SUM gate (output S) and a CONS gate (output C).
5. It cannot take a carry from the place below; a full adder can (unit 5).
6. Write `1`, carry `T`: −2 = `T1`.
7. Nine: 3 × 3.
8. "Add two trits".
