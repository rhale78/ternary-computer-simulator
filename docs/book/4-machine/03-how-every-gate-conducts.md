# 3. How every gate conducts

**Level:** College (reference chapter; the first section is School).
**You need:** chapter 2.
**You will have:** for every gate of the library, and for every input it can see, the names of the transistors that are closed and the level at the output. You can check any gate with a pencil.

## How to use this chapter

The tables below were **not typed**: `tools/book-schematics/tables.mjs gates` printed them from the files of `tern export transistors`, where the switch solver (`SwitchSolver`) had computed, for each input combination, which devices conduct and what level Y settles at. The device names (P1, N3, ...) are those in the pictures of [schematics/transistors](schematics/transistors/) and in [transistors.md](../../hardware/transistors.md).

Try this with the first gate, **AND2** (binary, only − and +). The row for A = +, B = − says: devices P2 and N3 conduct, and Y settles at −. Two devices only, one P and one N, and they pull towards different rails through different networks of the gate; the solver checks that none of the paths joins +5 V to −5 V. For the row (+, +) the closed devices are N1, N2 and P3, and Y is +. Open [AND2.svg](schematics/transistors/AND2.svg) next to the table and follow the wires of those devices with a finger.

Rules that hold in every table of this chapter:

* **Exactly one network wins.** For every row one of the pull-up (to +5 V), middle (to 0 V) and pull-down (to −5 V) networks is closed. The solver reports no rail-to-rail path in any row.
* **Names with a number above 4 or so belong to the networks, names 1 to 4 usually to the eyes** (the NTI and PTI copies of the inputs). A device name is only unique inside one gate.
* **Binary gates** show only rows with − and +. **MUX2** shows rows with S = − and +. **MUX3** shows the three values of S with data N = −, Z = 0, P = +, which is enough to see which transmission gates open (the data itself only passes through).
* Flip-flops and the bus driver have no table here: their drawings are `DFF.svg`, `DFFERZ.svg` and `TBUF.svg` in the same folder, and the flip-flop is explained in chapter 4.

A picture of each gate with one or two inputs, one panel per input combination, is in the file `<GATE>-states.svg` (green: conducting, blue: level −, grey: 0, orange: +).

## The tables

### AND2

| A | B | Y | devices that conduct |
|---|---|---|---|
| - | - | - | P1 P2 N3 |
| + | - | - | P2 N3 |
| - | + | - | P1 N2 N3 |
| + | + | + | N1 N2 P3 |

### AND3

| A | B | C | Y | devices that conduct |
|---|---|---|---|---|
| - | - | - | - | P1 P2 P3 N4 |
| + | - | - | - | P2 P3 N4 |
| - | + | - | - | P1 P3 N2 N4 |
| + | + | - | - | P3 N4 |
| - | - | + | - | P1 P2 N3 N4 |
| + | - | + | - | P2 N3 N4 |
| - | + | + | - | P1 N2 N3 N4 |
| + | + | + | + | N1 N2 N3 P4 |

### ANY

| A | B | Y | devices that conduct |
|---|---|---|---|
| - | - | - | P1 P2 P3 P4 N5 N6 N7 N8 N9 N10 N11 N12 |
| 0 | - | - | N1 P2 P3 P4 P10 N6 N7 N8 N9 N10 N12 |
| + | - | 0 | N1 N2 P3 P4 P6 P8 P10 N6 N8 P12 N10 N12 |
| - | 0 | - | P1 P2 N3 P4 P7 N5 N6 N7 N9 N11 N12 |
| 0 | 0 | 0 | N1 P2 N3 P4 P6 P7 P10 N6 N7 P11 N9 N12 |
| + | 0 | + | N1 N2 N3 P4 P6 P7 P8 P10 N6 P11 P12 N12 |
| - | + | 0 | P1 P2 N3 N4 P5 P7 P9 N5 N7 P11 N9 N11 |
| 0 | + | + | N1 P2 N3 N4 P5 P6 P7 P9 P10 P11 |
| + | + | + | N1 N2 N3 N4 P5 P6 P7 P8 P9 P10 P11 P12 |

