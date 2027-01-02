# 7. A performance model of the pipeline

**Level:** College.
**You need:** Part 4, chapters 6 and 7 (the five stages, hazards, forwarding, prediction); simple algebra.
**You will have:** one formula that predicts how many cycles a program takes, a table of what each event costs, the formula checked against four measured programs, and a computed model of the branch predictor.

## The simple idea

A pipeline works like a laundry: wash, dry, fold. Each load takes three steps, but a new load enters every step, so one finished load comes out every step. If everything flows, **one instruction finishes per cycle**. Things that hold the flow up are called **stalls** (the line waits) and **bubbles** (an empty slot goes through). Counting stalls and bubbles is how you predict the time.

## The model

Let a program run I instructions from the first fetch to the HLT (the HLT included). Then

  **cycles = I + 2 + B + S + W**

where

| Term | Meaning |
|---|---|
| I | instructions that enter the pipeline and are not thrown away, HLT included |
| 2 | a constant for filling the pipe. The tool counts a run until HLT is in the Memory stage; I did not derive the 2 from the circuit but found it by fitting the three documented runs below, and it also fits the fourth |
| B | **bubbles**: slots lost to jumps (below) |
| S | **stalls**: load-use hazards (1 each), multiply and divide (19 each), without forwarding the waits for results |
| W | memory time: stores, cache misses, `PUSH` and ports cost the bus time of 1 + the wait states |

The costs per event, from [docs/hardware/processor.md](../../hardware/processor.md) (measured on the gate-level board, 0 wait states, all switches on) and [docs/toolchain/optimising-by-hand.md](../../toolchain/optimising-by-hand.md):

| Event | Cost in cycles |
|---|---|
| Ordinary instruction | 1 |
| Relative jump guessed taken, taken | 1 empty slot |
| Relative jump guessed wrong | 2 empty slots |
| `JMP [reg]`, `BR3` away from the fall-through | 2 empty slots |
| `RET` | 3 empty slots |
| Load-use: the next instruction needs the loaded register | 1 stall |
| `MUL`, `MULH`, `DIV`, `MOD`, `MULW`, `DIVM` | 19 extra cycles (20 in Execute) |
| A store | 3 cycles (1 + 2) in total in the measurement table |
| Data-cache miss, W wait states | 0, 1, 3, 5, 7 stall cycles for W = 0 … 4 (that is 2W − 1 for W ≥ 1) |
| No pipeline (CFG 0) | 5 cycles per instruction |

### Checks against measurements

| Program | I | B | S | model | measured |
|---|---|---|---|---|---|
| `loop`: `MOV A,3; NOP; DJNZ A,loop; HLT` (3 rounds) | 8 | 4 | 0 | 8 + 2 + 4 = **14** | 14 |
| `hazard`: `MOV A,1000; MOV B,3; ADD A,B; LD C,[A]; ADD C,C; HLT` | 6 | 0 | 1 | 6 + 2 + 1 = **9** | 9 |
| the same `loop` with only PIPE on (CFG 1, no forwarding) | 8 | 4 | 1 | 8 + 2 + 5 = **15** | 15 |
| a program with one `MUL`: 4 instructions and HLT | 5 | 0 | 19 | 5 + 2 + 19 = **26** | 26 (the film in `processor.md`, CPI 6.50) |

For the `loop` row the bubbles are: two correct "taken" guesses (1 each) and one wrong guess (2) = 4. All three cases and the cycle counts come from the 14-cycle film in `processor.md`, which is also in Part 4, chapter 6.

**If you try it yourself:** the four runs have 0 wait states, so W = 0. `tern run --bare` has 2 wait states, the default of the machine, and no option for another number (`tern export verilog -o folder --program loop.asm --waits 0 --cfg 121` does run the gate-level board with 0 wait states, and writes `CYCLES 14` into `loop.expected.txt`; with `--cfg 1` it is 15, and the other two programs give 9 and 26). `tern run --bare` prints 22, 23 and 32 cycles for `loop`, `hazard` and the `MUL` program (run on 2026-12-27), because every miss of a cache then waits for the bus: that is the term W.

## A loop in closed form

