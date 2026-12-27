# Lab 2: Processes

**Kind:** Worksheet
**Level:** College.
**Time:** 90 minutes

Copy `code/burn.c`, `code/rec.c`, `code/mypid.asm` of the course to a folder, and run the machine with `--share folder` (the folder is drive `H:` inside; see the book chapter on the simulator tools). All commands below are typed at the prompt of TernDOS.

## 1. Start and look

Type `cc burn.c`, then `burn 30000 &`, then `ps` at once.

1. Which pid did the shell print? ______
2. In the table of `PS`: state of `BURN` ______; parent ______; CPU time ______
3. Type `ps` again a few times. What changes in the line of `BURN`? ______
4. What does the shell's own line (the `COMMAND` that you type into) say in the column State while `BURN` runs? ______ Why? ______

## 2. Several at once

Type `burn 30000 & burn 30000 & burn 30000 &`, then `ps`.

5. How many `BURN` lines are there? ______
6. Their states: ______
7. Only one of them can be `running`. Which one is it, and how do you know it is only one? ______
8. Type `ps` a second time. Did the states change? ______

## 3. The exit code

Type `asm mypid.asm`, `mypid`, `echo %ERRORLEVEL%`. Repeat `mypid` and `echo %ERRORLEVEL%` three times.

9. The numbers you saw: ______
10. Why do they go up? ______
11. Type `cc rec.c`, `rec`, `echo %ERRORLEVEL%`. What does the kernel say, and what is the code? ______

## 4. Fill the table

12. Start `burn 3000000 &` again and again until the shell says it cannot. How many processes could you start in all? ______ What did the message say? ______
13. How does this number fit "27 places, minus IDLE, SYSTEM and three shells"? ______
14. Now type `ps`. What happens? Then type `kill` and the pid of one `BURN`, and `ps` again. Why does `kill` still work? Read "The last slot is reserved" in [the kernel page](../../../os/kernel.md): from whom does the kernel keep the last place? ______

## 5. Think

15. Give one thing a `fork` of Unix does that `spawn` of TernDOS cannot. ______
16. Give one thing that is simpler here because there is no `fork`. ______

## Hand in

The sheet. Attach the `PS` table of question 2.
