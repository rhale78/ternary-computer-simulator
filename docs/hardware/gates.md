# Gate library

Every cell the circuits are built from is listed here. The numbers come from a throwaway program that reads the cell definitions (`src/TernarySim.Circuits/Gates.cs`, `Flops.cs`) and the transistor circuits that `TransistorLibrary` and `NetworkSynthesizer` produce from them (see `transistors.md`). Truth tables are the tables the gate simulator uses; the transistor solver reproduces every one of them (`CellCircuitTests.EveryLegalInput_GivesTheTableLevel_FullyDriven_WithoutSteadyCurrent`).

## How to read the tables

- A trit is written `−`, `0`, `+` (the user-interface notation; in text elsewhere `T`, `0`, `1`).
- **Transistors** is the device count of the transistor circuit, with P and N channel devices and how many have the high threshold.
- **Drive** is the output resistance in kΩ that the timing model uses (`CellTiming.DriveKiloOhms`). **Input load** is the gate capacitance of an input pin in femtofarads (fF).
- **Delay** is the time from an input change to the output change at a **reference load of 30.0 fF** (one STI input, 24.0 fF, plus 6 fF of wire). It comes from `CellTiming.DelayNs(pin, load)`: a fixed time for the pin plus a slope times the load. Both are read off the voltages inside the cell, for the slowest way in which this one input can change (`CellTiming.cs`). A cell that drives more input pins is slower; `timing.md` explains the model and the constants.
- **Instances** counts the cells of this kind in the elaborated board `TERN1` (ripple-carry adders). Cells of a vector (`MUX3x18`, 18 parallel MUX3) are counted per cell.
- A **binary** cell works only with the levels − and + ("false" and "true", −5 V and +5 V) and never sees 0. A **ternary** cell takes all three levels.

## Summary

