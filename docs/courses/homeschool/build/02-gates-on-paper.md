# Unit 2: Gates on paper

**Level:** School (11 to 14).
**Time:** about 50 minutes, then 20 minutes for the worksheet.
**You need:** unit 1, pencil, graph paper, and the machine for the last part.
**You will have:** a teenager who knows five gates (NOT, MIN, MAX, SUM and CONS) by their tables, and has checked them on the machine.

A **gate** is a small part that takes one or two trits in and gives one trit out, by a fixed rule. A computer is made of millions of gates. This unit meets the five that matter most.

![The table of MIN: rows A and columns B, with the smaller of the two in each cell.](min-table.svg)

*Figure 1: MIN. Every cell holds the smaller of the row and the column.*

## The tables

Write `1` for plus, `0` for zero and `T` for minus; the order is `T < 0 < 1`.

| Gate | Rule | Table in words |
|---|---|---|
| NOT (also STI) | turn the trit around | `1`→`T`, `0`→`0`, `T`→`1` |
| MIN | the smaller trit | `1 MIN T = T`, `0 MIN 1 = 0` |
| MAX | the larger trit | `1 MAX T = 1`, `0 MAX T = 0` |
| SUM | add, and write only the last trit | `1 SUM 1 = T`, `T SUM T = 1` |
| CONS | keep the trit if both are the same, else `0` | `1 CONS 1 = 1`, `1 CONS T = 0` |

Draw the full 3 × 3 tables with your teenager: MIN and MAX are done by looking at the order; SUM is "add and wrap": 2 becomes `T`, −2 becomes `1`. CONS is the carry of the sum, as in [Discover unit 5](../discover/05-adding.md).

## What to say and do

1. Draw the MIN table together (Figure 1) and ask: "Where have you met it?" The careful helper of Discover unit 6.
2. Draw MAX (the hopeful helper). Then NOT.
3. Draw SUM. Ask: "What does it do with `1` and `1`?" `T` (2 is written `1T`, and SUM is the last trit). Then draw CONS and point out: **SUM and CONS together are the two trits of a sum**: `1 + 1` is `1T`, SUM gives `T` and CONS gives `1`.
**4.** Check them on the machine. The calculator knows them as signs: `&` for MIN, `|` for MAX, `^` for SUM, `@` for the product, `~` for NOT. Quotes keep the shell from using the signs:

```text
C:\>CALC "1 & -1"
  decimal  -1
  trits    000000000 00000000T     0tT
  base 27  00000Z                  0zZ
  trytes   high 0, low -1
C:\>CALC "-1 | 0"
  decimal  0
  trits    000000000 000000000     0t0
  base 27  000000                  0z0
  trytes   high 0, low 0
C:\>CALC ~1
  decimal  -1
  trits    000000000 00000000T     0tT
  base 27  00000Z                  0zZ
  trytes   high 0, low -1
C:\>
```

Every cell of the tables of MIN, MAX, SUM, the product and NOT was checked this way on the real machine: 39 cases, one after another, and none differed from the tables above.
5. Now the **Lab**. Open the page and choose **Lab**. Pull a part from the palette on the left onto the board; the groups are *Inputs*, *Outputs*, *Inverters and detectors*, *Two inputs*, *Selectors*, *Memory*, *Bus* and *Binary gates*. Set a three-way switch by clicking its position, and read a lamp. A truth table of the circuit is in the side panel.

> **Compare with binary.** A binary machine has AND, OR, NOT and XOR. Ternary MIN, MAX, NOT and SUM do the same jobs on the values `0` and `1`... with a difference: in this design a binary AND uses 6 transistors and MIN uses 16, an XOR 12 and a SUM 36 (see [the history chapter](../../../book/6-deep/12-ternary-history-and-today.md)). Ternary gates are bigger. The advantage is not in the gate but in what **one wire** can say.

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| MIN and MAX swapped | The names sound alike | "MIN keeps the smaller; the careful one" |
| SUM of `1` and `1` written as `2` | There is no 2 | "Add and wrap. 2 wraps to `T`" |
| `~` typed without a space or `&` unquoted | The shell uses the signs | Put the whole calculation in quotation marks |
| Pulling a part with the wrong button in the Lab | The right button moves the board | See [the tools page](../../../guide/tools.md) |

## How to see that it was understood

Ask for the table of SUM without looking. Then ask what SUM and CONS give for `T` and `T`: SUM `1`, CONS `T` (because −2 = `T1`).

**Next:** [worksheet 2](02-gates-on-paper-worksheet.md), then [unit 3, the half adder](03-half-adder.md).
