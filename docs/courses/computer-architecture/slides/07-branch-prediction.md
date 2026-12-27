# Lesson 7: control hazards and branch prediction

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

A jump is a question that the pipeline answers late. In the meantime it has to fetch something. This lesson measures what a taken jump costs, how the predictor reduces it, and a jump pattern on which the predictor helps nothing.

> **Notes.** Reading: [Part 4, chapter 7](../../../book/4-machine/07-hazards-caches-guard-traps.md), "Control hazards and the predictor"; [processor.md](../../../hardware/processor.md), "Branch prediction". Lab: [Lab 7](../labs/07-branch-prediction.md).

## Try it first

`branch-pattern.asm` has a forward jump `JEQ skip` and a loop jump `DJNZ`. Run it with `STEP 0, START 0` (the `JEQ` is always taken) and CONFIG 121, and with CONFIG 112 (predictor off). How many cycles does the predictor save?

> **Notes.** The answer, 1,997, is on slide 4. The setting: `.equ STEP, 0`, `.equ START, 0`.

## Why a jump costs

A jump is settled in **Execute**, two stages after Fetch. By then two more instructions have been fetched, on the wrong path if the jump is taken.

```text
JEQ skip     F  D  E          the jump is settled here, cycle 3
NOP             F  D          fetched, thrown away
(next)             F          fetched, thrown away
skip: ...             F  D    the right instruction, 2 cycles late
```

*Figure 1: a taken jump with no guess: two empty slots.*

Measured costs on the T18 (Part 4, chapter 7):

| Case | Empty slots |
|---|---|
| a relative jump guessed taken, and taken | 1 |
| a relative jump guessed wrong | 2 |
| `JMP [reg]`, taken | 2 |
| `BR3`, taken | 2 |
| `RET` | 3 |

> **Notes.** A jump that is not taken and is not guessed taken costs nothing: the fetched instructions were the right ones.

## The predictor

27 counters, one per value of the **low three trits of the jump's address**. A counter is one trit: − not taken lately, 0 no idea, + taken. In Decode, a jump is guessed taken if its counter is + (or, with no history, if it jumps backward, as loops do). Execute settles it and moves the counter one step towards the truth: new = sign (old + outcome).

| Old | Outcome + | Outcome − |
|---|---|---|
| − | 0 | − |
| 0 | + | − |
| + | + | 0 |

A guess saves **one** of the two slots: the target is known in Decode, one stage early.

The table is tiny: 27 trits of memory and one gate per update (the whole predictor has 184 gates and 27 flip-flops). Real predictors use thousands of entries and remember patterns of several earlier outcomes.

> **Notes.** The table is the "sign of the sum" rule of the book. Ask: after two − outcomes, what does one + outcome do? It moves the counter from − to 0, not to +: the predictor needs two + outcomes to guess taken again. That is the **hysteresis** of a saturating counter.

## Measured: three patterns

`branch-pattern.asm`, 1000 rounds, instructions: 6,005 (always taken), 6,505 (every second), 7,005 (never taken).

| `JEQ` | Taken | Predictor on (121) | Predictor off (112) | Saved |
|---|---|---|---|---|
| always | 1,000 | 8,033 | 10,030 | 1,997 |
| every second | 500 | 8,533 | 9,531 | 998 |
| never | 0 | 8,033 | 9,031 | 998 |

Per round, the loop jump `DJNZ` is always taken and saves 1 cycle (998 for the three cases). So:

- **Always taken:** the predictor saves a second cycle per round: the `JEQ` is guessed well.
- **Never taken:** the `JEQ` costs nothing with or without a predictor.
- **Every second:** the predictor saves nothing for the `JEQ`. Its cost is the one of "no predictor": 500 taken jumps at 2 slots each = 1,000 cycles.

> **Careful.** Why nothing, and why not worse? Follow the counter. In this program the first round is **not taken**: the counter goes from 0 to −. The next round is taken: back to 0. Then − again. It swings between − and 0 and never reaches +, and a forward jump at 0 is guessed not taken. So the predictor says "not taken" every time, which is just what the machine does without a predictor: 500 taken rounds at 2 slots, the others free. Now begin with a taken round (`START 1`, `STEP 1`). The counter swings between + and 0: guessed taken when the jump is not taken, and not taken when it is. **Every** guess is wrong, the `JEQ` loses 2 slots in all 1,000 rounds, and the run takes 9,532 cycles, against 9,530 with the predictor off. The loss on the `JEQ` eats the whole gain on the `DJNZ`. A counter of one trit cannot learn "every second time"; which half it gets wrong depends on how the pattern begins.

