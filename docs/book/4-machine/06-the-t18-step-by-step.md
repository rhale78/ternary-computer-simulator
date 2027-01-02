# 6. The T18, step by step

**Level:** School (12 to 17), College for the boxes marked *Exactly*.
**You need:** chapters 4 and 5 (registers, ALU), and Part 1, chapter 5 ("what a computer is").
**You will have:** the life of one instruction from memory to register, and a film of a real loop, cycle by cycle, that you can read.

## The simple story

Think of a kitchen with five cooks in a row. One fetches the order slip, the next reads it, the next cooks, the next carries things to or from the pantry, the last puts the dish on the table. If each dish waited until the one before had left the kitchen, four cooks would stand idle at any time. So all five work at once, each on a **different** dish. This is a **pipeline**. When it runs smoothly, one dish leaves every moment even though each dish takes five moments from start to finish.

The T18 is that kitchen. The five stages:

| # | Stage | The question it answers | Path in the design |
|---|---|---|---|
| 1 | **Fetch** | what is the next instruction? | `u1/core/fetch` |
| 2 | **Decode** | what does it mean, and which registers does it need? | `u1/core/decode` |
| 3 | **Execute** | do the arithmetic, compare, decide a jump | `u1/core/execute` |
| 4 | **Memory** | read or write memory (only loads, stores, ports) | `u1/core/memory` |
| 5 | **Writeback** | put the result in a register | `u1/core/writeback` |

Between two stages there is a **pipeline register** that holds what one stage has finished until the next picks it up at the clock edge. A slot that holds no instruction is a **bubble**.

> **Stop here** if you like: the idea is five stages working on five instructions at once, with bubbles where there is nothing to do.

## What an instruction looks like

An instruction is 1, 2 or 3 **trytes** (a tryte is 9 trits). The first tryte has four fields:

| Trits | 8 | 7 to 4 | 3 to 2 | 1 to 0 |
|---|---|---|---|---|
| Field | form | op | rd | rs |

* **op** (−40 to 40) says what to do: ADD, MOV, LD, ...
* **rd** and **rs** (−4 to 4) name two registers (chapter 5).
* **form** says how long the instruction is: `R` (−) has registers only; `I` (0) has a 9-trit constant in the next tryte; `L` (+) has an 18-trit constant in the next two.

The length is therefore 2 + form: 1, 2 or 3 trytes. The nice trick is that this top trit goes straight into the carry input of the adder that computes PC + 2: the next address costs the same whatever the length.

Here is a real instruction taken apart. `ADD A, B, 42` is stored as the two trytes `487` and `42`:

```
487 = 0 × 6561 + 6 × 81 + 0 × 9 + 1
        form I     op = 6 (ADD)   rd = A (0)   rs = B (1)        constant 42 in the next tryte
```

So it means: A = B + 42. (Forms I and L read "rd = rs op constant"; form R reads "rd = rd op rs".) Check it yourself with exercise 2.

## The five stages

### 1. Fetch

The **program counter** (PC) holds the address of the next instruction. Fetch reads **three trytes at once** (27 trits) from the instruction cache, because it cannot know the length before it has seen the first tryte. It adds 2 + form to get the next PC.

Five things can change the PC, and the oldest wins: the next address in the row, the predictor's guess for a jump (chapter 7), a jump that Execute has settled, the return address read by RET, and a trap vector. After a reset the PC is −1,594,323, the middle of the ROM, which is −3¹³.

### 2. Decode

The first tryte always has the same layout, so the register numbers go straight to the register file while a **control table** works out what the op means. The table turns (op, form) into 27 yes/no or ternary signals ("which ALU operation", "write rd", "this is a load", "this is a jump", ...). A constant is widened to 18 trits with zeros: balanced numbers have no sign trit to copy.

### 3. Execute

This is where the work is done: the ALU and the multiplier (chapter 5), the comparison of a jump's condition with the flags, the special registers, and the discovery of every error (illegal op, division by zero, a forbidden instruction). The flags are written at the end of Execute and read here by the next jump, so a jump right behind a `CMP` always sees the right flags.

### 4. Memory

Only loads, stores and port instructions do anything here. One trit, ACCESS, says read (+), nothing (0) or write (−). The data cache or the bus answers with READY; until then the instruction waits, and so does everything behind it. This is also where the **page guard** checks the address (chapter 7).

### 5. Writeback

The result goes to the register file. A second write port writes a **stepped address** back to its base register: that is how `PUSH`, `POP`, `CALL` and `RET` change SP and do their memory access in one pass.

> **Exactly (College).** Counts from the elaborated design: Fetch 254 gates, Decode 254, Execute 1,702<!--=u1/core/execute.gates--> (ALU 835, multiplier 383), Memory 162, Writeback 19 (the board with ripple adders, `tern bench --sizes`, 2026-12-31). The whole chip has 5,031 gates (5,078 when its bus drivers are counted, too), 1,506 flip-flops and 159,520 transistors (with ripple adders); the page guard alone has 47,034<!--=u1/core/guard.transistors--> of those transistors ([processor.md](../../hardware/processor.md)).

## A film of a real loop

Here is a three-instruction program and the film of its run on the gate-level board, taken from [processor.md](../../hardware/processor.md) where the gate simulator produced it (0 wait states, all switches on). `tern run --bare` has 2 wait states and shows 22 cycles for this program, not the 14 of the film; `tern export verilog -o out --program loop.asm --waits 0 --cfg 121` runs it with 0 wait states and writes `CYCLES 14` into `out/loop.expected.txt`. Each row shows what each stage holds after one clock edge; a dash is a bubble.

```
_start:  MOV A, 3
loop:    NOP
         DJNZ A, loop
         HLT
```

