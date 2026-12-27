# Unit 3: Three-valued logic

**Level:** School (14 to 18); the proof boxes are College.
**Time:** about 60 minutes, then 25 minutes for the worksheet.
**You need:** Stage 2 units 2 and 3 (the gates), `CALC`.
**You will have:** a student who uses MIN, MAX and NOT as AND, OR and NOT of a logic with a third value, checks De Morgan's laws on all cases, and says what *maybe* does in a program.

![The three truth values yes, maybe and no on a line, with MIN taking the lower and MAX taking the higher](logic.svg)

*Figure 1: Put `no < maybe < yes`. AND is the lower of two, OR is the higher.*

## The aim

Binary logic has yes and no. A ternary wire can say a third thing. This unit makes that precise, so that the programs of the next units (`<=>`, `maybe`) mean something.

## What to say and do

**1.** Call the trits `1` = yes, `0` = maybe, `T` = no. **AND** is MIN, **OR** is MAX, **NOT** reverses. Check some cases on the machine (quote the sign, or `|` is taken by the prompt):

```text
C:\>CALC "0 | ~0"
  decimal  0
  trits    000000000 000000000     0t0
  base 27  000000                  0z0
  trytes   high 0, low 0
C:\>CALC "1 & ~1"
  decimal  -1
  trits    000000000 00000000T     0tT
  base 27  00000Z                  0zZ
  trytes   high 0, low -1
C:\>CALC "~(1 & 0) <=> (~1 | ~0)"
  decimal  0
  trits    000000000 000000000     0t0
  base 27  000000                  0z0
  trytes   high 0, low 0
C:\>
```

`0 | ~0` is `maybe OR (NOT maybe)`: the answer is *maybe*, not *yes*. In two-valued logic `p OR NOT p` is always true. Here it is not. This is the first honest surprise: **some laws of logic are lost** when a third value arrives.
2. **De Morgan holds.** `NOT (a AND b) = (NOT a) OR (NOT b)`. Check all nine pairs in a table. The last of the three lines above is one case: both sides are equal (`<=>` gives 0).
3. Make the student fill a 3 × 3 table for MIN and one for MAX from memory. Then ask for the **laws that survive**: AND and OR are commutative and associative, both distribute over each other, NOT of NOT gives back the value. And the laws that **do not**: `p OR NOT p = yes`, `p AND NOT p = no`.
**4.** **A program.** The Tercet program `MAYBE.TCT` of [Discover unit 6](../discover/06-yes-maybe-no.md) uses a three-valued `if`. Look at it again: `if raining` has three branches, `maybe` in the middle. Run it and answer `dunno`:

```text
H:\>TCT /R MAYBE.TCT < M1.TXT
Is it raining? (yes, no or dunno) Look out of the window.
```

5. Ask: "Which of the five gates of Stage 2 is an AND in the new sense?" MIN. "Which is a sum?" SUM, which is not part of the logic, it is arithmetic.

> **For the curious (College).** A set of gates is **functionally complete** if every function of trits can be built from it. MIN, MAX and NOT alone are *not* complete for all functions: they keep `0` at `0` when every input is `0`, so they cannot make a constant `1` from nothing. Adding the constants, or other gates, repairs it. [Three-valued logics and functional completeness](../../../book/6-deep/03-three-valued-logics.md) has the proofs.

> **Compare with binary.** Binary AND, OR, NOT are complete together; one gate (NAND) suffices. The ternary equivalent needs more kinds of gate, and designers argue about which. This is a real cost of the third value.

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| "maybe OR NOT maybe is yes" | The two-valued habit | Compute it with MAX and NOT, case by case |
| Mixing the logic reading (`&` is AND) with the arithmetic reading (SUM adds) | Same trits, two meanings | Say which you mean before you start |
| A vertical bar is taken by the prompt | The prompt has pipes | Put quotes round the whole expression |

## How to see that it was understood

Ask for a program fragment where *maybe* is the right answer, and one where it is the wrong one (a bank balance: no maybe allowed).

**Next:** [worksheet 3](03-three-valued-logic-worksheet.md), then [unit 4, review](04-review-1.md).
