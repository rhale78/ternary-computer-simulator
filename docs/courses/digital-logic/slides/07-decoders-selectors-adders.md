# Lesson 7: decoders, selectors, comparators and the half adder

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

Four small blocks do most of the work in a processor: a decoder (which one is it?), a selector (pick one), a comparator (which is bigger?) and an adder (put them together). We build each in both worlds and count what they cost.

> **Notes.** Reading: [Part 4, chapters 2 and 4](../../../book/4-machine/04-adders-memory-clock.md). Lab: [Lab 7](../labs/07-small-blocks.md). The design routine of this lesson (table, formula, gates, test) is the one the project asks for.

## Try it first

You have two switches, `A` and `B`, of two positions each (binary), or three each (ternary). A **decoder** turns the pair into a single lit lamp: one lamp for each combination.

How many lamps does each need? How many gates?

> **Notes.** Binary: 4 lamps for 2 bits. Ternary for a single trit: 3 lamps. For two trits: 9. A decoder of n inputs has 2ⁿ or 3ⁿ outputs.

## The decoders

**One trit into three lamps.** Three detectors:

| A | NTI (A is −) | ISZ (A is 0) | ISP (A is +) |
|---|---|---|---|
| `-` | `+` | `-` | `-` |
| `0` | `-` | `+` | `-` |
| `+` | `-` | `-` | `+` |

Exactly one of them is `+`. Cost: NTI 2 + ISZ 6 + ISP 4 = **12 transistors**.

**Two bits into four lamps.** Two inverters and four AND2: `¬A·¬B`, `A·¬B`, `¬A·B`, `A·B`. Cost: 2 × 2 + 4 × 6 = **28 transistors**.

> **Notes.** Both circuits were built in the Lab simulator and tested on every input. In the first one `A` can have any of three positions; in the second the switches only go to `-` and `+`.

## The selector

A selector passes one of several inputs, chosen by a control.

| | Binary | Ternary |
|---|---|---|
| Cell | MUX2: 6 transistors, passes A or B | MUX3: 16 transistors, passes N, Z or P |
| Control | two-way (never 0) | three-way |
| 4 or 9 inputs | 3 MUX2 for 4 inputs = 18 | 4 MUX3 for 9 inputs = 64 |
| Per input | 4.5 transistors | 7.1 transistors |

Inside the processor the selector is the most used cell: the board has about 2,500 MUX3 and about 1,900 MUX2 ([the gate library](../../../hardware/gates.md) counts them).

> **Notes.** 4 MUX3 for 9 inputs: three first-level MUX3 each pick one of three, one second-level MUX3 picks among the three results. 4 × 16 = 64 and 64 / 9 = 7.1. Binary 4 inputs: 2 + 1 = 3 MUX2 = 18 and 18 / 4 = 4.5.

## The comparator

How do you tell which of two numbers is larger?

**One trit.** The sign of `A − B` has three values: that is exactly the answer "less, equal, greater". Build it with an STI to turn B into −B and an ANY gate to give the sign of the sum, then three detectors:

`STI`(8) + `ANY`(24) + `NTI`(2) + `ISZ`(6) + `ISP`(4) = **44 transistors**.

**One bit.** Three lamps: `¬A·B` (less), XNOR (equal), `A·¬B` (greater): 2 INV + 2 AND2 + 1 XNOR2 = 4 + 12 + 12 = **28 transistors**.

Per bit of information: 44 / 1.585 = 27.8 for the trit, 28 for the bit. They are equal. (A coincidence, in this library, and only for this block.)

> **Notes.** The one-trit comparator is the exercise "Less, equal, greater" of the Lab. Do it live. Be careful with the last line: do not let it become a slogan. Per bit the adder lesson will give a different ratio.

## More trits: the LEAD gate

Two trits `A1 A0` and `B1 B0`: compare the high trits; only if they are equal does the low trit count. The gate **LEAD** passes its first input unless it is `0`, then the second.

`X = LEAD(sign(A1 − B1), sign(A0 − B0))`.

Four inputs, 81 rows, and no table: two small comparators and one LEAD (18 transistors). A tree of LEAD gates finds the sign of an 18-trit number in five levels.

> **Notes.** This is the Lab's exercise "Compare two numbers". The parallel in binary is a chain or tree built from the `A > B` and `A = B` signals of each bit. Both are the same shape; the ternary "less/equal/greater" fits in one wire, binary needs two.

## The half adder, both worlds

