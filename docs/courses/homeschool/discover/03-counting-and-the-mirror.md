# Unit 3: Counting, and the mirror that makes minus

**Level:** Start (8 to 11).
**Time:** about 35 minutes, then 15 minutes for the worksheet.
**You need:** units 1 and 2, the four cards.
**You will have:** a child who can count from −13 to 13 in the three signs, and knows the mirror: turn every `1` into `T` and every `T` into `1`, and the number becomes its opposite.

![Two rows of signs. The upper row is 1T0, which is 6. The lower row is T10, which is minus 6. Each sign of the upper row is turned over in the lower one.](mirror-6.svg)

*Figure 1: 6 is `1T0`, and −6 is `T10`. Every sign is turned over.*

## The aim

On this machine there is no "minus sign in front". A negative number is written with the same three signs. This is the nicest thing about the system, and a child of nine can see why in one minute.

## Prepare

The strip from unit 2 and the cards. A pencil with an eraser.

## What to say and do

1. Ask: "Weigh an apple of 6 grams." (`1T0`: the 9 opposite, the 3 with the apple.) Then: "What if the **weights** were on the apple's side and the apple on the other?" Let your child think. Then show: swap every weight to the other pan.
2. Write the new recipe: `T10`. Say: "That is **minus 6**. We turned every sign over." Check it: −9 + 3 = −6.
3. Play **the mirror game.** You say a number and its three signs, your child says the opposite: `11` (4) → `TT` (−4); `1T` (2) → `T1` (−2); `101` (10) → `T0T` (−10).
4. Count up together in signs: `0`, `1`, `1T`, `10`, `11`, `1TT`, `1T0`. The child says the number and writes the signs in the boxes.
5. Count down: `0`, `T`, `T1`, `T0`, `TT`, ... until −13 (`TTT`).

> **For the curious.** A number needs no minus sign, so there is **no "negative zero"** and no special rule for the minus. A computer that counts in twos has to invent a rule for negatives. Say it plainly: this is a real advantage of the three-sign system, and it is not magic. It has a price too: three-valued parts are bigger and harder to build than two-valued ones. The book says exactly how much more ([the radix economy](../../../book/6-deep/01-radix-economy.md)).

## On the computer

```text
C:\>CALC -6
  decimal  -6
  trits    000000000 000000T10     0tT10
  base 27  00000U                  0zU
  trytes   high 0, low -6
C:\>
```

The line `trits` ends in `T10`. The computer did the mirror. Let your child ask the machine for `CALC -4`, `CALC -10` and check against the paper.

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| Turning only the first sign | The mirror needs **every** sign | Touch each sign with a finger as you turn it |
| Turning the `0` into something | A zero stays a zero | "Nothing has no opposite" |
| Counting down and getting lost after `TT` | The step down is the mirror of the step up | Write the up-list first, then mirror each line |

## How to see that it was understood

Say "−7". If your child writes `T1T` after thinking "7 is `1T1`, turn it over", it is understood.

**Next:** [worksheet 3](03-counting-and-the-mirror-worksheet.md), then [unit 4, the first review](04-review-1.md).
