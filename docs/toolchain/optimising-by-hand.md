# Optimising by hand

For advanced students. This page says what an instruction costs on the T18, what makes the pipeline wait, and how to use `DJNZ`, `BR3`, auto-increment addressing and powers of three to write faster loops. Every number was **measured** on the machine model; the page says how. The instructions are on [instruction-set.md](instruction-set.md), the circuits behind the stalls on [../hardware/processor.md](../hardware/processor.md), and what the compiler already does for you on [compiler-inside.md](compiler-inside.md#every-optimisation-before-and-after).

Contents: [How the numbers were made](#how-the-numbers-were-made) · [What the switches do](#what-the-switches-do) · [What one instruction costs](#what-one-instruction-costs) · [What stalls the pipeline](#what-stalls-the-pipeline) · [Techniques](#techniques) · [Writing C that compiles well](#writing-c-that-compiles-well) · [A checklist](#a-checklist)

## How the numbers were made

- The machine model is the one the simulator uses: `FastEngine` with exact timing ([../simulator/engines.md](../simulator/engines.md)), a 5 MHz clock, and **2 wait states** on every memory access (the default of the model). A throwaway program assembled each test loop with the real assembler, ran it on `Computer` and read the cycle counter.
- "Cycles per round" is the **difference** between a run of 1,200 rounds and one of 200 rounds, divided by 1,000, so that start-up and the end are not counted. The loops are in the text; `N` stands for the number of rounds.
- "Per instruction" numbers use the same trick with 8 and 16 copies of the instruction in the loop body.
- `CFG` is the setting of the five switches ([instruction-set.md](instruction-set.md#special-registers)): `PIPE` 1, `FWD` 3, `BP` 9, `ICACHE` 27, `DCACHE` 81. The columns of the tables use these values:

| `CFG` | 0 | 1 | 4 | 13 | 40 | 121 |
|---|---|---|---|---|---|---|
| switches on | none | pipeline | + forwarding | + prediction | + instruction cache | + data cache (all) |

and, for the second set of tables, which turn the caches on first:

| `CFG` | 108 | 109 | 112 | 121 |
|---|---|---|---|---|
| switches on | both caches | + pipeline | + forwarding | + prediction (all) |

`os/samples/SPEED.C` measures the same effects from inside TernDOS. This is its output, compiled with `tern cc` and run on the machine:

```text
Clock cycles for one round. Each column switches one more feature on.

                      nothing  I-cache  D-cache pipeline  forward  predict
an empty loop            21.4     15.4     15.3      7.2      5.1      4.1
a chain of sums          49.5     35.5     35.4     17.2      9.2      8.2
adding up memory         37.5     27.5     25.4     11.2      8.2      7.2
an if, always true       42.5     30.4     30.4     10.2      8.2      7.2
an if, by chance         40.9     29.9     27.8     10.7      9.7      8.9
```

The columns of SPEED.C are cumulative in the order I-cache, D-cache, pipeline, forward, predict. `tern bench` measures something else: how fast the **simulator** runs on the host, not how fast a program runs on the T18:

```text
engine                         instructions/s         cycles/s  cycles/instr
fast, exact timing                121,805,771      388,500,468          3.19
fast, simple timing               377,892,735      377,892,735          1.00
gates, ripple-carry adder              45,346          144,882          3.20
gates, carry-select adder              46,562          148,733          3.19
transistors                            22,031           70,508          3.20
```

(The speeds depend on the host computer and on what else it is doing. The column `cycles/instr` describes the benchmark program: the exact-timing engine and the gate-level engines agree on it, 3.19, and 3.20 for the transistor model.)

## What the switches do

```mermaid
flowchart LR
    F[Fetch] --> D[Decode] --> E[Execute] --> M[Memory] --> W[Writeback]
    D -. "prediction: guess the target" .-> F
    E -. "jump settled: correct the guess" .-> F
    M -. "load value arrives" .-> E
```

The T18 has five stages ([../hardware/processor.md](../hardware/processor.md)). Without the pipeline switch an instruction goes through all five before the next one starts. Each switch removes one kind of waiting:

| Switch | Removes |
|---|---|
| `ICACHE` | the memory time of every instruction fetch |
| `DCACHE` | the memory time of loads that hit; stores still go to memory |
| `PIPE` | the idle stages: several instructions are in flight at once |
| `FWD` | waiting for a result that is one or two instructions ahead (all but a load) |
| `BP` | most of the cost of a taken jump, if the guess is right |

The order matters, because memory time can **hide** the others: with both caches off, every fetch waits for the bus, so a hazard that costs one cycle is lost in three cycles of waiting. Compare the two tables:

| Loop (cycles per round) | 0 | 1 | 4 | 13 | 40 | 121 |
|---|---|---|---|---|---|---|
| `ADD A, 1` + `DJNZ` | 14 | 9 | 9 | 9 | 3 | 3 |
| four `ADD` + `DJNZ` | 35 | 18 | 18 | 18 | 6 | 6 |

Going from `CFG` 1 to 4 to 13 (forwarding, prediction) changes nothing here, and going from 13 to 40 (the instruction cache) removes two thirds of the time. With the caches on first (second table), the pipeline matters:

| Loop (cycles per round) | 108 | 109 | 112 | 121 |
|---|---|---|---|---|
| `ADD A, 1` + `DJNZ` | 10 | 4 | 4 | 3 |

## What one instruction costs

Each row is one instruction repeated, measured in cycles for **one copy** (8 and 16 copies in a loop, difference divided by 8 per round). `B` = 7, `C` = 3, `X` = 3000 (the load and store hit the data cache after the first round).

| Instruction | `CFG` 0 | `CFG` 40 | `CFG` 108 | `CFG` 121 |
|---|---|---|---|---|
| `NOP`, `MOV B, C`, `ADD B, C` (1 tryte) | 7 | – | – | 1.02 |
| `ADD B, 1` (2 trytes) | 7 | 1.02 | 5.02 | 1.02 |
| `SHL B, 2` | 7 | – | – | 1.02 |
| `ADD B, C, 100000` (3 trytes) | 7 | – | – | 1.02 |
| `LD B, [X]` | 9 | 3.03 | 5.02 | 1.02 |
| `LDT B, [X]` | 9 | – | – | 1.02 |
| `ST [X], B` | 9 | 3.03 | 7.02 | 3.03 |
| `PUSH B`, `IN B, 103` | 9 | – | – | 3.03 |
| `MUL B, C`, `MULH B, C`, `DIV B, C` | 26 | – | – | 20 |
| a taken `JMP.I` or `JEQ` to the next instruction | 7 | – | – | 2.02 |

A dash means that the combination was not measured. (The ".02" and ".03" are start-up effects that the difference of the two runs does not cancel exactly; read 1.02 as 1 and 3.03 as 3.) Things to see:

- With the pipeline and the caches on, ordinary instructions take **1 cycle**, whatever their length.
- A **store costs 3 cycles**, also with the data cache on: a store always goes to memory. A load that hits the cache costs 1. `PUSH` and port instructions go to memory too.
- `MUL`, `MULH`, `DIV` and `MOD` take **19 extra cycles** (`MulDivCycles = 19` in `TimingModel.cs`): one per trit of the operand and one to finish. The 20 above is 1 + 19.
- A **taken jump** takes 2 cycles even when the predictor guesses right: one empty slot. `DJNZ` is a jump, so a loop of `DJNZ` costs its body plus 2 per round. The next section tells what a wrong guess costs.

## What stalls the pipeline

| Cause | Cost | How to see it |
|---|---|---|
| A **load-use** hazard: the instruction right after a load needs the loaded register | 1 cycle | the statistic `LoadUseStalls` of the engine |
| A **taken jump**, guessed right | 1 empty slot | |
| A jump **guessed wrong** | 2 empty slots | `Mispredicted` |
| `BR3` away from the fall-through, `JMP [reg]` | 2 empty slots | |
| `RET` | 3 empty slots | |
| `MUL`, `MULH`, `DIV`, `MOD` | 19 cycles | |
| A **store**, a miss in a cache, a `PUSH`, a port access | the memory time: 1 + the wait states | `MemoryReads`, `MemoryWrites`, cache hits and misses |

(The costs of the jump cases are from `docs/hardware/processor.md`, measured there on the gate-level board.) The predictor is a table of 27 counters indexed by the low three trits of the jump's address. It only knows **taken** and **not taken**: with no history, a backward jump is guessed taken. So a loop is predicted well, and `BR3` is not predicted at all: it costs nothing only when it falls through, i.e. when the sign is 0.

The statistics for a loop of 1,000 rounds with a load-use hazard, run with all switches on:

```text
LD B, [X] ; ADD A, B ; NOP ; DJNZ E, loop     (the add uses B right after the load)
stop=Halted instructions=4004 cycles=6026 cpi=1.505
loadUseStalls=999 condBranches=1000 taken=999 mispredicted=1 icacheHit=3997 icacheMiss=7 dcacheHit=999 dcacheMiss=1 reads=1000 writes=0

LD B, [X] ; NOP ; ADD A, B ; DJNZ E, loop     (one independent instruction in between)
stop=Halted instructions=4004 cycles=5027 cpi=1.255
loadUseStalls=0 condBranches=1000 taken=999 mispredicted=1 icacheHit=3997 icacheMiss=7 dcacheHit=999 dcacheMiss=1 reads=1000 writes=0
```

The same program with the same instructions takes 1,000 cycles fewer, one per round, with the instructions in a better order. The one mispredicted jump of the 1,000 is the last round, which leaves the loop. With the engine in "simple timing" every instruction is one cycle (4004 cycles); that mode is for speed of simulation, not for study.

## Techniques

### Count with DJNZ

`DJNZ r, label` subtracts 1 from `r` and jumps if it is not zero: one instruction for the counter and the test, with no flags needed. The three ways to write the same loop, measured:

```asm
; DJNZ                    ; down with SUB            ; up with CMP
loop:  ADD A, 3           loop:  ADD A, 3            loop:  ADD A, 3
       DJNZ E, loop              SUB E, 1                   ADD E, 1
                                 JNE loop                   CMP E, N
                                                            JLT loop
```

| Loop (cycles per round) | 0 | 1 | 4 | 13 | 40 | 121 |
|---|---|---|---|---|---|---|
| `DJNZ` | 14 | 9 | 9 | 9 | 3 | 3 |
| `SUB` + `JNE` | 21 | 12 | 12 | 12 | 4 | 4 |
| up-counter with `CMP` | 28 | 15 | 15 | 15 | 5 | 5 |

`DJNZ` saves one cycle per instruction it replaces. It needs a counter that runs **to zero**: count down, and if you need the index too, derive it (`n - i`) or keep a pointer. `DJNZ` does not change the flags; the guard `TST r` / `JLE` in front of the loop handles `n <= 0` (a `DJNZ` loop entered with 0 would not stop until its counter had gone all the way round).

### Unroll

The jump that closes a loop costs 2 cycles. Repeating the body four times before the jump spreads that cost:

| Loop (cycles per round) | 0 | 1 | 40 | 121 | per `ADD` at 121 |
|---|---|---|---|---|---|
| `ADD A, 1` + `DJNZ` | 14 | 9 | 3 | 3 | 3 |
| four `ADD` + `DJNZ` | 35 | 18 | 6 | 6 | 1.5 |

Unrolling makes the program longer, which uses instruction-cache space (the cache holds a limited number of trytes). The optimiser has no unrolling step ([compiler-inside.md](compiler-inside.md#phase-6-optimisation)), so this is yours to do.

### Shifts instead of multiply and divide

A shift by `n` trits multiplies by 3ⁿ, or divides by 3ⁿ rounding to the nearest. `SHL` is one cycle; `MUL` is 20. The constants 9 and 80 and a division by 3, in a loop, measured:

| Loop body (+ `DJNZ`) | 0 | 1 | 4 | 13 | 40 | 121 |
|---|---|---|---|---|---|---|
| `MUL B, A, 9` | 33 | 27 | 27 | 24 | 22 | 22 |
| `SHL B, A, 2` | 14 | 9 | 9 | 9 | 3 | 3 |
| `MUL B, A, 80` | 33 | 27 | 27 | 24 | 22 | 22 |
| `SHL B, A, 4` + `SUB B, A` | 21 | 12 | 12 | 12 | 4 | 4 |
| `DIV B, A, 3` | 33 | 27 | 27 | 24 | 22 | 22 |
| `SGN C, A` / `MOV B, A` / `SUB B, C` / `SHR B, 1` | 35 | 18 | 18 | 18 | 6 | 6 |

`80 = 81 - 1`, so `x * 80` is `(x << 4) - x`. The division by 3 must **truncate**, like C's `/`, but `SHR` rounds to the nearest; subtracting the sign of `x` first (`x - sgn(x)`, then shift by 1) gives the truncated quotient. The four-instruction sequence above gave the same result as `DIV A, 3` for 100, -100, 8, -8, 2 and 0 (33, -33, 2, -2, 0, 0). It is slightly slower than `DIV` only when everything is switched off (35 against 33 cycles per round of the loop), and **3.7 times faster** with all switches on (6 against 22). The C compiler does all of this for constants that have at most three non-zero trits; for division by 3ⁿ it uses a longer correction.

Powers of three are the cheap case: an index into an array of entries of 9 trytes is a `SHL` by 2.

### Auto-increment

`LD B, [X]+` loads and then adds 2 to `X`; `ST [X]+, B`, `LDT`, `STT` and the pre-decrement forms `-[X]` work the same way. One instruction does the work of two. The measurements walk over 100 words, 100 times (so the data stays in the data cache; the loops are the inner loops, cycles per inner round):

| Inner loop | `CFG` 0 | `CFG` 121 |
|---|---|---|
| `LD B, [X]+` / `ADD A, B` / `DJNZ` | 23.2 | 5.05 |
| `LD B, [X]` / `ADD X, 2` / `ADD A, B` / `DJNZ` | 30.2 | 5.05 |
| `LD B, [X]+` / `ADD C, 1` / `ADD A, B` / `DJNZ` | 30.2 | 5.05 |

With everything off, the instruction you leave out saves 7 cycles. With everything on, the three loops cost the same, **5**: the first one has a load-use stall right after its load (the `ADD A, B` needs `B` at once), which takes back the cycle that the shorter loop saved. The saving appears only if you can put **useful work** between the load and its use, so that the slot a stall would waste is filled. The compiler does this itself for `*p++` and for array loops (`LD D, [C]+` in the `sum` example of [compiler-inside.md](compiler-inside.md)).

The data cache holds 2,187 trytes, and 729 with the large caches switched off. The same inner loop run once over **2,000 trytes** (1,000 words, each read once) took 7 cycles per round with everything on, not 5, because every new word is a miss:

| Loop | `CFG` 40 | `CFG` 121 |
|---|---|---|
| `LD B, [X]+` / `ADD A, B` / `DJNZ`, streaming over 1,000 words | 7 | 7 |
| the same, over 100 words repeated | | 5.05 |

Keep a working set that you reuse within the data cache, and walk through large arrays only once.

### Fill the slot after a load

Move an instruction that does not depend on the loaded value between the load and its first use. The two loops below differ only in the order of `ADD A, B` and `NOP`:

| Loop (cycles per round) | 0 | 40 | 108 | 109 | 112 | 121 |
|---|---|---|---|---|---|---|
| `LD B,[X]` / `ADD A,B` / `NOP` / `DJNZ` | 30 | 8 | 20 | 8 | 7 | 6 |
| `LD B,[X]` / `NOP` / `ADD A,B` / `DJNZ` | 30 | 7 | 20 | 7 | 6 | 5 |

The stall is visible once the pipeline is on, and not before; without the pipeline there is nothing to overlap.

### `BR3`: three-way decisions

`BR3 less, greater` decides among three targets from the sign in one instruction; the zero case falls through. Two jumps do the same (`JLT less`, `JGT greater`). The loop below sends the value of `D` through -1, 0 and 1 in turn (so each way is taken a third of the time) and adds a different number in each:

```asm
loop:   ADD   D, 1
        CMP   D, 2
        JLT   .k
        MOV   D, -1             ; D runs -1, 0, 1, -1, 0, 1, ...
.k:     CMP   D, 0
        BR3   neg, pos          ; or:   JLT neg / JGT pos
        ADD   A, 100            ; zero: falls through
        JMP   next
neg:    ADD   A, 1
        JMP   next
pos:    ADD   A, 2
next:   DJNZ  E, loop
```

| Loop (cycles per round) | 0 | 1 | 4 | 121 |
|---|---|---|---|---|
| with `BR3` | 56.0 | 16.7 | 14.0 | 12.67 |
| with `JLT` and `JGT` | 60.7 | 17.3 | 14.7 | 13.33 |
| nothing decided (zero path only) | 51.3 | 15.3 | 12.7 | 11.0 |

`BR3` saves **about 0.67 cycles per decision** here (12.67 against 13.33 with all features on, on average over the three ways). Compared with the loop that decides nothing, a decision costs 1.67 cycles with `BR3` and 2.33 with two jumps. The model charges two empty slots for a `BR3` that does not fall through ([../hardware/processor.md](../hardware/processor.md)), because the predictor only knows taken and not taken, so a `BR3` whose ways are not equally likely should have its **most common way as the zero case**, which falls through and costs no slot. The compiler uses `BR3` for `branch`, `??` and the decisions of a `switch`.

### Predicted jumps

The closing jump of a loop is predicted taken and costs one empty slot. A data-dependent `if` is predicted from the history of that jump (a table of 27 counters selected by the low three trits of the jump's address), and a wrong guess costs 2 empty slots. In `SPEED.C` (last column, all features on), an empty loop takes 4.1 cycles per round, an `if` that is always true 7.2, and an `if` with an outcome by chance 8.9.

If a branch has a random outcome and a cheap alternative, use arithmetic instead: `SETLT`, `SGN`, `ABS` and the logic instructions need no jump.

## Writing C that compiles well

The compiler does the techniques above for you, in these cases ([compiler-inside.md](compiler-inside.md)):

- `for (i = 0; i < n; i++)` where `i` is not used for anything else in the body becomes a `DJNZ` loop, with a `TST` guard before it.
- An array indexed by the loop variable becomes a walking pointer: `v[i]` becomes `LD D, [C]+`.
- `x * 9`, `x * 4`, `x / 9` and `x % 3` with constants become shifts and additions.
- `*p++` becomes a `[X]+` access.
- A constant stored in every round is loaded once before the loop.

What stops it:

| In the source | Effect |
|---|---|
| using `i` for something other than counting (`arr[j] = j * j`) | the counter stays up-counting and the loop keeps its `CMP` and `JLT` |
| a multiplication by a variable, or by a constant with more than three non-zero trits | `MUL` (20 cycles) |
| `/` and `%` by a number that is not 3ⁿ | `DIV` and `MOD` (20 cycles) |
| a call, a system call or an `asm` in the loop | `HoistConstants` leaves such loops alone; and each `RET` costs 3 empty slots |
| more live values than 7 registers | values go to the stack (loads and stores, and a store costs 3 cycles) |
| `-O0` | locals in memory, a frame, and a store for every assignment |

Measured on the example function of [compiler-inside.md](compiler-inside.md): the same `scale_sum` took **21,883** cycles at `-O0` and **3,833** optimised with all features off, **9,035** and **989** with all on, for the same 100 rounds. The instruction count fell from 2,023 to 517.

## A checklist

1. Count down to zero with `DJNZ`; guard the entry with `TST` and `JLE`.
2. Multiply and divide by powers of three, and by constants of few trits, with `SHL`, `SHR` and `ADD`.
3. Use `[X]+` and `-[X]` for walking pointers, and put independent work between a load and the use of its value.
4. Make the most common way of a `BR3` the zero way; replace unpredictable `if`s with arithmetic if you can.
5. Keep the data you reuse within the data cache and the loop within the instruction cache; avoid stores in inner loops when a register will do.
6. Measure: put `MFS A, CYC` before and after the code, or use a copy of `SPEED.C` as a model. Change one thing at a time.
