# 11. Noise margins of three levels

**Level:** College.
**You need:** Part 4, chapter 1 (the three voltages −5 V, 0 V, +5 V) and chapter 3 (how a gate conducts); a feeling for the normal (bell) curve.
**You will have:** the price of putting a third level into the same supply range, in volts and in error rates, with a model you can run; and how the same factor 2 appears in the speed of the cells.

## The simple idea

A wire carries a voltage. Noise (heat, neighbours, a sagging supply) adds a small random push to it. The receiver decides the level by comparing with a **threshold**. As long as the push is smaller than the distance to the threshold, the decision is right. That distance is the **noise margin**.

Binary uses two levels in a window of 10 volts (−5 V to +5 V): each level is 5 V from the threshold at 0 V. Ternary uses three levels in the same window: −5, 0, +5, and the thresholds sit half way between neighbours, at −2.5 V and +2.5 V. **Each margin is 2.5 V, half of the binary one.** That is what `docs/hardware/ternary.md` says ("each gap is half as wide") and `docs/hardware/transistors.md` ("a real three-level design has half the noise margin of a binary one").

## What the machine does and does not model

In the simulator the thresholds are exact: a device is on or off at 2.5 V or 7.5 V from the lower end of its channel (`transistors.md`). **There is no noise in the simulation**, and `transistors.md` lists "noise, process variation, temperature, supply droop" among the things it leaves out. Everything below the next heading is therefore a model **about** the machine's levels, not something the simulator does.

What the circuit model *does* contain is the same factor 2 in time. `docs/hardware/timing.md` counts a node as *arrived* when it is within 2.5 V of its final level. A node that moves over the full 10 V swing, charged through a resistor, closes in on its target exponentially. The time to come within d volts is τ · ln(10 / d). For a binary design with threshold in the middle, d = 5 V and t = τ ln 2 = 0.693 τ. For the ternary design, d = 2.5 V and t = τ ln 4 = 1.386 τ, which is the value 1.39 in the table of `timing.md`. **The ternary node takes exactly twice as long to arrive over the full swing**, with the same resistance and capacitance. (A step from 0 V to a rail needs only ln 2, the same as binary: the factor applies to the worst step, − to +.)

## The model: r levels, Gaussian noise

Put r levels evenly in the window of 10 V. The spacing is 10 / (r − 1), and the margin (half the spacing) is m = 5 / (r − 1) volts: 5 V for r = 2, 2.5 V for r = 3, 1.67 V for r = 4, 1.25 V for r = 5.

Let the noise be Gaussian with standard deviation σ. A level that has a neighbour on one side only (the two outer ones) is misread when the noise exceeds m in one direction. A middle level has two neighbours. With the tail function Q(x) = the chance that a standard normal variable exceeds x, the **symbol error probability** averaged over equally likely levels is

  P(r) = 2 (1 − 1/r) · Q(m / σ).

For r = 2 that is Q(5/σ) (one error direction per level, 2 · ½ = 1); for r = 3 it is (4/3) Q(2.5/σ). The program `tools/book-models/noise-margins.mjs` evaluates this:

| σ (volts) | binary | ternary | quaternary | five levels |
|---|---|---|---|---|
| 0.40 | 3.7e-36 | 2.7e-10 | 2.3e-5 | 1.4e-3 |
| 0.60 | 3.9e-17 | 2.1e-5 | 4.1e-3 | 3.0e-2 |
| 0.80 | 2.1e-10 | 1.2e-3 | 2.8e-2 | 9.5e-2 |
| 1.00 | 2.9e-7 | 8.3e-3 | 7.2e-2 | 1.7e-1 |
| 1.25 | 3.2e-5 | 3.0e-2 | 1.4e-1 | 2.5e-1 |

The normal tail is **steep**, and halving the margin moves a design a long way along it: at σ = 0.8 V binary errs once in 5 × 10⁹ decisions, ternary once in 840.

The noise a design can stand for an error rate of 10⁻¹² (the program solved for σ; Q(x) = 10⁻¹² at x = 7.035):

| Levels r | Margin | Bits per symbol | σ allowed | Relative to binary |
|---|---|---|---|---|
| 2 | 5.00 V | 1.000 | 0.711 V | 1.000 |
| 3 | 2.50 V | 1.585 | 0.353 V | 0.497 |
| 4 | 1.67 V | 2.000 | 0.235 V | 0.331 |
| 5 | 1.25 V | 2.322 | 0.176 V | 0.248 |

So ternary needs **a circuit about twice as quiet** (σ half, noise power one quarter) for the same error rate, in the same supply window, and each extra level costs more: the allowed σ is about 1/(r − 1).

