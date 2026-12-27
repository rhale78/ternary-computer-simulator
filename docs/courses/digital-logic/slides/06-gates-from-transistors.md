# Lesson 6: from a table to transistors

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

A gate is a table. But a table has no wires. What is inside, so that the output is at +5 V, at 0 V or at −5 V exactly when the table says so? One idea answers it for both worlds: **a pull-up network, a pull-down network, and for three values a middle one**.

> **Notes.** Reading: [Part 4, chapters 1 to 3](../../../book/4-machine/01-electricity-and-three-levels.md) and [transistors](../../../hardware/transistors.md). Lab: [Lab 6](../labs/06-look-inside.md). Quiz 3 is this week (lessons 5 and 6).

## Try it first

In the Lab place two two-way switches, a **NAND2** gate and a lamp. Select the gate and open **Look inside**: you see its four transistors. Set the switches to `+ +`, then to `- -`.

Which transistors conduct? Which wire do they join to the output?

> **Notes.** Answer: with `+ +` the two N transistors conduct and join the output to −5 V (a `-`: NAND of two ones is zero). With `- -` the two P transistors conduct and join the output to +5 V.

## The switch picture

A transistor is a switch that a voltage closes.

| Kind | Closes when its gate is | Joins the output to |
|---|---|---|
| **P** | low | the + supply |
| **N** | high | the − supply |

In the machine "low" and "high" are measured from the end of the channel. The binary gates use the **low** threshold only. The ternary gates also use **high** devices (lesson 1).

> **Notes.** Do not go into silicon. The simulator's model is that a device either conducts or it does not, given its gate and the end of its channel (`docs/hardware/transistors.md`).

## NAND2: two networks

Printed with `tern export transistors NAND2`:

| A | B | Conducting | Output |
|---|---|---|---|
| `-` | `-` | P1, P2 | `+` |
| `-` | `+` | P1, N2 | `+` |
| `+` | `-` | P2 | `+` |
| `+` | `+` | N1, N2 | `-` |

- Pull-up: P1 and P2 in **parallel** to +5 V. One low input is enough.
- Pull-down: N1 and N2 in **series** to −5 V (N1 next to the output, N2 next to the supply). Both inputs must be high.
- In every row **exactly one network conducts**. So there is never a path from +5 V to −5 V: no steady current. Current flows only while an output changes.

> **Notes.** Look at the row `+ -`: N1 has a high gate, but it is not listed. N2 is open, so the wire between N1 and N2 floats, and N1 has no defined lower end. The solver of the machine counts a device as conducting only when its channel has a defined level at the end. Ask the students to find the same in the Lab. The export also contains rows with 0; see the next slide. Series = AND, parallel = OR: the pull-down is the dual of the pull-up, and that is De Morgan in copper.

## What a 0 does to a binary gate

The export also lists the row `A = 0` of the inverter INV:

| A | Conducting | Output |
|---|---|---|
| `-` | P1 | `+` |
| `0` | **P1 and N1** | 0 V |
| `+` | N1 | `-` |

With 0 on its input a binary inverter has **both** devices closed: a path from +5 V to −5 V through two transistors. The simulator calls the result 0 V, but a real circuit would burn current and could be damaged.

That is why the machine has a design rule (checked by its tests): a wire that feeds a binary gate **never rests at 0**.

> **Careful.** This is the reason why the two-way switch `-`/`+` exists in the Lab and why binary gates in the machine are used only for flags and enables.

## Three values: a third network

A ternary gate has **three** networks joined at the output:

| Network | Joins the output to | Output |
|---|---|---|
| pull-up | +5 V | `+` |
| middle | 0 V | `0` |
| pull-down | −5 V | `-` |

For every input exactly one of the three conducts. MIN, with 16 transistors, is built like this:

- 8 transistors (4 per input) decode each input into two clear signals (NTI and PTI copies, "the eyes").
- Pull-up: P5 and P6 in series (output `+` only if both inputs are `+`).
- Pull-down: N7 and N8 in parallel (output `-` if either input is `-`).
- Middle: the rest.

> **Notes.** The numbers are from the device list of `tern export transistors MIN` (P5, P6 pull up; N7, N8 pull down; P7, P8, N5, N6 middle). The decoders are there because a device switched directly by a ternary input would have only 2.5 V to spare.

