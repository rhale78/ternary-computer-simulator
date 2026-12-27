# 4. Adders, memory and the three-phase clock

**Level:** School (12 to 17) to College.
**You need:** chapters 1 to 3 of this part and Part 1, chapter 3 (adding by hand).
**You will have:** a full adder you can follow trit by trit, a picture of how one trit is *remembered*, and the reason the clock goes −, 0, +, 0.

## Adding, as a circuit

You add on paper from the right: two trits and a carry, write a digit, carry a carry. A **full adder** does exactly one such step. It has three inputs (A, B and the carry in, CIN) and two outputs (S, the digit, and COUT, the carry).

The TERN-1 full adder is made of five gates:

![Full adder at gate level (generated from the netlist)](schematics/gate-full-adder.svg)

| Gate | Inputs | Output |
|---|---|---|
| `half_sum` (SUM) | A, B | the digit of A + B |
| `half_carry` (CONS) | A, B | the carry of A + B |
| `sum` (SUM) | `half_sum`, CIN | S |
| `second_carry` (CONS) | `half_sum`, CIN | the carry of adding CIN |
| `carry` (ANY) | the two carries | COUT |

Why does it work? The sum of two trits and a carry lies between −3 and +3. Two trits (−4 to +4) hold that. A carry appears only when both inputs agree and are not 0: 1 + 1 = 2 = 3 + (−1), or −1 + −1 = −2 = −3 + 1. That is what CONS computes. The two carries can never be +1 together or −1 together, so ANY (the sign of their sum) joins them without losing anything.

### A worked example: 5 + 7

In trits 5 = `1TT` (9 − 3 − 1) and 7 = `1T1` (9 − 3 + 1). From the lowest trit:

| Trit | A | B | Carry in | Digit | Carry out |
|---|---|---|---|---|---|
| 0 | T | 1 | 0 | 0 | 0 |
| 1 | T | T | 0 | 1 | T (−1) |
| 2 | 1 | 1 | T | 1 | 0 |

The answer is `110` = 9 + 3 = 12. Note the **negative carry** in row 1: the second trit is −1 + −1 = −2, which is 1 − 3, so the digit is `1` and the carry is `T`. A negative carry costs nothing extra in balanced ternary, and that is why the same adder also subtracts.

### Many trits: ripple and carry-select

Chain full adders so each passes its carry to the next, and you have a **ripple adder**.

![Ripple adder of three trits](schematics/gate-ripple-adder-3.svg)

The carry has to walk through every stage in the worst case. For 18 trits the model measures 82.08 ns, with a depth of 37 gates ([datapath.md](../../hardware/datapath.md)). A **carry-select** adder computes each block of trits three times, once for each possible carry in (−1, 0, +1), and a three-way selector (MUX3) picks the right answer when the carry arrives. Measured for 18 trits:

| | Ripple | Carry-select |
|---|---|---|
| gates | 90 | 258 |
| transistors | 2,304 | 6,432 |
| gate depth | 37 | 14 |
| longest path | 82.08 ns | 45.41 ns |

Three times as many gates for 1.8 times the speed. It is the oldest trade in computer building: area against time. The board `TERN1` uses the ripple adders and `TERN1Fast` the carry-select adders; the server starts with the fast one.

> **Binary comparison.** Binary carry-select works too, but a block has only two possible carries (0 or 1), so it needs two copies, not three. The ternary price per block is higher, the number of blocks is smaller.

## Subtraction needs no new circuit

The adder takes a *factor* for B: +1 keeps B, −1 flips every trit of B (that is −B, free in balanced ternary), 0 switches B off. So A − B is A + (−B), on the same adder. Binary needs "flip all bits and add 1".

