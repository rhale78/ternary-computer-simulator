# Lesson 9: adders, subtraction and the arithmetic unit

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

An adder is the first big thing you build. This lesson builds it from the half adder, runs it, and then asks the question every designer asks: how fast is it, and what does speed cost? We measure on the machine's own circuits, with a binary adder of the same range next to it.

> **Notes.** Reading: [Part 4, chapters 4 and 5](../../../book/4-machine/04-adders-memory-clock.md), and for the proofs behind the carry [Part 6, chapter 5](../../../book/6-deep/05-carry-free-addition.md). Lab: [Lab 9](../labs/09-adders-in-the-lab.md). Quiz 4 is this week (lessons 7 to 9).

## Try it first

In the Lab choose **Circuit**, **Open**, and the example **3-trit ripple adder**. It adds `A` and `B`. Set A to 13 and B to 1. The display has four trits.

What does it show? Why does the sum of two 3-trit numbers need a fourth trit?

> **Notes.** 13 is the largest number of 3 trits. 13 + 1 = 14 = `1TTT` needs four. The carry of the top stage is the fourth trit.

## The full adder

Three trits in (A, B and the carry in), a digit and a carry out. Five gates:

| Gate | Inputs | Gives |
|---|---|---|
| `half_sum` (SUM) | A, B | the digit of A + B |
| `half_carry` (CONS) | A, B | the carry of A + B |
| `sum` (SUM) | `half_sum`, CIN | S |
| `second_carry` (CONS) | `half_sum`, CIN | the carry of adding CIN |
| `carry` (ANY) | the two carries | COUT |

![The gates of the full adder](../../../book/4-machine/schematics/gate-full-adder.svg)

*Figure 1: The full adder of the machine, drawn from its netlist (picture of Part 4, chapter 4).*

The two carries can never both be `+` or both `-`, so ANY (the sign of the sum) joins them without loss. The carry can be **negative**.

> **Notes.** The picture belongs to the book; the netlist is `Adders.FullAdder`. Walk through the case A = B = CIN = `+`: half_sum = `-`, half_carry = `+`, sum = SUM(−, +) = 0, second_carry = CONS(+, −) = 0, COUT = ANY(0, +) = `+`; 3 · 1 + 0 = 3 ✓.

## The same in binary

| | Binary | Ternary |
|---|---|---|
| Gates | 2 XOR2, 2 AND2, 1 OR2 | 2 SUM, 2 CONS, 1 ANY |
| Transistors | 42 | 128 |
| Depth | 3 | 3 |
| Carry range | 0 or 1 | −1, 0 or +1 |
| Information per stage | 1 bit | 1.585 bits |

```text
$ dotnet run --project docs/courses/digital-logic/code -- adders
FullAdder (library)    gates  5  depth 3  transistors 128  inputs tried 27  wrong 0
BinaryFullAdder        gates  5  depth 3  transistors  42  inputs tried  8  wrong 0
```
(Two of the four lines of the output; the half adders are the other two.)

Per bit of information: 128 / 1.585 = 81 transistors against 42: the ternary stage is **1.9 times larger** for the same information.

> **Notes.** The program tries every input and checks `3 · carry + sum` (ternary) or `2 · carry + sum` (binary) against A + B + CIN. It says "wrong 0" because none was wrong. Ask: why is the ternary stage so much bigger? SUM is 36 transistors where XOR2 is 12.

## The ripple adder

Chain the stages: the carry out of one is the carry in of the next.

- 18 trits: **90 gates**, depth **37** (2 gates per stage and one at the end), **2,304 transistors**.
- The carry may walk through every stage: that is the slowest path.

```text
ripple  18 trits: gates   90  depth  37  transistors  2304  minimum period  88.80 ns
binary  29 bits : gates  145  depth  59  transistors  1218  minimum period  37.11 ns
```

(Both are measured **between registers**, the way the board is measured: a register in front, a register behind. 18 trits hold as many numbers as 29 bits, 3¹⁸ = 387,420,489 against 2²⁹ = 536,870,912.)

In this model the ternary ripple adder is **about twice the size and about 2.4 times slower** than the binary one of the same range.

> **Careful.** The model is the machine's own and is not a measurement of a chip: the delay of SUM is 4.09 ns and of ANY 2.53 ns, and the delay of the binary gates is 0.6 to 1.2 ns. With other gates the picture may change. What does not change: in every stage the ternary carry passes through ANY, a gate with 24 transistors, while the binary one passes through a 6-transistor OR2.

> **Notes.** The measurement is the program `timing`. It also prints the critical path: the carry goes through `second_carry` (CONS, 0.8 ns) and `carry` (ANY, 3.6 ns) in each stage, 4.4 ns per stage. A binary stage takes about 1.1 ns (AND2 0.4 ns and OR2 0.7 ns). 18 × 4.4 = 79 ns; 29 × 1.1 = 31 ns. The program prints both paths.

## Subtraction needs no new circuit

`A − B = A + (−B)`, and `−B` is one STI per trit. In the Lab, put an STI in front of every input of B in the ripple adder: the display then shows A − B.

