# Transistors: from voltages to trits

This page shows how the TERN-1 turns three voltage levels into logic, one transistor at a time. Sources: `src/TernarySim.Circuits/Transistors/` (the circuits `TransistorLibrary.cs`, `NetworkSynthesizer.cs`, `FlopCircuit.cs`; the solver `SwitchSolver.cs`, `ElectronFlow.cs`, `FlopModel.cs`) and section 1 of `docs/spec/05-circuits.md`. The device lists and solver results below were printed by a throwaway program that calls those classes; nothing is typed in by hand.

## The supply

The machine has three supply rails. A trit is a voltage at one of them.

| Trit | Rail | Name in the code |
|---|---|---|
| −1 | −5 V | `RailMinus` (node 0) |
| 0 | 0 V | `RailZero` (node 1) |
| +1 | +5 V | `RailPlus` (node 2) |

One step between rails is 5 V. The solver counts in **half steps** of 2.5 V (`SwitchSolver.VoltsPerStep`), so the rails are −2, 0 and +2 in its integer arithmetic, and an in-between voltage such as +2.5 V is +1.

## The two transistors and their thresholds

An **N-channel** MOSFET is a switch whose control wire (the **gate**) turns it on when the gate voltage is high enough above the lower end of the channel. A **P-channel** MOSFET turns on when the gate is low enough below the higher end of the channel. Binary CMOS has one threshold for each; the TERN-1 has two, so a single device can tell 0 from + or − from 0:

| Class | Threshold | Half steps |
|---|---|---|
| Low | 2.5 V | 1 |
| High | 7.5 V | 3 |

The conduction rule the solver uses (`SwitchSolver.Conducting`):

| Device | Conducts when |
|---|---|
| N, low | the gate is more than 2.5 V above the lower channel end |
| N, high | the gate is more than 7.5 V above the lower channel end |
| P, low | the gate is more than 2.5 V below the higher channel end |
| P, high | the gate is more than 7.5 V below the higher channel end |

With an N device whose lower end sits on −5 V: the gate at 0 V is 5 V above, so a *low* N device conducts for 0 and + but a *high* N device only for +. A P device with its higher end on +5 V is the mirror: low conducts for − and 0, high only for −. This is the whole trick. A rail-to-rail swing of 10 V is divided into three levels by two threshold classes.

A device also **limits** what it can pass. An N device passes a voltage only up to (gate − threshold); a P device down to (gate + threshold). So an N device with its gate at 0 V and a low threshold cannot pull a node above −2.5 V. The solver keeps such levels as **weak** levels (see below).

## Two-transistor inverters

Two inverters detect one trit value. Each has one P device to +5 V and one N device to −5 V, joined at the output Y.

| Cell | Device | Type | Threshold | Gate | Between | Conducts when |
|---|---|---|---|---|---|---|
| NTI | P1 | P | high | A | Y and +5 V | A is − |
| NTI | N1 | N | low | A | Y and −5 V | A is 0 or + |
| PTI | P1 | P | low | A | Y and +5 V | A is − or 0 |
| PTI | N1 | N | high | A | Y and −5 V | A is + |

**NTI** ("negative threshold inverter") gives +5 V only for A = −, and −5 V for 0 and +. **PTI** gives −5 V only for A = +, and +5 V for − and 0. The solver confirms:

| A | NTI output | PTI output |
|---|---|---|
| − | +5.0 V (P1 conducts) | +5.0 V (P1 conducts) |
| 0 | −5.0 V (N1 conducts) | +5.0 V (P1 conducts) |
| + | −5.0 V (N1 conducts) | −5.0 V (N1 conducts) |

Exactly one device of each pair conducts for every input, so there is no steady current from rail to rail. NTI and PTI outputs only ever sit at ±5 V. They are **full-swing, two-valued** signals, and that makes them safe to drive other transistors. Every larger gate in the machine starts by making NTI and PTI copies of its inputs.

## The standard inverter STI

Negating a trit (−→+, 0→0, +→−) needs the middle level as well, so the STI has **eight** transistors:

