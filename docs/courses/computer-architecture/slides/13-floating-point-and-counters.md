# Lesson 13: floating point and measuring with counters

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

Two questions that every architecture course ends up asking: how do you keep real numbers in a few trits, and how do you find out how long something took? This lesson answers both on the T18: the 18-trit float, the math chip that speeds it up, and two kinds of counter you can read from a program. Quiz 6 is this week.

> **Notes.** Reading: [Part 6, chapter 6](../../../book/6-deep/06-floating-point.md) (formats and error bounds), [pins-and-counters](../../../hardware/pins-and-counters.md). Lab: [Lab 13](../labs/13-floats-and-counters.md).

## Try it first

```text
tern run --type "FLOATS /T" --seconds 30
```

(It builds the system first and takes about half a minute of your time.) It times the four float operations in software and on the math chip. Which operation gains most?

> **Notes.** Output below. Division gains most: 375 against 97 cycles (3.9 times). The run takes about 37 seconds of real time on our machine because the system is built in memory first.

## The 18-trit float

One word: **4 trits of exponent e and 14 trits of mantissa M**: value = M × 3^(e − 13). Normalised: |M| ≥ 797,162.

| Quantity | Value |
|---|---|
| largest FLT_MAX | 1.8236494e19 |
| smallest FLT_MIN | 4.1126342e-20 |
| epsilon (gap above 1) | 6.27e-7 = 3⁻¹³ |
| information | 22.19 bits, 6.68 decimal digits |
| whole numbers exact up to | 2,391,484 |

**A third is exact, a half is not.** In base 3 one third is `0.1`, one half is `0.1111…` forever. The book measured: 0.1 prints as 0.100000021, 0.5 (as the float 0.499999895), 1/3 prints as 0.333333333.

> **Notes.** The numbers are from Part 6, chapter 6, which computed them with a program and checked them against `float.h`. In binary 0.5 is exact and 1/3 is not; here it is the other way round for those two. Ask: which is more common in programs? (Halves, powers of 2 and tenths are all common; this is a real disadvantage of base 3 for people who think in decimals and binary.)

## Rounding comes free

Cutting trits off a balanced numeral gives the **nearest** number: no extra rounding logic. In binary, round-to-nearest needs an adder step and a rule for ties. This is a true gain of the balanced system (chapter 2 of Part 6 proves it).

**Wobble:** the relative gap between neighbouring floats is not constant: from 1.25e-6 just above a power of 3 to 4.18e-7 just below the next, a ratio of nearly 3 (in binary it is 2).

> **Careful.** The T18 has **no floating-point instruction**. The C `float` is made by a software library of whole-number instructions. The math chip U25 below is a separate device on the bus.

> **Notes.** A ternary standard like IEEE 754 does not exist; this format is the course's machine's own. Do not suggest that other machines use it.

## The math chip U25

A device with ports 144 (command and status), 145 (A), 146 (B) and 147 (result). The program writes the operands, a command, waits, and reads the result.

| Command | Does | Cycles |
|---|---|---|
| 1 | add | 4 for the sum |
| −1 | subtract | |
| 3 | multiply | 16 |
| −3 | divide | 34 |
| 2 | compare | |
| 4 | whole number to float | |
| −4 | float to whole number, cut | |
| −2 | float to whole number, rounded | |

`math-chip.asm` computes 7 / 2: whole to float (twice), divide, then cut and rounded back. Result: **cut 3, rounded 3**. The rounded answer is 3, not 4, because the float for 3.5 is a little less than 3.5 (a half is not exact in base 3). With 8 / 3: cut 2, rounded 3.

> **Careful.** The cycle counts in the table are those of the chip's own operation; a program also pays for the port transactions (3 cycles each) and the wait loop. See the next slide.

> **Notes.** `math-chip.asm` is in the code folder: 57 instructions, 231 cycles for the five operations. The comment in the file says why the rounded result is 3.

## Software against the chip

`FLOATS /T` on TernDOS (cycles per operation, measured with a counter, call overhead included):

| | chip | software |
|---|---|---|
| a + b | 60 | 147 |
| a − b | 61 | 192 |
| a × b | 76 | 152 |
| a ÷ b | 97 | 375 |

