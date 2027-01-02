# Lesson 9: caches

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

Memory is slow; a cache is a small fast copy of what you used lately. This lesson gives the exact rule of the T18's two caches, tests it with two small programs, and shows both a program that the cache helps a lot and one that it cannot help at all. Quiz 4 is this week.

> **Notes.** Reading: [Part 6, chapter 8](../../../book/6-deep/08-cache-model.md) (the rule and the model, checked on the machine) and [Part 4, chapter 7](../../../book/4-machine/07-hazards-caches-guard-traps.md), "Memory and the caches". Lab: [Lab 9](../labs/09-caches.md).

## Try it first

`two-loads.asm` reads two words in every round, from addresses `GAP` trytes apart. Run it with the **small caches** (`--small-cache`; on the web page: **Hardware**, **Large caches** off), once with `.equ GAP, 100` and once with `.equ GAP, 729`. Same instructions, same loop. How different are the cycles?

> **Notes.** 4,026 and 7,024. Slide 4 has the full table.

## The rule

The T18 comes with caches of 2,187 trytes. This lesson measures the **small** ones of 729: a program of a few lines already fills them, and the numbers are easy to do by hand. For the large ones put 2,187 for 729 and seven trits for six; nothing else changes. All runs of this lesson use `tern run --bare file --small-cache`.

| Item | T18, small caches |
|---|---|
| Caches | one for instructions, one for data |
| Size | 3 banks × 243 entries = **729 trytes** each |
| Place of an address | its low six trits (address mod 729): one place only. **Direct mapped** |
| Tag | the 8 trits above |
| Hit | all the trytes wanted are in the cache: 1 for a tryte, 2 for a word, 3 for an instruction |
| Miss | the bus fetches **three trytes** from the missed address and keeps all three |
| Store | always goes to memory; does not fill the data cache |

Two addresses compete exactly when their difference is a multiple of 729. "Mod 729" costs nothing in hardware: it is the low six trits, no gate.

> **Notes.** A binary cache of 1,024 entries would take the low 10 bits in the same way. The only ternary thing is that the size is a power of three. The book gives the full rule with sources.

## What the rule predicts

| Sequence | Misses per 300 loads (book model) |
|---|---|
| trytes, stride 1 | 100 (one in three) |
| trytes, stride 3 or more | 300 (all) |
| words in sequence | **all** miss on the first pass: a word needs two trytes, and the miss brought three |
| two words 6 apart | almost none |
| two words 729 apart | all (they use the same place) |
| array of 729 trytes, read again and again | only the first pass misses |

Two surprises for people who know binary caches: **reading words in order never hits on the first pass**, and a cache of 729 trytes holds a 729-tryte array **exactly**.

> **Notes.** Values from `tools/book-models/cache.mjs`, described in Part 6 chapter 8. Students may reproduce them: the chapter has the program.

## Measured: two loads that fight

`two-loads.asm`: 1000 rounds of `LD A, [X]`, `LD B, [Y]` with Y = X + GAP. 3,004 instructions.

| GAP | Cycles |
|---|---|
| 6, 100, 731, 1000 | 4,026 |
| 727 | 4,028 |
| 728, 729, 730 | **7,024** |

- Apart: 4,026 cycles. Fighting: 7,024, **almost twice**, for the same instructions.
- Not only 729 conflicts: 728 and 730 do too, because a word covers two trytes and a miss fills three, so the fill of one load lands on the places of the other.
- With the data cache off (CONFIG 40) every case costs 7,031: the fighting loop gets **no benefit** from the cache.

> **Careful.** At GAP = 727 the fill of the second word (Y, Y + 1, Y + 2) does land on the place of X. Why is the run only 2 cycles longer? Because it happens **once**. The third tryte of that fill pushes X out. The next load of X misses and fetches X, X + 1, X + 2 again, and this pushes out only Y + 2, which nobody needs: a word is two trytes. From then on X, X + 1, Y and Y + 1 lie side by side and every load hits. One extra miss in the whole run: 4,028 against 4,026. At 728, 729 and 730 each fill pushes out a tryte that the other word **needs**, so both loads miss in every round. The rule for two words: they fight when the difference of their addresses is a multiple of 729, or one more, or one less.

> **Notes.** The two-loads programs are in the code folder. This is a *conflict miss*: the cache is large enough in total, but both addresses want the same place.

## Measured: an array that fits and one that does not

`array-passes.asm`: adds the words of an array, 10 passes.

| Array | Fits in 729 trytes? | Cycles (121) | Cycles (no data cache) | Saved |
|---|---|---|---|---|
| 300 words = 600 trytes | yes | 15,681 | 21,081 | 5,400 (1.8 per load) |
| 400 words = 800 trytes | no | 22,177 | 28,081 | 5,904 (1.5 per load) |
| 600 words = 1,200 trytes | no | 39,777 | 42,081 | 2,304 (0.4 per load) |