## What it costs

| Gate | Transistors | First-pin delay |
|---|---|---|
| INV | 2 | 0.40 ns |
| NAND2 | 4 | 0.96 ns |
| XOR2 | 12 | 1.18 ns |
| NTI | 2 | 0.71 ns |
| STI | 8 | 0.84 ns |
| MIN, MAX | 16 | 1.48 ns |
| CONS | 16 | 0.91 ns |
| ANY | 24 | 2.53 ns |
| SUM | 36 | 4.09 ns |
| MUX2 / MUX3 | 6 / 16 | 0.77 / 1.94 ns |

(Reference load of 30 fF, model of [the gate library](../../../hardware/gates.md).)

SUM is 3 times as many transistors as XOR2, and about 3.5 times as slow.

> **Notes.** The delays belong to the simulator's model: "round numbers for a CMOS process with 5 V supplies" ([timing](../../../hardware/timing.md)). The comparison between two gates hardly depends on them. They are not measurements of a chip.

## Where the ternary gate is worse, honestly

- It needs **decoders**: a ternary gate has an overhead of 4 transistors per input before the logic starts.
- It has a third network, the middle one.
- Two thresholds: more kinds of device, more things to get right in manufacturing. (The model does not show this.)
- No steady current only in the model: with real devices a leaking device makes the middle level worse than the outer ones.

Where it is **better**: a wire carries more, so a design that needs fewer wires may recover part of the cost. Lesson 9 measures that on an adder.

> **Notes.** The last bullet is a real point of caution: this machine's model has no leakage, no noise and no temperature (`transistors.md`, "What the model leaves out"). Do not let anybody walk out thinking they have seen a power estimate.

## Summary

- A gate is a pull-up and a pull-down network (binary) or three networks (ternary).
- Series is AND-like, parallel is OR-like; the pull-down is the dual of the pull-up.
- Exactly one network conducts for every legal input: no steady current in the model.
- A binary gate must never see 0: both of its devices would conduct.
- Ternary gates are about 3 to 4 times bigger and slower than their binary cousins.

> **Notes.** Hand out Lab 6. Quiz 3 follows.

## Exercises

1. NOR2: which devices form the pull-up, and how are they connected? Check with the table of NAND2 turned around.
2. In the INV table, which row has two devices on? What would a real circuit do?
3. MIN has 16 transistors and its inverted partner NMIN has 18. In binary, NAND2 has 4 and AND2 has 6. What do you learn from the two facts together?
4. A binary XOR2 has 12 transistors and four NAND2 have 16. Why use the XOR2 cell?
5. (Harder) SUM can be built from three MUX3 (lesson 5). How many transistors is that, and how does it compare with the SUM cell?
6. (Harder) Work out the ratio of transistors for MIN against NAND2, MIN against AND2, SUM against XOR2, and STI against INV. Is "three to four times" a fair first estimate?

## Answers

1. NOR2: two P in **series** to +5 V (the output is `+` only if both inputs are `-`) and two N in **parallel** to −5 V (one `+` input is enough). It is NAND2 with series and parallel exchanged. The export lists P1 and P2 conducting for (−,−), which is both in series.
2. The row A = `0` with P1 and N1. In a real circuit current flows from +5 V through P1 and N1 to −5 V, which wastes power and may destroy the gate.
3. The library says 18 transistors (9 P and 9 N) for NMIN against 16 for MIN. In binary it is the other way round: NAND2 has 4 transistors and AND2 has 6. So "inverted means cheaper" is a fact about binary CMOS, not a law.
4. Its 12 transistors are fewer than 16, and its path is one gate deep against three. The four-NAND form only shows that NAND is enough.
5. Three MUX3 have 3 × 16 = 48 transistors. The SUM cell has 36. The cell is a network designed for SUM alone, and the selector version is bigger.
6. MIN against NAND2: 16 / 4 = 4. MIN against AND2: 16 / 6 = 2.7. SUM against XOR2: 36 / 12 = 3. STI against INV: 8 / 2 = 4. So "three to four times" is a fair first estimate for the gates of this library, and the decoders (8 of the 16 transistors of MIN) are a big part of it.