And a sum of 1/1000² + 1/999² + … + 1/4 + 1 (the first thousand terms of the series for π²/6): software 935,084 cycles, chip 304,485: **3.1 times as fast**, with the same result in every trit (1.6439341).

Where does the chip's time go? A divide takes 34 cycles in the chip; the measured 97 cycles also contain the writes of the two operands, the command, the status polling and the read of the result.

> **Notes.** The measured numbers are from our run of the command at the top; the book's page quotes the same. A chip that needs 34 cycles but costs 97 to use is a lesson in the **cost of the interface**.

## Measuring time: the cycle counter

`MFS reg, CYC` reads the cycle counter. Read it before and after a piece of code, subtract:

```text
        MFS   D, CYC
loop:   MUL   A, B
        DJNZ  C, loop
        MFS   E, CYC
        SUB   E, D              ; E = cycles for 100 rounds
```

`cyc-timer.asm` gives **E = 2,204** for 100 rounds, 22 per round: 20 for the `MUL`, about 2 for the rest.

`MFS CYC` itself costs a few cycles and the pipeline is not empty at that moment, so a small piece of code is measured with an error of some cycles. Measure something that runs at least 100 cycles, or repeat it.

> **Notes.** Ask: what is measured when the code in the middle is shorter than the pipeline? The overlap with the instructions before and after.

## Measuring time: a counter chip

The chip U17 has three counters on ports 116 to 121: CHANNEL (117) chooses a counter, COUNT (118) shows what is left, RELOAD (119) is the period, MODE (121) runs it; mode trit 2 chooses what is counted (cycles, edges at the input pin, or the ends of the counter before).

`counter-timer.asm`: counter 0, RELOAD 30,000, MODE 1 (run, counting cycles), the same 100 `MUL`s, then `IN D, COUNT`. Elapsed = 30,000 − D = **2,215 cycles**.

Compare 2,204 by `MFS CYC`: **11 cycles apart**, which is the cost of the counter set-up lines and the port transactions around it.

Why have a counter chip when `CYC` exists? It counts **pulses at a pin** too (an external frequency or events), can run **in the background** and **raise an interrupt**.

> **Careful.** Reading a counter takes a port transaction of 3 cycles; the value is that of the moment of the read, which is not the moment of the instruction before. For long sections the error disappears; for short ones it dominates.

## Summary

- Float = 4 exponent trits + 14 mantissa trits; epsilon 6.27e-7; 6.7 digits. A third is exact, a half is not.
- Rounding by cutting trits is free in balanced ternary.
- The T18 has no float instruction; the software library is slow; the math chip is 2 to 3.9 times faster per operation and 3.1 times on a series.
- `MFS CYC` and the counter chip measure cycles; they agree within about 11 cycles on a 2,200-cycle test.
- The cost of using a device includes its interface.

> **Notes.** Hand out Lab 13. Quiz 6 follows.

## Exercises

1. What is the largest whole number a float holds exactly, and why?
2. Why is 0.5 not exact and 1/3 exact in this format, and what is it in IEEE binary?
3. By what factor is the chip faster for a division, from the table?
4. The chip divides in 34 cycles. Why does a division take 97 cycles in `FLOATS`?
5. (Harder) You time a piece of code of 8 cycles with `MFS CYC`. What would you say about the result?
6. (Harder) Use the data of the `FLOATS` table: how many chip additions per second at 5 MHz, and how many software ones?

## Answers

1. 2,391,484 (the largest mantissa, (3¹⁴ − 1) / 2); a larger whole number needs more than 14 trits.
2. A third is `0.1` in base 3, one half is 0.1111… (not finite). In IEEE binary a half is exact and a third is not.
3. 375 / 97 = 3.9.
4. The program must write two operands and a command to ports (3 cycles each), wait in a polling loop, and read the result; these add up to about 63 cycles.
5. It is unreliable: the pipeline overlaps the code with its neighbours, and `MFS CYC` has its own cost of a few cycles. Time a loop of the code instead.
6. Chip: 5,000,000 / 60 = about 83,000 per second. Software: 5,000,000 / 147 = about 34,000 per second.
