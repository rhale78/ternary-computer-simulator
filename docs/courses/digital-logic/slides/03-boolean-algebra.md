# Lesson 3: Boolean algebra

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

Two values, three operations, and a handful of laws. Everything a binary computer does is built on this lesson. We learn it in the Lab, with the binary gates of the machine, and keep an eye on the ternary world that comes next.

> **Notes.** Reading: [Part 4, chapter 2](../../../book/4-machine/02-gates.md), the section on binary gates, and [the gate library](../../../hardware/gates.md). Lab: [Lab 3](../labs/03-xor-from-nand.md). Students need the truth-table habit more than the algebra: make them fill tables by hand before they use a law.

## Try it first

In the Lab pull two **two-way switches** (group **Inputs**) named `A` and `B`, an **AND2** gate (group **Binary gates**) and a lamp. Wire them. Click through the four positions and write the lamp down. Then replace AND2 with NAND2, with OR2 and with XOR2.

What does `-` mean here, and what does `+` mean?

> **Notes.** Answer: in a binary circuit `-` is "false" or 0, and `+` is "true" or 1. A two-way switch never gives 0, the middle level. The binary gates of the machine only ever see − and +; a 0 on their input would close both of the devices of an inverter at the same time (a short circuit), so the machine's design rules forbid it.

## Four tables

The machine prints them from the very definitions it is built from:

```text
$ dotnet run --project docs/courses/digital-logic/code -- tables AND2 OR2 NAND2 XOR2
AND2 (binary: only - and +)
  A \ B   -  +
  -       -  -
  +       -  +

OR2 (binary: only - and +)
  A \ B   -  +
  -       -  +
  +       +  +

NAND2 (binary: only - and +)
  A \ B   -  +
  -       +  +
  +       +  -

XOR2 (binary: only - and +)
  A \ B   -  +
  -       -  +
  +       +  -
```

Read `-` as 0 and `+` as 1.

> **Notes.** Every table in this course was printed by the program `tables` of docs/courses/digital-logic/code. Run it at the front of the room if a student doubts one.

## The laws

| Law | AND form | OR form |
|---|---|---|
| Identity | A · 1 = A | A + 0 = A |
| Null | A · 0 = 0 | A + 1 = 1 |
| Idempotent | A · A = A | A + A = A |
| Complement | A · ¬A = 0 | A + ¬A = 1 |
| Commutative | A · B = B · A | A + B = B + A |
| Associative | (A · B) · C = A · (B · C) | (A + B) + C = A + (B + C) |
| Distributive | A · (B + C) = A·B + A·C | A + B·C = (A + B) · (A + C) |
| Absorption | A · (A + B) = A | A + A·B = A |
| De Morgan | ¬(A · B) = ¬A + ¬B | ¬(A + B) = ¬A · ¬B |

Every law is proved by writing the truth table of both sides and comparing them. There are only 2ⁿ rows.

> **Careful.** Do not learn the table. Learn **how to check a law**: write all rows, evaluate both sides, compare. The complement law is the one that fails in the ternary world next week.

> **Notes.** Give them De Morgan as an exercise at the board, two variables, four rows, ninety seconds.

## NAND is enough

NAND alone can build everything:

- NOT: `NAND(A, A)` = ¬A.
- AND: `NOT(NAND(A, B))`.
- OR: `NAND(¬A, ¬B)` (by De Morgan).
- XOR in four NANDs:

```mermaid
flowchart LR
    A[A] --> n1[NAND n1]
    B[B] --> n1
    A --> n2[NAND n2]
    n1 --> n2
    B --> n3[NAND n3]
    n1 --> n3
    n2 --> n4[NAND n4]
    n3 --> n4
    n4 --> X[A xor B]
```

*Figure 1: Exclusive or from four NAND gates. n1 = NAND(A, B), n2 = NAND(A, n1), n3 = NAND(B, n1), X = NAND(n2, n3).*

Lab 3 builds it. The machine checks every row: it gives `-` for `- -`, `+` for `- +`, `+` for `+ -`, `-` for `+ +`.

> **Notes.** This circuit was built and run in the Lab's simulator (the program of the Lab itself) for the four inputs, and gave exactly the XOR table. The fact that you can build everything from NAND is why real chips use NAND gates as a basic cell.