### BUF

| A | Y | devices that conduct |
|---|---|---|
| - | - | P1 P2 N3 N4 |
| 0 | 0 | N1 P2 P4 N3 |
| + | + | N1 N2 P3 P4 |

### CONS

| A | B | Y | devices that conduct |
|---|---|---|---|
| - | - | - | P1 P2 P3 P4 N5 N6 N7 N8 |
| 0 | - | 0 | N1 P2 P3 P4 P8 N5 N6 N8 |
| + | - | 0 | N1 N2 P3 P4 P6 P8 N6 N8 |
| - | 0 | 0 | P1 P2 N3 P4 P7 N5 N6 N7 |
| 0 | 0 | 0 | N1 P2 N3 P4 P7 P8 N5 N6 |
| + | 0 | 0 | N1 N2 N3 P4 P6 P7 P8 N6 |
| - | + | 0 | P1 P2 N3 N4 P5 P7 N5 N7 |
| 0 | + | 0 | N1 P2 N3 N4 P5 P7 P8 N5 |
| + | + | + | N1 N2 N3 N4 P5 P6 P7 P8 |

### GATE0

| EN | A | Y | devices that conduct |
|---|---|---|---|
| - | - | 0 | N2 P2 |
| 0 | - | - | N1 N2 P2 N3 |
| + | - | - | N1 N3 |
| - | 0 | 0 | N2 P2 |
| 0 | 0 | 0 | P2 N3 |
| + | 0 | 0 | P1 N1 N3 |
| - | + | 0 | N2 P2 |
| 0 | + | + | P1 P2 N3 |
| + | + | + | P1 N3 |

### INV

| A | Y | devices that conduct |
|---|---|---|
| - | + | P1 |
| + | - | N1 |

### ISP

| A | Y | devices that conduct |
|---|---|---|
| - | - | P1 N2 |
| 0 | - | P1 N2 |
| + | + | N1 P2 |

### ISZ

| A | Y | devices that conduct |
|---|---|---|
| - | - | P1 P2 N2 |
| 0 | + | N1 P2 P3 |
| + | - | N1 N3 |

### LEAD

| HI | LO | Y | devices that conduct |
|---|---|---|---|
| - | - | - | P1 P2 P3 P4 N5 N6 N7 N8 N9 |
| 0 | - | - | N1 P2 P3 P4 P5 N5 P8 N6 N8 N9 |
| + | - | + | N1 N2 P3 P4 P5 P7 N5 P8 |
| - | 0 | - | P1 P2 N3 P4 N5 N6 N7 N9 |
| 0 | 0 | 0 | N1 P2 N3 P4 P5 N5 P8 P9 N6 N9 |
| + | 0 | + | N1 N2 N3 P4 P5 P7 N5 P8 P9 |
| - | + | - | P1 P2 N3 N4 N6 N7 N9 |
| 0 | + | + | N1 P2 N3 N4 P5 P6 P8 P9 N9 |
| + | + | + | N1 N2 N3 N4 P5 P6 P7 P8 P9 |

### MAX

| A | B | Y | devices that conduct |
|---|---|---|---|
| - | - | - | P1 P2 P3 P4 N5 N6 N7 N8 |
| 0 | - | 0 | N1 P2 P3 P4 N5 N6 P8 N8 |
| + | - | + | N1 N2 P3 P4 P6 P8 N8 |
| - | 0 | 0 | P1 P2 N3 P4 N5 N6 P7 N7 |
| 0 | 0 | 0 | N1 P2 N3 P4 N5 N6 P7 P8 |
| + | 0 | + | N1 N2 N3 P4 P6 P7 P8 |
| - | + | + | P1 P2 N3 N4 P5 N5 P7 |
| 0 | + | + | N1 P2 N3 N4 P5 N5 P7 P8 |
| + | + | + | N1 N2 N3 N4 P5 P6 P7 P8 |

### MIN

