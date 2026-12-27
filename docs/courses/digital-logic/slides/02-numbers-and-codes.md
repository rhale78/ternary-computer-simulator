# Lesson 2: numbers in two systems

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

Eight bits count to 255, or from −128 to 127 if you want negative numbers. Five trits count from −121 to 121. This lesson puts the two side by side: how to write a number, how to negate it, how to compare it, and what each system costs.

> **Notes.** Reading: [Part 1, chapter 1](../../../book/1-counting/01-the-balance-scale.md) for the idea (weights on a scale) and [balanced ternary](../../../hardware/ternary.md) for the exact rules. Lab: [Lab 2](../labs/02-numbers-on-the-machine.md). Quiz 1 is in this week.

## Try it first

Start the simulator. In the **Screen**, at the prompt `C:\>`, type:

```text
calc 25
calc -25
```

The machine prints, among other lines:

```text
C:\>calc 25
  decimal  25
  trits    000000000 0000010T1     0t10T1
  base 27  00001Y                  0z1Y
C:\>calc -25
  decimal  -25
  trits    000000000 00000T01T     0tT01T
  base 27  0000Z2                  0zZ2
```

Look at the two trit rows. What happened to every `1`, and every `T`?

> **Notes.** Printed by `tern run --type "calc 25" --type "calc -25" --seconds 5`; the first start builds the system and takes some seconds. Answer: every 1 became T and every T became 1. Negation is a flip of every trit. Do not explain more yet; come back to it on the slide "Negation".

## The same number, two ways

