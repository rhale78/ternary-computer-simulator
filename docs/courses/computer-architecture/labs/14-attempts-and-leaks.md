# Lab 14: attempts and leaks

**Kind:** Worksheet
**Level:** College.
**Time:** 75 minutes
**You need:** the .NET SDK, lesson 14. `tern` stands for `dotnet run --project src/TernarySim.Cli --`.
**You will have:** a table of what an ordinary program cannot do, the overhang measured, and a report on one repair.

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

## Part B. The overhang (25 minutes)

4. Copy `docs/book/6-deep/examples/guard-overhang.asm` and run it with `tern run --bare`. Copy C, D, E: ______ ______ ______
5. What is C divided by 3⁹ (19,683)? ______ What does it tell you? ______
6. Change the marker of page 41 from 777 to 5 (`MOV A, 777`). C is now: ______ Check: 5 × 19,683 = ______
7. Change the program so that the word load is at 29,523 instead of 29,524 (one tryte earlier). What happens to C? ______ Why? ______
8. Which tryte of page 41 does the **store** overwrite? ______ Is that visible in the output? ______

## Part C. A repair (20 minutes)

9. Pick one repair from lesson 14 (a worthless first tryte, a gap page, or checking both trytes) and say how you would carry it out **in this program**. ______
10. Carry out the first one: set the marker of page 41 to 0 before the ordinary program starts. Run it. C: ______ E: ______ What did the repair fix, and what did it not? ______

## Hand in

Parts A to C.