| A | B | Y | devices that conduct |
|---|---|---|---|
| - | - | - | P1 P2 P3 P4 N5 N6 N7 N8 |
| 0 | - | - | N1 P2 P3 P4 N5 N6 N8 |
| + | - | - | N1 N2 P3 P4 N6 N8 |
| - | 0 | - | P1 P2 N3 P4 P7 N5 N6 N7 |
| 0 | 0 | 0 | N1 P2 N3 P4 P7 P8 N5 N6 |
| + | 0 | 0 | N1 N2 N3 P4 P6 P7 P8 N6 |
| - | + | - | P1 P2 N3 N4 P5 P7 N5 N7 |
| 0 | + | 0 | N1 P2 N3 N4 P5 P7 P8 N5 |
| + | + | + | N1 N2 N3 N4 P5 P6 P7 P8 |

### MUL

| A | B | Y | devices that conduct |
|---|---|---|---|
| - | - | + | P1 N2 P3 P4 P5 P6 P8 N6 |
| 0 | - | 0 | N1 P2 P3 P4 P5 P6 N6 P10 N7 N9 |
| + | - | - | N1 P2 N3 P4 P5 P6 P7 N7 N9 N11 |
| - | 0 | 0 | P1 N2 P3 N4 P5 P8 N6 P11 N7 N8 |
| 0 | 0 | 0 | N1 P2 P3 N4 P5 N6 P10 P11 N7 |
| + | 0 | 0 | N1 P2 N3 N4 P5 P7 P10 P11 N7 N11 |
| - | + | - | P1 N2 P3 N4 N5 N6 P11 N8 N10 |
| 0 | + | 0 | N1 P2 P3 N4 N5 P9 N6 P10 P11 N10 |
| + | + | + | N1 P2 N3 N4 N5 P7 P9 P10 P11 N10 N11 |

### MUX2

| S | A | B | Y | devices that conduct |
|---|---|---|---|---|
| - | - | - | - | N1 P3 |
| + | - | - | - | N2 N3 |
| - | 0 | - | 0 | P1 N1 P3 |
| + | 0 | - | - | N2 N3 |
| - | + | - | + | P1 P3 |
| + | + | - | - | N2 N3 |
| - | - | 0 | - | N1 P3 |
| + | - | 0 | 0 | P2 N2 N3 |
| - | 0 | 0 | 0 | P1 N1 P3 |
| + | 0 | 0 | 0 | P2 N2 N3 |
| - | + | 0 | + | P1 P3 |
| + | + | 0 | 0 | P2 N2 N3 |
| - | - | + | - | N1 P3 |
| + | - | + | + | P2 N3 |
| - | 0 | + | 0 | P1 N1 P3 |
| + | 0 | + | + | P2 N3 |
| - | + | + | + | P1 P3 |
| + | + | + | + | P2 N3 |

### MUX3

| S | N | Z | P | Y | devices that conduct |
|---|---|---|---|---|---|
| - | - | 0 | + | - | N1 P2 N2 P5 N6 P7 N8 |
| 0 | - | 0 | + | 0 | P2 N2 P3 N3 N5 P6 P7 N8 |
| + | - | 0 | + | + | P3 P4 N5 P6 N7 P8 |

### NAND2

| A | B | Y | devices that conduct |
|---|---|---|---|
| - | - | + | P1 P2 |
| + | - | + | P2 |
| - | + | + | P1 N2 |
| + | + | - | N1 N2 |

### NMAX

| A | B | Y | devices that conduct |
|---|---|---|---|
| - | - | + | P1 N2 P3 P4 P5 P6 P7 N6 N7 |
| 0 | - | 0 | N1 P2 P3 P4 P5 P6 N6 N7 P9 |
| + | - | - | N1 P2 N3 P4 P5 P6 N7 N9 |
| - | 0 | 0 | P1 N2 P3 N4 P5 P7 N6 N7 P8 |
| 0 | 0 | 0 | N1 P2 P3 N4 P5 N6 N7 P8 P9 |
| + | 0 | - | N1 P2 N3 N4 P5 N7 N9 |
| - | + | - | P1 N2 P3 N4 N5 N6 N8 |
| 0 | + | - | N1 P2 P3 N4 N5 N6 N8 |
| + | + | - | N1 P2 N3 N4 N5 N8 N9 |

