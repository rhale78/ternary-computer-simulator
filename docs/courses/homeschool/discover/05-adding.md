# Unit 5: Adding on paper

**Level:** Start (8 to 11).
**Time:** about 40 minutes, then 20 minutes for the worksheet.
**You need:** units 1 to 4, pencil and paper.
**You will have:** a child who adds two small numbers written with `1`, `0` and `T`, place by place, and knows what to do with a carry.

![A table with the nine sums of two signs. Sums of 2 become T and carry 1, sums of minus 2 become 1 and carry T.](add-table.svg)

*Figure 1: Adding two signs. Red cells are `1`, blue cells are `T`, grey ones are `0`.*

## The aim

Adding with three signs is easier than with ten digits, because there are only **nine** sums to know. And there is one trick to learn: when the answer is too big for one place, it moves to the next place as a **carry**.

## What to say and do

1. Start with the sums that need no thinking: anything plus `0` is itself. `1 + T` is `0` (a weight on both pans cancels).
2. The one new thing: `1 + 1` is 2, and **2 is written `1T`** (3 − 1). One place holds only `1`, `0` or `T`. So we write the `T` here and **carry** a `1` to the next place. Say it like a story: "Two weights of 1 gram do not fit in one place. Put a `T` here and move a 3 to the left."
3. In the same way `T + T` is −2 = `T1`: write `1` here and carry `T`.
4. Work through `11 + 1` together (4 + 1):
   - place 1: `1 + 1` = `1T`. Write `T`, carry `1`.
   - place 3: `1` (the old one) `+ 0` `+ 1` (the carry) = `1T`. Write `T`, carry `1`.
   - place 9: `0 + 0 + 1` = `1`.
   - The answer reads `1TT`, which is 5.
5. Put the question to your child: "What is 4 + 3?" (`11 + 10`). Place 1: `1 + 0 = 1`. Place 3: `1 + 1 = 1T`, write `T`, carry `1`. Place 9: `1`. Answer `1T1`, which is 7.
6. **Taking away.** To subtract, add the mirror. `11 − 1` is `11 + T`: place 1: `1 + T = 0`. Place 3: `1`. Answer `10`, which is 3.

> **Compare with binary.** A computer that counts in twos has only four sums of two digits, and a carry whenever the sum is 2. It has no mirror trick: it needs a special rule (two's complement) for taking away. Ternary is nicer for this. It is not cheaper to build, though: its parts are larger. The book says how much in [the radix economy](../../../book/6-deep/01-radix-economy.md).

## On the computer

The computer can check any sum. Let your child type it and compare.

```text
C:\>CALC 0t11 + 0t1
  decimal  5
  trits    000000000 0000001TT     0t1TT
  base 27  000005                  0z5
  trytes   high 0, low 5
C:\>
```

The machine says `1TT`, the same as the paper.

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| Writing `2` | There is no 2 | Say: "there are only `1`, `0` and `T`. Two is `1T`" |
| Forgetting the carry | It is written small and far away | Write the carry **above** the next place, in a different colour |
| Carry of the wrong sign | `T + T` carries `T`, not `1` | Say: "the carry has the sign of the sum" |
| Treating `T` as a mistake | It looks odd | Keep the strip with the boxes close by |

## How to see that it was understood

Ask for `1T + 1T` (2 + 2). Place 1: `T + T` = `T1`, write `1`, carry `T`. Place 3: `1 + 1` = `1T`, plus the carry `T` = `1`. Answer `11`, which is 4. If the carry `T` is handled, the idea is there.

**Next:** [worksheet 5](05-adding-worksheet.md), then [unit 6](06-yes-maybe-no.md).