| Cell | Inputs | Transistors | P / N / high | Drive kΩ | First-pin delay ns | Instances | Use |
|---|---|---|---|---|---|---|---|
| STI | A | 8 | 4 / 4 / 4 | 20 | 0.842 (A) | 287 | Negation. Inside every flip-flop. Used directly in the multiplier (MulDiv), the system controller and synthesised logic; the ALU negates an operand with a MUL gate instead. |
| NTI | A | 2 | 1 / 1 / 1 | 10 | 0.705 (A) | 149 | Tests "is the input −". The decoder inside every other ternary cell; also used alone (149 instances on the board, in the ALU, caches, interrupt chip, memory controller and others). |
| PTI | A | 2 | 1 / 1 / 1 | 10 | 0.705 (A) | 36 | Tests "is the input +", inverted. Used in the ALU and as decoder inside cells. |
| BUF | A | 8 | 4 / 4 / 2 | 20 | 1.058 (A) | 1182 | Restores drive strength on a signal that feeds many inputs (reset, load and select lines, address pins, amplifiers in the ALU and the caches). |
| MIN | A,B | 16 | 8 / 8 / 4 | 30 | 1.484 (A) | 28 | Ternary AND. Part of the logic unit (instruction AND) and of the logic synthesizer (`Logic.Synthesize`). |
| MAX | A,B | 16 | 8 / 8 / 4 | 30 | 1.484 (A) | 131 | Ternary OR. Instruction OR, flag combination, bus and interrupt logic. |
| NMIN | A,B | 18 | 9 / 9 / 7 | 30 | 1.348 (A) | 3 | Ternary NAND. Appears only inside synthesised logic (`Logic.cs`). |
| NMAX | A,B | 18 | 9 / 9 / 7 | 30 | 1.400 (A) | 2 | Ternary NOR. Appears only inside synthesised logic (`Logic.cs`). |
| SUM | A,B | 36 | 18 / 18 / 6 | 40 | 4.087 (A) | 1187 | Sum digit of a half adder (the 1187 instances are mostly adder bits). Instruction XOR is a tritwise SUM. |
| CONS | A,B | 16 | 8 / 8 / 4 | 20 | 0.909 (A) | 1217 | Carry of a half adder. Instruction CNS is a tritwise CONS. |
| ANY | A,B | 24 | 12 / 12 / 4 | 40 | 2.532 (A) | 622 | Joins the two carries of a full adder (they never both have the same non-zero value), and counts in the branch predictor. |
| MUL | A,B | 22 | 11 / 11 / 7 | 20 | 1.773 (A) | 234 | Trit product. Operand control for the adder (multiply by −1, 0 or +1: negate, clear or keep), instruction MSK, the multiplier digit. |
| LEAD | HI,LO | 18 | 9 / 9 / 4 | 40 | 1.996 (HI) | 861 | Sign of a word: a tree of LEAD cells finds the most significant non-zero trit (`Words.Sign`, ALU sign flag, divider). |
| MUX3 | S,N,Z,P | 16 | 8 / 8 / 2 | 30 | 1.936 (S) | 2513 | Three-way selector controlled by a trit. Result selection in the ALU, forwarding, carry-select adders, barrel shifter rows, register file read ports. |
| MUX2 | S,A,B | 6 | 3 / 3 / 0 | 20 | 0.769 (S) | 1923 | Two-way selector controlled by a two-level (binary) signal. Address and target selection, pipeline register inputs. The select must never be 0. |
| GATE0 | EN,A | 5 | 2 / 3 / 0 | 20 | 0.416 (EN) | 487 | Passes a trit or gives 0. Operand control in the ALU (clears an operand), cache and hazard logic, timer. |
| ISZ | A | 6 | 3 / 3 / 2 | 20 | 1.316 (A) | 315 | Zero detector (315 instances; for example the zero tests in the interrupt chip). |
| ISP | A | 4 | 2 / 2 / 1 | 10 | 0.707 (A) | 276 | Plus detector (276 instances; for example the direction and data tests in the interrupt chip). |
| SAME | A,B | 28 | 14 / 14 / 6 | 40 | 4.033 (A) | 176 | Equality of two trits. Comparators (cache tag, hazard and register-number checks, divider). |
| INV | A | 2 | 1 / 1 / 0 | 10 | 0.396 (A) | 273 | Binary NOT. Control logic. |
| AND2 | A,B | 6 | 3 / 3 / 0 | 10 | 0.601 (A) | 548 | Binary AND (548 instances: pipeline control, bus unit, caches). |
| AND3 | A,B,C | 8 | 4 / 4 / 0 | 10 | 0.824 (A) | 380 | Binary AND of three (execute stage, fetch stage, register file, wiring). |
| OR2 | A,B | 6 | 3 / 3 / 0 | 10 | 0.613 (A) | 256 | Binary OR. |
| OR3 | A,B,C | 8 | 4 / 4 / 0 | 10 | 0.899 (A) | 55 | Binary OR of three (wiring). |
| NAND2 | A,B | 4 | 2 / 2 / 0 | 20 | 0.960 (A) | 33 | Binary NAND (interrupt chip, synthesised logic). |
| NOR2 | A,B | 4 | 2 / 2 / 0 | 20 | 0.970 (A) | 4 | Binary NOR (memory stage, pipeline control). |
| XOR2 | A,B | 12 | 6 / 6 / 0 | 20 | 1.175 (A) | 1 | Binary XOR (execute stage). |
| XNOR2 | A,B | 12 | 6 / 6 / 0 | 20 | 1.175 (A) | 0 | Binary XNOR (synthesised logic only; not used on the board). |
| TBUF | EN,A | 4 | 2 / 2 / 0 | 20 | 0.692 (EN) | 459 | Drives the shared data bus. Every bus driver is 27 of these (`u1/bus/drivers`, one per trit) with the output left floating when EN is not +. |
| DFF | D,CLK | 48 | 24 / 24 / 18 | 20 | 2.095 (CLK) | 0 | Flip-flop, see below. |
| DFFE | D,EN,CLK | 58 | 29 / 29 / 20 | 20 | 2.187 (CLK) | 670 | Flip-flop, see below. |
| DFFRN | D,RST,CLK | 53 | 26 / 27 / 18 | 20 | 2.095 (CLK) | 59 | Flip-flop, see below. |
| DFFRZ | D,RST,CLK | 53 | 26 / 27 / 18 | 20 | 2.095 (CLK) | 177 | Flip-flop, see below. |
| DFFRP | D,RST,CLK | 53 | 27 / 26 / 18 | 20 | 2.095 (CLK) | 2 | Flip-flop, see below. |
| DFFERN | D,EN,RST,CLK | 63 | 31 / 32 / 20 | 20 | 2.187 (CLK) | 142 | Flip-flop, see below. |
| DFFERZ | D,EN,RST,CLK | 63 | 31 / 32 / 20 | 20 | 2.187 (CLK) | 1712 | Flip-flop, see below. |
| DFFERP | D,EN,RST,CLK | 63 | 32 / 31 / 20 | 20 | 2.187 (CLK) | 26 | Flip-flop, see below. |

