# Worksheet 6: A circuit that remembers

**Kind:** Worksheet
**Level:** School (11 to 14).
**Time:** 20 minutes

The memory follows DATA while WRITE is `+`. While WRITE is `-` it keeps what it has.

1. The lamp starts at `0`. Fill in what it shows after each step.

   | step | WRITE | DATA | lamp after the step |
   |---|---|---|---|
   | 1 | `+` | `1` |  |
   | 2 | `+` | `T` |  |
   | 3 | `-` | `1` |  |
   | 4 | `+` | `0` |  |
   | 5 | `-` | `T` |  |

2. How many different values can a word of 18 trits keep? Write the sum as 3 to a power, then say the number in words.

   ______

3. Draw the loop of Figure 1 in your own way: the selector, the DATA input and the wire that goes back.

   *Room to draw: 5 cm*

4. A binary word of 18 bits keeps how many values? Which is more? Write the two numbers.

   ______

## Check-up

5. Why does the lamp keep its trit when WRITE is `-`? ______

6. Which part makes a gate remember: the gate or the wiring? ______

7. How many trits are in a word? ______

## Answers

1. `1`, `T`, `T`, `0`, `0`.
2. 3¹⁸ = 387,420,489: about 387 million.
3. The selector's output goes back to one of its own inputs.
4. 2¹⁸ = 262,144. The 18 trits keep more, because each place has three values.
5. Because the selector then picks its own output, so the loop sends the same trit round.
6. The wiring.
7. 18.