| Binary two's complement | Balanced ternary |
|---|---|
| invert B, **add one** (carry in = 1) | flip B (STI per trit), carry in = 0 |

The adder has a "factor" input in the processor: +1 keeps B, −1 flips it, 0 switches it off.

> **Notes.** This circuit was tried on all 729 pairs of numbers from −13 to 13 in the Lab's simulator, and the display gave the right difference each time. The factor input is in [Part 4, chapter 5](../../../book/4-machine/05-registers-and-alu.md).

## Faster: carry-select

Compute each block of trits three times, once for each carry in (`-`, `0`, `+`), and let a MUX3 pick the right result when the carry arrives.

| | Ripple | Carry-select |
|---|---|---|
| 4 trits | 20 gates, depth 9, 512 transistors, 27.3 ns | 32 gates, depth 8, 800 transistors, 27.0 ns |
| 9 trits | 45 gates, depth 19, 1,152 transistors, 49.2 ns | 113 gates, depth 11, 2,816 transistors, 37.9 ns |
| 18 trits | 90 gates, depth 37, 2,304 transistors, 88.8 ns | 258 gates, depth 14, 6,432 transistors, 55.3 ns |

(Minimum period between registers.) Nearly three times the transistors for 1.6 times the speed at 18 trits. At 4 trits it does not pay at all.

A binary block needs only two copies. The ternary price per block is higher; there are fewer blocks.

> **Notes.** The book's own table says 82.08 ns and 45.41 ns for the adder alone ([datapath](../../../hardware/datapath.md)); ours include the clock-to-output time of the register in front and the setup time of the register behind, which is why the numbers differ. Say so if a student compares. The ratio is what counts.

## Comparing with an adder

Which of two numbers is bigger? Subtract and look at the sign.

- Ternary: the sign of a number is its top non-zero trit: a tree of LEAD gates, five levels for 18 trits.
- Binary two's complement: the top bit. Free. (But two's complement overflows if the numbers are far apart, and the comparison of unsigned numbers is another test.)

The processor keeps the sign in one trit in its flags: `-` less, `0` equal, `+` greater.

> **Notes.** The Lab exercise "Compare two numbers" builds the 2-trit version with LEAD.

## An arithmetic unit

An ALU is an adder, a logic unit (MIN, MAX, SUM and CONS per trit) and a selector that picks the result. The control word of the instruction decides. [Part 4, chapter 5](../../../book/4-machine/05-registers-and-alu.md) takes the T18's ALU apart.

```mermaid
flowchart LR
    A[A] --> ADD[Adder]
    B[B] --> F[Factor: keep, flip or zero]
    F --> ADD
    A --> LOG[Logic: MIN MAX SUM CONS]
    B --> LOG
    ADD --> SEL[Selector MUX3]
    LOG --> SEL
    SEL --> R[Result]
```

*Figure 2: The shape of an ALU: the factor unit feeds the adder, the logic unit works on the same inputs, and a selector chooses.*

> **Notes.** This is the shape, not the T18's wiring. Students will do their own in the project.

## Summary

- A full adder is five gates in both worlds. The ternary one has 128 transistors against 42.
- A ripple adder chains them; its depth grows with the width.
- Subtraction is a flip of B (ternary) or an invert plus one (binary).
- Carry-select buys speed with area: three copies per block in ternary.
- In this model the ternary ripple adder is larger and slower than the binary one of the same range.

> **Notes.** Hand out Lab 9. Quiz 4 follows.

## Exercises

1. Add 13 and 14 as balanced ternary, trit by trit.
2. Subtract 5 from 7 by flipping and adding, in trits: `1T1` − `1TT`.
3. How many gates and what depth has a 9-trit ripple adder? Use "2 gates per stage plus 1 at the end".
4. When does a 4-trit ripple adder give a wrong answer without telling? How do you detect it?
5. (Harder) Why does a ternary carry-select block need three copies and a binary one two?
6. (Harder) In the table the 4-trit carry-select adder is hardly faster than the ripple one. Why?

## Answers

1. 13 = `0111`, 14 = `1TTT`. From the right: 1 + T = 0, 1 + T = 0, 1 + T = 0, 0 + 1 = 1: `1000` = 27 ✓.
2. `1T1` is 7 and `1TT` is 5. Flip `1TT` to `T11` (−5) and add from the right. Lowest trit: 1 + 1 = 2, which is digit `T` and carry `1`. Middle trit: `T` + `1` + carry `1` = 1, digit `1`, carry 0. Top trit: `1` + `T` = 0. The result is `01T` = 3 − 1 = 2 ✓.
3. 9 stages, so 2 × 9 + 1 = 19 deep and 9 × 5 = 45 gates, as the table says.
4. When the result is outside −40 to 40: the carry out is not 0 and the digits wrapped (`40 + 1` gives `-40` with a carry out `+` in the program). A detector on the carry out finds it.
5. The carry in can be `-`, `0` or `+` (three values), and a block must have a result ready for each; a bit has two values.
6. A block of two or three trits saves only a few gate delays and costs a MUX3 to choose; for short adders the extra gates do not repay.
