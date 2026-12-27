# Lesson 5: making a circuit small

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

Any table can become a circuit. The first circuit you write down is usually too big. This lesson shows the pencil method (Karnaugh maps), the program that does the same job (the synthesiser of the machine), and what changes when a wire has three values.

> **Notes.** Reading: [Part 4, chapter 2](../../../book/4-machine/02-gates.md) (how a gate is built from selectors), and [describing circuits](../../../hardware/describing-circuits.md). Lab: [Lab 5](../labs/05-small-circuits.md). Karnaugh maps are in every textbook; here they are short on purpose, and the second half of the lesson is about what the maps cannot do.

## Try it first

Decimal digits 0 to 9 are written in four bits: `D C B A` with D = 8, C = 4, B = 2, A = 1. We want a circuit with one output `BIG` that is **1 for the digits 5 to 9**.

The codes for 10 to 15 never occur. What should `BIG` do for them?

> **Notes.** Let them think for a minute. The answer "anything" is the point of the lesson: those rows are **don't-cares**, and a don't-care is free room.

## The map

A Karnaugh map writes the table as a grid in which neighbours differ in **one** variable (Gray order: 00, 01, 11, 10). A group of 1, 2, 4 or 8 neighbouring ones is a product with fewer variables.

| DC \ BA | 00 | 01 | 11 | 10 |
|---|---|---|---|---|
| **00** | 0 | 0 | 0 | 0 |
| **01** | 0 | 1 | 1 | 1 |
| **11** | x | x | x | x |
| **10** | 1 | 1 | x | x |

