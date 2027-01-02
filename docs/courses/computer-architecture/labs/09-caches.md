# Lab 9: caches

**Kind:** Worksheet
**Level:** College.
**Time:** 75 minutes
**You need:** the .NET SDK, lesson 9. `tern` stands for `dotnet run --project src/TernarySim.Cli --`.
**You will have:** a map of the addresses that conflict, a measured hit gain for two array sizes, and a layout fix of your own.

**Use the small caches in the whole lab:** `tern run --bare file --small-cache`. The standard ones are three times as large, and these programs would fit into them without a conflict.

## Part A. The conflict map (25 minutes)

1. Run `code/two-loads.asm` for GAP = 6, 100, 727, 728, 729, 730, 731, 1000 and 1458 (edit `.equ GAP`). Cycles:

| GAP | 6 | 100 | 727 | 728 | 729 | 730 | 731 | 1000 | 1458 |
|---|---|---|---|---|---|---|---|---|---|
| Cycles | | | | | | | | | |

2. Which gaps conflict? ______ Is 1458 a conflict? Why? ______
3. Set GAP to 729 and `CONFIG` to 40 (no data cache; add `MOV E, 40` / `MTS CFG, E` at the top). Cycles: ______ How much does the cache gain here? ______
4. At 727 the fill of the second word (three trytes) reaches the place of the first tryte of the first word. Still the run is only 2 cycles longer than at 731. Why? ______ (Lesson 9, the box "Careful".)

## Part B. Array passes (25 minutes)

5. Run `code/array-passes.asm` with WORDS = 100, 300, 364, 400, 600 at CONFIG 121 and 40. Fill in:

| WORDS | Trytes | 121 | 40 | Saved | Saved per load |
|---|---|---|---|---|---|
| 100 | | | | | |
| 300 | | | | | |
| 364 | | | | | |
| 400 | | | | | |
| 600 | | | | | |

(Loads = WORDS × 10.)
6. Where does the saving per load start to fall? ______ Is it a cliff or a slope? ______
7. By the rule, 364 words are 728 trytes and fit. What do you see? ______

## Part C. Fix a layout (25 minutes)

8. `code/two-arrays.asm` adds two arrays of 150 words (300 trytes each, 600 together: they fit in the cache), 10 passes. B starts at 2000 + OFFSET. Run it with OFFSET = 1458 (two times 729) and CONFIG 121, then CONFIG 40. Cycles: ______ and ______ What do you conclude about the cache here? ______
9. Choose a new OFFSET so that the arrays use different places of the cache (hint: 729 is the size; half of it is 365). Which did you choose, and what do you get? ______
10. Try OFFSET = 1500. Cycles: ______ The arrays overlap partly: why is the result between the other two? ______
11. What would you tell a programmer who finds a loop much slower than its instruction count suggests, and who reads two arrays in it? ______

## If you have time left

12. Run `two-loads.asm` with GAP 729 and then 2187, both **without** `--small-cache`. Cycles: ______ and ______ Explain both with the size of the large caches. ______

## Hand in

Parts A to C with the programs.
