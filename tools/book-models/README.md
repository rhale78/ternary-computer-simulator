# Models behind Part 6 of the book

Small Node programs (no packages) that compute the numbers quoted in `docs/book/6-deep/`. Run any of them with `node tools/book-models/<file>`. They print their results; nothing is written.

| File | Chapter | What it computes |
|---|---|---|
| `bt.mjs` | helper | balanced ternary to and from integers |
| `radix-economy.mjs` | 1 | r / ln r and digit counts for 3^18 |
| `balanced-proofs.mjs` | 2 | uniqueness, rounding by cutting trits, sign of the leading trit |
| `clones-unary.mjs` | 3 | how many one-input functions a set of gates generates (27 = complete) |
| `clones-binary.mjs` | 3 | the same for two-input functions (pass a JSON list of sets as the argument) |
| `polynomials-mod3.mjs` | 3 | the gates as polynomials over GF(3) |
| `median-laws.mjs` | 4 | median and consensus identities, full adder carry |
| `carry-free.mjs` | 5 | redundant-digit addition, carry functions and their closure, prefix depth |
| `floats.mjs` | 6 | counts and bounds of the two real-number formats |
| `predictor.mjs` | 7 | the branch predictor's counter rule on branch patterns |
| `cache.mjs` | 8 | the cache's fill rule on address sequences |
| `network-check.mjs` | 10 | the network check register, polynomial model, order of x, distance |
| `golay.mjs` | 10 | ternary Golay code, Hamming and tetracode |

`network-check.mjs` was compared with the C# `NetworkPort.CheckOf` on six frames (values in chapter 10). The cache and predictor programs model the rules written in `docs/hardware/processor.md` and `src/TernarySim.Machine/Engine/CacheModel.cs`; they are not the machine.
