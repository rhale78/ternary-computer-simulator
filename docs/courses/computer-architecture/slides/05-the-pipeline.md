# Lesson 5: the pipeline, switch by switch

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

The five switches of the machine let you turn the pieces of a fast processor on one at a time. This lesson measures what each one buys on one program, and finds out that the first switch buys less than you would think.

> **Notes.** Reading: [Part 4, chapter 7](../../../book/4-machine/07-hazards-caches-guard-traps.md), the section "The CFG switches", and [Part 6, chapter 7](../../../book/6-deep/07-pipeline-performance-model.md). Lab: [Lab 5](../labs/05-switch-by-switch.md).

## Try it first

`config-loop.asm` runs 1000 rounds of four instructions. Run it with `.equ CONFIG, 1` (only the pipeline) and with `.equ CONFIG, 40` (pipeline, forwarding, predictor and instruction cache). Which is faster, and by how much? Guess, then run.

> **Notes.** 40 = PIPE 1 + FWD 3 + BP 9 + ICACHE 27. The switch values add up: the table on the next slide has all of them.

## The switches

| Switch | Value | What it turns on |
|---|---|---|
| PIPE | 1 | overlap the five stages |
| FWD | 3 | forwarding: a result goes straight to the next instruction |
| BP | 9 | the branch predictor |
| ICACHE | 27 | the instruction cache |
| DCACHE | 81 | the data cache |
| GUARD | 243 | the page guard (lesson 12) |
| MAP | 729 | virtual addresses (lesson 12) |

The machine starts with all of the first five on: **121**. A program writes `MTS CFG, reg`. A switch is on only when its trit is **+**. CFG 3 is FWD alone, and CFG 122 is not "121 and one more": in balanced ternary 122 = 243 − 121, which is GUARD on and all five others at −. Both run exactly like CFG 0.

> **Notes.** Measured on `config-loop.asm`: CFG 0, 3 and 122 all take 30,036 cycles. The reason for 3: without overlap an instruction has gone through Writeback before the next one is fetched, so there is never a result to forward; FWD, and BP as well, have nothing to do without PIPE. The caches do work without PIPE: CFG 120 (both caches, FWD and BP, no PIPE) takes 20,044 cycles. The reason for 122: write it in trits, + − − − − −. A student who adds 1 to 121 has not turned on "one more thing"; the carry has turned five switches off. The instruction set page says "+ is on" for every trit of CFG.

## The ladder, measured

Program `config-loop.asm`: 4,006 instructions.

| CONFIG | Switches on | Cycles | CPI |
|---|---|---|---|
| 0 | none | 30,036 | 7.50 |
| 1 | PIPE | 18,020 | 4.50 |
| 4 | PIPE, FWD | 18,020 | 4.50 |
| 13 | + BP | 18,023 | 4.50 |
| 40 | + ICACHE | 7,031 | 1.76 |
| 121 | + DCACHE | 5,033 | 1.26 |

Each row adds one switch to the one above. Look where the big steps are: **PIPE (−40 %) and ICACHE (−61 %)**. FWD and BP give nothing yet, and DCACHE gives −28 % on top of that.

> **Notes.** The shape is the lesson. Ask: why does forwarding not help in row 4? Answer on the next slide.

## Why the first switch buys so little

With the instruction cache off, every instruction is fetched from memory. A bus transaction costs 1 + W cycles, with W = 2 on the board: **3 cycles**. The pipeline can start one instruction per cycle, but the fetch stage can only deliver one every 3 cycles, and it is the slowest stage.

```text
Fetch     |I1 I1 I1|I2 I2 I2|I3 I3 I3|...      one instruction per 3 cycles
Decode          |I1|        |I2|
```

For this program: 4,006 instructions × about 4.5 cycles. The loop has a load as well, which also needs the bus: every `LD` costs 3 more.

That is why the next switch, the instruction cache, matters more than forwarding: **a pipeline is only as fast as the slowest stage**, and here the slowest stage is memory.

> **Notes.** The picture is schematic and not a trace. The real trace is in the book's film at the start of Part 4 chapter 6. Keep it light: the point is "one stage waits, all wait".

## Taking one switch away

All on is 5,033. Take one away:

