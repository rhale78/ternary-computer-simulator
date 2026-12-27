# Unit 2: Reading and writing with three signs

**Level:** Start (8 to 11).
**Time:** about 40 minutes, then 15 minutes for the worksheet. Ten of the minutes are at the computer.
**You need:** unit 1, the four cards, and for the last part a grown-up who can start TernarySim (see [the README](../README.md#safety)).
**You will have:** a child who reads `1T0` as 6, writes small numbers with `1`, `0` and `T`, and has seen the computer say the same.

![The four places 27, 9, 3, 1 with the signs 0, 1, T, 0 under them. They make 6.](places-6.svg)

*Figure 1: `1T0` means 9 − 3 = 6. The 27 is not used.*

## The aim

Your child learns that a number is a **recipe**: each place has a weight, and the sign says plus, nothing or minus. Reading is adding up. Writing is finding the recipe.

## Prepare

- The cards from unit 1.
- A strip of paper with four boxes, labelled 27, 9, 3, 1 from left to right.
- For the machine part: start TernarySim with the internet gateway locked (`start.cmd -NoInternet`, or `./start.sh -NoInternet`). Nobody needs the internet for anything in this course.

## What to say and do

1. Write `1T0` in the boxes (`0`, `1`, `T`, `0`). Say: "Add up what the weights do: nine, minus three, nothing. What is it?" Answer: 6.
2. Read four more together: `11` is 3 + 1 = 4, `1TT` is 9 − 3 − 1 = 5, `10T` is 9 − 1 = 8, `101` is 9 + 1 = 10.
3. Switch: you say a number, your child writes it. Start with 3, 4, 6, 9. For 12 ask "What is the biggest weight that is **not more than** 12?" (9). Then 12 − 9 = 3, which is one weight. So 12 is `110`.
4. For a number like 14 the nearest weight is the **27**, which is too big. Say: "Use it anyway. It is 13 too much. Take 13 off with the other weights: 9 + 3 + 1 on the apple's pan." So 14 is `1TTT`.
5. Now the machine.

## On the computer

Click once on the black screen. Type the line and press Enter. The computer adds up for you:

```text
C:\>CALC 0t1T0
  decimal  6
  trits    000000000 0000001T0     0t1T0
  base 27  000006                  0z6
  trytes   high 0, low 6
C:\>
```

`0t` in front means "these are trits". Your child may notice that the computer writes 18 trits with a lot of zeros in front. That is the same as writing `0006` in front of a number on paper.

Type `TRITS` and the machine writes the whole table from −13 to 13 (it has more lines than the screen holds, so the first lines scroll away: type `TRITS | MORE` to see them page by page). The part for 1 to 13 is:

```text
        1                1       1   1
        2               1T       2   3 - 1
        3               10       3   3
        4               11       4   3 + 1
        5              1TT       5   9 - 3 - 1
        6              1T0       6   9 - 3
        7              1T1       7   9 - 3 + 1
        8              10T       8   9 - 1
        9              100       9   9
       10              101       A   9 + 1
       11              11T       B   9 + 3 - 1
       12              110       C   9 + 3
       13              111       D   9 + 3 + 1
```

> **Careful.** `1T` is one number and not two: 3 − 1 = 2. A child who reads it as "one T" has not yet got the idea that **place** matters. Go back to the boxes.

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| Reading from the left without weights: `1T0` = "one, minus, zero" | The three signs look like a code | Always put the boxes 27, 9, 3, 1 under the signs |
| Forgetting that the 9 comes before the 3 | We read from the left | Say "from big to small" every time |
| Being afraid of the 27 | It looks too big | "It is allowed to be too big. The other weights can take the extra away" |
| The computer prints something strange | A typing mistake | Look at the answer: `Bad command or file name` just means retype it |

## How to see that it was understood

Without the strip, your child reads `1TT` (5) and writes 9 as `100` and 10 as `101`. One wrong is fine; ask to check with `CALC`.

**Next:** [worksheet 2](02-reading-and-writing-worksheet.md), then [unit 3](03-counting-and-the-mirror.md).