| Device | Type | Threshold | Gate | Channel between | Group | Conducts when |
|---|---|---|---|---|---|---|
| P1 | P | high | A | NTI(A) and +5 V | decode A | A is − |
| N1 | N | low | A | NTI(A) and −5 V | decode A | A is 0 or + |
| P2 | P | low | A | PTI(A) and +5 V | decode A | A is − or 0 |
| N2 | N | high | A | PTI(A) and −5 V | decode A | A is + |
| P3 | P | high | A | Y and +5 V | pull up | A is − |
| P4 | P | low | NTI(A) | j1 and 0 V | middle | A is 0 or + |
| N3 | N | low | PTI(A) | Y and j1 | middle | A is − or 0 |
| N4 | N | high | A | Y and −5 V | pull down | A is + |

P1, N1 and P2, N2 are an NTI and a PTI. P3 and N4 pull the output to the outer rails straight from the input A: P3 (a high-threshold P device) conducts only for −, N4 only for +, and they use the input itself because next to an outer rail the threshold class already separates the levels. The middle level needs two devices in series, P4 and N3, joined at the stack node j1 and connecting Y to 0 V. P4 conducts when NTI(A) is −5 V (A is 0 or +). N3 conducts when PTI(A) is +5 V (A is − or 0). Both together mean A = 0.

| A | Conducting devices | Y |
|---|---|---|
| − | P1, P2, P3 | +5.0 V |
| 0 | N1, P2, P4, N3 | 0.0 V |
| + | N1, N2, P4, N4 | −5.0 V |

The solver reports no rail-to-rail path in any of the three rows (`SteadyPaths` is empty).

### Where the electrons go

`ElectronFlow` records which devices carry charge when an input changes. For the STI with A going from 0 to +:

```
wave 0: node Y       0.0 V -> -2.5 V   via N4  (-5 V -> Y)
wave 0: node PTI(A) +5.0 V -> -5.0 V   via N2  (-5 V -> PTI(A))
wave 0: node j1      0.0 V -> -2.5 V   via N4 , N3
wave 1: node Y      -2.5 V -> -5.0 V   via N4  (-5 V -> Y)
wave 1: node j1     -2.5 V -> 0.0 V   via P4  (j1 -> 0 V)
```

A "wave" is one gate delay. In wave 0 N4 starts to pull Y toward −5 V, but the old middle path (N3 and P4) is still on, because PTI(A) has not flipped yet, and pulls toward 0 V. The solver marks the node as fighting and takes the average, −2.5 V. In wave 1 PTI(A) is −5 V, N3 cuts off, and Y finishes the fall to −5 V. The same program shows A from − to 0:

```
wave 0: node NTI(A) +5.0 V -> -5.0 V   via N1  (-5 V -> NTI(A))
wave 1: node Y      +5.0 V ->  0.0 V   via P4 , N3  (0 V -> j1 -> Y)
wave 1: node j1     +2.5 V ->  0.0 V   via P4
```

The rule behind the paths: a rising node pushes electrons toward a higher rail, a falling node is filled with electrons from a lower rail. Current flows only while an output changes; between changes the gate draws nothing. Static logic like this is why the machine's power would be dominated by switching.

## How a gate is made from its truth table

`NetworkSynthesizer.Build(gate)` takes the truth table of any gate and produces three switch networks, joined at the output:

| Network | Connects the output to | Devices | Active where the result is |
|---|---|---|---|
| Pull up | +5 V | P | + |
| Middle | 0 V | N and P mixed (both pass 0 V in full) | 0 |
| Pull down | −5 V | N | − |

For every input combination exactly one network conducts. A network is built from series and parallel parts: "and" is series, "or" is parallel. Each leaf is one device and tests one of four conditions on one input:

| Condition | Short name |
|---|---|
| x is − | IsMinus |
| x is − or 0 | NotPlus |
| x is + | IsPlus |
| x is 0 or + | NotMinus |

"x is 0" is "x is − or 0" in series with "x is 0 or +". The device that tests a condition needs a control wire with the right polarity. Next to an outer rail two of the four conditions can use the input itself, because the thresholds separate the levels there (P high for −, P low for − or 0 at +5 V; N high for +, N low for 0 or + at −5 V). But such a device has only 2.5 V to spare, so in series with others it is allowed only right at the rail; anywhere else it would hardly conduct (`timing.md` shows by how much). All others use the decoded copies NTI(x) or PTI(x), or an inverted decoder output where the rail needs the opposite polarity. The synthesizer tries every possible set of decoders per input, builds the cheapest networks for each, and keeps the cheapest total. The cost is 64 per device plus the height of the longest series path, so the device count dominates and short series stacks break ties. For one or two inputs it searches all networks exhaustively (`SmallNetworks`); for more it covers the "on" rows with boxes and factors common terms.

