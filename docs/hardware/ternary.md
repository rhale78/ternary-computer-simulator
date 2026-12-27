# Balanced ternary

This page explains the number system of the TERN-1 from the beginning. Every later page assumes it. Source of the numbers below: `src/TernarySim.Core/T3.cs`. Every example on this page was printed by a throwaway program that calls that file, not worked out by hand.

## Trits

A **bit** has two values. A **trit** has three. In **balanced ternary** the three values are −1, 0 and +1. The word "balanced" means the values sit evenly around zero, so negative numbers need no sign bit and no two's-complement trick.

| Value | Written in text | Written in the user interface | Voltage on the TERN-1 (see `transistors.md`) |
|---|---|---|---|
| −1 | `T` | `-` | −5 V |
| 0 | `0` | `0` | 0 V |
| +1 | `1` | `+` | +5 V |

The letter `T` is an upside-down 1. In code and in this documentation `T` is always −1.

A string of trits is a number. The trit at position *i*, counted from 0 at the right, has weight 3^*i*. The value is the sum of trit × weight.

| String | Weights | Value |
|---|---|---|
| `1TTT0` | 81, 27, 9, 3, 1 | 81 − 27 − 9 − 3 + 0 = **42** |
| `T1110` | 81, 27, 9, 3, 1 | −81 + 27 + 9 + 3 = **−42** |
| `111` | 9, 3, 1 | 13 |
| `TTT` | 9, 3, 1 | −13 |

Look at the second row. Negating a number means flipping every trit: `1` becomes `T`, `T` becomes `1`, `0` stays. `1TTT0` is 42, and `T111` followed by 0 is −42. No carry, no "add one". This is the main attraction of the system, and the TERN-1 negates in one gate level (the STI gate, see `gates.md`).

### Converting a decimal number

Divide by 3 and choose the remainder from {−1, 0, +1} instead of {0, 1, 2}. When the ordinary remainder is 2, use −1 and add 1 to the quotient.

| Step | Number | Remainder | Quotient |
|---|---|---|---|
| 1 | 42 | 0 | 14 |
| 2 | 14 | −1 (`T`) | 5 |
| 3 | 5 | −1 (`T`) | 2 |
| 4 | 2 | −1 (`T`) | 1 |
| 5 | 1 | +1 (`1`) | 0 |

Read the remainders from the last step to the first: `1TTT0`. The program prints the same string for 42 (`00001TTT0` with nine trits).

## Trytes and words

The TERN-1 groups trits in two sizes. Both are fixed; the hardware has no other widths.

| Name | Trits | Range | Distinct values | Where it appears |
|---|---|---|---|---|
| Trit | 1 | −1 .. +1 | 3 | one wire |
| **Tryte** | 9 | −9,841 .. +9,841 | 19,683 = 3^9 | one memory cell, one instruction slot |
| **Word** | 18 | −193,710,244 .. +193,710,244 | 387,420,489 = 3^18 | a register, an address, the ALU width |

The limits are (3^*n* − 1) / 2: for 9 trits (19,683 − 1) / 2 = 9,841, for 18 trits (387,420,489 − 1) / 2 = 193,710,244. The range is symmetric, so there is exactly one zero and as many negative numbers as positive ones. Compare this with two's complement, where the range has one more negative number than positive.

A word is stored as two trytes, **low tryte first**. `T3.Lo(w)` and `T3.Hi(w)` split a word and `T3.Join(lo, hi)` joins them. The program printed, for 100,000, `Lo = 1585`, `Hi = 5`, and `Join` gives 100,000 again: 5 × 19,683 + 1,585.

Both sizes wrap around. A tryte holds −9,841..9,841, so 9,842 becomes −9,841 (`T3.Wrap9`). The word 193,710,244 plus 1 is −193,710,244 with a carry of +1 (`T3.Add`), and −193,710,244 plus −1 is 193,710,244 with a carry of −1. The carry itself is a trit, so it can be negative.

