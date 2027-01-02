# Lab 4: Traps and system calls

**Kind:** Worksheet
**Level:** College.
**Time:** 90 minutes

Files: `code/callcost.c`, `code/bad.asm`, `os/kernel/syscall.c`, `os/kernel/trap.asm`, `os/lib/sys.h`.

## 1. Measure

Run `cc callcost.c`, `callcost` three times.

1. The two numbers each time: ______
2. A system call costs how many times an ordinary call? ______
3. The cost of **one** system call in cycles (your number divided by 100, minus the loop and the ordinary call: say how you do the subtraction): ______

## 2. Read the kernel

Open `os/kernel/syscall.c`.

4. Find `sys_getpid`. Copy its body: ______
5. Find the table `calls[]`. What is the type of its entries? ______
6. What number does `SYS_GETPID` have (`os/lib/sys.h`)? ______ Which place of the table is it? ______
7. What does `syscall()` do when the number is 0 or too large? ______

## 3. Break it

Run `asm bad.asm`, `bad`, `echo %ERRORLEVEL%`.

8. The exit code: ______ What is it in `sys.h` (`E_...`)? ______
9. Change `999` in `bad.asm` to `0`, then to `108`, and run again. What happens each time? ______ (108 is a real call that needs arguments: what does the kernel do with arguments that are zero?)

## 4. Which cost is which?

The seven steps of the slide are: save the return address and flags; change the stack; push the frame; check the stack pointer; look up the call; pop the frame; `RETI`.

10. In `os/kernel/trap.asm`, `trap_entry` begins at line 85 and `trap_exit` at line 158. Count the lines with an instruction in the entry (to the line before `trap_exit`) and in the exit (to the line before `math_order`). Numbers: ______ ______
11. About how many of the cycles you found in question 3 do they explain? ______
12. What is the rest? ______

## 5. Why check?

13. A program calls `READ` with a buffer address of 100. What should the kernel do? ______ The function `bad_buffer` in `os/kernel/syscall.c` decides. Write the number `USER_LOW` that it compares with and the file where you found it: ______

## Hand in

The sheet.