(`x` = don't care. Digit 4 is row `01`, column `00`: BIG is 0.)

> **Notes.** Work it with them: row `01` holds the digits 4, 5, 7, 6 in column order 00, 01, 11, 10, so 5, 7 and 6 are ones and 4 is zero. Row `10` holds 8, 9, 11, 10.

## Reading the groups

With the don't-cares counted as ones where they help:

- the whole lower half, rows `11` and `10`, is one group: `D`
- the cells 5, 7, 13, 15: columns `01` and `11` in rows `01` and `11`: `C · A`
- the cells 6, 7, 14, 15: columns `11` and `10` in rows `01` and `11`: `C · B`

`BIG = D + C·A + C·B = D + C·(A + B)`.

Without the don't-cares you would need `D·¬C·¬B` as well (for 8 and 9): a bigger circuit.

> **Careful.** A don't-care is a promise: the situation never happens. If the circuit meets it, it may answer anything. For the digit decoder of a calculator that promise is fine. For a safety system it is not.

## What a program makes of it

The machine has a synthesiser (`Logic.Synthesize`) that takes a table with don't-cares and makes gates. Here it is on our `BIG`:

```text
$ dotnet run --project docs/courses/digital-logic/code -- synth
binary, rows 10-15 are don't-care: gates 2, depth 2, transistors 12  [2 x MUX2]
binary, rows 10-15 forced to -: gates 4, depth 3, transistors 22  [1 x AND2, 1 x MUX2, 1 x NOR2, 1 x OR2]
```

With the don't-cares it finds **12 transistors**, without them **22**. And it is smaller than the hand formula `D + C·(A + B)` with AND2 and OR2 (3 gates, 18 transistors): it uses the cheap two-way selector `MUX2` (6 transistors): `BIG = C ? (A ? 1 : B) : D`.

> **Notes.** The program is docs/courses/digital-logic/code/SynthLab.cs. Ask them to verify the selector form on the map: C = 0: BIG is D (digits 0 to 3 give 0, 8 and 9 give 1). C = 1 and D = 0 (digits 4 to 7): BIG = A + B, which is `A ? 1 : B`. For D = 1 and C = 1 it is a don't-care.

## A map for three values?

A trit has three values, so a map for two trits is a 3 × 3 grid. The trouble: for values `-`, `0`, `+` there is no order in which every cell is a neighbour of the others in the way Gray code gives for bits. A rectangle of equal values is still a good group, but the simple "one variable changes" rule no longer holds the same way.

So the usual tool of ternary design is a different idea: **split on one variable**.

`f(A, B) = MUX3(A; f(-, B), f(0, B), f(+, B))`

Each piece is a function of one trit, and any one-trit function is a MUX3 with three constants (or a simple gate). Equal pieces are built **once**. That is what the synthesiser does: a shared decision tree.

> **Notes.** The MUX3 is the selector of the machine: S, N, Z, P pins: it passes N, Z or P as S is `-`, `0` or `+`. The same splitting works for bits (Shannon expansion), and then it is a MUX2.

## One trit, any function

A one-input function is a table with three entries. A single MUX3 with three constants builds it:

| Function | `f(-)`, `f(0)`, `f(+)` | Built as |
|---|---|---|
| STI | `+`, `0`, `-` | MUX3(A; +, 0, −) |
| NTI | `+`, `-`, `-` | MUX3(A; +, −, −) |
| a constant `+` | `+`, `+`, `+` | the rail |

There are 3³ = **27** of them. SUM(A, B) is three MUX3: one makes `B − 1`, one `B + 1`, and one chooses by A. (The Lab has this as an exercise.)

> **Notes.** The cost: a MUX3 is 16 transistors, so SUM from MUX3 is 48 transistors, against 36 for the SUM cell. The cell is smaller because its networks are designed for it, see lesson 6.

## An example with the tool: the median

The median of three trits is the middle one. Written as MAX of MIN: `MAX(MIN(A, B), MIN(A, C), MIN(B, C))` needs 5 gates, 80 transistors. The synthesiser gives:

```text
ternary, median of three trits: gates 4, depth 2, transistors 64  [1 x CONS, 1 x MAX, 1 x MIN, 1 x MUX3]
Median3 checked on 27 rows, wrong: 0
```

Four gates and 64 transistors, and the program has checked all 27 rows. The tool found a smaller circuit than the formula.

> **Notes.** Why does it work? Not asked of the students, but: the median is `MUX3(CONS(...))`-like because if two of the three agree, that value is the median (CONS finds agreement), otherwise the pair that disagrees decides. It is a nice example: do not claim you can see it in the map.

## What we learn, and what is worse in ternary

| Point | Binary | Ternary |
|---|---|---|
| Pencil method | Karnaugh map, up to 4 or 5 variables | no simple map; split by MUX3 |
| Number of rows of n inputs | 2ⁿ | 3ⁿ |
| A table with 4 inputs | 16 rows | 81 rows |
| Don't-cares | the same use | the same use |
| Tools | everywhere | the synthesiser of this machine, for at most 8 trits |

The growth 3ⁿ is the price of three values: every extra input triples the table. It is also what you pay for a wider function, per wire.

> **Notes.** The limit "at most 8 input trits" is in `Logic.MaxInputTrits`. That is 6,561 rows. Make them compute 3⁸.

## Summary

- A table becomes a circuit; the first circuit is usually too large.
- A Karnaugh map groups ones; don't-cares are free ones.
- BIG = D + C·(A + B) by hand; the synthesiser finds `C ? (A ? 1 : B) : D` with 12 transistors.
- For three values the tool is the shared decision tree: split on one trit, build equal pieces once.
- The median of three trits needs 4 gates and 64 transistors, found by the synthesiser.

> **Notes.** Hand out Lab 5. Quiz 3 is next week; it covers lessons 5 and 6.

## Exercises

1. Make the Karnaugh map for "the digit is even" (A = 0) for the digits 0 to 9 with don't-cares. What is the smallest formula?
2. Make a map for "the digit is a multiple of 3" (0, 3, 6, 9). How many products does the smallest formula need?
3. How many rows does a table of 3 binary inputs have? Of 3 ternary inputs? Of 4 and 4?
4. Write one-input functions as MUX3 with constants: the function `-, -, +` (that is `f(-) = -`, `f(0) = -`, `f(+) = +`).
5. (Harder) How many different tables of two ternary inputs and one ternary output are there? Write the number as a power of 3.
6. (Harder) Why does a don't-care make the circuit smaller or equal, never larger?

## Answers

1. A = 0 for the digits 0, 2, 4, 6, 8 and for the don't-cares 10, 12, 14. `EVEN = ¬A`, because for the valid digits an even digit is exactly one with A = 0. One inverter, no more.
2. The ones are 0 (`0000`), 3 (`0011`), 6 (`0110`) and 9 (`1001`). No two of them are neighbours in the map, because no two of them differ in one bit. So no group covers two of them, and you need at least four products. Four are enough, if you use the don't-cares: `0000`, `0011`, `6 with 14` (`C·B·¬A`) and `9 with 11` (`D·¬C·A`). It is a poor fit for a map, and it is easy to see why: "divisible by 3" has nothing to do with single bits.
3. 2³ = 8; 3³ = 27; 2⁴ = 16 and 3⁴ = 81.
4. `f(-) = -`, `f(0) = -`, `f(+) = +` is ISP (the plus detector): a MUX3 with S = A, N = −, Z = −, P = +.
5. A table has 3² = 9 rows and each answers one of 3 values: 3⁹ = 19,683 functions (3^(3²)).
6. A don't-care row can be given either value. The synthesiser may choose the value that makes the circuit smallest, and one of the choices is the value it would have had to have anyway. So the best circuit it can find with the freedom is never larger.