## From a table to a circuit

Any table can be written as a **sum of products**: one product for every row with the value 1, joined by OR.

Majority of three (+ when at least two inputs are +): the rows 011, 101, 110, 111 give

`M = ¬A·B·C + A·¬B·C + A·B·¬C + A·B·C`, which simplifies to `M = A·B + A·C + B·C`.

How many functions are there? Two inputs: 2⁴ = **16**. Three inputs: 2⁸ = **256**. In general 2^(2ⁿ).

> **Notes.** Ask: how many gates does M = AB + AC + BC need? Three AND2 and two OR2, five gates. Lesson 5 makes this smaller with Karnaugh maps and with a program.

## The binary gates of the machine

| Gate | Function | Transistors |
|---|---|---|
| INV | NOT | 2 |
| NAND2, NOR2 | inverted AND, OR | 4, 4 |
| AND2, OR2 | AND, OR | 6, 6 |
| XOR2, XNOR2 | differs, matches | 12, 12 |
| AND3, OR3 | three inputs | 8, 8 |

The inverting gates are **cheaper** than the plain ones: the output stage of a CMOS gate already inverts. AND is a NAND followed by an inverter (4 + 2 = 6).

> **Notes.** The counts were read from the device lists of `tern export transistors` and agree with the table in `docs/hardware/gates.md`. Ask: then why does anybody use AND at all? Because people think in AND, and because a NAND-only design may be deeper.

## Binary next to ternary

| Question | Binary | Ternary |
|---|---|---|
| Values on a wire | 2 | 3 |
| Functions of one input | 4 | 27 |
| Functions of two inputs | 16 | 19,683 |
| Gates needed to build **any** function | one (NAND) | a set of several; and the usual ones are **not** enough (lesson 4) |
| Inverter | 2 transistors | 8 (STI) |

> **Notes.** The 19,683 is 3⁹. The point for the room: binary has a tiny world of functions, so one simple gate generates all of it. Ternary has a huge one, and the question "which gates are enough" is real work. That is the subject of next week.

## Summary

- Boolean algebra has two values and AND, OR, NOT; every law is checked by a truth table.
- NAND (or NOR) alone builds everything.
- Any table is a sum of products; a table of n inputs has 2ⁿ rows.
- In the simulator `-` is 0 and `+` is 1, and a binary wire never rests at the middle level.
- Inverting gates are cheaper than plain ones.

> **Notes.** Hand out Lab 3. Next lesson: three values.

## Exercises

1. Prove De Morgan, ¬(A + B) = ¬A · ¬B, by a truth table.
2. Build OR from NAND gates only. How many NANDs?
3. The XOR of the machine has 12 transistors. The four-NAND XOR of the figure has how many? Which is smaller?
4. Write the sum of products for XOR, and the sum of products for XNOR. How many products does each have?
5. (Harder) Show that NOR alone is also enough.
6. (Harder) The distributive law A + B·C = (A + B)·(A + C) has no copy in ordinary arithmetic. Prove it with a truth table, and say what row the arithmetic version would fail on.

## Answers

1. A B: 00 → ¬(0) = 1 and 1·1 = 1. 01 → ¬1 = 0 and 1·0 = 0. 10 → 0 and 0·1 = 0. 11 → 0 and 0·0 = 0. Both sides agree on all four rows.
2. Three NAND gates: two to make ¬A and ¬B (`NAND(A, A)`, `NAND(B, B)`) and one `NAND(¬A, ¬B)`.
3. Four NAND2 have 4 × 4 = 16 transistors. The XOR2 cell has 12, so the cell is smaller; the four-NAND version only shows that NAND is enough.
4. XOR = ¬A·B + A·¬B (two products). XNOR = ¬A·¬B + A·B (two products).
5. NOT = NOR(A, A). OR = NOT(NOR(A, B)). AND = NOR(¬A, ¬B) by De Morgan. With NOT, AND and OR you can build everything.
6. With A = 1 both sides are 1 (1 + anything = 1; (1 + B)(1 + C) = 1). With A = 0 the left is B·C, the right is B·C. All rows agree. In ordinary arithmetic A + B·C ≠ (A + B)(A + C) for example when A = 2, B = C = 1: left 3, right 9.
