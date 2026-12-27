# Lab 5: switch by switch

**Kind:** Worksheet
**Level:** College.
**Time:** 75 minutes
**You need:** the .NET SDK, lesson 5. `tern` stands for `dotnet run --project src/TernarySim.Cli --`.
**You will have:** the ladder of the five switches for a program, and one prediction that you checked.

## Part A. The ladder (30 minutes)

1. Run `code/config-loop.asm` with CONFIG = 0, 1, 4, 13, 40 and 121 (edit `.equ CONFIG`). Fill in:

| CONFIG | Cycles | CPI | Saved against the row above |
|---|---|---|---|
| 0 | | | |
| 1 | | | |
| 4 | | | |
| 13 | | | |
| 40 | | | |
| 121 | | | |

2. Which two steps give the most? ______ Which two give nothing? ______
3. Now take one switch away from 121: run 118 (no FWD), 112 (no BP), 94 (no ICACHE), 40 (no DCACHE).

| CONFIG | Off | Cycles | Cost of removing it |
|---|---|---|---|
| 118 | FWD | | |
| 112 | BP | | |
| 94 | ICACHE | | |
| 40 | DCACHE | | |

4. In question 1, FWD gave nothing. In question 3, removing it cost cycles. Explain the difference in two sentences. ______

## Part B. A prediction (25 minutes)

5. Add `MUL B, B` to the loop, directly after `ADD A, B` (so the loop has 5 instructions), and set CONFIG back to 121. Predict the cycles with the rule "MUL takes 20 cycles in Execute": ______
6. Run it. Cycles: ______ Was the prediction right? If not, what did you leave out? ______
7. The `MUL` result is not used. Replace it with `ADD B, B` and run again: ______ How many cycles did the `MUL` cost per round, compared with the `ADD`? ______

## Part C. Make the machine slower and faster (15 minutes)

8. Run `sum10.asm` with CONFIG 0, 1, 121 (add the two `MTS` lines at the top). Cycles: ______ ______ ______ Compare with the table in lesson 4 (169, 107, 53).
9. `CFG` can be changed while a program runs. Put `MOV E, 0` / `MTS CFG, E` in the middle of `config-loop.asm`, after 500 rounds (use a second counter, or run two loops one after the other). What cycles do you expect? ______ Measured: ______

## Hand in

Parts A to C and the changed programs.
