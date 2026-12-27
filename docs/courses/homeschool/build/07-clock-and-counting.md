# Unit 7: The clock, and a counter

**Level:** School (11 to 14).
**Time:** about 50 minutes, then 20 minutes for the worksheet.
**You need:** unit 6, the Lab.
**You will have:** a teenager who has made a circuit count with a clock, and can say why a clock is needed at all.

![A clock beat as a square wave with four numbered quarters, and a counter box that steps from minus to zero to plus on each full beat.](clock.svg)

*Figure 1: A beat of the clock has four quarters. The counter steps once per full beat.*

## The aim

A circuit that remembers (unit 6) plus a gate that adds one makes a **counter**. A **clock** says when to take the next value. Without it, the loop would race round and nobody could say what it holds.

## What to say and do

1. Ask: "If a loop adds one to itself all the time, what is in it?" Nobody knows: it never stops. We need something that says "now", once in a while. That is the **clock**.
2. In the Lab, choose **Circuit**, **Open**, then **Counter through -, 0, +**. The page says: "The flip-flop holds the count, SUM adds one, and the clock says when. After + it starts again at -. Pause it to go step by step."
3. Use **Step** (a quarter of a cycle) and **Cycle** (four quarters) to move through it. In the four quarters the clock wire shows `-`, `0`, `+`, `0`, and the counter takes its next value when the clock goes up to `+`. **Start again** switches off and on. **Start again** puts the counter at `0`. Press **Cycle** once: the lamp X shows `+`. Press it again: `-`. Again: `0`. One **Cycle** is one count (we tried this in the page). Ask: how many cycles until it shows the same trit again? Three.
4. Open **3-trit counter**. It counts from −13 to 13. "A place moves on when the places below it carry. Hold RESET through one clock cycle to go back to 0." Let your teenager find out what comes after 13. It wraps to −13: 27 values in a loop.
5. Do the lesson **Keeping a trit** again, step "Two latches, one moment", to see why one latch is not enough, and why the clock has four quarters in this design. (Do not skip this lesson: it is the heart of this unit.)
6. Ask: how fast does the clock of the TERN-1 beat? The machine runs at about five million cycles in a second (5 MHz). The page can slow it down so that you can see single steps.

> **Compare with binary.** A binary counter does the same with bits: 0, 1, 0, 1. A three-value counter has one more state per place: for the same number of places it counts 1.5 times as high in the first place and 3¹⁸ ÷ 2¹⁸ ≈ 1,478 times as high in a whole word of 18 places. That is a real advantage of the idea. The cost is the bigger parts of unit 6.

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| The counter does not move | The clock is paused | Press **Step** or **Cycle** |
| The count jumps | A place carried to the next | Look at the places that changed together |
| Confusion about quarters | The clock has four steps in one beat | Press **Step** four times and watch each |

## How to see that it was understood

Ask: "What does a 3-trit counter show after `110` (12) and one more beat?" `111` (13). And after that? It wraps to `TTT` (−13).

**Next:** [worksheet 7](07-clock-and-counting-worksheet.md), then [unit 8, the second review](08-review-2.md).