**What you gain:** log₂ 3 = 1.585 bits per wire instead of 1. **What you pay:** 2 in margin, hence a quarter of the noise power, or a bigger swing. If you keep the margin at 5 V by doubling the supply to ±10 V, the switching energy of a full swing, which is proportional to C V², goes up by 4 for 1.585 times the information: **2.5 times the energy per bit** for a full-swing transition. These are the arithmetic of the model, not measurements of the TERN-1.

> **And in binary?** This is where the trade of this chapter is made in real products today, on the wires between chips, where each wire is expensive and a sender can be tuned. The graphics memory GDDR6X sends **four** levels on a wire (PAM4, two bits). Its successor GDDR7 went back to **three** (PAM3: levels +1, 0 and −1, three bits in two cycles, which is 1.5 bits a symbol and not the 1.585 of the limit). Micron describes the trade as the one of this chapter: a higher voltage margin and a simpler encoder, against fewer bits for each cycle (sources: the [JEDEC](https://www.jedec.org/news/pressreleases/jedec-publishes-gddr7-graphics-memory-standard) page for GDDR7, and the [Micron](https://in.micron.com/about/blog/memory/dram/unveiling-the-next-generation-of-graphics-memory-gddr7) page on its design). Logic inside the chip, where the wires are short and cheap, still uses two levels. Flash memory is the other place where many levels are normal: a cell of TLC flash keeps three bits as eight levels of charge, and it pays for it in the way this chapter says, with a margin that is small and wears out.

## Where the two halves meet

The radix-economy chapter (chapter 1) counted *devices* (transistors) and found base 3 closest to the optimum. This chapter counts *margin*. The two are not independent: the hardware count there assumed the cost of an r-level gate grows only with the number of levels it must tell apart, and that every level-pair is as safe as in binary. In the model of this chapter, safety shrinks as 1/(r − 1). A fair comparison puts both costs in one number; this book does not claim a result for the combined figure, because it depends on the noise of a real process, which the simulator does not have. **Radix economy alone is therefore not the whole story**, and chapter 1 says so too.

## Exercises

1. (College) The thresholds of a ternary gate are at −2.5 V and +2.5 V. How far from the nearest threshold is the level 0 V? The level +5 V?
2. (College) A binary design has noise with σ = 0.5 V. Use the first table: what is the error rate? And the ternary design with the same noise?
3. (College) Show with the formula that the error probability of the ternary system equals (4/3) Q(2.5/σ).
4. (Advanced) A device that is switched by a ternary input has a high threshold of 7.5 V above its lower channel end (`transistors.md`). The lower end is at −5 V. For which of the three input levels does it conduct, and how many volts of margin has each case against the threshold?
5. (Advanced) Compute how long, in time constants, a node takes to come within 2.5 V of its target when it starts at −5 V and the target is +5 V, and when it starts at 0 V and the target is +5 V.
6. (Advanced) By how much must the supply be raised for a ternary design to have the same margin as the binary design on ±5 V? What happens to the energy per full swing?

## Answers

1. 2.5 V from either threshold; +5 V is 2.5 V from the threshold at +2.5 V.
2. At σ = 0.5 V, between the rows 0.4 and 0.6: binary below 10⁻¹⁶, ternary between 2.7 × 10⁻¹⁰ and 2.1 × 10⁻⁵. The program gives the exact row if you set σ = 0.5: binary Q(10) = 7.6 × 10⁻²⁴; ternary (4/3) Q(5) = 3.8 × 10⁻⁷.
3. Outer levels err only toward the middle: Q(m/σ) each; the middle level errs in two directions: 2 Q(m/σ). Average: (1/3)(Q + 2Q + Q) = (4/3) Q. In general 2 (1 − 1/r) Q: two directions for r − 2 inner levels and one for 2 outer ones: (2(r − 2) + 2)/r = 2(r − 1)/r.
4. The device is on when its gate is more than 7.5 V above −5 V, i.e. above +2.5 V. Input +5 V: on, 2.5 V above the threshold. Inputs 0 V and −5 V: off; 0 V is 2.5 V below the threshold, −5 V is 7.5 V below. So the margin is 2.5 V on each side of the decision, as the model says.
5. From −5 V: distance 10 V, within 2.5 V: τ ln 4 = 1.386 τ. From 0 V: distance 5 V: τ ln 2 = 0.693 τ.
6. A margin of 5 V needs a spacing of 10 V, which is a window of 20 V (±10 V): twice the supply. A full swing then takes 4 times the energy (energy ∝ V²).
