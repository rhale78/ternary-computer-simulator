# 8. A model of the caches

**Level:** College, Advanced for the exercises.
**You need:** Part 4, chapter 7 (what a cache is, hit and miss); chapter 7 of this part (cycle counting); remainders (mod).
**You will have:** the exact rule by which each cache of the TERN-1 decides hit or miss, a small program that applies the rule, and numbers checked against runs on the simulator, including two results that are not obvious.

## The simple idea

Memory is slow, the cache is a small fast copy of the part of memory you used lately. Two questions describe any cache: **where** may a piece of memory be kept (the mapping), and **how much** comes in at a miss (the fill rule). The TERN-1 answers: *in exactly one place* and *three trytes*. Everything below follows from these two answers.

This chapter speaks of the **small** caches: their numbers are easier to do by hand, and small programs already fill them. Build them in with `tern run --bare file --small-cache`, or switch **Large caches** off in **Hardware**. For the large ones, the standard ([part 4, chapter 7](../4-machine/07-hazards-caches-guard-traps.md#small-and-large-caches)), put 2,187 for 729, 729 for 243 and "low seven trits" for "low six trits", and everything holds again.

## The rule

Sources: [docs/hardware/processor.md](../../hardware/processor.md) (section "Caches and bus unit") for the circuit and `src/TernarySim.Machine/Engine/CacheModel.cs` for the model the fast engine uses (the documentation says that tests hold the model to the cycle counts of the circuit).

| Item | Rule |
|---|---|
| Two caches | one for instructions, one for data, same design |
| Size | 3 banks × 243 entries = **729 trytes** each |
| Place of an address | bank = lowest address trit; entry = the next five trits. That is, the place is given by the **low six trits** (the address modulo 729) |
| Tag | the eight trits above (trits 6 to 13); the top trit also names the region (0 RAM, + video memory, − ROM) |
| Which addresses | only addresses between −2,391,484 and +2,391,481 are ever cached (trits 14 to 17 all 0, also in the row behind). The large caches go up to 7,174,450, the end of the upper RAM |
| Hit | **all** the trytes wanted are held: 1 for a tryte, 2 for a word (18 trits), 3 for an instruction fetch |
| Miss | the bus fetches the **three trytes** starting at the missed address and keeps all three, each in its own place, throwing out what was there |
| Stores | a store always goes to memory (3 cycles in the table of `optimising-by-hand.md`); it does not fill the data cache |

A cache with one place per address is called **direct mapped**. Two addresses compete for a place exactly when they differ by a multiple of 729.

The balanced residue makes this neat: "the same low six trits" and "the same remainder mod 729" are the same condition.

## Consequences, proved from the rule

**1. Sequential tryte reads miss once in three.** A miss at A brings A, A + 1, A + 2. The next two reads hit; the third (A + 3) misses. Miss rate 1/3 for one tryte at a time.

**2. Stride 2 over trytes misses once in two** (A misses and fills A..A+2; A + 2 hits; A + 4 misses), and **stride 3 or more misses every time**: the three kept trytes never contain the next address.

**3. Reading words in sequence never hits.** A word needs two trytes. A miss at A fills A..A+2. The next word is at A + 2 and needs A + 2 and A + 3, but A + 3 is not there: miss, which fills A + 2..A + 4. The next word, at A + 4, needs A + 5: miss. By induction **every word of a sequential scan misses**. Only words at stride 1 (overlapping) hit half of the time.

**4. An array of up to 729 trytes read again and again stays in the cache**; after the first pass there are no misses. Two arrays whose addresses differ by 729 compete for the same places.

**5. Instructions.** A fetch needs three trytes. After a miss at pc the next instruction, at pc + length, needs up to pc + length + 2, but only pc + 2 was brought: the first time through straight-line code **every instruction misses**, as the 14-cycle film in `processor.md` shows (cycles 1 to 3 are all misses). A loop that fits in 729 trytes misses on its first round only.

`tools/book-models/cache.mjs` applies the rule to address sequences. Its results (a computation from the rule):

| Sequence | Loads | Misses | Rate |
|---|---|---|---|
| Trytes, stride 1 | 300 | 100 | 33 % |
| Trytes, stride 2 | 300 | 150 | 50 % |
| Trytes, stride 3 | 300 | 300 | 100 % |
| Words, stride 1 | 100 | 50 | 50 % |
| Words, stride 2 (a normal array of words) | 100 | 100 | **100 %** |
| Two words 6 apart, alternately, 100 rounds | 200 | 2 | 1 % |
| Two words 729 apart, alternately, 100 rounds | 200 | 200 | 100 % |
| Array of 729 trytes, 4 passes by trytes | 2,916 | 243 | 8.3 % |
| Array of 800 trytes, 4 passes by trytes | 3,200 | 411 | 12.8 % |

The last row shows that exceeding the size does not destroy the cache: only the 71 trytes that collide are thrashed.

## Checked on the simulator

Programs of a loop of `LDT` or `LD` and a `DJNZ` were run with `tern run --bare --small-cache` (fast engine, otherwise default settings, which means 2 wait states; the cycle count only). The extra cycles are compared with a twin program that reads the same address again and again, which has one miss only:

| Program | Cycles | Twin | Extra | Misses predicted by the rule, minus the twin's 1 |
|---|---|---|---|---|
| `LDT B,[X]+`, 200 rounds | 684 | 618 | 66 | 67 − 1 = 66 ✓ |
| `LDT B,[X]+`, 300 rounds | 1,017 | 918 | 99 | 100 − 1 = 99 ✓ |
| `LD B,[X]+` (words), 100 rounds | 418 | 318 | 100 | 100 − 1 = 99 (one more) |
| `LD B,[X]+` (words), 10 / 50 / 200 rounds | 58 / 218 / 818 | 48 / 168 / 618 | 10 / 50 / 200 | N − 1 (one more each) |
| `LD B,[X]` and `LD C,[Y]`, Y = X + 729, 100 rounds | 724 | 426 (Y = X + 6) | 298 | 198 (1.5 cycles each) |

Reading the table honestly:

- **The tryte scans agree exactly** with the rule: the extra cycles equal the extra misses, at one cycle per miss.
- **The word scan is the rule's surprise, and the machine confirms it**: every load of the word array costs an extra cycle, exactly as if none hit. The count is 1 cycle more than I predicted (N against N − 1). The extra cycle comes in the first rounds: with 2 rounds the walk costs 3 cycles more than its twin, with 3 rounds 3, with 4 rounds 4, and from there on 1 more for each round.
- **The conflict test** costs 1.5 cycles per extra miss, not 1. The reason is the place of the load in the loop. Measured with 300 tryte loads, which have 99 more misses than the twin: `LDT; DJNZ` takes 99 cycles more, `NOP; NOP; LDT; DJNZ` 99, but `LDT; NOP; NOP; DJNZ` 198. So a miss costs **2** cycles, and only **1** when the load stands just before a jump that is taken (it seems that the wait fills the empty slot behind the jump). In the conflict test the first load of a round costs 2 and the second 1: 3 cycles for two misses. This was measured, not traced in the circuit.

The documented table of data-cache miss stalls for wait states W = 0 to 4 (0, 1, 3, 5, 7) is 2W − 1 for W ≥ 1. The command-line tool runs with W = 2 (`WaitStates` in `src/TernarySim.Machine/Computer.cs`), for which that table gives 3. The loops above measure 1 or 2. The table comes from another program, where the loaded value is used at once, so the cost of a miss depends on what stands around the load.

> **And in binary?** The TERN-1 caches are about the simplest that make sense: one place for each address (direct mapped), and a line of three trytes. Real caches of today are **set associative**, which means that an address may stand in one of several places (often eight in the first-level cache), so two addresses that differ by a multiple of the cache size no longer throw each other out as in the table above. They have lines of 64 bytes, not three trytes, and a hardware prefetcher that begins to read the next line when it sees a scan. The word scan that misses every time here (the machine's surprise, consequence 3) would be nearly free there. Ternary has no part in this: the line length that fits the 3-tryte fetch is a choice of the design, and the same rule in binary would pick 4 or 8 bytes.

## Average access time

If a fraction m of the loads miss and a miss costs P extra cycles, the cost of a load is

  **1 + m · P** cycles.

For the word scan above, m = 1 and P = 1 (measured; P is 2 when the load does not stand before the jump): 2 cycles per load. For a loop over a tryte array, m = 1/3: 1.33 cycles. For a table that is read again and again within 729 trytes, m ≈ 0.

With W wait states the documented P is 2W − 1 for a data miss. At W = 4, P = 7 and the word scan costs 8 cycles per load, the tryte scan 1 + 7/3 = 3.33. The cache is what makes a slow memory tolerable, and what it cannot help with (a word scan) becomes the dominant cost.

## A question for the research reader

The fill rule (three trytes from the missed address) fits the 3-tryte instruction fetch. Data words are 2 trytes, and for a sequential word scan the fill never covers the next word (consequence 3). Other fill rules (a different line length, lines aligned to multiples of 2 or 3) would change the miss rates in the table; the circuit reads three banks "wherever they start", so alignment is a free choice of the design. This chapter does not evaluate any of them: it only shows how to count misses for a rule, with `tools/book-models/cache.mjs` as a tool.

## Exercises

1. (College) Use the rule to find how many of 90 sequential tryte loads starting at address 3000 miss.
2. (College) A data table of 700 trytes is read once, tryte by tryte. How many misses? Read a second time?
3. (College) Why does reading two arrays A and B in the same loop, with the addresses of A and B differing by exactly 1,458, make the cache useless?
4. (Advanced) Prove that for tryte loads with stride s, the miss rate is 1 / ⌈3 / s⌉ for s = 1, 2, and 1 for s ≥ 3.
5. (Advanced) With W = 2 wait states and a data-miss stall of 2W − 1, compute the average cost per load for a tryte scan and for a word scan.
6. (Advanced) The instruction cache holds 729 trytes. A loop of 900 trytes of code is run 1,000 times. Explain why the cache hit rate is much worse than for a 700-tryte loop. Which instructions miss?
7. (Advanced) A program walks through a table of 900 words again and again. How many of its loads hit in a data cache of 729 trytes, and how many in one of 2,187? Compare your answer with the sieve in the table of part 4, chapter 7. Why does the sieve have a few hits even in the small cache?

## Answers

1. A miss every third load: 90 / 3 = 30 misses (loads at 3000, 3003, …).
2. First read: ⌈700 / 3⌉ = 234 misses. Second read: 0 (700 ≤ 729, nothing was thrown out).
3. 1,458 = 2 × 729, so A[i] and B[i] have the same place: each load of B throws out what A[i], A[i + 1], A[i + 2] had brought, and the reverse. (Two words 729 apart: 200 misses of 200 loads in the table.)
4. After a miss at A the cache holds A, A + 1, A + 2. The next address A + s is held iff s ≤ 2. For s = 1: A + 1 and A + 2 are held, A + 3 is not: the pattern miss, hit, hit repeats: 1/3 = 1 / ⌈3 / 1⌉. For s = 2: A + 2 is held (hit), A + 4 not (miss): 1/2 = 1 / ⌈3 / 2⌉. For s ≥ 3: A + s is never held: 1.
5. P = 2 · 2 − 1 = 3. Tryte scan: 1 + 3 · (1/3) = 2 cycles. Word scan: 1 + 3 · 1 = 4 cycles.
6. The loop covers 900 places but there are 729: about 171 trytes of code collide with others. On every round, the instructions that map to those places are thrown out by the other half and miss again on the next round; the rest stay. The exact figure depends on the layout. The loop of 700 trytes has no collisions after the first round.
7. The table has 1,800 trytes. In the small cache no load ever hits: a word scan misses always (consequence 3), and before the next pass begins, the later words have taken every place. In the large one all 900 loads of the first pass miss and every load after that hits, because 1,800 ≤ 2,187. The few hits of the sieve in the small cache belong to other loads of the program and of the kernel, such as return addresses and variables on the stack.
