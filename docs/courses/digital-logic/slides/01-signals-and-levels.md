# Lesson 1: a wire, a voltage and a decision

**Kind:** Slides
**Level:** College (first years at a university).
**Time:** 90 minutes

How does a wire say "yes", "no", or "I do not know"? This lesson starts with a lamp and a switch, and ends with the one idea the whole course stands on: a receiver looks at a voltage and decides a level.

> **Notes.** Start the simulator before the students come in and open the Lab (section Lab, top of the page). Have one projector picture of the Lab ready with a three-way switch and a lamp already joined. The reading for this lesson is [Part 4, chapter 1](../../../book/4-machine/01-electricity-and-three-levels.md). Lab sheet: [Lab 1](../labs/01-three-levels-in-the-lab.md).

## Try it first

In the Lab, pull a **three-way switch** and a **lamp** onto the board. Draw a wire from the pin of the switch to the pin of the lamp. Click the three positions of the switch.

- The lamp shows `-`, `0` and `+`.
- Now pull a **two-way switch** (it has only `-` and `+`) and do the same.

Question for the room: what is the difference? Which one is the binary world?

> **Notes.** Give them two minutes, then ask for a show of hands before you say anything. Most say "the three-way one has one more position". Good. The point of the next slides is: that third position costs something, and gives something.

## What a wire really carries

A wire carries a **voltage**, not a 0 or a 1. A receiver compares it with **thresholds** and decides which **level** it is.

| | Binary | Ternary (TERN-1) |
|---|---|---|
| Levels | 2 | 3 |
| Voltages in this simulator | −5 V and +5 V | −5 V, 0 V and +5 V |
| Thresholds | 1, at 0 V | 2, at −2.5 V and +2.5 V |
| Distance from a level to the nearest threshold | 5 V | 2.5 V |

> **Notes.** The simulator's binary gates use the same supply as the ternary ones, so the comparison is fair on voltage. A real binary chip uses 0 V and a supply such as 1 V to 5 V; only the ratio matters here. Write "margin = distance to the nearest threshold" on the board.

## Noise margin: what three levels cost

Noise pushes a voltage away from where it should be. The receiver is right as long as the push is smaller than the **noise margin**.

- Binary: 5 V.
- Ternary in the same window: **2.5 V, half as much**.

A model with Gaussian noise (Part 6, chapter 11) says: for the same error rate of one in 10¹², ternary needs noise about **half** as large as binary does (0.35 V against 0.71 V). That is a quarter of the noise power.

> **Careful.** This is a model about the machine's levels. The simulator itself has **no noise at all**: a level is exact. What you will see in the Lab is the logic, not the electrical trouble.

> **Notes.** The numbers come from `tools/book-models/noise-margins.mjs`, run with `node tools/book-models/noise-margins.mjs`. Say clearly: this is a calculation, not a measurement of a chip. Nobody has built this board.

## One transistor, two thresholds

A transistor is a switch that a voltage closes. The simulator knows two kinds of threshold: **low** (2.5 V) and **high** (7.5 V), both measured from the lower end of the channel.

| Gate at | Low-threshold N | High-threshold N |
|---|---|---|
| −5 V (trit −) | open | open |
| 0 V (trit 0) | closed | open |
| +5 V (trit +) | closed | closed |

So one device asks "is it not minus?" and the other asks "is it plus?". With the P devices as mirror images you can ask all three questions of one wire.

> **Notes.** This is the table of the book, chapter 1. Do the first row slowly on the board: gate at −5 V is 0 V above the lower end, so both stay open. Then ask: which question does the high N answer? ("is it plus?") If a student has seen CMOS before, say that this is the same idea with a second bar for the jump.

## The two eyes: NTI and PTI

Two transistors, one P and one N, make a **detector**.

| A | NTI gives | PTI gives |
|---|---|---|
| − | + | + |
| 0 | − | + |
| + | − | − |

NTI says "A is minus" (it gives `+` only then). PTI says "A is not plus" (it gives `-` only for `+`). Both only ever give `-` or `+`, so the next gate can read them with no doubt.