The gain falls as the array grows past 729 trytes: 1.8, 1.5 and 0.4 cycles per load for 600, 800 and 1,200 trytes. It is a slope, not a cliff, because only the part that overlaps thrashes (as the chapter says).

**One pass gains nothing.** With `PASSES` set to 1 the 300 words take 2,135 cycles with the data cache and 2,135 without it. Every word misses the first time (a miss at A brings A, A + 1 and A + 2; the next word needs A + 2 and A + 3), and a miss costs what a load without a cache costs. Nothing fetches ahead, so the cache pays only from the second pass on.

> **Careful.** We measured these three sizes and 364 words (728 trytes, 1.8 per load, as the rule says). We have not measured the curve further out.

## The price of a miss

For one miss on this board: the bus transaction takes 1 + W cycles for the first tryte; a miss at W = 2 costs about 3 cycles, a hit 1. The book documents the stall of a data miss for W = 0 to 4 as 0, 1, 3, 5, 7 cycles (2W − 1 for W ≥ 1).

Average memory access time:

```text
AMAT = hit time + miss rate × miss penalty
```

With a hit time of 1 and a penalty of 2: one miss in three (sequential trytes) gives 1 + 1/3 × 2 = 1.67 cycles per access; all misses give 3. A better cache lowers the miss rate; a faster bus lowers the penalty. **Changing W from 2 to 1 helps every program, a bigger cache only those that miss.**

> **Notes.** The 2W − 1 figure is from the book chapter; the penalty of 2 for W = 2 is derived (1 + W − 1). We say "about" because the book also noted one cycle extra per miss in its own runs.

## The instruction cache

The instruction cache works by the same rule with a fetch of three trytes. Straight code misses on **every** instruction the first time: after a miss at pc, the next instruction at pc + length needs up to pc + length + 2, and only pc + 2 was brought. A loop that fits in 729 trytes misses on its first round only.

That is why lesson 1's `sum10` had CPI 2.0: ten rounds are mostly the first-round misses. In lesson 5, the switch was worth 9,993 cycles in `config-loop`: the loop is four instructions and runs 1,000 times, and **every instruction fetch without the cache costs 3 cycles**.

> **Notes.** Mention that real instruction caches have longer lines to bring more per miss; the T18's three-tryte fill is what the fetch reads at once.

## What is missing compared with a binary cache

| | T18 | Typical binary design (general remark) |
|---|---|---|
| Associativity | 1 way (direct mapped) | often 2 to 8 ways |
| Fill | 3 trytes from the missed address | a line of 32 or 64 bytes |
| Writes | to memory directly, no fill | write-back or write-through with a buffer |
| Levels | 1 | two or three |

A **direct-mapped** cache is the cheapest and has the conflict problem you measured. Associativity is the remedy. We have not built one for the T18; it would be a good project.

> **Notes.** The right-hand column is a general statement, not from a source in the repository; keep it as a remark. The T18 numbers are from the book.

## Summary

- Direct mapped, 729 trytes (large: 2,187), index = low six trits (seven), miss fills three trytes.
- Words in order always miss the first time; a loop in the cache misses once.
- Two loads 728 to 730 apart: 7,024 against 4,026 cycles. Conflict.
- An array of 600 trytes: cache saves 1.8 cycles per load. 800 trytes: 1.5.
- AMAT = hit time + miss rate × penalty.

> **Notes.** Hand out Lab 9. Next: bus and DMA.

## Exercises

1. Two arrays start at 2000 and 3458. Do they conflict, word by word?
2. 3,000 trytes are read once, in order, tryte by tryte. How many misses?
3. A cache has hit time 1, penalty 10 and miss rate 5 %. AMAT?
4. Why do words in sequence always miss the first time?
5. (Harder) What is the smallest and the largest GAP in 700 to 760 at which two words conflict, by the measured result?
6. (Harder) Propose a layout of two 300-word arrays so that they never conflict.

## Answers

1. 3,458 − 2,000 = 1,458 = 2 × 729: yes, the same places for every word.
2. One in three: 1,000 misses.
3. 1 + 0.05 × 10 = 1.5 cycles.
4. A miss at A brings A, A + 1 and A + 2. The next word is at A + 2 and needs A + 2 and A + 3; A + 3 is not there.
5. 728 to 730 conflict (measured with `GAP` = 727 and 731 not). Any gap that is a multiple of 729 plus −1, 0 or +1 conflicts: 728 to 730 in this range.
6. Put the second array at a distance of 729 × k + 365 from the first. Measured in the lab with two arrays of 300 trytes: OFFSET 1458 gives 18,097 cycles (the same as without the data cache) and OFFSET 1823 = 1458 + 365 gives 12,697. Or interleave the two arrays in one array of pairs.
