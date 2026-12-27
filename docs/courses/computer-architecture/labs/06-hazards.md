# Lab 6: hazards

**Kind:** Worksheet
**Level:** College.
**Time:** 60 minutes
**You need:** the .NET SDK, lesson 6. `tern` stands for `dotnet run --project src/TernarySim.Cli --`.
**You will have:** a dependent and an independent chain measured, a load-use stall found and removed, and one question that you answered by an experiment of your own.

## Part A. ALU dependence (15 minutes)

1. Run `code/alu-chain-dependent.asm` and `code/alu-chain-independent.asm` with `.equ CONFIG, 121` and with 118 (forwarding off).

| Program | 121 | 118 |
|---|---|---|
| dependent | | |
| independent | | |

2. What does forwarding save on the dependent chain, in cycles and per round (1000 rounds)? ______
3. Change the dependent program to **two** dependent ADDs and one independent (`ADD A, A, 1`, `ADD A, A, 1`, `ADD B, B, 1`). Predict the cost of FWD off: ______ Measure: ______

## Part B. Load-use (20 minutes)

4. Run `code/loop-dependent.asm` and `code/loop-reordered.asm` with CONFIG 121 and 118.

| Program | 121 | 118 |
|---|---|---|
| dependent | | |
| reordered | | |

5. The difference at 121: ______ In rounds: 1000. So per round: ______ cycles. Name the cause. ______
6. Why is the difference the same (about 999) at 118? ______
7. In `loop-reordered.asm` the `NOP` stands for useful work. Replace it with `ADD E, E, 1` and run at 121: cycles ______ Instructions ______ What happened to the CPI? ______

## Part C. Your own experiment (20 minutes)

8. Question: **does a `ST` right after the `LD` of the same register cost a stall?** Write two loops that differ only in this, run them at 121 and answer. Hint: `LD B, [X]` / `ST [Y], B` / `NOP` / `NOP` against `LD B, [X]` / `NOP` / `ST [Y], B` / `NOP`, both then `DJNZ`; give both the same five instructions per round. Cycles: ______ ______ Answer: ______
9. Take the last `NOP` out of both loops, so that the store of the second loop stands directly in front of `DJNZ`. Cycles: ______ ______ The difference per round is now: ______ Which second thing differs between the two loops now, besides the distance from the `LD` to the `ST`? ______ (Lesson 6, answer 5.) What does this tell you about "the two loops differ in only one thing"? ______

## Part D. Find it in compiled code (5 minutes)

10. Compile `code/sum.c` with `-O0` (`tern cc code/sum.c -O0 -S`). Find one `LD` followed directly by an instruction that uses the loaded register. Copy the two lines: ______

## Hand in

Parts A to D and your programs of part C.
