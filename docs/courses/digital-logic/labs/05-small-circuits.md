# Lab 5: small circuits

**Kind:** Worksheet
**Level:** College.
**Time:** 75 minutes
**You need:** the simulator running, the .NET SDK, and lesson 5.
**You will have:** a map and a circuit by hand, a circuit by the synthesiser, and a SUM gate built from selectors.

## Part A. BIG by hand (15 minutes)

1. Fill in the Karnaugh map of `BIG` (1 for the digits 5 to 9, x for 10 to 15). Draw the groups on it.

| DC \ BA | 00 | 01 | 11 | 10 |
|---|---|---|---|---|
| **00** | | | | |
| **01** | | | | |
| **11** | | | | |
| **10** | | | | |

   *Room to draw: 4 cm*

2. Write the formula: ______
3. Count the gates and transistors of your formula with AND2 and OR2 (6 transistors each): ______

## Part B. BIG in the Lab (15 minutes)

4. In the Lab build your formula. Four two-way switches `A`, `B`, `C`, `D`, your gates, one lamp. Test the ten valid digits: set the switches to the digit (`-` is 0, `+` is 1) and note the lamp. (The Lab has no digit input for binary: you set the four switches by hand.)

| Digit | 0 | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 |
|---|---|---|---|---|---|---|---|---|---|---|
| BIG | | | | | | | | | | |

5. Now build the form of the synthesiser, `BIG = C ? (A ? 1 : B) : D`, with two **MUX2** gates from the group **Selectors** (MUX2 passes its pin `A` when the select is `-` and `B` when it is `+`) and one constant `+` (a **constant level**). Do both circuits agree for the ten valid digits? ______

## Part C. The tool (10 minutes)

```text
dotnet run --project docs/courses/digital-logic/code -- synth
```

6. Copy the first two output lines. ______
7. By how many transistors does the don't-care save? ______ What would you have to promise to use it? ______

## Part D. SUM out of selectors (25 minutes)

8. In the Lab open the side panel tab **Exercises** and choose **SUM out of selectors**. The exercise lays switches and a lamp on the bench. You may only use MUX3 gates (and constants).
9. Build SUM and press **Check**. Write down how many MUX3 you used and what each does. ______
10. A MUX3 has 16 transistors. How many transistors do your selectors have? ______ And the SUM cell of the library? ______ (36, see the [gate library](../../../hardware/gates.md).)

## Part E. Think (10 minutes)

11. For three-valued inputs a table of 4 inputs has 81 rows. Why can nobody draw a map for it on paper? What do you do instead? ______

## Hand in

Parts A to E, and the circuits of part B and part D as files (**Circuit**, then **Export as a file**).
