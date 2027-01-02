# Lab 12: the page guard

**Kind:** Worksheet
**Level:** College.
**Time:** 75 minutes
**You need:** the .NET SDK, lesson 12. `tern` stands for `dotnet run --project src/TernarySim.Cli --`.
**You will have:** a program in the ordinary mode that the guard refuses, three counts of traps, and the cost of demand paging.

## Part A. Watch a refusal (25 minutes)

1. Run `code/guard-pages.asm` as it is. Instructions ______ cycles ______ E (traps) ______
2. Delete the line that loads page 68 and run again. Instructions ______ cycles ______ E ______
3. Restore it and make the guard off: change `MOV A, 364` to `MOV A, 121`. Instructions ______ cycles ______ E ______ What does the program do in mode + with the guard off? ______
4. Why does the program with four pages trap 40 times and with three pages 3 times? Use the table of the guard in lesson 12. ______
5. Change the loads to pages 41, 42, 43, 44 (addresses 729 × page: 29889, 30618, 31347, 32076). Traps: ______ Why does it differ from question 1? ______

## Part B. Modes (15 minutes)

6. Put an `OUT 9, A` before the loop (an instruction that mode + may not use). Which trap does it cause, and what does E show? ______ (Look at the handler `h3` and what it does.)
7. In which mode does the handler run? ______ How do you know? ______

## Part C. Demand paging (35 minutes)

8. Run `os/bare/PAGES.ASM` (`tern run --bare`). Instructions ______ cycles ______ Copy the three rows of the screen: ______
9. Compute: cycles per trap (use 41 traps and the program's own 4,635 cycles): (cycles − 4,635) / 41 = ______
10. How many times as many cycles as the program itself needs? ______ (all cycles / 4,635)
11. The page-in copies 729 trytes. With the mover of lesson 10 at 1.4 cycles per tryte, what would one copy cost, and how many copies are there (16 in, 8 out)? ______ Estimated total ______ Compare with the cycles per trap of question 9: ______
12. Write one paragraph: when does a program thrash, and what are two remedies? ______

## Hand in

Parts A to C and your changed programs.
