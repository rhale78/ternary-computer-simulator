# Lab 8: performance detective

**Kind:** Worksheet
**Level:** College.
**Time:** 75 minutes
**You need:** the .NET SDK, lesson 8. `tern` stands for `dotnet run --project src/TernarySim.Cli --`.
**You will have:** a ranking of the switches for three programs and your reasons for each, backed by runs.

**Use the small caches:** `tern run --bare file --small-cache`. Mystery C is about their size.

## Part A. The three mysteries (45 minutes)

1. Write your guess first: which switch matters most for mystery A / B / C (not counting the instruction cache)? ______ / ______ / ______
2. Run each program with CONFIG 121, 118 (no FWD), 112 (no BP), 94 (no ICACHE) and 40 (no DCACHE). Files: `code/mystery-a.asm`, `mystery-b.asm`, `mystery-c.asm`.

| Program | 121 | 118 | 112 | 94 | 40 |
|---|---|---|---|---|---|
| A | | | | | |
| B | | | | | |
| C | | | | | |

3. Cost of removing each switch (cycles minus the 121 column):

| Program | FWD | BP | ICACHE | DCACHE |
|---|---|---|---|---|
| A | | | | |
| B | | | | |
| C | | | | |

4. For each program, rank the switches, leaving the instruction cache out. Was your guess right? ______ ______ ______
5. For each program give one sentence of **reason** that you can back by looking at the code: ______ ______ ______

## Part B. Change the program, not the machine (20 minutes)

6. In mystery C change `GAP` from 729 to 731 and run at 121. Cycles ______ What switch worth does the data cache have now (run 40)? ______
7. In mystery A make the loop `LD`, `NOP`, `ADD A, B`, `DJNZ` and run at 121 and 118. Cycles ______ ______ What did the hazard cost before, and what is left? ______

## Part C. One more (10 minutes)

8. In mystery B use a second register for the toggle so that the chain is shorter. Run at 121 and 118: ______ ______ Did you expect the worth of FWD to change? ______

## Hand in

Parts A to C, with your changed programs. Midterm: next lesson.
