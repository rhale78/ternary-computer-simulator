# Unit 6: Memory, the clock and the registers

**Level:** School (14 to 18).
**Time:** about 60 minutes, then 25 minutes for the worksheet.
**You need:** Stage 2 units 6 and 7, unit 5.
**You will have:** a student who can explain how a trit is kept, why a clock is needed, what the registers and the ALU do, and what one instruction does to them.

```mermaid
flowchart LR
    R[Registers: SP FP Y X A B C D E] --> ALU[ALU]
    ALU --> R
    R <--> M[Memory over the bus]
    PC[Program counter] --> M
    M -- instruction --> D[Decode]
    D --> ALU
```

*Figure 1: The datapath in one picture. The T18 has nine general registers of 18 trits and a program counter.*

## The aim

A computer is a **datapath** (registers, an ALU, memory) and a **controller** (decode) that says what happens at each step. The student sees how the parts of Stage 2 fit together.

## What to say and do

1. **Keeping a trit.** A trit is kept by a circuit that listens to its own output (Stage 2 unit 6). A register is 18 of these in a row, with a wire to say "take what is on the input now". The clock says *when* (Stage 2 unit 7). Open the Lab example **A trit memory** again and change the input while the "take" switch is off. What stays?
2. **Why a clock?** Without one, the answer of an adder would be used before the carries have finished. The clock is the agreement: *look at the results only at this moment*. The clock wire has three levels and goes through four phases in each beat; the book calls it a three-phase clock ([Adders, memory and the three-phase clock](../../../book/4-machine/04-adders-memory-clock.md)).
3. **The registers.** The T18 has nine of 18 trits: `SP`, `FP`, `Y`, `X`, `A`, `B`, `C`, `D`, `E`, a program counter, and four flag trits `S`, `C`, `I`, `M` ([processor](../../../hardware/processor.md)). The programs of units 9 and 10 use `A` to `E` and `X`.
4. **The ALU** takes two operands and an operation and gives a result and the flags. Its operations are the gates of Stage 2 and the adder of unit 5, and a multiplier. After a compare, the flag `S` holds `-`, `0` or `+`: less, equal, greater. This is what `BR3` reads in unit 10.
5. Do the lesson **One instruction at a time** again, with this picture: what moves from where to where, in the instruction `ADD A, 1`?

   | Step | What happens |
   |---|---|
   | fetch | the program counter gives an address; the instruction comes from memory |
   | decode | the first tryte says what kind and which registers |
   | execute | the ALU adds 1 to `A` |
   | memory | nothing, for this instruction |
   | write back | the result goes into `A` |

   These are the five stages of the pipeline of the next unit.

> **Compare with binary.** The structure is the same as in any simple processor. Binary registers hold bits; these hold trits, and the flag after a compare has three states, not two flags (zero and negative). One trit says less, equal or greater; a binary processor usually uses two flags for the same.

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| A register thought of as a "number" | It holds a pattern | Show the same pattern as a number, a letter and an address |
| Clock thought of as speed only | It is also an agreement | Ask what would happen with no clock in the adder |
| Mixing `SP` and `PC` | Both are addresses | `SP` is for data; `PC` for the next instruction |

## How to see that it was understood

Ask your student to draw the datapath without looking, and to follow `ADD A, B` through it.

**Next:** [worksheet 6](06-memory-clock-and-alu-worksheet.md), then [unit 7](07-the-pipeline.md).
