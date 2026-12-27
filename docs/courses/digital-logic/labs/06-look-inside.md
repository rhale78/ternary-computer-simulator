# Lab 6: look inside the gates

**Kind:** Worksheet
**Level:** College.
**Time:** 75 minutes
**You need:** the simulator running, the .NET SDK, and lesson 6.
**You will have:** a list of which transistors conduct in a binary and in a ternary gate, and your own count of the devices.

## Part A. NAND2 in the Lab (15 minutes)

1. Place two two-way switches, a **NAND2** and a lamp. Select the gate: the **Details** tab shows **Look inside** (press **Enlarge** to read the names).
2. For each position of the switches, write the transistors that conduct, and the level of the output.

| A | B | Transistors that conduct | Output |
|---|---|---|---|
| `-` | `-` | | |
| `-` | `+` | | |
| `+` | `-` | | |
| `+` | `+` | | |

3. Which two transistors form the pull-up? In series or in parallel? ______
4. And the pull-down? ______
   One row of your table has only one conducting transistor. Which row, and why is the other pull-down transistor not listed, although its gate is high? ______

## Part B. The forbidden row (10 minutes)

5. Place a three-way switch, an **INV** gate and a lamp. Set the switch to `0`. Look inside the INV. Which devices conduct? ______
6. What would this mean in a real circuit? ______ Why does the machine use INV only after two-way switches or flags? ______

## Part C. A ternary gate (15 minutes)

7. Place two three-way switches, a **MIN** and a lamp. Look inside. Set A and B to `+ +`, `0 +` and `- +`. For each, say what the output is and which transistors conduct (the Lab lists them or colours them).

| A | B | Output | Conducting |
|---|---|---|---|
| `+` | `+` | | |
| `0` | `+` | | |
| `-` | `+` | | |

8. In the row `+ +`, which transistors join the output to +5 V? How are they connected? ______

## Part D. Voltages over time (10 minutes)

9. Select the NAND2 and choose **Voltages over time**. Let the input B stay at `+` and A go from `-` to `+`. Play it. Write down the delay shown. ______
10. Change the number of gates behind the output from 1 to 16. What happens to the delay? ______ Why? ______

## Part E. Counting devices with a program (15 minutes)

In a terminal in the folder of the repository:

```text
dotnet run --project src/TernarySim.Cli -- export transistors -o transistors
```

This writes one file for every cell. Open `transistors/NAND2.json` and `transistors/MIN.json`. In PowerShell the number of devices is:

```text
(Get-Content transistors/NAND2.json | ConvertFrom-Json).devices.Count
```

11. Fill in the table.

| Cell | Devices |
|---|---|
| INV | |
| NAND2 | |
| NOR2 | |
| NTI | |
| STI | |
| MIN | |
| SUM | |
| DFF | |

12. Is the number of devices of your table the number in the [gate library](../../../hardware/gates.md)? ______
13. The file has a list `states`. For NAND2, find the entry with `inputs` `[1, 1]` and the list `on`: it holds the numbers of the conducting devices. Which are they? ______

## Hand in

Parts A to E.