Cost: **2 transistors** each. The binary inverter INV also has 2.

> **Notes.** These two rows are checked: `tern export transistors NTI` lists exactly one closed device in each row, and `tern export transistors` writes all 31 drawings. Have them find the row where NTI and PTI differ: that is the row A = 0, and it is the third level.

## The standard inverter

STI turns a trit upside down: `-` to `+`, `+` to `-`, and `0` stays `0`.

- Binary inverter: **2 transistors**.
- STI: **8 transistors**. Four of them are an NTI and a PTI (the eyes). The others connect the output to +5 V, to −5 V, or, for the middle level, to 0 V.

Negating a number in balanced ternary is exactly this gate, once for every trit. No carry, no "add one".

> **Notes.** The 8 comes from the library: `docs/hardware/gates.md`. Ask: why must the middle level have its own connection? Because with A = 0 neither eye is "on", so something else has to hold the output at 0 V.

## Look at it in the Lab

1. Place a three-way switch, an STI and a lamp. Wire them, click the switch.
2. Select the STI and open **Look inside** in the side panel: the transistors, with the conducting ones marked.
3. Choose **Voltages over time**: the output of a gate does not jump, it moves.

> **Careful.** The curves are a simplified model. The machine itself works with levels, not with curves. The Lab says so in its window.

> **Notes.** Do this live. Pick A = 0 and let them see which devices conduct (the two that join the output to 0 V). The side panel also shows the truth table of the circuit.

## Where ternary is worse

| What | Binary | Ternary | So |
|---|---|---|---|
| Noise margin in the same window | 5 V | 2.5 V | ternary is touchier |
| Inverter | 2 transistors | 8 | four times as much |
| AND and OR | 6 | 16 | about three times |
| XOR against SUM | 12 | 36 | three times |
| Information per wire | 1 bit | 1.585 bits | ternary wins a little |

A trit holds 1.585 bits, but costs three to four times the transistors of a bit gate in this library. Whether that is a good trade is the question of the whole course. The honest answer so far: **not obviously**.

> **Notes.** The costs are from `docs/hardware/gates.md` and are repeated by the machine itself, see Lab 1. Do not let them leave with "ternary is better" or "ternary is worse". They leave with a table they can defend. Part 6, chapter 1 has the radix-economy argument; it counts digit states, not these gates.

## Summary

- A wire carries a voltage; a receiver compares it with thresholds and decides a level.
- Binary: two levels, one threshold, margin 5 V. Ternary: three levels, two thresholds, margin 2.5 V.
- Two kinds of threshold, low and high, let one wire be asked three questions.
- NTI and PTI are two transistors each. STI is eight, INV two.
- Ternary gives 1.585 bits a wire and pays in margin and transistors.

> **Notes.** Hand out Lab 1. Next week: numbers, binary and balanced ternary, side by side (reading: Part 1, chapter 1, and `docs/hardware/ternary.md`).

## Exercises

1. Which of the two transistors of an NTI conducts when A = 0, the P or the N? Which row of the table of NTI proves it?
2. A binary design has a 10 V window and thresholds in the middle. How far from the threshold is a level? Now put three levels in the same window. How far?
3. (Harder) With σ = 0.8 V of noise, the book's model gives the error rate of the binary design as 2.1 × 10⁻¹⁰ and of the ternary one as 1.2 × 10⁻³. How many times more often does the ternary design make a mistake? Say in one sentence why a "small" change of margin has such a big effect.
4. (Harder) Four levels in the same window need which noise margin? Check with the formula m = 5 V / (r − 1).

## Answers

1. The N conducts. In the row A = 0 the P is open (its gate is only 5 V below +5 V, and it needs 7.5 V) and the N is closed.
2. 5 V in the binary design. In the ternary design 2.5 V, because the three levels −5, 0, +5 are 5 V apart and the thresholds sit half way.
3. About 5.7 million times more often (1.2 × 10⁻³ / 2.1 × 10⁻¹⁰). The tail of the normal curve falls very steeply, so halving the margin moves the design a long way along it.
4. m = 5 / 3 = 1.67 V.