## Counting the cost of a loop

For a loop of N rounds and b instructions where the loop jump is guessed: each round has b instructions and 1 empty slot. That is (b + 1) cycles per round when nothing else stalls.

| Program | b | Measured per round | (b + 1) |
|---|---|---|---|
| `loop-reordered.asm`, CONFIG 121 | 4 | 5.03 | 5 |
| `config-loop.asm`, CONFIG 112 (no predictor) | 4 | 6.03 | 6 |

The loop jump costs 2 empty slots without a predictor, 1 with one. The rest of the 0.03 is the start of the program.

**Unrolling** repeats the loop body inside the loop, so that the jump comes less often. The jump at the end of the first copy disappears. For b = 4, that is 3 instructions of work and the jump: two copies are 3 + 3 + 1 = 7 instructions and 1 empty slot, (7 + 1)/2 = 4 cycles per original round instead of 5 (measured: 4,039 cycles for the 1,000 rounds instead of 5,033). Cost: code size.

> **Notes.** Ask students to compute the unrolled cost for 4 copies: (13 + 1)/4 = 3.5 (measured: 3,551 cycles).

## What the predictor does not do

- It does not help `JMP [reg]`, `BR3` and `RET`. The target of `JMP [reg]` and `RET` is not known in Decode. `BR3` has two targets, and one trit of history says "taken or not", not which one. All three are never guessed and pay their 2 or 3 slots every time they jump.
- It cannot know a pattern that the low three trits of two jump addresses mix: two jumps whose addresses agree in these three trits **share a counter** (aliasing).
- It makes no difference to **correctness**: a wrong guess is slow, never wrong.

Bigger predictors use larger tables and the history of the last outcomes. In a deeper pipeline a wrong guess costs more slots, because the jump is settled later; the T18 has only five stages, so its penalty is small.

> **Notes.** We give no number for real processors: look one up from a processor manual before you quote it.

## Summary

- A jump is settled in Execute: a taken jump without a guess costs 2 slots.
- The predictor: 27 one-trit counters picked by the low trits of the address; a right guess saves one slot.
- Measured: always taken saves 1,997 cycles in 1,000 rounds; every second saves 998; never saves 998 (all from the loop jump).
- `JMP [reg]`, `BR3` and `RET` are not predicted.
- Unrolling reduces the number of jumps.

> **Notes.** Hand out Lab 7. Next week: review and the midterm.

## Exercises

1. How many empty slots does a taken `DJNZ` cost with and without the predictor?
2. What is the cost per round of `loop-reordered.asm` with the predictor off?
3. A loop of 3 instructions runs 100 rounds. Estimate the cycles with the predictor on.
4. Two jumps whose addresses are 27 apart. What do they share, and what can go wrong?
5. (Harder) Why is a backward jump guessed taken when there is no history?
6. (Harder) A `BR3` costs 2 empty slots when taken. Is `BR3` still better than two conditional jumps? Count.

## Answers

1. One with the predictor, two without.
2. 6.03 cycles: 4 instructions + 2 slots.
3. About 100 × (3 + 1) = 400 plus the start.
4. The low three trits of an address repeat every 27 trytes, so two jump addresses 27 apart point at the same counter. If one is mostly taken and the other mostly not, they spoil each other's counter.
5. Loops jump backward most of the time: all rounds but the last are taken.
6. Count the slots as well as the instructions. `BR3` is never guessed: 2 slots whenever it jumps, none when it falls through. A conditional jump that is guessed right costs 1 slot when taken and none when not. In `three-way-br3.asm` and `three-way-jumps.asm` (500 negative numbers, a zero, 499 positive ones) a negative round is 6 instructions + 4 slots with `BR3` and 6 + 3 with the jumps; a positive round is 5 + 3 with `BR3` and 6 + 2 with the jumps. That is 10 against 9 and 8 against 8, and it gives the measured 9,038 against 8,546 cycles. `BR3` wins when the outcomes are hard to guess (a wrong guess costs 2 slots, so two jumps can lose up to 4), or when "equal", which falls through for nothing, is the common case.
