# Lab 6: a guest on TernDOS

**Kind:** Worksheet
**Level:** College.
**Time:** 90 minutes
**You need:** lesson 6, and `hi.asm`, `shout.asm`, `mypid.asm` and `forbidden.asm` from `docs/courses/assembly/code/`, on drive H of the simulator (share a folder with the machine, or use the program list of the page).
**You will have:** programs that talk to the system, and the exact words that the system answers when you break its rules.

On the command line you can run the same commands. `tern run disk.tfs --share <folder> --type "h:" --type "asm hi.asm" --type "hi"` does what the web page does. (`disk.tfs` comes from `tern build os -o <folder>`.)

## Part A. Run (20 minutes)

1. `ASM HI.ASM` and `HI`. What does the assembler print? ______ What does the program print? ______

2. Change the text in `hi.asm` to your own and assemble again. Does the length (the number of trytes after the name) change? ______ By how much? ______

3. Run `mypid` three times and write down `%ERRORLEVEL%` each time: ______ ______ ______ Explain the pattern. ______

## Part B. Write (40 minutes)

4. Write `twice.asm`: it writes `Hello` two times, on two lines. Which system call do you use for each? ______ How many times does the program run `INT 33` in all? ______

5. Write `echo.asm`: it reads a line and writes it back unchanged. The answer of `READ` in `A` tells how many trytes came. Which register keeps that number until `WRITE` needs it? (`INT 33` changes `A`.) ______

6. Write `lower.asm` from `shout.asm`: turn capital letters into small ones. Which lines of `shout.asm` do you change? ______

7. Write `ask.asm`: it writes `Name? `, reads a line and writes `Hello, ` followed by the line. Paste your program:

   ```text
   ______
   ______
   ______
   ______
   ```

## Part C. Break the rules (15 minutes)

8. Run `forbidden.asm`. The system answers: ______ Which instruction was it? ______ In which mode does the kernel run, and in which does your program run? (See the flag `M` in [the instruction set page](../../../toolchain/instruction-set.md#registers-and-flags).) ______

9. What does the message say you have to do if the program has to use that instruction? ______ Why can a school not simply allow it for every program? ______

10. Write a program that gives a wrong system call number (for example `A` = 999). What does the call return in `A`? (Exit with it as the exit code and read `%ERRORLEVEL%`.) ______

## Part D. Think (15 minutes)

11. `WRITE` takes the **length** in trytes. What would a function like `puts` need to do to find the length of a text? ______

12. The program does not know where in memory it has been loaded. Why does it still find its own text? (One sentence; the count of relocations in the first line of `tern dis` helps.) ______

## Hand in

The filled sheet, `ask.asm` and `echo.asm`.
