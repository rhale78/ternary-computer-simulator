# Unit 2: Balanced arithmetic, and why it works

**Level:** School (14 to 18).
**Time:** about 60 minutes, then 25 minutes for the worksheet.
**You need:** Stage 2 (adding with a carry), pencil, `CALC`.
**You will have:** a student who multiplies in balanced ternary, can explain why **every** whole number has exactly one writing, and knows why shortening a number rounds it correctly.

```mermaid
flowchart TD
    A[k trits: 3 to the k patterns] --> B[They reach the numbers from minus M to plus M, with M = 3 to the k minus 1, over 2]
    B --> C[That is also 3 to the k numbers]
    C --> D[So each number has exactly one pattern]
```

*Figure 1: The idea of the proof, in one picture.*

## The aim

Stage 1 and 2 used balanced ternary. This unit asks why it is allowed to: no number is written twice, none is missing. That is an old, nice proof, and a good first proof for a student.

## What to say and do

**1.** **Multiplying.** The product of two trits is a table you already know: `1 × 1 = 1`, `1 × T = T`, `T × T = 1`, anything times `0` is `0`. That is the machine's `@`. Multiplying numbers is **shift and add**: for each trit of the second number, add the first number shifted by that place, with its sign.
Work `1T1 × 11T` (7 × 11) on paper:
- trit `T` at place 0: add −7, i.e. `T1T`
- trit `1` at place 1: add 7 shifted by one place, `1T10`
- trit `1` at place 2: add 7 shifted by two places, `1T100`
- the sum is 77.

Check on the machine:

```text
C:\>CALC 0t1T1 * 0t11T
  decimal  77
  trits    000000000 0000100TT     0t100TT
  base 27  00003W                  0z3W
  trytes   high 0, low 77
```

It says 77. You will find no table of 9 × 9 to learn: there are only three signs.
2. **The proof.** Let `k` trits be given. They make `3^k` patterns. The biggest number is `1 1 ... 1` (k ones): 1 + 3 + 9 + ... + 3^(k−1) = (3^k − 1) / 2. The smallest is its mirror. How many whole numbers lie from −(3^k − 1)/2 to (3^k − 1)/2? Exactly 3^k.
   - **Claim:** every number in that range has a pattern. For `k = 1` the numbers −1, 0, 1 have `T`, `0`, `1`. If it is true for `k` trits, take a number `n` in the range of `k + 1` trits. Choose the top trit so that `n` minus it times 3^k lies in the range of `k` trits (it does: shift by 0 or ±3^k). So `n` has a pattern.
   - So there are 3^k patterns and 3^k numbers, each number has at least one pattern: **each number has exactly one**. (If two patterns gave one number, some number would have none.)
**3.** **Shortening rounds well.** Take away the lowest trits of a number and you get the nearest whole result, not the one below. In decimal, cutting digits always rounds **down**. In balanced ternary the cut-off part is at most half of the last place, so the rest is the **nearest** value. The machine does this with a shift:

```text
C:\>CALC "100 >> 2"
  decimal  11
  trits    000000000 00000011T     0t11T
  base 27  00000B                  0zB
  trytes   high 0, low 11
C:\>CALC "50 >> 2"
  decimal  6
  trits    000000000 0000001T0     0t1T0
  base 27  000006                  0z6
  trytes   high 0, low 6
```

100 ÷ 9 is 11.1, and 50 ÷ 9 is 5.6, which rounds to 6, not 5.

> **Compare with binary.** Binary two's complement has one more negative number than positive ones (−128 to 127 in a byte) and needs a special rule for the sign. Binary cutting bits always rounds down, so computations drift. In balanced ternary the range is symmetric, there is one zero, and cutting rounds to nearest. These are real advantages of the number system. They are **not** advantages of the hardware: you pay for them with larger parts.

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| Sign mistakes in the partial products | `T × T = 1` surprises | Use the mirror: multiplying by `T` is the mirror of the number |
| Losing a shift | The partial products must line up by place | Write the places 1, 3, 9, 27 over the columns |
| The proof is "obvious" | It hides the counting | Ask: "How many numbers are there? How many patterns?" |

## How to see that it was understood

Ask: "Could two different patterns give the same number?" and have them answer with the counting argument.

**Next:** [worksheet 2](02-balanced-arithmetic-worksheet.md), then [unit 3](03-three-valued-logic.md).