| Number | Binary (8 bits, two's complement) | Balanced ternary (`T` is −1) |
|---|---|---|
| 5 | `00000101` | `1TT` = 9 − 3 − 1 |
| −5 | `11111011` | `T11` = −9 + 3 + 1 |
| 25 | `00011001` | `10T1` = 27 − 3 + 1 |
| −37 | `11011011` | `TT0T` |
| 100 | `01100100` | `11T01` |

The weights are powers of 2 (1, 2, 4, 8, …) in binary and powers of 3 (1, 3, 9, 27, …) in ternary. In balanced ternary a digit may also be **minus**: that is what lets the number carry its own sign.

> **Notes.** The ternary strings were made with `tools/book-models/bt.mjs` (node tools/book-models/bt.mjs table prints a table); the binary ones are standard. Have them check one row by adding the weights.

![The three levels of a wire, and where a receiver puts its thresholds](levels.svg)

*Figure 1: Three levels on a wire and the two thresholds between them. The distance from a level to the nearest threshold is the noise margin.*

## Range and size

| Digits | Binary two's complement | Balanced ternary |
|---|---|---|
| 3 | −4 to 3 | −13 to 13 |
| 5 | −16 to 15 | −121 to 121 |
| 8 | −128 to 127 | −3,280 to 3,280 |
| 9 | −256 to 255 | −9,841 to 9,841 |
| 18 | −131,072 to 131,071 | −193,710,244 to 193,710,244 |

Balanced ternary is **symmetric**: n trits reach ±(3ⁿ − 1)/2. Two's complement is not: there is one more negative number than positive, and its negation overflows (−128 has no +128 in 8 bits).

> **Notes.** The 18-trit row is the word size of the TERN-1. Ask the room: what does that equal in bits? log₂(3¹⁸) = 28.5 bits, so about 29 bits, not 18. A trit holds 1.585 bits.

## Negation

- **Binary:** flip every bit, then **add one**. (An adder and a carry chain.)
- **Balanced ternary:** flip every trit. **That is all.** No carry. (One STI gate for each trit.)

Subtraction is then addition of a negated number, with no extra circuit. (Lesson 9 builds it.)

> **Notes.** Show it on the board: 5 = `1TT`, flip: `T11` = −5. Then −128 in 8 bits: invert 01111111, add one: 10000000 again, so −(−128) = −128. This is not a trick question; it is the asymmetry of two's complement.

## Sign and size, rounding

| Question | Binary | Balanced ternary |
|---|---|---|
| Is it negative? | look at the top bit | look at the **top non-zero trit** |
| Is it zero? | all bits 0 | all trits 0 |
| Cut a number to fewer digits | drops the low bits: **rounds down** (always toward minus) | drops the low trits: **rounds to the nearest** |

Balanced ternary rounds to nearest by simply cutting, and there is never a tie: the weights are odd.

> **Careful.** "Top non-zero trit" costs more than "the top bit": finding it needs a chain of LEAD gates (a tree of depth about log n). The binary sign bit needs nothing.

> **Notes.** Proof of the rounding rule: [Part 6, chapter 2](../../../book/6-deep/02-balanced-ternary-proofs.md). Example: 100 = `11T01`; cut the lowest trit: `11T0` = 33 and 100/3 = 33.3. Good. Do not claim it for every purpose: cutting one trit changes the scale by 3.

## Converting by hand

**Decimal to balanced ternary:** divide by 3, and when the remainder is 2 write `T` and add 1 to the quotient.

| Step | Number | Remainder | Quotient |
|---|---|---|---|
| 1 | 42 | 0 | 14 |
| 2 | 14 | −1 (`T`) | 5 |
| 3 | 5 | −1 (`T`) | 2 |
| 4 | 2 | −1 (`T`) | 1 |
| 5 | 1 | +1 (`1`) | 0 |

Read upward: `1TTT0` = 81 − 27 − 9 − 3 = 42.

**Binary to ternary** has no shortcut. Ternary and binary are not related by a power: 2 and 3 are coprime. This is the price of mixing them (a converter needs division by 3).

> **Notes.** Do the second example live with them: 58 = `1T011` (81 − 27 + 0 + 3 + 1).

## Where the ternary side is worse

| Point | Binary | Ternary |
|---|---|---|
| Circuit for one digit | cheap, wide margin | dearer, half the margin (lesson 1) |
| Short form for people | hex: 4 bits in one character | base 27: 3 trits in one character, but nobody is used to it |
| Software and tools | everywhere | exist only here |
| Speed of sign detection | the top bit | a tree of LEAD gates |

Where it is **better**: negation is free, rounding is cutting, the range is symmetric, and a trit holds 1.585 bits.

> **Notes.** This is the slide to leave on the screen during the discussion. Ask for a vote: which would you rather build a calculator on? There is no right answer; the right habit is to name the cost.

## Summary

- A number is a sum of digits times weights: powers of 2, or powers of 3.
- Balanced ternary needs no sign bit and no two's complement: negate by flipping.
- n trits reach ±(3ⁿ − 1)/2. 18 trits reach ±193,710,244, as many values as 28.5 bits.
- Cutting trits rounds to the nearest number. Cutting bits rounds down.
- Sign needs the top non-zero trit, which costs a gate tree.

> **Notes.** Hand out Lab 2. Quiz 1 follows after the break (15 minutes, closed book).

## Exercises

1. Write 37 and −37 in balanced ternary with 5 trits.
2. Write −100 as 8-bit two's complement and as balanced ternary.
3. What is `1T01T` in decimal? What is `T10T1`?
4. How many trits are needed to count to 1,000,000 in both directions (−1,000,000 to 1,000,000)? How many bits in two's complement?
5. (Harder) Show that flipping every trit of a balanced ternary number gives the negative of the number.
6. (Harder) In 8-bit two's complement, what is −(−128)? Why is there nothing like it in balanced ternary?

## Answers

1. 37 = 27 + 9 + 1, so with the weights 27, 9, 3, 1 it is `1101`, and with 5 trits `01101`. Flip every trit: −37 is `0TT0T`.
2. −100 in 8 bits: 100 = `01100100`, invert `10011011`, add one: `10011100`. In balanced ternary 100 = `11T01`, so −100 = `TT10T`.
3. `1T01T` = 81 − 27 + 0 + 3 − 1 = 56. `T10T1` = −81 + 27 + 0 − 3 + 1 = −56, the first one with every trit flipped. The machine agrees: `calc 0t1T01T` prints `decimal  56`.
4. 3¹³ = 1,594,323 and (3¹³ − 1)/2 = 797,161 is not enough; 3¹⁴ = 4,782,969 and (3¹⁴ − 1)/2 = 2,391,484 is enough: 14 trits. In bits: 2²⁰ = 1,048,576 so −2²⁰ … 2²⁰ − 1 needs 21 bits.
5. A number is Σ dᵢ·3ⁱ. Flipping every digit gives Σ (−dᵢ)·3ⁱ = −Σ dᵢ·3ⁱ. This works because −1 is also a digit.
6. Invert `10000000` to `01111111`, add one: `10000000`. The result is −128 again. Balanced ternary has as many positive as negative numbers (3ⁿ values, symmetric around 0), so every number has a negative.
