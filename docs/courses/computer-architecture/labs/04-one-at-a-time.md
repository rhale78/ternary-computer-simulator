# Lab 4: one at a time, then overlapped

**Kind:** Worksheet
**Level:** College.
**Time:** 60 minutes
**You need:** the .NET SDK, lesson 4. `tern` stands for `dotnet run --project src/TernarySim.Cli --`.
**You will have:** the same program measured with no overlap, with a pipeline and with everything on, and the stage sizes of the chip.

Files are in `docs/courses/computer-architecture/code/`.

## Part A. Three settings (20 minutes)

1. Open `config-loop.asm`. It is 1000 rounds of `LD`, `NOP`, `ADD`, `DJNZ`. The line `.equ CONFIG, 121` sets the switches. Run it with CONFIG = 0, 1 and 121 (edit the number each time). Fill in:

| CONFIG | Instructions | Cycles | CPI |
|---|---|---|---|
| 0 | | | |
| 1 | | | |
| 121 | | | |

2. How many times faster is CONFIG 121 than CONFIG 0? ______ And CONFIG 1 than CONFIG 0? ______
3. With five stages, you could hope for 5 times. Is your number above or below 5? ______ Give one reason (use the lesson). ______
4. Change `.equ CONFIG` to 4 (pipeline and forwarding, no caches). Cycles: ______ Why is this the same as for CONFIG 1? ______ (Think about what is slowest: the fetch from the bus costs 1 + W cycles.)

## Part B. The size of the stages (15 minutes)

5. Open `docs/book/4-machine/06-the-t18-step-by-step.md`, the box "Exactly". Gates: Fetch ______ Decode ______ Execute ______ Memory ______ Writeback ______ Which stage is the largest? ______ What is in it that makes it so large? ______
6. Open `docs/hardware/processor.md`, the table of the pipeline registers. How many flip-flops has the register between Decode and Execute? ______ Between which two stages is the next one, and how many? ______
7. A flip-flop with reset is 63 transistors. How many transistors do the 159 flip-flops of Decode to Execute need at least? ______

## Part C. Your own design question (15 minutes)

8. Stages of 25, 45, 70, 35 and 25 ns (made up). Clock of a single-cycle design: ______ Clock of a pipeline: ______ Speed-up for 1,000 instructions without stalls: ______
9. The cheapest improvement is to cut the 70 ns stage into two of 35. New clock: ______ Number of stages: ______ New speed-up over the single-cycle design: ______
10. What does the new design cost? (Name two things in the machine.) ______

## Part D. Measure the first round (10 minutes)

11. Run `sum10.asm` with CONFIG-like lines: put `MOV E, 121` and `MTS CFG, E` at the top, then run once with 121 and once with 0. Cycles: ______ and ______
12. Make the loop run 100 rounds instead of 10 (`MOV C, 100`) and run both again. Cycles: ______ and ______ Cycles per instruction: ______ and ______
13. The ratio between the two settings: for 10 rounds ______ for 100 rounds ______ Why did it change? ______

## Hand in

Parts A to D.