### NMIN

| A | B | Y | devices that conduct |
|---|---|---|---|
| - | - | + | P1 P2 N3 P4 P5 P6 P7 |
| 0 | - | + | N1 P2 N3 P4 P5 P7 P9 |
| + | - | + | N1 N2 P3 P4 P5 P7 P9 |
| - | 0 | + | P1 P2 N3 N4 P5 P6 P8 |
| 0 | 0 | 0 | N1 P2 N3 N4 P5 P8 P9 N6 N7 |
| + | 0 | 0 | N1 N2 P3 N4 P5 P8 P9 N7 N8 |
| - | + | + | P1 P2 N3 N4 N5 P6 P8 N9 |
| 0 | + | 0 | N1 P2 N3 N4 N5 P8 P9 N6 N9 |
| + | + | - | N1 N2 P3 N4 N5 P8 P9 N8 N9 |

### NOR2

| A | B | Y | devices that conduct |
|---|---|---|---|
| - | - | + | P1 P2 |
| + | - | - | N1 |
| - | + | - | P1 N2 |
| + | + | - | N1 N2 |

### NTI

| A | Y | devices that conduct |
|---|---|---|
| - | + | P1 |
| 0 | - | N1 |
| + | - | N1 |

### OR2

| A | B | Y | devices that conduct |
|---|---|---|---|
| - | - | - | P1 P2 N3 |
| + | - | + | N1 P3 |
| - | + | + | P1 N2 P3 |
| + | + | + | N1 N2 P3 |

### OR3

| A | B | C | Y | devices that conduct |
|---|---|---|---|---|
| - | - | - | - | P1 P2 P3 N4 |
| + | - | - | + | N1 P4 |
| - | + | - | + | P1 N2 P4 |
| + | + | - | + | N1 N2 P4 |
| - | - | + | + | P1 P2 N3 P4 |
| + | - | + | + | P2 N1 N3 P4 |
| - | + | + | + | P1 N2 N3 P4 |
| + | + | + | + | N1 N2 N3 P4 |

### PTI

| A | Y | devices that conduct |
|---|---|---|
| - | + | P1 |
| 0 | + | P1 |
| + | - | N1 |

### SAME

| A | B | Y | devices that conduct |
|---|---|---|---|
| - | - | + | P1 N2 P3 N4 P5 P6 P7 P9 P12 P13 |
| 0 | - | - | N1 P2 P3 N4 P5 P6 P7 P9 P10 P12 N7 N8 N12 N14 |
| + | - | - | N1 P2 N3 P4 P5 P6 P7 P8 P9 P10 N8 N10 N12 N14 |
| - | 0 | - | P1 N2 P3 N4 N5 P6 P9 N7 N8 N11 N13 |
| 0 | 0 | + | N1 P2 P3 N4 N5 P6 P9 P10 P12 P14 N13 N14 |
| + | 0 | - | N1 P2 N3 P4 N5 P6 P8 P9 P10 N8 N10 N13 N14 |
| - | + | - | P1 N2 P3 N4 N5 N6 N7 N9 N11 N13 |
| 0 | + | - | N1 P2 P3 N4 N5 N6 N7 N9 N13 N14 |
| + | + | + | N1 P2 N3 P4 N5 N6 P8 P10 P11 P14 N9 N10 N13 N14 |

### STI

| A | Y | devices that conduct |
|---|---|---|
| - | + | P1 P2 P3 |
| 0 | 0 | N1 P2 P4 N3 |
| + | - | N1 N2 P4 N4 |

### SUM

