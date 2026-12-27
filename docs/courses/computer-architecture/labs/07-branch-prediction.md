# Lab 7: branch prediction

**Kind:** Worksheet
**Level:** College.
**Time:** 75 minutes
**You need:** the .NET SDK, lesson 7. `tern` stands for `dotnet run --project src/TernarySim.Cli --`.
**You will have:** the cost of three jump patterns, a measurement of `BR3`, and one program that you made faster by unrolling.

## Part A. Three patterns (25 minutes)

1. In `code/branch-pattern.asm` the constants `STEP` and `START` choose the pattern. Run the three cases with CONFIG 121 and CONFIG 112. Fill in:

| STEP | START | The `JEQ` is | Instructions | 121 | 112 | Saved |
|---|---|---|---|---|---|---|
| 0 | 0 | always taken | | | | |
| 1 | 0 | taken every second round | | | | |
| 0 | 1 | never taken | | | | |

2. The loop jump `DJNZ` is taken 1000 times in all three. How much does the predictor save on it alone? ______ (Use the never-taken row.)
3. What does the predictor save on the `JEQ` in the first two rows? ______ and ______
4. In your own words: for which kind of jump does this predictor help, and for which not? ______

## Part B. BR3 against two jumps (25 minutes)

5. Write two loops of 1000 rounds that sort a number into negative, zero or positive and add 1 to a counter of that kind (use registers D, E, B). The first uses `CMP` and `BR3`; the second `CMP`, `JLT` and `JGT`. Feed both the sequence of the loop counter minus 500 (negative, zero or positive in long runs).
6. Instructions and cycles of both (CONFIG 121): ______ ______ ______ ______
7. Which is faster? ______ By how much per round? ______ Is `BR3` worth it in your program? ______
7b. Now run `code/three-way-br3.asm` and `code/three-way-jumps.asm` and compare with yours: ______ ______

## Part C. Unrolling (20 minutes)

8. Take `code/loop-reordered.asm` and make the work of the loop appear twice before one `DJNZ` (7 instructions, 500 rounds, same work). Run at CONFIG 121: instructions ______ cycles ______
9. Predict first with (b + 1) per round: ______ How close? ______
10. Now four copies (250 rounds). Cycles: ______ What do you give up for the saved cycles? ______

## Hand in

Parts A to C and your programs.
