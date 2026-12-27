# Lab 11: traps and interrupts

**Kind:** Worksheet
**Level:** College.
**Time:** 75 minutes
**You need:** the .NET SDK, lesson 11. `tern` stands for `dotnet run --project src/TernarySim.Cli --`.
**You will have:** a handler you changed, the cost of a trap measured, and a timer interrupt that you configured.

## Part A. Follow a trap (20 minutes)

1. Run `code/traps.asm --trace`. Find the line `INT 5`. Which instruction comes next in the trace? ______ At which address? ______ What is the slot of vector 5 (IVEC + 9 × 5)? ______
2. Find the `DIV` and the line after it. Which instruction runs next? ______ Which register shows the cause ______ and what is its value ______
3. Comment out the two lines in `handler_div` that move EPC (`ADD E, E, 1` and `MTS EPC, E`) and run with `--seconds 2`. What happens? ______ Why? ______ (Restore them afterwards.)

## Part B. Cost of a trap (20 minutes)

4. Run `code/trap-cost.asm` with ROUNDS = 100 and 1000. Cycles: ______ ______ Replace `INT 5` by `NOP` and run again: ______ ______
5. Cycles per round with the trap: ______ without: ______ The cost of one trap: ______ cycles. Does it depend on ROUNDS? ______
6. Add three instructions to the handler (for example `PUSH A`, `POP A` and a `NOP`) before `RETI`. How many more cycles per round? ______ Does it match the number of instructions? ______

## Part C. A timer (35 minutes)

7. Run `code/timer-interrupt.asm`. Instructions ______ cycles ______ D ______
8. Change RELOAD (in the code it is 200) to 100 and the number of ticks to 10. Predict the cycles: ______ Run: ______
9. Run `code/timer-latency.asm` with RELOAD = 50, 100, 200, 400. E ______ ______ ______ ______ Compute E − RELOAD: ______ ______ ______ ______
10. What is the fixed part, and how would you find out where it comes from? ______
11. With RELOAD = 20 and a handler that takes 25 cycles, what do you expect? Try it and report: ______

## Hand in

Parts A to C.