Take a loop of b body instructions and a closing `DJNZ`, run N rounds, with a setup of s instructions before it and an HLT after it. Each round has b + 1 instructions. The jump is guessed taken N − 1 times correctly (1 bubble each) and wrongly once, on the last round (2 bubbles). So

  I = s + N (b + 1) + 1,  B = (N − 1) + 2 = N + 1,

  **cycles = s + N (b + 1) + 1 + 2 + N + 1 = N (b + 2) + s + 4.**

For N = 3, b = 1, s = 1: 3 · 3 + 1 + 4 = 14 ✓.

For large N the cost per round is **b + 2**: the body, the `DJNZ`, and the one empty slot after the taken jump. A loop of one instruction and a `DJNZ` runs at 3 cycles per round, so that two instructions take 3 cycles: CPI 1.5. A loop of 9 body instructions runs at 11 cycles per 10 instructions, CPI 1.1: **long loop bodies hide the cost of the jump**. (Loop unrolling does exactly this.)

### Checked against the documentation's big loop

[optimising-by-hand.md](../../toolchain/optimising-by-hand.md) lists a loop of N = 1,000 rounds with b = 3, run with all switches on:

| Variant | Instructions | Cycles | CPI |
|---|---|---|---|
| `LD B,[X]; ADD A,B; NOP; DJNZ` (load-use in every round) | 4,004 | 6,026 | 1.505 |
| `LD B,[X]; NOP; ADD A,B; DJNZ` (no hazard) | 4,004 | 5,027 | 1.255 |

The closed form gives N (b + 2) = 5,000 plus about 7 for the setup and exit: **about 5,007**. The measurement is 5,027, so the model is short by 20 cycles, 0.4 per cent. The listing shows 7 instruction-cache misses and 1 data-cache miss; the run has 2 wait states, the default (the same loop under `tern run --bare`, with one setup instruction less, took 5,023 cycles for 4,003 instructions). The 8 misses wait for the bus, 2 to 3 cycles each, and that is about the 20; I did not trace them one by one. The difference between the two variants is **999 cycles**: one stall per round for 999 rounds (the listing says `loadUseStalls=999`). The model, with S = 999, gives 5,007 + 999 = 6,006, and the measured 6,026 differs from it by the same 20.

Two lessons:

1. **Order matters.** Moving one independent instruction between the load and its use saves 16.6 per cent of the cycles (999 of 6,026) with no change to the result.
2. **The rest is small.** After the model has accounted for the jump and the hazard, 0.4 per cent is left.

## From cycles to time

The time is cycles × clock period. The board's crystal gives 5 MHz, a period of 200 ns. The timing analysis (`docs/hardware/timing.md`, `board.md`) finds a **minimum period** of 189.1<!--=board.ns--> ns (5.29<!--=board.mhz--> MHz) with ripple adders and 152.5<!--=fast.ns--> ns (6.56<!--=fast.mhz--> MHz) with carry-select adders, so the 5 MHz clock leaves 8 per cent of margin on the slower design.

| Program | CPI | Instructions per second at 5 MHz |
|---|---|---|
| No pipeline (CFG 0) | 5 | 1.0 million |
| Loop with a hazard in every round | 1.505 | 3.32 million |
| Same loop, reordered | 1.255 | 3.98 million |
| Ideal (CPI 1) | 1 | 5.0 million |

The speed-up of the pipeline for the reordered loop is 5 / 1.255 = **4.0**; this compares two different programs (the 5 cycles per instruction are the documented figure for CFG 0), so it is an estimate, not a measurement of one program run both ways.

A faster adder buys a faster clock, not a different CPI: carry-select adders raise the allowed clock from 5.29<!--=board.mhz--> to 6.56<!--=fast.mhz--> MHz (+24 per cent) and cost 2.8 times the transistors of the adder alone (chapter 5). The board does not run faster unless its crystal is changed, because the clock is a given.

> **And in binary?** Today's processors face the same trade and solve it differently. Their pipelines are much longer (some ten to twenty stages and more) so that each stage is short and the clock fast, and they pay with a branch that is wrong, which empties a long pipeline. So their predictors are far better than 27 counters: they remember the history of many branches and look it up with a hash. They do not take their clock from a crystal of their own speed: a crystal of some tens of MHz is multiplied by a circuit (a PLL) to some GHz, and the clock speed changes with the load. The T18's pipeline is five stages, its crystal is its clock, and its guess is a counter of one trit: it is a model to understand, and not a design that would compete.

