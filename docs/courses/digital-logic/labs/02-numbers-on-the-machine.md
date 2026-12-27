# Lab 2: numbers on the machine

**Kind:** Worksheet
**Level:** College.
**Time:** 60 minutes
**You need:** the simulator running, and lesson 2.
**You will have:** a circuit that negates a number, and a table that you checked against the machine.

## Part A. Convert by hand, check with the machine (20 minutes)

Convert each number by hand into balanced ternary (use `T` for −1). Then ask the machine: at the prompt of the **Screen** type `calc` and the number, for example `calc 58`. The line "trits" shows the answer with the leading zeros.

| Number | By hand | `calc` says | Same? |
|---|---|---|---|
| 10 | | | |
| 37 | | | |
| 58 | | | |
| 100 | | | |
| 200 | | | |
| −100 | | | |

1. Which of your answers was wrong the first time, and why? ______

Now the other direction. Work out the decimal value of `1T01T` and of `T10T1` by hand. Type `calc 0t1T01T` and `calc 0tT10T1` (the prefix `0t` says "trits follow"). ______

## Part B. A circuit that negates (20 minutes)

In the Lab, choose **Circuit**, then **New**, and build this:

- one **number input** (group **Inputs**). It gives a number from −13 to 13 as three trits on the pins `T0`, `T1` and `T2`.
- three **STI** gates, one behind each pin
- one **number display** (group **Outputs**) set to 3 trits. Wire the outputs of the three STI gates to its pins `T0` to `T2`.

Click the number input to 5, 7 and −13, and write what the display shows.

| Input | Display |
|---|---|
| 5 | |
| 7 | |
| −13 | |
| 0 | |

2. Add a **trit display** behind the number input and another behind the STI gates. Write 5 and its negative in trits: ______ and ______.
3. What does the circuit do for every number between −13 and 13? Why does it need no carry? ______

## Part C. The binary side (15 minutes)

4. Negate 5 in 8-bit two's complement by hand: invert, add one. ______
5. Which of the two negations used an adder? ______
6. In 8 bits, what is −(−128)? ______ Is there a trit number that has no negative? Say why. ______

## Part D. Sizes (5 minutes)

7. Fill in the table. 3^n counts all the values n trits can hold.

| Trits | 3^n | Reach (±) | Bits that hold as many values (log₂ 3^n) |
|---|---|---|---|
| 5 | | | |
| 9 | | | |
| 18 | | | |

## Hand in

Parts A to D, and the circuit of part B as a file (**Circuit**, then **Export as a file**).