```
cyc | Fetch | Decode | Execute | Memory | Writeback | notes
  1 | NOP | MOV A, 3 | - | - | - | I$ Miss, bus Fetch
  2 | DJNZ A, -1594321 | NOP | MOV A, 3 | - | - | I$ Miss, bus Fetch
  3 | - | DJNZ A, -1594321 | NOP | MOV A, 3 | - | predict taken, I$ Miss, bus Fetch
  4 | NOP | - | DJNZ A, -1594321 | NOP | MOV A, 3 | fwdA=Writeback, I$ Hit, RETIRE
  5 | DJNZ A, -1594321 | NOP | - | DJNZ A, -1594321 | NOP | I$ Hit, RETIRE
  6 | - | DJNZ A, -1594321 | NOP | - | DJNZ A, -1594321 | predict taken, I$ Hit, RETIRE
  7 | NOP | - | DJNZ A, -1594321 | NOP | - | I$ Hit
  8 | DJNZ A, -1594321 | NOP | - | DJNZ A, -1594321 | NOP | I$ Hit, RETIRE
  9 | - | DJNZ A, -1594321 | NOP | - | DJNZ A, -1594321 | predict taken, I$ Hit, RETIRE
 10 | - | - | DJNZ A, -1594321 | NOP | - | wrong path, redirect->-1594318, I$ Hit
 11 | HLT | - | - | DJNZ A, -1594321 | NOP | I$ Hit, RETIRE
 12 | ILL | HLT | - | - | DJNZ A, -1594321 | I$ Miss, bus Fetch, RETIRE
 13 | - | ILL | HLT | - | - | redirect->-1594317, I$ Miss, bus Fetch
 14 | - | - | - | HLT | - | 
cycles=14 instructions=7 cpi=2.00 hazardStalls=0 muldivStalls=0 memStalls=0 redirects=2 I$ hit/miss=8/5 D$ hit/miss=0/0
```

How to read it. Pick `MOV A, 3` and follow it diagonally: Decode in cycle 1, Execute in 2, Memory in 3, Writeback in 4. Pick `DJNZ`: the first copy goes Fetch (2), Decode (3), Execute (4), Memory (5), Writeback (6). Each instruction moves one box to the right per cycle.

| Cycle | What happens |
|---|---|
| 1 to 3 | The pipeline fills. The three fetches miss the instruction cache (`I$ Miss`) and read the bus. |
| 3 | `DJNZ` is in Decode. The predictor says "taken" (a backward jump is a loop). Fetch is redirected, so the slot behind the DJNZ is empty. That is the one bubble of a correct guess. |
| 4 | `fwdA=Writeback`: the DJNZ needs A, but `MOV A, 3` has not yet written it back. Execute takes the value straight from Writeback. No stall. |
| 4 to 9 | Two more passes of the loop. Each pass is `NOP`, `DJNZ`, one bubble: 3 cycles for 2 instructions. |
| 10 | The third `DJNZ` finds A = 0, so it does not jump. The guess "taken" was wrong: `wrong path, redirect->-1594318`. |
| 11 to 14 | Two bubbles pass through Execute while `HLT` is fetched. Fetch has read past the HLT and finds an `ILL` (all-zero memory is op 0, illegal), but that is thrown away once the HLT leaves. |

Totals: **14 cycles for 7 instructions, 2.00 cycles each**; two redirects; instruction cache 8 hits and 5 misses.

Honest note: without the pipeline the same program needs 38 cycles (5.43 each, see chapter 7). The pipeline buys about a factor of 2.7 here, and it never gets to the ideal 1.0 because of the guess, the bubbles and the first cache misses.

## Try it

1. Run the program on the simulator's pipeline view (Part 2) and watch the colours move to the right.
2. `tern run --bare prog.asm --trace` prints the instructions *in program order*, the film above prints them *by stage*. Compare.

## Exercises

1. Which of the five stages does `ADD A, B` use for real work? Which does it only pass through?
2. Decode the two trytes `487 42` yourself, with the formula `tryte = form × 6561 + op × 81 + rd × 9 + rs`. What does `-5993` (one tryte) decode to? (Table in [instruction-set.md](../../hardware/instruction-set.md): form R is −1.)
3. In the film, why does `MOV A, 3` need to wait for no one, but `DJNZ A, loop` in cycle 4 reads A from Writeback?
4. (College) The film shows 3 cycles per loop pass for 2 instructions. If the predictor were perfect, would it be fewer? Where does the third cycle come from?
5. (College) A program has 1,000 instructions and no jumps or loads. How many cycles do five stages need, ignoring the cache? How many would an unpipelined machine with five cycles per instruction need?

## Answers

1. Fetch, Decode, Execute and Writeback do work (read, decode, add, write the result); Memory only passes it through (the table of chapter 7 says ACCESS = 0 for ADD).
2. 487 = 0 × 6561 + 6 × 81 + 0 × 9 + 1: form I, op 6 = ADD, rd = A, rs = B, so `ADD A, B, 42`. −5993 = −6561 + 568 = −6561 + 7 × 81 + 0 × 9 + 1: form R, op 7 = SUB, rd = A, rs = B: `SUB A, B`.
3. `MOV A, 3` has only a constant, nothing is read. The DJNZ reads A, which MOV only writes in Writeback (cycle 4); forwarding hands the value over from the Writeback stage in the same cycle.
4. No. A taken jump costs one empty slot even when the guess is right, because the target is only known in Decode, one stage after the Fetch of the following address. That slot is the third cycle.
5. 1,000 + 4 = 1,004 cycles (the first instruction takes 5 and each later one adds 1). The unpipelined machine needs 5,000. About a factor of 5.
