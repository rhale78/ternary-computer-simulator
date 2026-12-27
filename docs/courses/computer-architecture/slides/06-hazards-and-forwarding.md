# Lesson 6: hazards and forwarding

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

Instructions in a pipeline overlap, but they still depend on each other. A **hazard** is a place where the overlap would give a wrong answer. This lesson shows the data hazard, the two cures (forwarding and waiting), and a cure that is free: reorder the code. Quiz 3 is this week.

> **Notes.** Reading: [Part 4, chapter 7](../../../book/4-machine/07-hazards-caches-guard-traps.md), "Data hazards and forwarding". Lab: [Lab 6](../labs/06-hazards.md). The three kinds of hazard in textbooks are structural, data and control. This lesson is data; control is lesson 7; structural (two stages want the bus) comes back in lesson 10.

## Try it first

Three `ADD`s, each on the result of the one before (`alu-chain-dependent.asm`), against three `ADD`s on three different registers (`alu-chain-independent.asm`). Run both with CONFIG 121. Which is faster?

> **Notes.** They take the same time: 5,024 cycles. That is the surprise of the lesson: the dependence costs nothing **when forwarding is on**.

## The hazard

```text
ADD A, A, 1       Execute: computes A at the end of this cycle
ADD A, A, 1       Decode:  reads A now ... the old value
```

The first instruction writes A in **Writeback**, three stages later. The second reads A in **Decode**. Without help, the second would read the old A. Three ways out:

| Cure | What it does | Cost |
|---|---|---|
| Wait (stall) | the second instruction waits until A is written | cycles |
| Forward | take the result from the end of Execute, not from the register file | wires and a selector in front of the ALU |
| Reorder | put an independent instruction in between | the compiler's or your effort |

> **Notes.** The T18 does the second and falls back on the first in one case (next slide).

## Measured: what forwarding is worth

| Program (4,004 instructions) | FWD on (121) | FWD off (118) |
|---|---|---|
| three dependent ADDs per round | 5,024 | 9,020 |
| two dependent ADDs and one independent | 5,024 | 7,022 |
| three independent ADDs per round | 5,024 | 5,024 |

- With forwarding, dependence is **free**: same 5,024.
- Without it, an instruction waits in Decode until the one that makes its value has reached Writeback: **2 cycles** when the maker stands directly in front of it, **1** when one instruction lies between, none from two on.
- The chain of three costs 2 + 2 + 0 = **4 per round** (3,996 in all). The second and the third `ADD` stand directly behind their maker. The first `ADD` of the next round has the `DJNZ` and the empty slot of its jump in between, so it waits for nothing.
- Two dependent `ADD`s and one independent cost 2 per round (1,998): there is one pair.
- The independent chain does not care.

> **Careful.** The cost follows the **distance**, not the number of dependences. `ADD A, A, 1` / `ADD B, B, 1` / `ADD A, A, 1` has a distance of two and costs 1 cycle per round; with two other instructions between, nothing ([processor](../../../hardware/processor.md): "up to two cycles per dependency").

> **Notes.** The programs are in the code folder. The numbers are from `tern run --bare`.

## The case forwarding cannot fix: load-use

A load gets its value in the Memory stage, one stage **after** the ALU. The next instruction needs the value in Execute. Even a forward from the end of Memory arrives one cycle too late.

```text
LD  B, [X]       Fetch Decode Execute Memory   <- B exists here
ADD A, B                Fetch  Decode  (wait)  Execute
```

**One stall cycle**, always, however good the forwarding. The compiler's cure: put an independent instruction between the load and its use.

| Program | Cycles (CONFIG 121) | Cycles (CONFIG 118) |
|---|---|---|
| `loop-dependent.asm`: `LD`, `ADD A, B`, `NOP`, `DJNZ` | 6,032 | 7,031 |
| `loop-reordered.asm`: `LD`, `NOP`, `ADD A, B`, `DJNZ` | 5,033 | 6,032 |

Same four instructions, only the order: **999 cycles saved, one per round**.