The delay column is for the first input pin (flip-flops: CLK to Q). Each cell's section below lists every pin.

## Ternary cells with one input

### STI: Standard ternary inverter

Swaps - and +, keeps 0. This is negation. 8 transistors (4 P, 4 N; 4 high-threshold); drive 20 kΩ; input load A:24fF; delay A=0.842 ns; 287 instances on the ripple-adder board.

| A | Y |
| --- | --- |
| − | + |
| 0 | 0 |
| + | − |

Use: Negation. Inside every flip-flop. Used directly in the multiplier (MulDiv), the system controller and synthesised logic; the ALU negates an operand with a MUL gate instead.

### NTI: Negative ternary inverter

+ when the input is -, otherwise -. Detects a negative trit. 2 transistors (1 P, 1 N; 1 high-threshold); drive 10 kΩ; input load A:8fF; delay A=0.705 ns; 149 instances on the ripple-adder board.

| A | Y |
| --- | --- |
| − | + |
| 0 | − |
| + | − |

Use: Tests "is the input −". The decoder inside every other ternary cell; also used alone (149 instances on the board, in the ALU, caches, interrupt chip, memory controller and others).

### PTI: Positive ternary inverter

- when the input is +, otherwise +. 2 transistors (1 P, 1 N; 1 high-threshold); drive 10 kΩ; input load A:8fF; delay A=0.705 ns; 36 instances on the ripple-adder board.

| A | Y |
| --- | --- |
| − | + |
| 0 | + |
| + | − |

Use: Tests "is the input +", inverted. Used in the ALU and as decoder inside cells.

### BUF: Buffer

Repeats the input with fresh drive strength. 8 transistors (4 P, 4 N; 2 high-threshold); drive 20 kΩ; input load A:16fF; delay A=1.058 ns; 1182 instances on the ripple-adder board.

| A | Y |
| --- | --- |
| − | − |
| 0 | 0 |
| + | + |

Use: Restores drive strength on a signal that feeds many inputs (reset, load and select lines, address pins, amplifiers in the ALU and the caches).

### ISZ: Zero detector

+ when the input is 0, otherwise -. 6 transistors (3 P, 3 N; 2 high-threshold); drive 20 kΩ; input load A:16fF; delay A=1.316 ns; 315 instances on the ripple-adder board.

| A | Y |
| --- | --- |
| − | − |
| 0 | + |
| + | − |

Use: Zero detector (315 instances; for example the zero tests in the interrupt chip).

### ISP: Plus detector

+ when the input is +, otherwise -. 4 transistors (2 P, 2 N; 1 high-threshold); drive 10 kΩ; input load A:8fF; delay A=0.707 ns; 276 instances on the ripple-adder board.

| A | Y |
| --- | --- |
| − | − |
| 0 | − |
| + | + |

Use: Plus detector (276 instances; for example the direction and data tests in the interrupt chip).

## Ternary cells with two inputs

In each table the row is input A (HI for LEAD, EN for GATE0) and the column input B (LO).

### MIN: Minimum (ternary AND)

The lower of the two inputs. 16 transistors (8 P, 8 N; 4 high-threshold); drive 30 kΩ; input load A:16fF B:16fF; delay A=1.484, B=1.648 ns; 28 instances on the ripple-adder board.

| A \ B | − | 0 | + |
| --- | --- | --- | --- |
| − | − | − | − |
| 0 | − | 0 | 0 |
| + | − | 0 | + |

Use: Ternary AND. Part of the logic unit (instruction AND) and of the logic synthesizer (`Logic.Synthesize`).

### MAX: Maximum (ternary OR)

The higher of the two inputs. 16 transistors (8 P, 8 N; 4 high-threshold); drive 30 kΩ; input load A:16fF B:16fF; delay A=1.484, B=1.648 ns; 131 instances on the ripple-adder board.

