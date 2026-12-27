# 6. Floating point: the two formats and their error bounds

**Level:** College, Advanced for the proofs.
**You need:** chapter 2 of this part (rounding by cutting trits); Part 1, chapter 3 (rounding in the by-hand arithmetic).
**You will have:** the exact layout of the two real-number formats of the TERN-1 software (the C `float` and the BASIC real), how many numbers each holds, a proof of their rounding error bound, and numbers measured on the machine.

## The simple idea

A computer cannot keep every real number. It keeps a **mantissa** (the digits) and an **exponent** (where the point goes), like 6.02 × 10²³. The TERN-1 has no floating-point instruction; both formats are made by software out of whole-number instructions. Because the base is 3:

- a **third** is exact (`0.1` in base 3), a **half** is not (it is `0.1111…`, forever), and a **tenth** is not exact in either base;
- **rounding is free**: cutting trits off a balanced numeral already gives the nearest value (chapter 2, Theorem 4).

## Format 1: the C `float` (one word)

Source: [docs/toolchain/tern-c.md](../../toolchain/tern-c.md) (section "Floating point"), `os/lib/float.h`.

One word of 18 trits: **4 trits of exponent e** (−40 to 40) and **14 trits of mantissa**. With M the whole number held by the 14 mantissa trits,

  value = M × 3^(e − 13).

(The documentation writes the mantissa as the fraction m = M / 3¹³ and the value as m × 3^e; it is the same number.) The format is **normalised**: |M| ≥ (3¹³ + 1) / 2 = 797,162. The largest mantissa that fits in 14 trits is (3¹⁴ − 1) / 2 = 2,391,484. So |m| lies between 0.5 and 1.5, and the mantissa words in the range are 2 × (2,391,484 − 797,162 + 1) = 3,188,646 = 2 · 3¹³.

All of the following were computed by a program and agree with `float.h`:

| Quantity | Value | Reason |
|---|---|---|
| FLT_MAX | 1.8236494e19 | 2,391,484 × 3²⁷ |
| FLT_MIN | 4.1126342e-20 | 797,162 × 3⁻⁵³ |
| FLT_EPSILON | 6.2722547e-7 | 3⁻¹³: the gap above 1 (1 = 3¹³ × 3^(0−13)) |
| Different non-zero floats | 258,280,326 | 81 exponents × 3,188,646 mantissas |
| All words | 387,420,489 | 3¹⁸ = 81 × 3¹⁴ |
| Share of words that are normal | 2/3 exactly | 2 · 3¹³ of 3¹⁴ mantissa words |
| Information | 22.19 bits, 6.68 decimal digits | 14 trits × log₂ 3 and log₁₀ 3 |

One third of the mantissa words (those with |M| below 797,162) are not normal: the library does not produce them. A binary format loses half of its mantissa words to the same rule (the leading bit is 1), and IEEE gets the bit back by not storing it. Here the leading trit is not 0 but can be + or −, so the saving is smaller. That is **a real cost of the format**, not a feature.

**The gaps are uneven.** Between two floats the gap is 3^(e−13). Seen relatively it is 1/M, from 1/797,162 = 1.25e-6 (just above a power of 3) down to 1/2,391,484 = 4.18e-7 (just below the next). The ratio is nearly 3; in binary it is 2. This is called **wobble**.

| x | e | gap between floats near x |
|---|---|---|
| 1 | 0 | 6.27e-7 |
| 1,000 | 6 | 4.57e-4 |
| 1,000,000 | 13 | 1 |
| 10,000,000 | 15 | 9 |
| 1,000,000,000 | 19 | 729 |

So whole numbers are exact only up to 2,391,484 (`tern-c.md` says the same: "an `int` of more than 14 trits (above 2,391,484) is rounded").

### Measured on the machine

A program (`float a = 0.1; … printf("%.9f", …)`), compiled with `tern cc` and run with `tern run`, printed:

```
0.100000021
0.499999895
0.333333333
9999999.0
6.27225474e-07 1.82364944e+19
```

The inputs were `0.1`, `0.5`, `1.0 / 3`, `10000000.0`, then `FLT_EPSILON` and `FLT_MAX`.

| Input | Stored | What it shows |
|---|---|---|
| 0.1 | 0.100000021 | not exact; relative error 2.09e-7, inside the bound below |
| 0.5 | 0.499999895 | 2,391,484 × 3⁻¹⁴: all 14 mantissa trits are +, exponent −1 |
| 1/3 | 0.333333333 | **exact**: M = 3¹³, e = −1 |
| 10⁷ | 9999999 | the gap near 10⁷ is 9, and 10⁷ is not a multiple of 9 |

