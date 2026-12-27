# Lab 5: what does it cost?

**Kind:** Worksheet
**Level:** College.
**Time:** 90 minutes
**You need:** lesson 5, and `mul.asm`, `timing.asm`, `wide.asm`, `decimal.asm` from `docs/courses/assembly/code/`.
**You will have:** a table of the cost of instructions that you measured yourself, and numbers that do not fit into a word.

## Part A. Measure instructions (30 minutes)

1. Run `mul.asm`. Write down `C`, `D`, `E`, `Y`: ______ ______ ______ ______ The net cost of `MUL` is ______ cycles, of `SHL` ______, of `DIV` ______.

2. Change the program to measure `ADD`, `CMP`, `LD A, [word]` (you need a word in memory), `MUL` by a register instead of 9, and `MOD`. Fill the table. (Take the base line away every time.)

| Instruction | Cycles by the counter, minus the base line |
|---|---|
| `ADD X, B, 9` | |
| `CMP B, 9` | |
| `LD X, [word]` | |
| `MUL B, B` | |
| `MOD X, B, 9` | |

3. Which is cheapest, which is dearest? ______ By what factor? ______

4. You want `A` times 27. Write the instruction that does it in the fewest cycles: ______ And the instruction `A` divided by 27 rounded to the nearest: ______

## Part B. The switches of the processor (20 minutes)

5. In `timing.asm` change `CFG_VALUE` to each value of the table below and run. Write the value in `E` (the cycles for 100 rounds).

| `CFG` | What is on | Cycles |
|---|---|---|
| 0 | nothing | |
| 1 | pipelining | |
| 3 | forwarding (alone) | |
| 4 | pipelining and forwarding | |
| 40 | pipelining, forwarding, prediction and the instruction cache | |
| 121 | all | |

6. Why does turning on only forwarding (3) give nothing without pipelining (1)? Look at what forwarding does in [Assembly 4](../../../book/3-programming/asm-4-the-pipeline.md). ______

7. The speed-up from `CFG` 0 to 121 is ______ times. What do you think pays for it? (circuits, not cycles) ______

## Part C. Big numbers (25 minutes)

8. Run `wide.asm`. Then change the numbers so that the sum of the low words does **not** wrap: `a_low` = 1000, `b_low` = 2000, high words 1 and 2. What are `A` and `B`? ______ ______

9. Extend `wide.asm` to subtract (`SUB` and `SBB`): a - b with the numbers of question 8. What are `A` and `B`? ______ ______

10. Write `add3w.asm`: add three numbers of two words each. How many `ADC` do you need? ______

11. `decimal.asm` adds 501 to 1999. Change it to add 1 to 999 (`0z000001`, price `.tcd 999`). The result in base 27 is ______ Then run `MOV A, 7`, `ADD A, 5`, `DAA A`. Which base 27 number is in `A` before the `DAA` (use a second run without it) ______ and after it? ______

## Part D. Think (15 minutes)

12. A shop keeps prices in cents. Why is it a good reason to have decimal digits, not plain numbers? And what does it cost on this machine? ______

13. Count the cycles of the loop with `MUL A, 9` inside and of the loop with `SHL A, 2` inside. Run each 100 times, with the counter. ______ ______

## Hand in

The filled sheet and the programs of 10 and 13.