> **Notes.** The two loops differ by one swap. The NOP is a stand-in for useful work; in real code the compiler moves a real instruction there. The 999 and the 1,000 rounds fit "one stall per round".

## Where a stall goes

A stall is not a lost instruction: it is a **bubble**. The stage in front of the stall holds, the stage behind gets an empty slot (VALID = 0). Because one instruction waits, all those behind it wait too.

```text
cycle:     1  2  3  4  5  6  7
LD  B      F  D  E  M  W
ADD A,B       F  D  D  E  M  W        D twice: the stall
DJNZ             F  F  D  E  M  W     F twice: held behind it
```

*Figure 1: one stall cycle in a load-use pair. The instruction behind is held in Fetch.*

> **Notes.** The picture is the standard textbook diagram. The film of the real machine (all stages and signals) is in Part 4 chapter 6.

## What the compiler can do

Our compiler is small. In lesson 3 we saw that the optimiser keeps variables in registers; it does **not** reorder instructions to hide load-use stalls in the code we looked at (a measurement of one function, not a guarantee). So scheduling is a place where hand-written assembly can still beat the compiler, and where the iron law's first factor stays the same while the second drops.

To find a stall in your own program: count the instruction pairs where a `LD` is followed directly by a use. Every one costs a cycle in a loop that runs 1,000 times.

> **Notes.** Be careful in class: we did not compare against a real optimising compiler. The statement is about this one.

## Summary

- A data hazard: an instruction needs a result that is not yet written.
- Forwarding takes the result early; on the T18 it makes ALU dependences free.
- A load gives its value one stage later, so a load-use pair costs one cycle even with forwarding.
- Reordering the code removes the stall: 999 cycles saved in 1,000 rounds.
- Without forwarding an instruction directly behind its maker waits 2 cycles: a chain of three costs 4 cycles per round more.

> **Notes.** Hand out Lab 6. Next week: jumps. Quiz 3 is after this lesson.

## Exercises

1. Which pairs have a hazard? `ADD A, B` / `SUB C, A`; `LD A, [X]` / `ST [Y], A`; `MOV A, 5` / `MOV B, 6`.
2. Which of those cost a cycle with forwarding on, and why?
3. Reorder this code to remove the stall: `LD A, [X]`, `ADD B, A`, `LD C, [Y]`, `ADD D, C`.
4. Why is the first value of a loop not a hazard?
5. (Harder) A `ST` stores a value that the previous `LD` has just loaded. Is there a stall?
6. (Harder) How many stalls does a `POP` followed directly by use of the register cost, if `POP A` is `LD A, [SP]+`?

## Answers

1. The first pair (A) and the second (A is the data of the store). The third has no shared register.
2. With forwarding on, the first costs nothing (an ALU result is forwarded). The second is a load followed directly by a use of the same register: one stall cycle, see answer 5.
3. `LD A, [X]`, `LD C, [Y]`, `ADD B, A`, `ADD D, C`: the second load sits between the first load and its use.
4. Nothing before it writes the register it reads.
5. Yes, one cycle. The store picks up B in Execute, as an `ADD` would, although it needs it only in Memory; the T18 has no forward into the Memory stage. Measured with five instructions per round: `LD B, [X]`, `ST [Y], B`, `NOP`, `NOP`, `DJNZ` takes 9 cycles per round, and `LD B, [X]`, `NOP`, `ST [Y], B`, `NOP`, `DJNZ` takes 8. Be careful with four instructions per round: `LD`, `ST`, `NOP`, `DJNZ` takes 8,026 cycles and `LD`, `NOP`, `ST`, `DJNZ` 6,028, which is **2** per round. Only one of the two is the load-use stall. The other comes from the place of the store. A store always goes to memory and waits 2 cycles for the bus (W = 2). Directly in front of `DJNZ`, one of these cycles falls into the empty slot of the taken jump, which was lost in any case. The second loop changed two things at once.
6. `POP A` is a load, so one stall if the next instruction uses A.