| CONFIG | Off | Cycles | Cost of removing it |
|---|---|---|---|
| 121 | nothing | 5,033 | |
| 118 | FWD | 6,032 | +999 |
| 112 | BP | 6,031 | +998 |
| 94 | ICACHE | 15,026 | +9,993 |
| 40 | DCACHE | 7,031 | +1,998 |
| 109 | FWD and BP | 7,030 | +1,997 |

**Each part is worth a different amount, and they are not independent**: with the instruction cache off, the forwarding was not worth anything (row 4 of the last table); with it on, forwarding saves 999 cycles, one per round.

> **Careful.** This is one program. A different program has a different ladder: lessons 6 to 9 each pick a program where one switch matters most.

## MUL and DIV: the stage that is too big

`MUL`, `MULH`, `DIV` and `MOD` take **20 cycles in Execute**, and everything behind them waits. The multiplier is 346 gates, a fifth of Execute. A one-cycle multiplier would be much bigger, or much slower in clock. A designer chooses a number of cycles.

| Program | Cycles |
|---|---|
| `cyc-timer.asm`: 100 rounds of `MUL` and `DJNZ`, timed with `MFS CYC` | 2,204 |

That is 22 cycles per round: 20 for the `MUL` and about 2 for the rest.

> **Notes.** The program is in the code folder (lesson 13 uses its `MFS CYC` timing in detail). The 2,204 is the number the program put in E.

## The cost model of the book

For a program the book counts: cycles = instructions + 2 (fill and drain) + empty slots for jumps + stalls for load-use + wait cycles of memory. At 0 wait states and with everything on, a loop of N rounds with b instructions costs about N (b + 2) + s + 4 (Part 6, chapter 7). The model is a tool: **predict, then measure, then find out why they differ**.

> **Careful.** The book's numbers were measured at 0 wait states. `tern run --bare` has 2 (3 cycles per bus transaction) and no option for another number, so absolute cycle counts differ from the book's tables. The shape of every result is the same. To get the book's numbers: `tern export verilog -o out --program file.asm --waits 0 --cfg 121` runs the program on the gate-level board with 0 wait states and writes the count as `CYCLES` into `out/file.expected.txt` (the program must end with `HLT`). On the page of the simulator the settings have "Wait states, 0 to 8".

## Summary

- Five switches: PIPE 1, FWD 3, BP 9, ICACHE 27, DCACHE 81. All on is 121.
- On `config-loop`: no overlap 30,036 cycles, all on 5,033. The biggest steps are the pipeline and the instruction cache.
- A pipeline is limited by its slowest stage; here that is memory.
- Removing a part costs a different amount from adding it: the parts depend on each other.
- MUL and DIV occupy Execute for 20 cycles.

> **Notes.** Hand out Lab 5. Next: hazards (lesson 6).

## Exercises

1. Compute the CPI for CONFIG 94 (no instruction cache) from the table.
2. Which two switches give together the largest gain from CONFIG 1? Use the first table.
3. A student turns on CFG 3 and says "forwarding is on". Is it? What does the machine do?
4. By how much would the cost of the fetch per instruction (3 cycles) drop if W were 0? What would then limit the pipeline?
5. (Harder) Why is the gain of DCACHE (−28 % of the total) smaller than the gain of ICACHE?
6. (Harder) Predict the cycles of `config-loop.asm` with CONFIG 121 if a `MUL` were added to the loop. Then try it.

## Answers

1. 15,026 / 4,006 = 3.75.
2. ICACHE (from 18,020 to 7,031: −61 %) and then DCACHE; BP and FWD give nothing in this program.
3. The switch is on, but it has nothing to do. Without PIPE each instruction has left Writeback before the next is fetched, so every register is already written when it is read. CFG 3 takes the same cycles as CFG 0 (30,036 for `config-loop`).
4. One cycle instead of 3. Then the ALU and Execute (and the 20 cycles of MUL) limit it, and the loops and load-use stalls become visible.
5. The loop makes 1,000 loads against 4,006 instruction fetches, and a hit saves about 2 cycles (the 3-cycle bus transaction becomes 1 cycle). Removing the instruction cache cost 9,993 cycles, removing the data cache 1,998.
6. 5,033 + 1,000 × 20 = about 25,000: one more instruction and 19 more cycles for the MUL in every round. Measured with `MUL B, B` after the `ADD`: 25,031 cycles.