| A \ B | − | 0 | + |
| --- | --- | --- | --- |
| − | − | 0 | + |
| 0 | 0 | 0 | + |
| + | + | + | + |

Use: Ternary OR. Instruction OR, flag combination, bus and interrupt logic.

### NMIN: Inverted minimum (ternary NAND)

The lower input, inverted. 18 transistors (9 P, 9 N; 7 high-threshold); drive 30 kΩ; input load A:20fF B:24fF; delay A=1.348, B=1.404 ns; 3 instances on the ripple-adder board.

| A \ B | − | 0 | + |
| --- | --- | --- | --- |
| − | + | + | + |
| 0 | + | 0 | 0 |
| + | + | 0 | − |

Use: Ternary NAND. Appears only inside synthesised logic (`Logic.cs`).

### NMAX: Inverted maximum (ternary NOR)

The higher input, inverted. 18 transistors (9 P, 9 N; 7 high-threshold); drive 30 kΩ; input load A:20fF B:24fF; delay A=1.400, B=1.352 ns; 2 instances on the ripple-adder board.

| A \ B | − | 0 | + |
| --- | --- | --- | --- |
| − | + | 0 | − |
| 0 | 0 | 0 | − |
| + | − | − | − |

Use: Ternary NOR. Appears only inside synthesised logic (`Logic.cs`).

### SUM: Sum

Adds two trits and keeps the result trit. The carry comes from CONS. 36 transistors (18 P, 18 N; 6 high-threshold); drive 40 kΩ; input load A:16fF B:32fF; delay A=4.087, B=3.918 ns; 1187 instances on the ripple-adder board.

| A \ B | − | 0 | + |
| --- | --- | --- | --- |
| − | + | − | 0 |
| 0 | − | 0 | + |
| + | 0 | + | − |

Use: Sum digit of a half adder (the 1187 instances are mostly adder bits). Instruction XOR is a tritwise SUM.

### CONS: Consensus

The common value when both inputs agree, else 0. This is the carry of a half adder. 16 transistors (8 P, 8 N; 4 high-threshold); drive 20 kΩ; input load A:16fF B:16fF; delay A=0.909, B=0.960 ns; 1217 instances on the ripple-adder board.

| A \ B | − | 0 | + |
| --- | --- | --- | --- |
| − | − | 0 | 0 |
| 0 | 0 | 0 | 0 |
| + | 0 | 0 | + |

Use: Carry of a half adder. Instruction CNS is a tritwise CONS.

### ANY: Accept anything

The sign of A + B: whichever input is not 0 wins; opposite inputs cancel. 24 transistors (12 P, 12 N; 4 high-threshold); drive 40 kΩ; input load A:16fF B:16fF; delay A=2.532, B=2.985 ns; 622 instances on the ripple-adder board.

| A \ B | − | 0 | + |
| --- | --- | --- | --- |
| − | − | − | 0 |
| 0 | − | 0 | + |
| + | 0 | + | + |

Use: Joins the two carries of a full adder (they never both have the same non-zero value), and counts in the branch predictor.

### MUL: Trit product

Multiplies two trits. There is never a carry. 22 transistors (11 P, 11 N; 7 high-threshold); drive 20 kΩ; input load A:20fF B:24fF; delay A=1.773, B=1.549 ns; 234 instances on the ripple-adder board.

| A \ B | − | 0 | + |
| --- | --- | --- | --- |
| − | + | 0 | − |
| 0 | 0 | 0 | 0 |
| + | − | 0 | + |

Use: Trit product. Operand control for the adder (multiply by −1, 0 or +1: negate, clear or keep), instruction MSK, the multiplier digit.

### LEAD: Leading trit

HI unless it is 0, then LO. A tree of these finds the sign of a word. 18 transistors (9 P, 9 N; 4 high-threshold); drive 40 kΩ; input load HI:16fF LO:16fF; delay HI=1.996, LO=2.064 ns; 861 instances on the ripple-adder board.

| HI \ LO | − | 0 | + |
| --- | --- | --- | --- |
| − | − | − | − |
| 0 | − | 0 | + |
| + | + | + | + |

