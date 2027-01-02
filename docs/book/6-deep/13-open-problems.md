# 13. Open problems and things to try

**Level:** Research (with a College warm-up in the exercises).
**You need:** whatever chapter each problem names.
**You will have:** nine problems that this book **did not solve**, each with what is known (computed or measured in this repository), where the tools are, and a first step. Two of them come from things I found while writing chapters 8 and 9.

"Open" here means open **for this book**: I do not claim that nobody has solved them, only that I did not, and that the text above does not contain the answer. Where I give a number, it was computed with the programs in `tools/book-models/`.

## The problems

| # | Problem | Needs | Difficulty |
|---|---|---|---|
| 1 | A fill rule for the data cache that suits 2-tryte words | chapter 8 | College project |
| 2 | Prove that the guard is now complete (the overhang is repaired) | chapter 9 | Advanced |
| 3 | A combined figure of merit for radix: devices and noise | chapters 1, 11 | Research |
| 4 | A carry-free or prefix adder inside the T18: depth against transistors | chapter 5 | Advanced |
| 5 | A tree multiplier from the ternary full adder | chapters 5, 7 | Advanced |
| 6 | Smallest circuits over a cheap complete gate library | chapter 3 | Research |
| 7 | Error correction for memory: which code, at what price | chapter 10 | Advanced |
| 8 | Does balanced rounding make long sums more accurate? | chapter 6 | College project |
| 9 | A mechanised proof of the guard and of the ALU | chapters 4, 9 | Research |

### 1. A fill rule for the data cache that suits words

*Found in chapter 8.* On a miss the cache fills three trytes from the missed address. A word is two trytes. A sequential walk over an array of words never hits: 300 accesses, 300 misses; I confirmed the effect on the simulator (one extra cycle per load). `tools/book-models/cache-fill-rules.mjs` counts misses for other rules on the same access patterns (model only, not the circuit):

| Fill rule | tryte, stride 1 | word, stride 2 | word, stride 1 | fetch of 3, stride 1 |
|---|---|---|---|---|
| three from the address (the machine) | 100 | 300 | 150 | 300 |
| three from the first missing one | 100 | 200 | 101 | 101 |
| four from the address | 75 | 150 | 100 | 150 |
| aligned quadruple | 75 | 150 | 150 | 225 |
| two from the address | 150 | 300 | 300 | 300 |

A fill of four halves the misses of the word walk. The circuit reads three banks at once, so four trytes would need a second bus transaction on every miss, and the model does not count that cost.

Until 2027-01-01 this page said that a word walk can only hit when a fill brings two whole words. That was wrong, as the second row shows. When the first tryte of a word is there already, left over from the fill before, it need not be fetched again: the fill can begin at the first tryte that is **missing**, and the three it brings are all new. That costs no bus transaction more. In the fast engine (not in the circuit) this rule made real programs 1 to 13 % faster, nearly all of it in the **instruction** cache: `cc` 9 %, `grep` 9 %, `asm` 7 %, `tree` 13 %, `sort` 2 %. In the data cache alone it gave at most 1 %. The problem: find the rule (length, beginning, perhaps different for the two caches) with the lowest total time on the programs in `os/`, with the cost of the extra transfer included, and show it with the gate-level board. Two things to think about there: the trytes that are in the cache already have to be joined with those from the bus, and the address on the pins must not wait for the comparison of the tags, because the longest path of the board has no room for that.

### 2. Prove that the guard is complete