> **And in binary?** Binary has the same circuit with a different trick: flip every bit of B and add 1 (two's complement), and the 1 is fed in as the carry in, so the adder is shared too. The difference is not in the circuit but in the number: a two's complement number has one more negative than positive value (−128 to 127 in a byte), and its negation of the lowest number gives the same number again. A balanced ternary number is symmetric around 0, and `NEG` of any number is the exact opposite. The price of ternary is the size of the circuit. This full adder has 128 transistors (chapter 2, exercise 6). The usual textbook CMOS full adder of binary has 28, so even with the 1.58 bits that a trit carries, a ternary adder here costs about three times the transistors for each bit of information. The two circuits are not built with the same care, and this is one comparison, not a law, but it is the honest direction: in this design ternary is bigger.

## How a trit is remembered

Everything so far forgets as soon as the inputs change. A computer needs to **keep** a trit. The trick: a loop. Two inverters (two STI gates) pointing at each other keep whatever trit they were given:

```
     +----[ STI ]----[ STI ]----+
     |                          |
     +--------------------------+
```

The first STI turns the trit upside down, the second turns it back, and the loop gives the same trit forever. To put a new trit in, you cut the loop for a moment and let the new value in. The cutting is done by a **transmission gate**, a switch that passes any of the three levels.

A **latch** is such a loop with a door:

* door open: the output follows the input;
* door closed: the loop keeps the last trit.

A **flip-flop** (the part that stores one trit in a register) is two latches in a row, called **master** and **slave**. They are never open at the same time.

![One DFF, 48 transistors](schematics/transistors/DFF.svg)

48 transistors (24 P, 24 N, 18 with the high threshold). The variants add an *enable* (load only when told to), a *reset* (go to −, 0 or + when the reset wire is +), or both (63 transistors for the usual register trit).

## Why the clock has four phases

A binary flip-flop needs two clock signals that never overlap, or a special circuit to avoid a "race" when both latches are open a moment. The TERN-1 gets this free. Its clock is itself a ternary signal that goes

```
 -   0   +   0   -   0   +   0   ...
```

| Phase | Master latch | Slave latch |
|---|---|---|
| − | **open** (takes D) | closed |
| 0 | closed | closed |
| + | closed | **open** (copies the master, drives Q) |
| 0 | closed | closed |

The two "0" phases are the **gap** in which both doors are closed. Nothing can run through two flip-flops in one edge, however skewed the clock.

![The clock and a flip-flop](schematics/wave-clock.svg)

The state changes **on the way into +**. Look at the picture: Q changes only at the + phase and holds the value D had during the − phase before it. The crystal gives a sine wave; a ternary buffer with two thresholds cuts it into −, 0, +, 0 (U2, chapter 10). A third of the time the wave is above the upper threshold, a third below the lower, and a sixth on each passage in between: those passages are the gap.

> **Exactly (College).** The simulation settles each phase in zero time. The *timing analysis* of `timing.md` adds delays: the hold problem (a flip-flop must stop listening before the one in front of it speaks) is protected by the gap of one sixth of a cycle, 33 ns at 5 MHz, twice the measured clock skew of 16.2 ns.

## Registers

A **register** is a row of flip-flops that share a load wire. The register of the T18 holds a word of 18 trits. Here is the real one, generated from the netlist:

![An 18-trit register at gate level](schematics/gate-word-register.svg)

Read it from the left: `WE1` and `WE2` are two write enables, `WD1` and `WD2` two data inputs. A selector (MUX2 ×18) chooses port 1's data whenever port 1 writes, which is how port 1 wins if both write at once. An OR of the two enables is the load line. Eighteen `DFFERZ` flip-flops hold the word, resetting to 0. A BUF in front of RST gives the reset wire the strength to drive eighteen flip-flops.

The register file of the processor is nine of these, each with two write ports and read ports built from MUX3 selectors (chapter 5).

## Exercises

1. Add 13 and 14 in balanced ternary by hand, trit by trit, and check with 27.
2. Why can the two carries of a full adder never both be `1`? Try the case A = B = CIN = 1.
3. A 9-trit ripple adder has 45 gates and a depth of 19 (the numbers in [datapath.md](../../hardware/datapath.md)). Using "2 gates per stage plus 1", check the depth for 3, 9 and 18 trits.
4. (College) Carry-select blocks are 3, 4, 5, 6 trits long for 18 trits. Why does each block get one trit more than the one before? (Hint: the carry arrives later at every block.)
5. (College) In which phase of the clock can the data input of a flip-flop change without harm? In which phase must it be steady?
6. (College) The master latch is open at −, the slave at +. What happens to a trit that arrives at D *during* the + phase?

## Answers

1. 13 = `111` (9 + 3 + 1) and 14 = `1TTT` (27 − 9 − 3 − 1). Write 13 as `0111` and add from the right: 1 + T = 0, 1 + T = 0, 1 + T = 0, 0 + 1 = 1. The result is `1000` = 27. The carries cancel at every stage because each pair of trits is 1 + (−1).
2. With A = B = CIN = 1: `half_sum` is SUM(1,1) = T and `half_carry` is CONS(1,1) = 1. `sum` is SUM(T,1) = 0, `second_carry` is CONS(T,1) = 0 (they disagree). So the carries are 1 and 0, and COUT = 1. Total: 1 + 1 + 1 = 3 = 3 × 1 + 0 ✓. In general `second_carry` can only be non-zero if `half_sum` and CIN agree, which makes `half_carry` zero or of opposite sign.
3. 2 × 3 + 1 = 7 ✓, 2 × 9 + 1 = 19 ✓, 2 × 18 + 1 = 37 ✓.
4. The first block is a plain ripple adder, so its carry arrives after 2 × 3 gate delays. The next block does its three additions while it waits and needs only one MUX3 delay after the carry arrives, so it can be longer as long as its own three additions are done by then. Each later block can therefore be one trit longer.
5. D may change in the 0, + and 0 phases. It must be steady by the end of the − phase, in which the master latch is open: the timing model of `timing.md` calls the time it needs before the clock leaves − the setup time.
6. Nothing: the master is closed in + and in the 0 phases. The new trit is picked up in the next − phase.
