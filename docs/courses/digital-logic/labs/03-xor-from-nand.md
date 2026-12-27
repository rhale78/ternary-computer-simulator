# Lab 3: exclusive or from NAND

**Kind:** Worksheet
**Level:** College.
**Time:** 60 minutes
**You need:** the simulator running, and lesson 3.
**You will have:** a circuit of four NAND gates that behaves like the XOR gate of the machine, and proof that De Morgan's law holds in it.

## Part A. The four-NAND XOR (25 minutes)

1. In the Lab choose **Circuit**, then **New**. Build:
   - two **two-way switches** named `A` and `B`
   - four **NAND2** gates (group **Binary gates**)
   - one lamp named `X`
2. Wire them as in figure 1 of lesson 3: `n1` takes A and B; `n2` takes A and the output of `n1`; `n3` takes B and the output of `n1`; the last gate takes the outputs of `n2` and `n3` and drives the lamp.
3. Click the four positions of the switches (`-` is 0 and `+` is 1) and fill in the table.

| A | B | X (your circuit) |
|---|---|---|
| `-` | `-` | |
| `-` | `+` | |
| `+` | `-` | |
| `+` | `+` | |

4. Add an **XOR2** gate (not part of the circuit yet), give it A and B and its own lamp `Y`. Do the lamps `X` and `Y` always agree? ______
5. How many transistors does your circuit have, and how many the XOR2? Use the table of binary gates in lesson 3. ______ and ______

## Part B. De Morgan with lamps (15 minutes)

6. Open a new circuit with two two-way switches `A`, `B`. Build the left side of `¬(A · B)` with one NAND2 and a lamp `L`. Build the right side `¬A + ¬B` with two INV gates and one OR2 and a lamp `R`.
7. Run through the four positions. Do `L` and `R` always agree? ______
8. Do the same for `¬(A + B)` = `¬A · ¬B` with NOR2 on one side and INV and AND2 on the other. ______

## Part C. The same with a program (10 minutes)

This part needs the .NET SDK. In a terminal, in the folder of the repository:

```text
dotnet run --project docs/courses/digital-logic/code -- tables NAND2 XOR2
```

9. Compare the two tables with your table from part A. ______
10. In the Lab, the truth table of a circuit is in the side panel. Open it for the circuit of part A. Does it agree? ______

## Part D. Majority (10 minutes)

11. Build `M = A·B + A·C + B·C` with three **two-way switches**, three AND2 and two OR2. Write its table of eight rows. ______
12. M is + when at least two inputs are +. Does your table say the same? ______

## Hand in

- The tables, the answers, and the exported circuit files of parts A and D (**Circuit**, then **Export as a file**).
- One sentence: which is easier to read, the four-NAND circuit or the XOR2 gate?
