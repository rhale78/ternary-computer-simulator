# Unit 5: The full adder and the ripple

**Level:** School (11 to 14).
**Time:** about 50 minutes, then 20 minutes for the worksheet.
**You need:** unit 3, the Lab, the machine.
**You will have:** a teenager who has added two numbers of many trits with gates, with the carry running from place to place.

![A row of three full adders. The carry comes from the right, passes through each adder and goes out on the left.](ripple.svg)

*Figure 1: Three full adders in a row. This is a ripple adder.*

## The aim

A half adder cannot take a carry from the place below. A **full adder** can: it adds **three** trits, `A`, `B` and the carry in. Put many in a row, and you can add numbers of any length.

## What to say and do

1. Ask: "In Discover you added `11 + 1`. What did you do at the second place that the first place did not need?" You added a carry. So we need an adder with three inputs.
2. Show how to make it from what you know: two half adders and one more gate.
   - First half adder: `A` and `B` give `half` (SUM) and `c1` (CONS).
   - Second half adder: `half` and the carry in give the **sum** (SUM) and `c2` (CONS).
   - The carry out is `c1` joined with `c2`. The two carries are never opposite, so a gate called **ANY** (the sign of the sum) is enough.
3. Open the Lab, then **Circuit**, **Open**, and choose **Full adder**. Set three switches and read the lamps. Then open **3-trit ripple adder**. Change A and B with a click on `+` or `−`, and watch the display. The page says: "Negative numbers need nothing extra."
**4.** Run the same on the machine. The program `ADDER` shows every column of the sum, with exactly the names from step 2:

```text
C:\>ADDER 25 38
    25 =      10T1
    38 =      111T

place    a  b  carry in    half  c1    sum  carry out
    1    1  T      0       0     0     0    0
    3    T  1      0       0     0     0    0
    9    0  1      0       1     0     1    0
   27    1  1      0       T     1     T    1
   81    0  0      1       0     0     1    0
  243    0  0      0       0     0     0    0
  729    0  0      0       0     0     0    0
 2187    0  0      0       0     0     0    0
 6561    0  0      0       0     0     0    0

The gates say 63, the processor says 63.
```

Read the row for place 27: `a` is `1`, `b` is `1`, no carry in. `half` is `T`, `c1` is `1`. The sum is `T` and a carry of `1` goes to place 81. At place 81 there is nothing to add but the carry, and it is written down as `1`. 25 + 38 = 63, and the gates and the processor agree.
5. The carry has to **ripple** from the lowest place to the highest, one adder after another. The last sum has to wait for all the carries. That waiting is the weak spot of this design. The Lab lesson **An adder from five gates** (step *Waiting for the carry*) shows it.

> **Compare with binary.** A binary full adder does the same with two half adders and an OR; the carry ripples just the same. A ternary full adder handles a whole trit at a time, so a number with 1,000,000 values needs about 13 places in ternary and 20 in binary: a shorter row, a shorter ripple. But each ternary gate is bigger than a binary one (unit 2). Which wins depends on the size and speed of the real gates, and the idea alone does not decide it.

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| The carry added twice | `c1` and `c2` mixed up | They never both happen at once; `ANY` gives the one that is there |
| Forgetting the carry in at the lowest place | There is none | Its carry in is `0` |
| Reading the table sideways | Many columns | Put a ruler under the row |

## How to see that it was understood

Ask: "What are the sum trit and the carry for `1 + 1 + 1`?" Sum `0`, carry `1`: 3 = `10`.

**Next:** [worksheet 5](05-full-adder-worksheet.md), then [unit 6](06-keeping-a-trit.md).