Use: Sign of a word: a tree of LEAD cells finds the most significant non-zero trit (`Words.Sign`, ALU sign flag, divider).

### GATE0: Zero gate

Passes A while EN is +, otherwise gives 0. 5 transistors (2 P, 3 N; 0 high-threshold); drive 20 kΩ; input load EN:12fF A:4fF; delay EN=0.416, A=0.835 ns; 487 instances on the ripple-adder board.

| EN \ A | − | 0 | + |
| --- | --- | --- | --- |
| − | 0 | 0 | 0 |
| 0 | 0 | 0 | 0 |
| + | − | 0 | + |

Use: Passes a trit or gives 0. Operand control in the ALU (clears an operand), cache and hazard logic, timer.

### SAME: Equality

+ when both trits are equal, otherwise -. 28 transistors (14 P, 14 N; 6 high-threshold); drive 40 kΩ; input load A:20fF B:32fF; delay A=4.033, B=3.958 ns; 176 instances on the ripple-adder board.

| A \ B | − | 0 | + |
| --- | --- | --- | --- |
| − | + | − | − |
| 0 | − | + | − |
| + | − | − | + |

Use: Equality of two trits. Comparators (cache tag, hazard and register-number checks, divider).

## Selectors

### MUX3: three-way selector

Passes N, Z or P depending on whether S is −, 0 or +. Inputs S, N, Z, P (81 input combinations). 16 transistors (8 P, 8 N; 2 high-threshold); drive 30 kΩ; input load S:16fF N:4fF Z:4fF P:4fF; delay S=1.936, N=0.966, Z=1.607, P=1.215 ns; 2513 instances on the ripple-adder board. The delay from S (1.090 ns) is longer than from the data inputs (0.869 ns) because S is decoded first (NTI and PTI of S, plus their inverses, make the four control wires of the transmission gates).

| S | Y |
|---|---|
| − | N |
| 0 | Z |
| + | P |

Use: Three-way selector controlled by a trit. Result selection in the ALU, forwarding, carry-select adders, barrel shifter rows, register file read ports.

### MUX2: two-way selector

Passes A when S is −, B when S is +. Inputs S, A, B (27 combinations). 6 transistors (3 P, 3 N; 0 high-threshold); drive 20 kΩ; input load S:16fF A:4fF B:4fF; delay S=0.769, A=0.879, B=0.879 ns; 1923 instances on the ripple-adder board.

| S | Y in the library table |
|---|---|
| − | A |
| 0 | 0 (never relied on) |
| + | B |

S is a **binary** signal. With S = 0 the transistor circuit has both devices of its internal inverter on (P3 and N3 in `transistors.md`): the solver reports a steady current path for all nine input pairs with S = 0, so a design must never let S rest at 0. The test `StructureTests` checks that two-level signals never rest at 0. Use: Two-way selector controlled by a two-level (binary) signal. Address and target selection, pipeline register inputs. The select must never be 0.


## Binary cells

Inputs and outputs are − (false) and + (true). Each cell has the usual CMOS circuit between −5 V and +5 V.

| Cell | Function | Transistors | Drive kΩ | Delay ns | Instances | Use |
|---|---|---|---|---|---|---|
| INV | NOT for two-level signals: two transistors. | 2 | 10 | 0.235 (A) | 273 | Binary NOT. Control logic. |
| AND2 | + when both inputs are +. | 6 | 10 | 0.428 (A) | 548 | Binary AND (548 instances: pipeline control, bus unit, caches). |
| AND3 | + when all inputs are +. | 8 | 10 | 0.566 (A) | 380 | Binary AND of three (execute stage, fetch stage, register file, wiring). |
| OR2 | + when at least one input is +. | 6 | 10 | 0.428 (A) | 256 | Binary OR. |
| OR3 | + when at least one input is +. | 8 | 10 | 0.566 (A) | 55 | Binary OR of three (wiring). |
| NAND2 | - only when both inputs are +. | 4 | 20 | 0.497 (A) | 33 | Binary NAND (interrupt chip, synthesised logic). |
| NOR2 | + only when both inputs are -. | 4 | 20 | 0.497 (A) | 4 | Binary NOR (memory stage, pipeline control). |
| XOR2 | + when the inputs differ. | 12 | 20 | 0.607 (A) | 1 | Binary XOR (execute stage). |
| XNOR2 | + when the inputs match. | 12 | 20 | 0.607 (A) | 0 | Binary XNOR (synthesised logic only; not used on the board). |