| A | B | Y | devices that conduct |
|---|---|---|---|
| - | - | + | P1 N2 P3 N4 P5 P6 P7 P11 P12 P13 N7 N8 N9 N10 N18 |
| 0 | - | - | N1 P2 P3 N4 P5 P6 P7 P10 P11 P12 P16 N8 N9 N10 N11 N14 N16 N18 |
| + | - | 0 | N1 P2 N3 P4 P5 P6 P7 P9 P10 P11 P16 N8 N10 P18 N11 N14 N15 N16 |
| - | 0 | - | P1 N2 P3 N4 N5 P6 P7 P8 N7 N8 N9 N11 N12 N13 N18 |
| 0 | 0 | 0 | N1 P2 P3 N4 N5 P6 P7 P8 P10 P12 P16 N8 N9 P17 N11 N13 N16 N18 |
| + | 0 | + | N1 P2 N3 P4 N5 P6 P7 P8 P9 P10 P16 N8 P17 P18 N13 |
| - | + | 0 | P1 N2 P3 N4 N5 N6 P8 P12 P13 P14 P15 N7 N9 P17 N12 N13 N17 N18 |
| 0 | + | + | N1 P2 P3 N4 N5 N6 P8 P10 P12 P14 P15 P16 P17 N13 N16 N17 N18 |
| + | + | - | N1 P2 N3 P4 N5 N6 P10 P15 P16 N13 N15 N16 N17 |

### XNOR2

| A | B | Y | devices that conduct |
|---|---|---|---|
| - | - | + | P1 P2 P5 P6 N4 |
| + | - | - | N1 P2 P3 N3 N4 |
| - | + | - | P1 N2 P5 N5 N6 |
| + | + | + | N1 N2 P3 P4 N6 |

### XOR2

| A | B | Y | devices that conduct |
|---|---|---|---|
| - | - | - | P1 P2 P5 N5 N6 |
| + | - | + | N1 P2 P3 P4 N6 |
| - | + | + | P1 N2 P5 P6 N4 |
| + | + | - | N1 N2 P3 N3 N4 |


## Exercises

1. In the table of **NTI**, which single device is closed for A = −? For A = +? What is the common name of the circuit that results if you join the gates of those two?
2. In **STI**, for A = 0 four devices conduct. Say which of them belong to the "eyes" and which to the middle network.
3. Using the table of **MUX2**, which devices conduct when S = − and A = −, 0, +? What do you notice about the pair P1, N1?
4. (College) The table of **MIN** for (+, +) has the pull-up network closed. Which devices are in it? Which input pairs close the pull-down network?
5. (College) Count the devices that conduct in the 9 rows of **SUM**. Which row has the most? Why would a designer care (current only flows while a signal changes, but a long *series* chain limits speed)?

## Answers

1. For A = − the closed device is P1 and for A = + it is N1 (see the table of NTI). A P and an N device with their gates joined, one to each rail, is the shape of a CMOS inverter; NTI is that shape with two different thresholds.
2. From the STI table (chapter 2 repeats it): N1 and P2 belong to the eyes (the NTI and PTI pairs); P4 and N3 are the two in series that connect Y to 0 V.
3. A = −: N1 and P3. A = 0: P1, N1 and P3. A = +: P1 and P3. P3 conducts in all three rows, N1 for − and 0, P1 for 0 and +. P1 and N1 are the two halves of one transmission gate: the N half passes the low levels (− and 0), the P half the high levels (0 and +); together they pass any trit, with some overlap at 0 ([transistors.md](../../hardware/transistors.md), "Binary gates and transmission gates"). P3 makes the inverted select.
4. For (+, +): P5 and P6 in series (the pull-up) together with the decoders. The pull-down network closes for every pair with at least one −, i.e. (−,−), (−,0), (−,+), (0,−), (+,−).
5. From the table above: 15, 18, 18, 15, 18, 15, 18, 17 and 13 devices in the nine rows in order of the table. Most (18) for (0,−), (+,−), (0,0) and (−,+); fewest (13) for (+,+). The numbers only show how many devices are closed; the speed depends on how long the series chains are, which the timing analysis measures ([timing.md](../../hardware/timing.md)).
