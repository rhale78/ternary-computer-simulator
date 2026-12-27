# Lab 13: the critical path and the fan-out

**Kind:** Worksheet
**Level:** College.
**Time:** 75 minutes
**You need:** the .NET SDK and lesson 13.
**You will have:** the numbers that set a clock period, from your own runs, and a feeling for what a buffer does.

## Part A. Read a path (20 minutes)

```text
dotnet run --project docs/courses/digital-logic/code -- timing
```

1. Copy the line "ends at ... minimum period ..." of the ternary adder: ______
2. In the printed path, which cell comes first, and what does it cost? ______
3. Which two cells repeat in every stage? ______ What does each cost? ______
4. Add them: the cost of one stage is ______ ns. Multiply by 18 and compare with 88.8 ns: ______
5. Which kind of problem is this: a load problem, a depth problem or a ripple chain? ______
6. Copy the line of the binary adder: ______ Which two cells repeat there? ______ What does a stage cost? ______

## Part B. The fan-out (25 minutes)

```text
dotnet run --project docs/courses/digital-logic/code -- fanout
```

7. Fill in the table from the output.

| Gates | Buffers | Minimum period (ns) | Highest clock (MHz) | Cost of the flip-flop (first line) |
|---|---|---|---|---|
| 256 | 0 | | | |
| 256 | 4 | | | |
| 256 | 16 | | | |
| 256 | 64 | | | |

8. Which number of buffers is best? ______ Why is 64 worse than 16? ______
9. Now try your own numbers: `dotnet run --project docs/courses/digital-logic/code -- fanout 1024 32` and `... fanout 1024 64`. Write the periods. ______ Which is better? ______
10. For 1024 gates, which number of buffers do you expect to be best? Guess first, then try two more values. ______

## Part C. Setup and hold on paper (15 minutes)

11. A path: clock-to-Q 2.5 ns, 12 gates of 1.5 ns, setup 2.5 ns. Period? ______ Highest clock rate? ______
12. The clock reaches the second flip-flop 4 ns late (skew). The hold time is 2 ns, the clock-to-Q 2.5 ns and the logic on the path is a single gate of 0.4 ns. Does the new data arrive in time to avoid corrupting the old? ______ Compute: it arrives at ______ ns; the old must stay until ______ ns.
13. Can you fix the problem of question 12 by slowing the clock? ______ What can you do? ______

## Part D. Think (10 minutes)

14. The simulator says that a design runs at 11.3 MHz. Why is that not a promise about a chip? Give two reasons from the lesson. ______
15. Is the ternary adder slow because of its three levels, or because of the library's gates? Think about what could be done. ______

## Hand in

Parts A to D.