Truth tables of the two-input binary cells (A, B → Y):

| A | B | AND2 | OR2 | NAND2 | NOR2 | XOR2 | XNOR2 |
|---|---|---|---|---|---|---|---|
| − | − | − | − | + | + | − | + |
| − | + | − | + | + | − | + | − |
| + | − | − | + | + | − | + | − |
| + | + | + | + | − | − | − | + |

AND3 gives + only for (+, +, +); OR3 gives − only for (−, −, −).

## Flip-flops and the bus driver

A flip-flop stores one trit. It takes D when the clock reaches + and holds it until the next cycle (see `transistors.md` for the circuit). The clock goes −, 0, +, 0 in each cycle. All flip-flops share the same two-phase structure, so the delay is the time from the clock rising to + until Q has changed.

| Cell | Extra inputs | Reset value | Transistors | P / N / high | CLK→Q ns | Instances | Use |
|---|---|---|---|---|---|---|---|
| DFF | | none | 48 | 24 / 24 / 18 | 1.766 | 0 | plain register trit |
| DFFE | EN | none | 58 | 29 / 29 / 20 | 2.187 | 670 | register with load enable (holds when EN is not +) |
| DFFRN | RST | − | 53 | 26 / 27 / 18 | 2.095 | 59 | reset to −1 |
| DFFRZ | RST | 0 | 53 | 26 / 27 / 18 | 2.095 | 177 | reset to 0 |
| DFFRP | RST | + | 53 | 27 / 26 / 18 | 2.095 | 2 | reset to +1 |
| DFFERN | EN, RST | − | 63 | 31 / 32 / 20 | 2.187 | 142 | enable and reset to −1 |
| DFFERZ | EN, RST | 0 | 63 | 31 / 32 / 20 | 2.187 | 1712 | enable and reset to 0 (the usual register) |
| DFFERP | EN, RST | + | 63 | 32 / 31 / 20 | 2.187 | 26 | enable and reset to +1 |

`Flops.Get(hasEnable, resetTo)` returns the cell. The name is built from the options: `DFF`, then `E` for enable, `R`, then `N`, `Z` or `P` for the reset trit. While RST is + the flip-flop loads its reset value at the clock edge (`FlopDef.ResetTo`); `ModuleBuilder` connects `RST` automatically (see `describing-circuits.md`). Where the enable input EN is present, the flip-flop takes D only when EN is + (or when the enable is not connected).

The data-in pin D has no entry in the delay column because D only needs to be stable before the clock reaches +: the timing model treats it as a **setup** time (`timing.md`). The input load of D is 4 fF and of CLK 16 fF.

### TBUF: tri-state bus driver

`Gates.TriState` (cell name `TBUF`) has 4 transistors (2 P, 2 N, none with high threshold), drive 20 kΩ, delay 0.692 ns from EN and 0.791 ns from A. A transmission gate connects A to the output Y while EN is +. While EN is not + the output is **floating**: it is connected to nothing. A floating wire keeps its charge in the transistor model (`NodeStatus.Floating`), and in the gate simulator a bus wire with no driver reads as `Floating` and with two drivers that disagree as `Conflict` (level codes 3 and 4, `describing-circuits.md`). 459 TBUF cells are on the board; 27 of them are the CPU's data drivers in `u1/bus/drivers`. The test `ASwitchedOffBusDriver_HasNoPathWhateverTheBusCarries` checks that a driver that is off has no conducting path.

### MEMCELL: one memory cell

`MemoryCell.Def` has 22 transistors: two STI in a loop (16), a write switch, a loop switch and a read switch (2 each). While `STORE` is + the loop is open and D goes in; while `OPEN` is + the cell drives `BIT`. It has no clock. In the design it is a macro, because its trit comes from the array beside it through the pin `KEPT`. It is not in the timing tables: the model counts 5 ns for a whole array. [video.md](video.md#one-memory-cell) shows it at work.

## Where to go next

`describing-circuits.md` shows how these cells are wired together in C#. `datapath.md` shows the larger parts built from them.
