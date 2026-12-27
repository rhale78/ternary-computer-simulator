# Lab 13: floats, and time with counters

**Kind:** Worksheet
**Level:** College.
**Time:** 75 minutes
**You need:** the .NET SDK, lesson 13. `tern` stands for `dotnet run --project src/TernarySim.Cli --`.
**You will have:** the chip and software float timings, a float that rounds the wrong way for a reason, and two ways of timing code compared.

## Part A. Software against chip (15 minutes)

1. Run `tern run --type "FLOATS /T" --seconds 30`. Copy the table (it takes about half a minute to build the system first):

| | chip | software |
|---|---|---|
| a + b | | |
| a − b | | |
| a × b | | |
| a ÷ b | | |

2. Speed-up per operation (software / chip): ______ ______ ______ ______ Which is largest? ______
3. The series: software ______ cycles, chip ______ cycles, factor ______ Do the two give the same sum? ______
4. A program does 10 additions and 1 division per float step. Which gives the larger share of its time on the chip? ______

## Part B. The math chip by hand (25 minutes)

5. Run `code/math-chip.asm`. Copy B and C: ______ ______ Instructions and cycles: ______ ______
6. Change the numbers to 8 and 3 (in the two `MOV A, 7` and `MOV A, 2` lines). B and C: ______ ______ Which is the right whole number for 8/3 rounded to nearest? ______
7. Change them to 6 and 3. Result: ______ Explain, using "a third is exact": ______
8. Try 1 and 2 (that is 0.5). What does the rounded result give, and why? ______
9. Compare 231 cycles for the five operations of `math-chip.asm` with the sum of the chip's own cycle counts from the lesson (4 + 16 + 34 for the sum, product and quotient). What is the rest? ______

## Part C. Timing code (30 minutes)

10. Run `code/cyc-timer.asm` with ROUNDS = 10, 100, 1000. E: ______ ______ ______ Cycles per round: ______ ______ ______
11. Run `code/counter-timer.asm` with the same ROUNDS (RELOAD 30,000 is enough up to 1000 rounds; the counter must not reach 0 and start again). Elapsed: ______ ______ ______
12. Difference between the two methods for each ROUNDS: ______ ______ ______ Is it constant? ______ What is it? ______
13. Replace the `MUL A, B` in `cyc-timer.asm` by a single `ADD A, B` and ROUNDS = 1. What do you measure? ______ Is it believable for one instruction? ______

## Hand in

Parts A to C.
