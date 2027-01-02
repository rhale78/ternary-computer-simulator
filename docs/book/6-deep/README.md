# Part 6. Going deeper

**Level:** College, Advanced and Research. Each chapter says which.
**You need:** Parts 1 and 4 (at least chapters 1 to 6), calculus up to derivatives, modular arithmetic, a little linear algebra for the chapter on codes.
**You will have:** proofs and measurements behind the claims of the other parts, and a list of questions that nobody has answered.

This part is for readers who want to know *why*, and who want to check. Every chapter has the same shape: the simple idea first, then the exact statement and proof, then exercises with worked answers in the last section. Wherever a number comes from the repository (a measured cycle count, a transistor count) the chapter says so and links to the page it comes from. Wherever a number was computed for this book, the chapter says it was computed. Where something is not known, it says that too.

| # | Chapter | Level | What you get |
|---|---|---|---|
| 1 | [Radix economy and its honest limits](01-radix-economy.md) | College | Why three is the best integer base in one model, and why that model is not the whole story |
| 2 | [Balanced ternary: the proofs](02-balanced-ternary-proofs.md) | College | Existence, uniqueness, range, negation, rounding by truncation, comparison by the leading trit |
| 3 | [Three-valued logics and functional completeness](03-three-valued-logics.md) | College, Advanced | Kleene and Łukasiewicz; which gate sets can build everything, computed |
| 4 | [Median and consensus](04-median-and-consensus.md) | Advanced | The algebra of the gates CONS, MIN, MAX; the half and full adder as identities |
| 5 | [Carry-free addition and adder depth](05-carry-free-addition.md) | College, Advanced | A constant-depth adder in a redundant system; carry prefix as function composition |
| 6 | [Floating point: the two formats and their error bounds](06-floating-point.md) | College, Advanced | Error bounds for the 14-trit C float and the 27-trit BASIC real, run on the machine |
| 7 | [A performance model of the pipeline](07-pipeline-performance-model.md) | College | Cycles = instructions + 2 + bubbles + stalls, tested against measured runs |
| 8 | [A model of the caches](08-cache-model.md) | College, Advanced | Direct-mapped, three trytes per fill; why a walk over words never hits |
| 9 | [The memory guard: a security argument](09-memory-guard-security.md) | Advanced | What the guard promises, what it does not, and a measured hole |
| 10 | [Check codes and error-correcting codes](10-codes.md) | College, Advanced, Research | The serial trit, the network check over GF(3), the ternary Golay code |
| 11 | [Noise margins of three levels](11-noise-margins.md) | College | The price of the middle level, in volts and in error rates |
| 12 | [Ternary computing, then and now](12-ternary-history-and-today.md) | College | A careful history, where three values are used today, each claim marked checked or recalled |
| 13 | [Open problems and things to try](13-open-problems.md) | Research | Nine problems, with what is already known |
| 14 | [One job on six levels](14-one-job-on-six-levels.md) | College, Advanced | A checksum from the textbook down to a chip, each step measured, and when a step is not worth it |

## How to use the exercises

Each exercise has a level. The answers are worked, not only stated. Where an answer was computed by a program (an exhaustive search, a table), the program is named in the text so that you can write your own and compare.

## Programs and examples

Every number that was computed for this part comes from a small Node program (no packages) in [`tools/book-models/`](../../../tools/book-models/README.md). The assembly programs that were run on the machine are in [`examples/`](examples/):

| File | Chapter | What it shows |
|---|---|---|
| [`guard-overhang.asm`](examples/guard-overhang.asm) | 9 | A word access at the last tryte of a granted page, which once reached into the next page and is stopped now |
| [`cache-tryte-scan.asm`](examples/cache-tryte-scan.asm), [`cache-tryte-same.asm`](examples/cache-tryte-same.asm) | 8 | A walk over trytes against reading one tryte again and again |
| [`cache-word-scan.asm`](examples/cache-word-scan.asm), [`cache-word-same.asm`](examples/cache-word-same.asm) | 8 | The same for words: the walk never hits |
| [`cache-conflict-729.asm`](examples/cache-conflict-729.asm), [`cache-no-conflict.asm`](examples/cache-no-conflict.asm) | 8 | Two words 729 trytes apart against two words 6 trytes apart |

Run one with `tern run --bare docs/book/6-deep/examples/guard-overhang.asm`; every run prints the instruction and cycle counts in its first line.