### Table of examples

The first column is the value, the second the 18-trit string, the third the six base-27 digits (next section).

| Value | 18 trits | Base 27 |
|---|---|---|
| 0 | `000000000000000000` | `000000` |
| 1 | `000000000000000001` | `000001` |
| −1 | `00000000000000000T` | `00000Z` |
| 14 | `000000000000001TTT` | `00001M` |
| 42 | `00000000000001TTT0` | `00002N` |
| −42 | `0000000000000T1110` | `0000YC` |
| 9,841 | `000000000111111111` | `000DDD` |
| −9,841 | `000000000TTTTTTTTT` | `000MMM` |
| 19,683 | `000000001000000000` | `001000` |
| 193,710,244 | `111111111111111111` | `DDDDDD` |

## Base 27

Eighteen trits are hard to read. Three trits make one digit of base 27, because 3^3 = 27. The TERN-1 uses **balanced** base 27: 27 digits meaning −13 to +13. The digit characters are

```
 value: -13 -12 -11 -10  -9  -8  -7  -6  -5  -4  -3  -2  -1   0   1 ...  9  10  11  12  13
 digit:   M   N   P   Q   R   S   T   U   V   W   X   Y   Z   0   1 ...  9   A   B   C   D
```

(printed by `T3.ToBase27` for −13..13 as `MNPQRSTUVWXYZ0123456789ABCD`). The letter O is left out so it cannot be mistaken for zero. A tryte is three digits, a word six. The digit for three trits is their value: `1TT` is 9 − 3 − 1 = 5, digit `5`; `TTT` is −13, digit `M`.

Why base 27 and not base 9? Three trits per digit lines up with the tryte (9 trits = 3 digits). Hexadecimal does the same job for binary: four bits per digit.

## Literals

`T3.TryParse` and the assembler accept these forms. Results from the program:

| Text | Meaning | Value |
|---|---|---|
| `42`, `-42` | decimal | 42, −42 |
| `0t1T0` | trits | 6 |
| `0z01M` | base 27 | 14 (0·729 + 1·27 − 13) |
| `0x1F` | hexadecimal, for programmers used to it | 31 |

## Tritwise operations

Logic on whole words works trit by trit. The five two-input operations the hardware offers (`T3.Min`, `Max`, `Mask`, `Consensus`, `Sum`) are listed here with the full results; `gates.md` shows the circuit for each.

| a | b | MIN | MAX | MASK (a×b) | CONS | SUM (a+b mod 3) |
|---|---|---|---|---|---|---|
| −1 | −1 | −1 | −1 | +1 | −1 | +1 |
| −1 | 0 | −1 | 0 | 0 | 0 | −1 |
| −1 | +1 | −1 | +1 | −1 | 0 | 0 |
| 0 | −1 | −1 | 0 | 0 | 0 | −1 |
| 0 | 0 | 0 | 0 | 0 | 0 | 0 |
| 0 | +1 | 0 | +1 | 0 | 0 | +1 |
| +1 | −1 | −1 | +1 | −1 | 0 | 0 |
| +1 | 0 | 0 | +1 | 0 | 0 | +1 |
| +1 | +1 | +1 | +1 | +1 | +1 | −1 |

- **MIN** and **MAX** are the ternary AND and OR. On the values 0 and +1 only they give exactly the binary AND and OR.
- **MASK** is the product. Zero in either input blanks the output, so one operand can serve as a mask.
- **CONS** (consensus) gives the shared value when both inputs agree and 0 otherwise. It is the carry of a half adder.
- **SUM** is addition modulo 3, with the result taken from {−1, 0, +1}: 1 + 1 = 2, which is −1. It is the sum digit of a half adder.
- **NTI** and **PTI** are one-input operations that tell trits apart. NTI gives +1 only for −1 and −1 otherwise; PTI gives +1 only for 0 and +1. The TERN-1 uses them to build the other gates (see `transistors.md`).

