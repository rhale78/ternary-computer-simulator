# Lesson 11: registers, counters and shift registers

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

One flip-flop holds a trit. A row of them holds a number, and with a little logic in front it holds a number that counts, a number that waits, or a number that moves along. Three small circuits do all of it. Quiz 5 is this week.

> **Notes.** Reading: [Part 4, chapter 5](../../../book/4-machine/05-registers-and-alu.md). Programs: `registers` in the course's code folder. Lab: [Lab 11](../labs/11-registers-and-counters.md).

## Try it first

Open the example **3-trit counter** in the Lab. Run the clock. Hold **RESET** through one clock cycle.

What are the smallest and the largest number it shows? What happens after the largest?

> **Notes.** −13 to 13; after 13 it wraps to −13. The description of the example says so. A counter of n trits goes through 3ⁿ values.

## A register with a load line

A register is a row of flip-flops that share a load wire. Without `LOAD` it keeps its value.

The program `registers` builds a 3-trit register and drives it. Output (pasted):

```text
Register of three trits (D shown as a number, then Q after the clock edge):
  LOAD=+ D=  5 -> Q=  5 (1TT)
  LOAD=- D=  9 -> Q=  5 (1TT)
  LOAD=- D= -7 -> Q=  5 (1TT)
  LOAD=+ D= -7 -> Q= -7 (T1T)
  LOAD=+ D= 12 -> Q= 12 (110)
```

With `LOAD = -` the register ignores D and keeps 5. In the library the cell with enable and reset to 0 is **DFFERZ**: 63 transistors a trit. An 18-trit register has 18 × 63 = 1,134 transistors.

> **Notes.** The register in the book (the T18's) also has a second write port and a selector in front: see the book's picture. The program makes it with `b.Reg(name, d, enable, resetTo)`.

## Why flip-flops share one clock

Every flip-flop takes its input at the same rise to `+`. In the Lab the **Shift register** example says it: "All flip-flops take their input at the same moment, so no trit runs through two of them at once."

```mermaid
flowchart LR
    IN[IN] --> F0[Flip-flop 0]
    F0 --> F1[Flip-flop 1]
    F1 --> F2[Flip-flop 2]
    F2 --> F3[Flip-flop 3]
    CK[Clock] -.-> F0
    CK -.-> F1
    CK -.-> F2
    CK -.-> F3
```

*Figure 1: A shift register: one new trit enters at each clock rise and every trit moves on by one place.*

> **Notes.** If the flip-flops took their input at slightly different moments, the first could change before the second had read it. The gap in the clock (lesson 10) and the hold time (lesson 13) are there to prevent that.

## The shift register, run

The program feeds `+`, `-`, `0`, `+` and then zeros into a 4-trit shift register (newest trit on the right):

```text
  IN=+  Q=0001
  IN=-  Q=001T
  IN=0  Q=01T0
  IN=+  Q=1T01
  IN=0  Q=T010
  IN=0  Q=0100
  IN=0  Q=1000
  IN=0  Q=0000
```

Four trits go in, and after four more cycles they have gone out at the far end. It delays a stream by four cycles, and it turns a stream of trits one after another (serial) into four trits at once (parallel).

> **Notes.** `T` is −1 in the printed output. Point out that after the fourth input all four trits are there at once: serial to parallel. Reading the other way, serial output, is parallel to serial with a load line (exercise 5).

## The counter

A counter adds one at every clock rise. For one trit that is the gate SUM with 1, and a carry (CONS) goes to the next trit:

`new = SUM(old, carry in)`, `carry out = CONS(old, carry in)`

The first trit has carry in = `+` (one is added). The program counts two trits for eleven cycles after reset:

```text
1 (01)  2 (1T)  3 (10)  4 (11)  -4 (TT)  -3 (T0)  -2 (T1)  -1 (0T)  0 (00)  1 (01)  2 (1T)
```

It counts 1, 2, 3, 4 and then wraps to −4: nine values in all. The Lab's **3-trit counter** is the same with three trits (−13 to 13).

> **Notes.** The line starts at 1 because the reset leaves 0 and the first clock adds one. A binary counter goes `0, 1, 2, ... 2ⁿ−1`; the ternary counter goes through negative numbers on the way. This is a nicety of the balanced representation, and it has a price: negative numbers in the display.

## Counting in both worlds

| | Binary counter | Ternary counter |
|---|---|---|
| Next-state gates per place | XOR2 and AND2 (18 transistors) | SUM and CONS (52 transistors) |
| Flip-flop per place | one | one |
| Values per place | 2 | 3 |
| 9 values | 4 bits: 16 values | 2 trits: 9 values |
| Wraps after | 2ⁿ | 3ⁿ |

A ternary counter of 2 trits is the better fit for 9 values; for 8 values binary fits exactly. The cost per place is 2.9 times as many gate transistors, and the flip-flop cost (63 for DFFERZ) is the same for either.

> **Careful.** "The same flip-flop" is true only of this library: it has no binary one (lesson 10). The honest reading is: the flip-flop dominates the cost of a counter, and there the ternary design has no disadvantage.

> **Notes.** The numbers: a 2-trit counter has 2 × 63 = 126 transistors of flip-flops and 36 + 16 + 36 = 88 of gates (the last place needs no CONS). The comparison with a binary counter is an exercise.

## The enable and the reset

Two extra wires turn up everywhere:

- **Enable (load).** The flip-flop takes D only while enable is `+`. It is a MUX2 in front of D, with Q fed back.
- **Reset.** While reset is `+` the flip-flop goes to a fixed value (0 for DFFERZ), whatever else happens.

The Lab's counter says: "Hold RESET through one clock cycle to go back to 0." The reset takes effect at the clock edge, like everything else.

> **Notes.** The reset is **synchronous** here: it needs a clock edge, which is why the Lab asks for one cycle. An asynchronous reset works at once; that variant is not in the gate library.

## Summary

- A register is a row of flip-flops with a shared clock and a load wire.
- A shift register passes a trit on at every rise: delay and serial-to-parallel conversion.
- A counter is a row of SUM and CONS gates in front of the flip-flops.
- The flip-flops cost more than the gates in a small counter.
- Reset and enable are one more wire each.

> **Notes.** Hand out Lab 11. The next lesson puts the pieces together into a state machine.

## Exercises

1. A 3-trit register has LOAD = `-` and holds 5. What does it hold after the next clock, whatever D is?
2. How many transistors do the flip-flops of an 18-trit register have, if each is a DFFERZ?
3. A 4-trit shift register is empty. You feed `1, 1, 1, 1`. What does it hold after the fourth clock?
4. How many different values has a 5-trit counter, and how many bits would you need for the same?
5. (Harder) How would you make a 4-trit shift register that can also be loaded with 4 trits at once?
6. (Harder) A binary 4-bit counter uses an XOR2 and an AND2 for each place. Compute its gate transistors, and its total with the ternary DFFERZ as flip-flop (63 each).

## Answers

1. 5: the register ignores D when LOAD is `-`.
2. 18 × 63 = 1,134.
3. `1111` (the newest on the right); all four trits are `+`.
4. 3⁵ = 243 values; 8 bits (256 values) are needed, as 2⁷ = 128 is too few.
5. Put a MUX2 in front of every flip-flop. With `LOAD = +` it passes the parallel input; otherwise it passes the neighbour. That is 4 MUX2 (24 transistors) more.
6. 4 × 18 = 72 transistors of gates; 4 × 63 = 252 for flip-flops, so 324 in all. (The first place needs no XOR with a carry, so the real number is somewhat less.)
