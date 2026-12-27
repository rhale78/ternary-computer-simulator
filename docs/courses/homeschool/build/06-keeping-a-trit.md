# Unit 6: Keeping a trit

**Level:** School (11 to 14).
**Time:** about 50 minutes, then 20 minutes for the worksheet.
**You need:** unit 2 (the gates), the Lab.
**You will have:** a teenager who has seen a circuit that remembers a trit, and knows how many values a word of the machine can keep.

```mermaid
flowchart LR
    D[DATA] --> M{Selector: WRITE?}
    M -- WRITE is plus --> L[Lamp: follows DATA]
    L --> M
    M -- WRITE is minus --> K[Lamp keeps its trit]
```

*Figure 1: A selector that listens to itself.*

## The aim

Gates have no memory: their output follows their input at once. Yet a computer remembers. The trick is a **loop**: a gate whose output goes back to its own input.

## What to say and do

1. Ask: "A gate forgets as soon as its input changes. How would you build something that keeps a trit?" Let your teenager think. The answer is not in the gate but in the **wiring**.
2. Show the loop. A **selector** has three inputs and picks one by a control trit. Wire it so that one choice is the new value (DATA) and the other is **its own output**. While WRITE is `+` the lamp follows DATA. When WRITE changes to `-` the selector picks its own output, and the trit goes round in the loop and stays.
3. In the Lab, choose **Circuit**, **Open**, then **A trit memory**. The page says: "While WRITE is + the lamp follows DATA. Set WRITE to -, then move DATA: the trit goes round in the loop and stays."
   - Set WRITE to `+`, DATA to `1`. The lamp shows `+`.
   - Set WRITE to `-`. Now change DATA to `T`. The lamp still shows `+`.
4. Many such loops in a row make a register. A word of the machine is 18 trits in a row. How many different values can it keep? 3 × 3 × ... 18 times: 3¹⁸ = 387,420,489 values, from −193,710,244 to +193,710,244. Ask your teenager to check this with the machine: `CALC 193710244 * 2 + 1` gives `decimal 387420489`.
5. Do the lesson **Keeping a trit** in the page (its steps are "A ring that remembers", "Two latches, one moment", "Eighteen in a row" and "Memory for more").

> **Compare with binary.** A bit can be kept by two NOT gates in a ring. A trit needs a selector that listens to itself, which is bigger. A memory cell is where the three values hurt the most, because **memory is most of a computer**: millions of cells. The book discusses this in [the radix economy](../../../book/6-deep/01-radix-economy.md).

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| The lamp changes at once although WRITE is `-` | The wire from the lamp back to the selector is missing | Check that the loop is closed |
| "Memory is a place" | We think of boxes | Say: it is a **loop** that keeps going round |

## How to see that it was understood

Ask: "What happens to the lamp if I turn WRITE to minus and then change DATA?" Nothing: it keeps its trit.

**Next:** [worksheet 6](06-keeping-a-trit-worksheet.md), then [unit 7](07-clock-and-counting.md).