### Worked example: MIN

MIN (ternary AND) has 16 devices, one more than twice the NTI/PTI pairs of its two inputs. Eight make the decoders (P1..N4 for A, P3..N4 for B), eight make the three networks:

| Device | Type | Gate | Between | Group | Conducts when |
|---|---|---|---|---|---|
| P5 | P low | PTI(B) | j1 and +5 V | pull up | B is + |
| P6 | P low | PTI(A) | Y and j1 | pull up | A is + |
| P7 | P low | NTI(B) | j2 and 0 V | middle | B is 0 or + |
| P8 | P low | NTI(A) | j3 and j2 | middle | A is 0 or + |
| N5 | N low | PTI(A) | Y and j3 | middle | A is − or 0 |
| N6 | N low | PTI(B) | Y and j3 | middle | B is − or 0 |
| N7 | N low | NTI(A) | Y and −5 V | pull down | A is − |
| N8 | N low | NTI(B) | Y and −5 V | pull down | B is − |

Reading it: Y = + when A is + **and** B is + (P5 and P6 in series). Y = − when A is − **or** B is − (N7 or N8 in parallel). Y = 0 when neither is − and not both are +: P7 and P8 in series say "A and B are both ≥ 0", N5 or N6 in parallel say "one of them is ≤ 0". Together that is exactly MIN. The solver agrees for all nine input pairs; for example for inputs (+, +) it reports Y = +5.0 V with N1, N2, N3, N4, P5, P6, P7, P8 conducting (decoders plus the pull-up), and for (0, −) Y = −5.0 V.

Each cell in `gates.md` has its device count and group sizes printed from the same synthesizer.

## Binary gates and transmission gates

Not every signal in the machine is ternary. Flags, enables and selects are **binary**: they only use −5 V and +5 V. A binary gate is an ordinary CMOS gate between ±5 V. The inverter `INV` has P1 (low threshold) to +5 V and N1 (low threshold) to −5 V: one device conducts for − and the other for +. The binary AND2, OR2, NAND2, NOR2, XOR2 and XNOR2 have the usual 6, 6, 4, 4, 12 and 12 devices (`gates.md`).

A **transmission gate** is an N and a P device in parallel, turned on and off by complementary wires. One device alone cannot pass all three levels. A conducting N device with its gate at +5 V passes voltages only up to 2.5 V (gate − low threshold), and a conducting P device with its gate at −5 V passes only down to −2.5 V (gate + low threshold). Together they pass every level: the N half carries the low end and the P half the high end. The multiplexer `MUX2` (2 inputs A, B, binary select S) is four pass devices and an inverter of S:

| Device | Type | Gate | Between | Conducts when |
|---|---|---|---|---|
| P1 | P low | S | A and Y | S is − |
| N1 | N low | not S | A and Y | S is − |
| P2 | P low | not S | B and Y | S is + |
| N2 | N low | S | B and Y | S is + |
| P3 | P low | S | not S and +5 V | S is − |
| N3 | N low | S | not S and −5 V | S is + |

When S is −, P1 and N1 both conduct and pass A to Y (any level −, 0, +); when S is +, P2 and N2 pass B. P3 and N3 are the inverter that makes "not S". The same idea gives the three-way multiplexer MUX3, the gate GATE0 (pass A or force 0) and the tri-state buffer TBUF used on the shared bus.

## The flip-flop

A flip-flop stores one trit. The TERN-1 flip-flop (`DFF`) has 48 devices, 24 P and 24 N. It is two **latches** in series:

- The **master** latch accepts D while the clock is − (a transmission gate, P1 and N1).
- The **slave** latch copies the master's output while the clock is + (P6 and N6) and drives Q.

Each latch is a loop of two STI inverters with a feedback transmission gate that closes when the input gate opens: the master's feedback (P15, N15) conducts for clock 0 and +, the slave's (P20, N20) for clock − and 0. At clock 0 both input gates are closed and both feedback gates conduct, so both latches hold. The clock is encoded in three levels (−, 0, +), and NTI and PTI of CLK (and their inverses) make the four control wires that open and close the gates. A cycle is the sequence −, 0, +, 0 (spec 02, `GateEngine` phases 0..3).

