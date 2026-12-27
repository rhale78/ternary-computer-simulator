# Lab 1: three levels in the Lab

**Kind:** Worksheet
**Level:** College.
**Time:** 60 minutes
**You need:** the simulator running (see the [syllabus](../README.md#what-to-install)), and lesson 1.
**You will have:** a small circuit file and a table of what you saw.

In this lab you place your first parts, read their truth tables off the screen and count transistors with a program. Nothing can break.

## Part A. A wire, a switch, a lamp (10 minutes)

1. Open the page and choose **Lab**. Choose **Circuit**, then **New**.
2. From the palette on the left, group **Inputs**, pull a **three-way switch** onto the board. From **Outputs** pull a **lamp**. Draw a wire from the pin of the switch to the pin of the lamp.
3. Click each position of the switch. Write down what the lamp shows.

| Switch | Lamp |
|---|---|
| `-` | ______ |
| `0` | ______ |
| `+` | ______ |

4. Remove the switch and pull a **two-way switch** instead. How many positions does it have? ______

## Part B. Three one-input gates (15 minutes)

Build this circuit. Name the switch `A` (select it and press F2).

- one three-way switch `A`
- three gates from the group **Inverters and detectors**: NTI, PTI, STI
- three lamps, one behind each gate, named `NTI`, `PTI` and `STI`
- a wire from `A` to the input of every gate

Click the three positions of `A` and fill in the table.

| A | NTI lamp | PTI lamp | STI lamp |
|---|---|---|---|
| `-` | | | |
| `0` | | | |
| `+` | | | |

5. For which value of A do NTI and PTI give different answers? ______
6. Open the **truth table** in the side panel. Does it agree with your table? ______

## Part C. Look inside (15 minutes)

7. Set A to `0` and select the STI gate. The **Details** tab shows **Look inside** (press **Enlarge** to read the names). Which transistors conduct? Write their names (P1, N2, and so on). ______
8. Do the same with A at `+`. ______
9. Select the NTI gate and **Look inside**. For each position of A, how many of its two transistors conduct? ______
10. Select the STI and choose **Voltages over time**. Choose A going from `-` to `+`, and one gate behind it. Play it. Then choose 16 gates behind it. What changes in the curve? ______

## Part D. Counting transistors with a program (15 minutes)

This part needs the .NET SDK. Open a terminal in the folder of the repository.

```text
dotnet run --project docs/courses/digital-logic/code -- tables STI NTI PTI AND2 NAND2
```

The program prints the truth tables of the gates, read from the very definitions that the Lab uses. Compare them with Part B. Then write the transistor counts, which `tern export transistors` lists as the devices of each drawing (the numbers are also in [the gate library](../../../hardware/gates.md)):

| Gate | Binary or ternary | Transistors |
|---|---|---|
| INV | | |
| NAND2 | | |
| NTI | | |
| STI | | |
| MIN | | |
| SUM | | |

11. How many times as many transistors does the ternary AND (MIN) need as the binary AND (AND2 has 6)? ______
12. A binary full adder is 2 XOR, 2 AND and 1 OR. Its transistors: ______. A ternary full adder is 2 SUM, 2 CONS and 1 ANY. Its transistors: ______.

## Hand in

- The tables of parts A and B, and your answers to the questions.
- The circuit of part B, saved with **Circuit**, then **Export as a file**.
- Two sentences: what surprised you about the middle level?