## Shifts and rounding

Shifting a balanced number one place left multiplies it by 3. `Shl(5, 2)` is 45 (5 × 9). Shifting right divides by 3 and **rounds to the nearest integer**:

| Value | Shift right by 1 | Exact value / 3 |
|---|---|---|
| 4 | 1 | 1.33 |
| 5 | 2 | 1.67 |
| 13 | 4 | 4.33 |
| 14 | 5 | 4.67 |
| −5 | −2 | −1.67 |
| −14 | −5 | −4.67 |

The result is the number left over when the lowest trit is dropped. The dropped trit is −1, 0 or +1, so it is worth at most one third of a unit and never reaches a half. A tie can never happen, because 3 is odd. This is the property that gives balanced ternary its fame: **truncating a number already rounds it**. Binary needs a separate rounding step. (In C# code `T3.Shr` has to add a correction, (3^*n* − 1) / 2, before it floors, because the integer type stores the value, not the trits.)

The shift count is the low three trits of the count operand, which makes a count from −13 to +13; a negative count shifts the other way. `ShiftCount(14)` is −13 and `ShiftCount(27)` is 0. **Rotate** moves trits out of one end into the other: rotating 1 by −1 gives 3^17 = 129,140,163, the leftmost trit set.

## Comparison

Two numbers compare by their trit strings, most significant trit first, exactly as dictionary order: the first position where they differ decides, and −1 < 0 < +1. No unsigned/signed split exists. The hardware finds the sign of a difference with a "lead" tree (`gates.md`, LEAD). The ALU subtracts and the flag logic reads the sign of the result (`datapath.md`); the divider reads the sign of a sum without finishing the carry chain (`datapath.md`, SumSign).

## How much information is a trit?

A trit carries log₂ 3 = 1.585 bits.

| Size | Values | Bits needed in binary |
|---|---|---|
| 1 trit | 3 | 1.58 |
| tryte, 9 trits | 19,683 | 14.26 (14 bits give 16,384, 15 give 32,768) |
| word, 18 trits | 387,420,489 | 28.53 |

The textbook radix-economy argument says a digit of radix *r* costs about *r* units of hardware and a number of N values needs ln N / ln *r* digits. Cost = *r* / ln *r*. It is smallest at *r* = *e* ≈ 2.718, so base 3 (2.73) beats base 2 (2.89) by about 5 percent and base 4 (2.89) equals base 2. This is arithmetic, not a measurement of the TERN-1; it assumes cost grows linearly with the number of levels.

## Where three values help, and where they do not

| Helps | Why |
|---|---|
| Sign | The top non-zero trit is the sign. No sign bit. |
| Negation | Flip every trit. One gate level, no carry. |
| Rounding | Truncation is rounding (see above). |
| Subtraction | The adder takes a carry of −1, so the same adder subtracts: `A − B` is `A + (−B)` with the flip free. |
| Three-way compare | One value of a trit is "less", "equal" or "greater". The BR3 instruction branches on it (`instruction-set.md`). |
| Range | One word covers as many values as 28.5 bits. |

| Does not help | Why |
|---|---|
| Voltage margins | Three levels must fit in the same supply range as two, so each gap is half as wide (see `transistors.md`: ±5 V rails, thresholds at 2.5 V and 7.5 V). |
| Cost of a gate | A ternary inverter needs eight transistors for the standard version (STI) against two in binary CMOS (`transistors.md`, `gates.md`). |
| Tools and data | Every network, file format and library outside the machine is binary. |
| Storage | The simulator keeps a tryte in a 16-bit integer on the host; real hardware would need a ternary memory cell. |
| Bit tricks | Many binary algorithms (masks, population counts, parity) have no direct ternary form. |

## Where to go next

`transistors.md` shows how three voltage levels become trits in silicon. `gates.md` lists the gates that compute the operations above.