Add two digits, give the digit that fits and the carry.

| | Binary | Ternary |
|---|---|---|
| Sum digit | XOR2 (12) | SUM (36) |
| Carry | AND2 (6) | CONS (16) |
| Transistors | 18 | 52 |
| Combinations of A and B | 4 | 9 |
| Results | 0, 1, 2 (needs 2 bits) | −2 to 2 (digit and carry) |

```text
$ dotnet run --project docs/courses/digital-logic/code -- adders
TernaryHalfAdder       gates  2  depth 1  transistors  52  inputs tried  9  wrong 0
FullAdder (library)    gates  5  depth 3  transistors 128  inputs tried 27  wrong 0
BinaryHalfAdder        gates  2  depth 1  transistors  18  inputs tried  4  wrong 0
BinaryFullAdder        gates  5  depth 3  transistors  42  inputs tried  8  wrong 0
```
(The first four lines of the output; the rest is a ripple adder demo.)

Check: `3 · carry + sum = A + B` in every one of 9 rows. For `+ +`: SUM = `-`, CONS = `+`, and 3 − 1 = 2.

> **Notes.** The program checks the claim on every input and also the full adders (next lesson's subject): see lab 7. Remind them that carry in the ternary case can also be `-` (for −1 + −1 = −2).

## Where ternary costs more, where it does not

| Block | Binary | Ternary | Ratio |
|---|---|---|---|
| decoder (one digit) | 28 (2 bits, 4 outputs) | 12 (one trit, 3 outputs) | different outputs: no fair ratio |
| selector per input | 4.5 | 7.1 | 1.6 |
| comparator, per bit of information | 28 | 27.8 | 1.0 |
| half adder | 18 | 52 | 2.9 |

The ratios depend on what you compare, and on the library. A decoder of three outputs against four is not a pair to rank. **A fair rule: always compare circuits that do the same job.**

> **Careful.** Do not add up a table like this into one "ternary is x times worse". There is no such number.

> **Notes.** Write the rule on the board: same job, same input range, same output. Ask: is a 9-way selector the same job as an 8-way selector? (No: 8 against 9 inputs.) That is why the per-input column exists.

## Summary

- A decoder turns a code into one lit line. A selector picks one input. A comparator gives less, equal, greater.
- A trit answers a three-way question in one wire: comparison fits a trit exactly.
- LEAD joins comparisons of several trits.
- A half adder is two gates: SUM and CONS, XOR2 and AND2.
- Always compare circuits that do the same job.

> **Notes.** Hand out Lab 7. Week 8 is review and the midterm exam.

## Exercises

1. Build a decoder from a trit into three lamps with the detectors NTI, ISZ, ISP. Why do you not need an inverter?
2. A 3-way selector has 16 transistors. How many MUX3 does a 27-way selector need? How many transistors?
3. A binary 8-way selector needs how many MUX2, and transistors?
4. Check the half adder for the row `- -`: SUM and CONS give what? And is `3 · carry + sum` equal to −2?
5. (Harder) Two trits `A1 A0` against `B1 B0`: compute `LEAD(sign(A1 − B1), sign(A0 − B0))` for A = `+ -`, B = `+ 0`.
6. (Harder) A 2-bit comparator needs `A1 > B1`, or equal and `A0 > B0`. Write its formula for "A greater than B". Count its gates in AND2, OR2, INV, XNOR2.

## Answers

1. Each detector looks at one value: NTI at `-`, ISZ at `0`, ISP at `+`. The trit has three values and there are three detectors, so nothing needs to be inverted.
2. 27 inputs: 9 + 3 + 1 = 13 MUX3, which is 13 × 16 = 208 transistors.
3. 7 MUX2 (4 + 2 + 1), 7 × 6 = 42 transistors.
4. SUM(`-`, `-`) = `+` and CONS(`-`, `-`) = `-`. Then 3 · (−1) + 1 = −2 ✓.
5. A1 − B1: both `+`, the sign of the difference is `0`. A0 − B0 = `-` − `0` = `-`. LEAD(`0`, `-`) = `-`. So A is less than B. Check in numbers: A = 3 · 1 − 1 = 2, B = 3 · 1 + 0 = 3, and 2 < 3 ✓.
6. `GT = A1·¬B1 + XNOR(A1, B1)·A0·¬B0`. Gates: 2 INV, 3 AND2 (one with three inputs counted as AND3 or two AND2), 1 XNOR2, 1 OR2.
