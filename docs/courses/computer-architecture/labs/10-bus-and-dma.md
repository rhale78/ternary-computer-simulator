# Lab 10: the bus and the block mover

**Kind:** Worksheet
**Level:** College.
**Time:** 75 minutes
**You need:** the .NET SDK, lesson 10. `tern` stands for `dotnet run --project src/TernarySim.Cli --`.
**You will have:** the break-even point of a loop against the mover, a copy done by the mover, and a measurement of what the processor loses while the mover works.

## Part A. Fill with the processor and with the mover (25 minutes)

1. Run `code/fill-cpu.asm` and `code/fill-mover.asm` with TRYTES = 10, 50, 100, 200, 1000. Fill in the cycles:

| TRYTES | 10 | 50 | 100 | 200 | 1000 |
|---|---|---|---|---|---|
| processor | | | | | |
| mover | | | | | |

2. Where does the mover start to win? ______ Compute from your table: cycles per tryte of the processor ______, and of the mover (slope between 200 and 1000) ______, and the setup of the mover ______
3. At the end of `fill-mover.asm` register B counts how often the program asked "ready?". Copy B for TRYTES = 100 and 1000: ______ ______ What does it tell you about how long the mover works? ______

## Part B. Copy (20 minutes)

4. Run `code/copy-mover.asm` and `code/copy-cpu.asm`. Cycles: ______ ______ Instructions: ______ ______ D at the end (it must be 7): ______ ______
5. Change the copy of `copy-mover.asm` to go **down** (order −1) for the same 1000 trytes from 20000 to 30000. For a copy downwards the registers SOURCE and DESTINATION must hold "the address behind the last tryte" (block-mover page, table of the registers). Which two values do you write? ______ and ______ Does D end as 7? ______

## Part C. What does the processor lose? (25 minutes)

6. Run `code/fill-overlap.asm` with WORK = 1000 and 4000 (TRYTES 4000), and again with TRYTES = 1 (the mover does almost nothing). Fill in:

| | WORK 1000 | WORK 4000 |
|---|---|---|
| mover 4000, processor works | | |
| mover 1, processor works | | |
| mover 4000, WORK 1 | | |

7. Cycles that the mover costs the processor: (row 1 − row 2) = ______ and ______ Compare with the cycles of the mover alone (row 3). The processor's share of the time while the mover works is about ______ %
8. Do the two numbers of question 7 agree? ______ What would you expect if the processor and the mover never disturbed each other? ______

## Hand in

Parts A to C.