*Found in chapter 9, and repaired on 2026-12-31.* A word at the last tryte of a granted page used to reach the first tryte of the next page. Now the guard is asked for both pages ([how](09-memory-guard-security.md#the-hole-that-was-measured-and-closed)). What is left is the proof. The tests compare random programs with a reference; they show that no difference was found, not that there is none. The problem: write down, for every instruction that touches memory, which trytes it can reach, and show from the circuit (`u1/core/guard`, `u1/core/translation`, `u1/bus`) that none of them goes out without a yes for its page.

### 3. A combined figure of merit for radix

Chapter 1 counts devices and finds the optimum near 3 or 4. Chapter 11 shows the margin shrinking as 1/(r − 1). Combine them: pick a noise model, require an error rate, let the supply grow if needed, count the energy per bit transferred and the area per bit stored, and say which radix wins and **how that answer depends on the noise model**. The honest result may be "it depends", but then the dependence is the result. A hint of how the answer can change: for a memory (multi-level flash is an example) the cost is per stored bit and the noise is fixed by the physics, so a different radix may win than for a logic gate.

### 4. A faster adder inside the T18

The adder of the board is ripple (37 levels) or carry-select (14 levels, 2.9 times the gates). Chapter 5 gives two other designs: the 5-step prefix tree (depth ⌈log₂ 18⌉ = 5 combine steps; each combine is a function of two 2-trit values) and the redundant digit adder. The problem: build the prefix adder with the library (`Adders.cs` is the model to follow), count its gates and transistors, run `TimingAnalysis` on it, and compare with the table in `datapath.md`. The ALU is 109.26 ns of the 189.1<!--=board.ns--> ns period with ripple adders (`timing.md`), so the question is how much of the clock the adder really limits. (A faster adder helps only if the adder is on the longest path.)

### 5. A tree multiplier

`MulDiv` takes 19 extra cycles per multiply (`optimising-by-hand.md`). The ternary full adder takes three trits and gives two: a (3,2) counter. A column of n partial products can therefore be reduced to two numbers by repeated groups of three. For 18 partial products the number of rows goes 18 → 12 → 8 → 6 → 4 → 3 → 2: **6 levels** of full adders (computed), then one carry-propagating add. The problem: estimate the area (each full adder removes one row, so 16 full adders per column of 18 rows) and delay of such a multiplier from the numbers in `datapath.md`, and decide whether it could replace a 19-cycle sequential unit. Then check how often programs multiply (`MUL` is 20 cycles in the table; chapter 7 shows how much a rare instruction costs).

### 6. Smallest circuits over a cheap library

Computed here (`tools/book-models/cheapest-library.mjs`, with the rails as free constants and the transistor counts of `gates.md`): the cheapest sets of cells of the board that are functionally complete cost **20 transistors**, for example {NTI, NMIN} (2 + 18) or {NTI, PTI, CONS} (2 + 2 + 16). Compare the 24 to 40 of a set with STI, MIN and MAX. Webb's single function, Webb(x, y) = ROT(MAX(x, y)), where ROT is the cyclic step − → 0 → + → −, **alone** generates all 27 one-input functions, without constants (computed). The problem is the real one: which circuits of the **fewest gates** compute each of the 19,683 two-input functions? Completeness says it can be done; it says nothing about size. A systematic search (breadth-first over circuits, with the cost in transistors) answers it for small sizes, and could be compared with `Logic.Synthesize`.

### 7. Error correction for memory

Chapter 10: a 9-trit tryte protected by a shortened ternary Hamming code needs 3 check trits (12 trits per tryte, 33 % more storage) and corrects one error; for an 18-trit word 4 check trits suffice (22 %). The problem: where in the board would the check trits live (the memory chips carry no spare trits), what do the encoder and decoder cost in gates and in cycles on the memory path, and what error rate must the memory have before this pays? The last question cannot be answered inside the simulator, which has no memory errors; the answer needs a model of the errors, which is part of the problem.

### 8. Rounding and long sums

Chapter 6: rounding by cutting trits is rounding to nearest with no extra hardware, and the rounding error is symmetric about 0 (the discarded trits are balanced). The conjecture to test: summing many numbers in a balanced ternary float accumulates error more slowly (or not) than in a binary float of the same relative precision, because the rounding errors have no bias. Test it: run sums of random numbers in the C `float` of the machine and in a binary format of equal worst-case error, compare the error growth with n, and say what the wobble of chapter 6 does to it. The machine runs the experiment itself (`tern run`).

### 9. A mechanised proof

The guard's argument in chapter 9 and the identities of chapters 2 and 4 were checked by exhaustive computation or by hand. A **mechanised** proof would model the T18's mode and guard rules and the half and full adders in a proof assistant or an SMT solver (ternary values map onto finite domains), and prove: no ordinary program can change the mode; every load or store outside a granted page traps, **with the word overhang as the counter-example that the proof must either exclude or admit**; and the ALU adder computes the sum of balanced numbers for all 3³⁷ inputs (not by testing). The 3³⁷ is the reason why testing cannot do it.

## What this book did not do

- It did not measure power, area, yield or any physical property. The simulator has none.
- It did not compare with other ternary designs in detail (chapter 12 says why).
- The three cache effects measured in chapter 8 are explained by more measurements only (a miss costs 1 or 2 cycles, by the place of the load in the loop); they were not traced in the circuit.
- The constant 2 of the pipeline formula (chapter 7) is fitted, not derived from the circuit.

## Exercises (a warm-up for the problems)

1. (College) Write the table of Webb(x, y) = ROT(MAX(x, y)) on the values −, 0, +, and show that Webb(x, x) = ROT(x).
2. (Advanced) Build MAX from Webb alone.
3. (Advanced) Why does a tree of full adders reduce 18 rows to 2 in 6 levels? Give the recurrence.
4. (College) How many check trits does a shortened Hamming code need for 18 data trits? What fraction of storage is that?
5. (College) {NTI, NMIN} costs how many transistors? Use `gates.md`.
6. (Advanced) For the word walk of 300 accesses, how many misses does a fill of four trytes give, and why is it half?

## Answers

1. The table, rows a, columns b = −, 0, +: a = −: 0, +, −; a = 0: +, +, −; a = +: −, −, −. Row a = −, for example: MAX(−, −) = −, ROT(−) = 0; MAX(−, 0) = 0, ROT(0) = +; MAX(−, +) = +, ROT(+) = −. On the diagonal MAX(x, x) = x, so Webb(x, x) = ROT(x): 0, +, −.
2. ROT has order 3: ROT(ROT(ROT(z))) = z, so ROT(ROT(Webb(x, y))) = ROT(ROT(ROT(MAX))) = MAX(x, y). With ROT(z) = Webb(z, z): let w = Webb(x, y); then MAX(x, y) = Webb(u, u) where u = Webb(w, w). That is three Webb gates.
3. Each full adder takes 3 rows to 2, so n rows become ⌈2n / 3⌉ rows: 18, 12, 8, 6, 4, 3, 2. That is 6 steps.
4. A Hamming code with r check trits covers (3ʳ − 1)/2 − r data trits: r = 3: 10; r = 4: 36. So 18 data trits need 4 check trits: 22 trits in all, 4/18 = 22 % extra (4/22 = 18 % of the stored trits).
5. NTI 2 + NMIN 18 = 20 transistors.
6. A four-tryte fill holds two whole words. The first word of each pair misses and brings the second with it: 150 misses of 300 (the table).