(The values 0.1 and 0.5 are what the book's own model of the format gives too: M = 1,434,891, e = −2 for 0.1.)

## The error bound

**Theorem.** Let x be a real number whose magnitude lies between FLT_MIN and FLT_MAX. The float fl(x) nearest to x satisfies

  |fl(x) − x| ≤ 3⁻¹³ · |x|

(that is, relative error at most ε = FLT_EPSILON = 6.27e-7).

**Proof.** Choose e so that M_real = x / 3^(e−13) lies in [3¹³/2, 3¹⁴/2) = [797,161.5, 2,391,484.5). Such an e exists, since multiplying x by 3 moves M_real by a factor 3 and the interval is exactly one factor 3 wide. The nearest integer M to M_real lies in [797,162, 2,391,484], so it is a legal normal mantissa. The error in M is at most 1/2, and |M_real| ≥ 3¹³/2. So the relative error is at most (1/2) / (3¹³/2) = 3⁻¹³. ∎

**Tightness.** The bound is nearly reached: a program rounded 2,000,000 random numbers and saw a worst relative error of 6.2685e-7 against the bound 6.2723e-7.

**Compare.** IEEE single precision has unit roundoff 2⁻²⁴ = 5.96e-8. The ternary float is **10.5 times coarser** in the worst case. Its mantissa holds 22.2 bits of information against 24 for IEEE single (23 stored plus the hidden one), a third of its mantissa words are not normal, and the worst case of rounding sits at the low end of each factor-3 range (the wobble). In practice the machine's `printf` shows 6 or 7 digits.

**Whole-number conversion.** An `int` above 2,391,484 is rounded when it becomes a `float`; below that it is exact.

**Cancellation.** Subtracting two close numbers keeps the *absolute* errors and so loses relative accuracy. Exercise 4 shows a case of 80 per cent.

## Format 2: the BASIC real (two words and a tryte)

Source: [docs/os/basic.md](../../os/basic.md), section "Numbers: the balanced ternary floating point format".

36 trits: **27 trits of mantissa** (a word of 18 and a tryte of 9) and **9 trits of exponent**. If M is the whole number held by the mantissa trits,

  value = M / 3²⁶ × 3^exp.

The first trit is before the point and is worth 1. Normal means: the first trit is not 0. So M lies between (3²⁶ + 1)/2 and (3²⁷ − 1)/2, and M / 3²⁶ between 0.5000000000002 and 1.4999999999998 (computed; the manual says "between 0.5 and 1.5").

| Quantity | Value |
|---|---|
| Mantissa information | 42.8 bits, 12.9 decimal digits |
| Exponent range | −9,841 … 9,841 (a signed tryte) |
| Largest magnitude | about 3^9841 = 10^4695.35 |
| Relative error bound u | 1 / (3²⁶ + 1) = 3.93e-13 |

The manual calls 3.93e-13 "the unit"; the exact value of 3⁻²⁶ is 3.9341e-13.

The same proof gives the bound: the interval of the real mantissa is [3²⁶/2, 3²⁷/2), the error in M is at most 1/2, so the relative error is at most 3⁻²⁶ (1 / (3²⁶ + 1) when the number is already a stored value).

The manual says that `PRINT` shows 10 digits so that `0.1 + 0.2` prints as `0.3`. That is a remedy for a real effect: the stored sum differs from the stored `0.3` by about one unit in the 13th digit, and showing 10 digits hides it.

## What the table of the two formats says

| | C `float` | BASIC real |
|---|---|---|
| Size | 1 word (18 trits) | 36 trits |
| Mantissa trits | 14 | 27 |
| Exponent | 4 trits, ±40 | 9 trits, ±9,841 |
| Worst relative error | 6.27e-7 | 3.93e-13 |
| Decimal digits that mean something | 6 to 7 | 12 to 13 |
| Largest number | 1.8e19 | about 10^4695 |

## Exercises

1. (College) Write 1/3, 1/9 and 3 as floats: give M and e for each. Which of them is exact?
2. (College) Why is 0.5 not exact, and what is the stored value? (Use M = 2,391,484 and e = −1.)
3. (Advanced) How many different floats are there between 1 and 3 (including 1, excluding 3)? Use the gap near 1.
4. (Advanced) The float nearest to 10⁷ is 9,999,999 (gap 9). Compute x + 5 with x = 9,999,999: what float is it, and what is (x + 5) − x? What is the relative error of that difference?
5. (Advanced) Prove that the gaps never exceed 3^(e−13) and are relatively at most 1/797,162 of the number.
6. (Research-flavoured) Suppose you wanted a float word without the wasted third of the mantissa words. Describe one way (hint: balanced numerals; a "hidden" leading trit cannot be 0, so it is ±1; so a stored sign could be merged with it) and say what it would cost in the hardware.

## Answers

1. 1/3 = 3¹³ × 3^(−1−13): M = 1,594,323 = 3¹³, e = −1, exact. 1/9: M = 3¹³, e = −2, exact. 3: M = 3¹³, e = 1, exact. All three are exact.
2. 0.5 is 0.1111… in base 3 and so would need infinitely many trits. With 14 trits the nearest candidates are M = 2,391,484 at e = −1, value 2,391,484 / 3¹⁴ = 0.4999998955, and M = 797,162 at e = 0, value 0.5000003136; the first is nearer. This matches the machine's output 0.499999895.
3. With e = 0 the mantissas M = 3¹³ = 1,594,323 up to 2,391,484 give the values from 1 up to 2,391,484 / 3¹³ = 1.4999994 (gap 3⁻¹³): that is 2,391,484 − 1,594,323 + 1 = 797,162 floats. With e = 1 the mantissas 797,162 up to 1,594,322 give the values from 1.5000009 up to just below 3 (gap 3⁻¹²): 797,161 floats. Total 1,594,323 = 3¹³. So there are exactly 3¹³ floats in [1, 3).
4. x + 5 = 10,000,004. The grid near it is the multiples of 9: 9,999,999 and 10,000,008. The distances are 5 and 4, so x + 5 rounds to 10,000,008. Then (x + 5) − x = 9 where the true value is 5: the error is 4, which is 80 per cent of 5.
5. The gap at exponent e between consecutive mantissas M and M + 1 is 3^(e−13). A float with mantissa M is M × 3^(e−13) ≥ 797,162 × 3^(e−13) in magnitude, so the gap relative to the number is at most 1/797,162.
6. One way: store a sign trit and 13 trits of magnitude with an implied leading digit 1 (sign-magnitude). All mantissa words are then used. The price: negation is no longer "flip every trit" but a change of the sign trit, and adding two floats needs a magnitude comparison and a sign-dependent add or subtract. Balanced numerals avoid exactly that, so the wasted third buys simplicity.
