# Lab 14: attempts and leaks

**Kind:** Worksheet
**Level:** College.
**Time:** 75 minutes
**You need:** the .NET SDK, lesson 14. `tern` stands for `dotnet run --project src/TernarySim.Cli --`.
**You will have:** a table of what an ordinary program cannot do, and a report on a hole that was found and closed, with what the repair costs.

## Part A. Attempts (30 minutes)

1. `code/attempts.asm` grants page 40, read only, and runs one instruction in mode +. Change the line after `try:` and run. Fill in (E is what the handler read from CAUSE; the final `HLT` of the program also traps with −3 if nothing else did):

| Instruction | Trapped? | E | Meaning |
|---|---|---|---|
| `LD B, [29889]` | | | |
| `LD B, [29000]` | | | |
| `ST [29000], A` | | | |
| `OUT 9, A` | | | |
| `MTS CFG, A` | | | |
| `INT 3` | | | |
| `MOV SP, 5` | | | |

2. Page of the address 29889: ______ (729 × page − 4 = 29,885). Check: ______
3. Add three attempts of your own and fill in: ______ ______ ______ Which did you expect to trap and not?  ______

## Part B. The hole that was closed (25 minutes)

4. Copy `docs/book/6-deep/examples/guard-overhang.asm` and run it with `tern run --bare`. Copy C, D, E: ______ ______ ______
5. Which page does D name? ______ (D = 729 × page − 4.) The word begins in page 40. Why is that not the page in D? ______
6. Before the repair the same program gave C = 15,293,691. Divide that by 3⁹ (19,683): ______ What had the program read? ______
7. Change `LD C, [X]` to `LDT C, [X]`. Does the load trap now? ______ Which instruction traps instead? ______ Why does a tryte at 29,524 need no second page? ______
8. Change X to 29,523 instead (and put `LD` back). Which instructions trap now? ______ Why? ______

## Part C. What the repair costs (20 minutes)

9. Grant page 41 as well: put `MOV A, 29890` and one more `MTS CAUSE, A` behind the first `MTS CAUSE, A`. Replace the lines from `LD C, [X]` to `LDT D, [Y]` by a loop: `MOV D, 1000`, then `again:   LD C, [X]`, then `DJNZ D, again`. Run it with X = 29,522 and with X = 29,524. Cycles: ______ ______ Difference for each load: ______
10. The data cache is on. Why does the load at 29,522 cost no waiting, and what are the two extra cycles at 29,524? (The book chapter says it.) ______
11. Another repair would have been a page without an entry above every block. What does that cost, and who has to know the rule? ______

## Hand in

Parts A to C.
