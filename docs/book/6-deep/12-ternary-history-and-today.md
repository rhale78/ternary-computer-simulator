# 12. Ternary computing, then and now

**Level:** College.
**You need:** Part 1 (balanced ternary), chapters 1 and 11 of this part (radix economy, noise margins).
**You will have:** a short, careful history; a list of places where three levels or three values are really used today; and a clear mark on every statement saying whether it was checked in this repository or only recalled.

## How to read this chapter

This book is built so that every number is checked against the repository or computed. History and the state of industry cannot be checked there. I have written down only things I am sure of, and **I mark each one**:

| Mark | Meaning |
|---|---|
| **checked** | computed here, or read in `docs/` and the source |
| a name with a link | said by this source; the original papers were not looked up |
| **recalled** | I am sure of it from the literature, but I did not look it up in this session and the repository cannot confirm it. A reader who needs it for anything important should look it up |

I have left out dates, names and numbers I was not sure of. If a line you expect is missing, that is why.

## Early history

| Item | Mark |
|---|---|
| **Balanced ternary as a way to weigh.** Bachet's problem: which set of weights lets a balance scale weigh every whole number of units, with weights on either pan? The answer 1, 3, 9, 27 … is the balanced ternary system (Part 1, chapter 1; chapter 2 of this part proves the optimality) | **checked** (the mathematics) |
| **Fowler, England, 1840.** Thomas Fowler built a mechanical calculating machine that worked in a balanced ternary notation | [Wikipedia, Ternary computer](https://en.wikipedia.org/wiki/Ternary_computer) |
| **Setun, Moscow, 1958.** The first computer in this family: built at Moscow State University by a team led by Nikolay Brusentsov, balanced ternary, made in a small series (tens of machines) | [Wikipedia, Setun](https://en.wikipedia.org/wiki/Setun) |
| **Knuth** calls balanced ternary "perhaps the prettiest number system of all" in volume 2 of *The Art of Computer Programming* (section 4.1) | as [Simple Talk](https://www.red-gate.com/simple-talk/opinion/opinion-pieces/power-three-wooden-computer/) quotes the third edition |

What the history says about the *TERN-1*: it is a modern design in the same number system, not a copy of Setun; the repository does not describe Setun's instruction set, and I make no claim about its likeness.

## Why the machines did not win

The reasons are the two trade-offs of this part, in numbers:

1. **Hardware.** A ternary gate costs more than a binary gate: in this design an inverter goes from 2 to 8 transistors (STI), a two-input AND/OR from 6 to 16 (MIN/MAX), an XOR from 12 to 36 (SUM) (chapter 1, **checked**).
2. **Noise.** Three levels in the same voltage window have half the margin (chapter 11, **checked** by computation of the model). Binary logic could be made faster and quieter in the same technology.

Meanwhile binary had a huge head start in manufacturing. That last point is a statement about the history of an industry, not something I computed.

## Where three values are used today

None of these is a ternary *computer*. They show the three-level idea earning its place when the **medium** has a particular noise or cost structure.

| Place | What is three-valued | Mark |
|---|---|---|
| Line codes: AMI and HDB3 in telephone trunk lines, MLT-3 in 100BASE-TX Ethernet, PAM-3 in 100BASE-T1 (automotive Ethernet) | The signal on the wire has three levels (+, 0, −), usually to keep the signal free of a direct-current part and to use the cable's bandwidth well | **recalled** |
| TCAM (ternary content-addressable memory) in network routers | Each cell stores 0, 1 or X ("don't care"), so one lookup matches a whole address range. It is a three-state memory, not three-valued arithmetic | **recalled** |
| Multi-level flash memory | A cell stores one of 4, 8 or 16 charge levels (2, 3, 4 bits per cell). This is the radix trade-off of chapters 1 and 11, paid in margin and in write/read time | **recalled** |
| Neural networks with ternary weights, for instance the 1.58-bit language models published by Microsoft Research in 2024 | Each weight is −1, 0 or +1, so a multiplication becomes "add, skip or subtract". log₂ 3 = 1.585 is where "1.58" comes from | **recalled** (the arithmetic is **checked**) |

The last row deserves a closer look because it is the place where the TERN-1's own gate shows up: the product of two trits is the gate MUL of this machine (`docs/hardware/gates.md`), and a dot product of ternary weights with data needs no multiplier, only a sign-controlled adder. The ALU of the TERN-1 does exactly this when you give it a factor in {−1, 0, +1} (`datapath.md`: FACTOR into the adder is "pass, flip every trit, or switch off").

## What the simulator can and cannot tell you

| It can | It cannot |
|---|---|
| Count gates, transistors and gate delays of a ternary design (`docs/hardware/`) | Say what a real chip with real noise would do (the model has none, `transistors.md`) |
| Show that the instruction set and the pipeline are sound and fast enough on paper | Say anything about manufacturing yield or cost |
| Let you experiment with ideas such as a median gate or a carry-free adder (chapters 4 and 5) | Replace a measurement on silicon |

## Exercises

1. (College) The TERN-1 word has 18 trits. How many bits would a binary machine need to hold the same range (−193,710,244 to +193,710,244)? How many bits of information does a word hold?
2. (College) A neural-network weight takes one of the values −1, 0, +1. How many weights fit in one TERN-1 word if each is stored as a trit? Compare with the 1-bit-per-weight case in a 28-bit word.
3. (College) A bit has 1 bit of information. What is the information of one trit in bits, and how many trits give at least as much information as 32 bits?
4. (Advanced) An old trick packs 5 trits into one byte (3⁵ = 243 ≤ 256). How many bits per trit is that? How close is it to the limit log₂ 3?
5. (Advanced) Why can AMI, a three-level line code in which the 1s alternate in sign, not carry arbitrary trits? How much data does it carry per symbol?
6. (Research-flavoured) The inverter costs 8 transistors in this design against 2 in binary CMOS. Which numbers from chapters 1 and 11 would you need to decide whether a ternary chip could be competitive, and which of them can the simulator not give you?

## Answers

1. The range has 2 × 193,710,244 + 1 = 387,420,489 = 3¹⁸ values. A signed binary number needs 29 bits (2²⁸ = 268,435,456 is too small, 2²⁹ = 536,870,912 is enough). A word holds 18 × log₂ 3 = 28.53 bits.
2. 18 weights (one per trit), against 28 for the binary 1-bit case: fewer, but each has three values.
3. log₂ 3 = 1.585 bits. 32 / 1.585 = 20.19, so 21 trits (3²⁰ = 3,486,784,401 is less than 2³² = 4,294,967,296; 3²¹ = 10,460,353,203 is more).
4. 8 bits / 5 trits = 1.6 bits per trit against the limit 1.585: 0.9 % above the information content, because 243 of 256 byte values are used (95 %).
5. The rule "the 1s alternate in sign" ties each symbol to what came before. A stream of arbitrary trits could have +, +, + in a row, and the running sum would leave its narrow range, which the code exists to prevent. So AMI sends **bits**: a 1 as + or − alternately and a 0 as 0. That is 1 bit per symbol, not 1.585, in exchange for a signal with no direct-current part. HDB3 adds substitutions to avoid long runs of 0.
6. From chapter 1: the transistor ratios and the radix-economy figure (the hardware cost); from chapter 11: the noise model and what σ the circuit can reach. The simulator gives the first kind exactly; for the second it gives nothing (no noise), nor for power, area, yield or cost per wafer.