## The branch predictor as a machine

Per `processor.md`: 27 counters, each one trit, chosen by the low three trits of the jump's address. A counter says − (not taken lately), 0 (no history) or + (taken lately). The guess is the counter's sign when it is not 0, and the direction (backward jumps are guessed taken) when it is 0. After the jump is settled the counter becomes sign(old + outcome), with outcome +1 for taken and −1 for not taken.

This is a **3-state saturating counter**. `tools/book-models/predictor.mjs` simulated it on branch patterns (this is a computation from the rule in the document, **not a measurement on the board**):

| Branch pattern | Branches | Wrong guesses | Rate |
|---|---|---|---|
| Loop of 10 rounds, run once | 10 | 1 | 10 % |
| Loop of 10 rounds, run 100 times | 1,000 | 100 | 10 % |
| Loop of 2 rounds, run 100 times | 200 | 100 | 50 % |
| Always taken, 1,000 times, backward | 1,000 | 0 | 0 % |
| Always taken, 1,000 times, forward | 1,000 | 1 | 0.1 % |
| Never taken, 1,000 times, forward | 1,000 | 0 | 0 % |
| Alternating taken, not taken, backward | 1,000 | 500 | 50 % |
| Alternating, forward | 1,000 | 1,000 | 100 % |
| Taken, taken, not taken, repeated | 999 | 333 | 33 % |

Reading the table:

- **A loop is wrong once per exit.** After the exit the counter goes from + to 0, and 0 plus "backward" says taken again, so the first round of the next run of the loop is guessed right. One wrong guess per loop: at 2 empty slots against 1, a loop of N rounds costs one extra slot per run.
- **Alternation is the worst case:** 100 per cent wrong on a forward branch (the counter and the direction fight each other). A saturating counter is a weak guess for a pattern with period 2.
- The counters are indexed by 3 trits, so two branches whose addresses agree in their low three trits **share** a counter and can disturb each other (aliasing). 27 counters are not many for a large program.

## Exercises

1. (College) A loop has 5 body instructions and a `DJNZ`, runs N = 200 rounds, setup s = 2. Predict the cycles with the closed form and the CPI.
2. (College) In the 1,000-round loop above, moving an instruction removed the stall. How many cycles per round did the loop cost before and after? (Use the measured values.)
3. (College) The machine runs at 5 MHz. How long, in milliseconds, do 5,027 cycles take?
4. (Advanced) Suppose 10 per cent of the instructions of a program are `MUL` (20 cycles each in Execute) and all others cost 1.255 cycles. What is the CPI? If the multiply took 10 cycles, what would the speed-up be? (This is a made-up program to show the arithmetic of Amdahl's law.)
5. (Advanced) Show with the counter rule that a backward loop of 2 rounds run again and again has 1 wrong guess per run, and so the rate of 50 per cent in the table.
6. (Advanced) A data-cache miss with 3 wait states: how many stall cycles does the table give? Check with the formula 2W − 1.

## Answers

1. b = 5, N = 200, s = 2: cycles = 200 · 7 + 2 + 4 = 1,406. Instructions = 2 + 200 · 6 + 1 = 1,203. CPI = 1,406 / 1,203 = 1.169.
2. Before: 6,026 / 1,000 = 6.03 cycles per round; after: 5.03. The body is 3 instructions and a `DJNZ`: 4 cycles plus the empty slot = 5, plus 1 for the stall before.
3. 5,027 × 200 ns = 1,005,400 ns = 1.005 ms.
4. CPI = 0.9 × 1.255 + 0.1 × 20 = 1.1295 + 2.0 = 3.13. With a 10-cycle multiply: 1.1295 + 1.0 = 2.13. Speed-up = 3.13 / 2.13 = 1.47. Even though the multiply is halved, 10 per cent of the instructions give 64 per cent of the time (2.0 of 3.13), the rest of the speed-up is limited by what is not multiply.
5. The branch is backward. The counter starts at 0: first guess taken (direction), outcome taken: counter = sign(0 + 1) = +. Second guess taken, outcome not taken (the exit): wrong; counter = sign(+ + −) = 0. Next run: back at the start state. One wrong guess per run of 2 branches.
6. The table gives 5. The formula: 2 × 3 − 1 = 5 ✓.