The solver steps a flip-flop with D = +, stored − through one cycle and prints these node levels (V):

| Clock | master | slave | Q |
|---|---|---|---|
| − | +5 (took D) | +5 | −5 |
| 0 | +5 | +5 | −5 |
| + | +5 | −5 | +5 |
| 0 | +5 | −5 | +5 |

(The slave latch node `slave` stores the inverse of Q in this circuit, because each latch has an inverting STI loop: Q follows `slave` through one more inversion.) Q changes only when the clock reaches +. That is the "edge": Q captures the value D had during the clock's − phase.

Variants (`gates.md`): the **enable** flip-flops (DFFE, DFFERN, ...) add four devices that drive Q through an output stage of their own, because their enable selector is wired back to Q and would otherwise disturb the stored trit while EN switches. The **reset** variants (DFFRN, DFFRZ, DFFRP; reset to −, 0 or +) add a pass stage with a tie device to a rail. Device counts: DFF 48, DFFE 58, DFFRN/RZ/RP 53, DFFERN/ERZ/ERP 63.

## How the solver works

`SwitchSolver.Solve(circuit, inputs, previous)` is a switch-level solver. It follows these steps:

1. Rails are fixed at −2, 0, +2 half steps. Inputs are set to 2 × the trit. All other nodes start from the previous state (this is the stored charge) or from 0.
2. **Spread.** Starting at every rail and input, the solver follows each conducting channel to the node on its other end. For each device it computes a limit: for N, gate − threshold, for P, gate + threshold (in half steps). The voltage that arrives is passed unchanged if it is inside the limit; otherwise it is cut to the limit, and the arrival is marked "up to" (from an N device) or "down to" (from a P device). A node therefore receives a set of (voltage, kind) arrivals.
3. **Combine.** Each non-source node turns its arrivals into a voltage and a status:

   | Status | Meaning |
   |---|---|
   | Driven | one full rail level arrives |
   | Weak | only limited arrivals (cut off before the full level); the node keeps its old voltage within the limits |
   | Floating | nothing arrives; the node keeps its charge |
   | Fighting | two different levels arrive; the solver takes the average |

4. **Charge sharing.** Nodes that are floating or weak and joined by a conducting channel are brought to their average (in whole half steps toward 0).
5. Steps 2 to 4 repeat in **rounds**, each round one gate delay, until nothing changes (at most 200 rounds, `MaxRounds`). The rounds are recorded as *waves*, which `ElectronFlow` uses.
6. **Steady paths.** After settling, the solver looks for conducting channels that join two different supply levels. Such a path would waste current for as long as the input stays; `SteadyPaths` lists them and `Problem` describes any trouble. The cells of the library have none.

`FlopModel` adds time: it keeps a table of the next state for every combination of D, EN, RST and the stored trit (81 entries, key = d + 3·en + 9·rst + 27·q) and `Cycle()` runs the four clock phases. `CellModel` in the simulator keeps the solved output for every input combination of every gate, so a big design does not solve each transistor on every cycle; where a binary input pin sees an in-between level it falls back to the library table (flag `Fault`).

## What the model leaves out

| Left out | Consequence |
|---|---|
| Analog behaviour | A node is one of five half-step levels (−2..+2). There is no continuous voltage, no overshoot, no ringing. |
| Leakage and static current | A cut-off device carries nothing. |
| Noise, process variation, temperature, supply droop | Thresholds are exactly 2.5 V and 7.5 V. A real three-level design has half the noise margin of a binary one. |
| Body effect, channel-length effects | The limit rule (gate − threshold) is exact and constant. |
| Device sizes | All devices are alike. Drive strength and capacitance in `timing.md` come from the cell, not from the device. |
| Wire resistance and layout | Wires add a fixed 6 fF (`timing.md`). |
| Charge injection, clock skew, metastability | The clock is perfect; a flip-flop never goes metastable. |
| Power | The simulator does not report power. |

The model is meant to show what each transistor does and to prove that the library gates compute their tables, not to predict silicon.

## Where to go next

`gates.md` lists every cell with truth table and device count. `describing-circuits.md` shows how gates are connected in C#.
