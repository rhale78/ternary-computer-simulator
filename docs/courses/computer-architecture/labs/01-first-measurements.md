# Lab 1: first measurements

**Kind:** Worksheet
**Level:** College.
**Time:** 60 minutes
**You need:** the .NET SDK and the files of the repository (see the [syllabus](../README.md#what-to-install)), and lesson 1.
**You will have:** three measured programs with their instructions, cycles, CPI and time, in the form the course asks for.

In this lab `tern` stands for `dotnet run --project src/TernarySim.Cli --` if you have no `tern` program. Run the commands in the folder of the repository.

## Part A. Run and read (15 minutes)

1. Run the program of lesson 1 with its trace:

```text
tern run --bare docs/courses/computer-architecture/code/sum10.asm --trace
```

Copy the last line before the registers (the one that begins "The program has ended"): ______
2. Which register holds the sum at the end? ______ What is its value? ______ (The registers are printed in decimal, in trits and in base 27.)
3. In the trace, which two instructions repeat? ______ How many times? ______
4. Compute: instructions ______, cycles ______, CPI ______, time at 5 MHz ______ µs.

## Part B. Two engines (10 minutes)

5. Run the same program with the gate engine: `tern run --bare docs/courses/computer-architecture/code/sum10.asm --engine gates`. Copy the cycles: ______ By how much do they differ from the fast engine? ______
6. Do the same with `loop-reordered.asm` from the same folder, on both engines. Cycles fast: ______ gates: ______ Difference: ______
7. Does the difference depend on the length of the program? ______ Which engine will you use from now on, and why? ______

## Part C. Change one factor (20 minutes)

8. Copy `sum10.asm` to `sum20.asm` and change the loop to add 1 to 20 (`MOV C, 20`). Predict first: instructions ______ cycles ______
9. Run it. Instructions ______ cycles ______ CPI ______ Was your prediction right? ______
10. Now make the loop body longer: add a `NOP` between `ADD` and `DJNZ`. Predict the instructions and the cycles for 10 rounds: ______ Run: ______
11. Which factor of the iron law changed in 8, and which in 10? ______

## Part D. Amdahl by hand (10 minutes)

12. A program spends 30 % of its time on loads. A cache makes the loads 3 times faster. What is the speed-up of the whole program? ______
13. A friend says: "my design is 2 times faster because the clock is 2 times faster". What question do you ask first? ______

## Part E. Report (5 minutes)

14. Fill in the table in the form of lesson 1 ("how to report a result").

| Program | Engine | Setting | Instructions | Cycles | CPI | Time at 5 MHz |
|---|---|---|---|---|---|---|
| sum10 | | CFG 121 | | | | |
| sum20 | | CFG 121 | | | | |
| sum10 with NOP | | CFG 121 | | | | |

## Hand in

Parts A to E and the changed programs.
