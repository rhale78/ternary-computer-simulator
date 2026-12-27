# Lab 8: the first program of the machine

**Kind:** Worksheet
**Level:** College.
**Time:** 90 minutes
**You need:** lesson 8, and `counter.asm` from `docs/courses/assembly/code/`, and `HELLO.ASM`, `SUM.ASM` and `BLINK.ASM` from `os/bare/`.
**You will have:** a boot disk of your own with your own program on it, and the first step of the project.

## Part A. Three ways to start (30 minutes)

1. Run `os/bare/HELLO.ASM` the three ways of the lesson: directly, as a boot disk, as a ROM. Write the line "The program has ended" or the last line in brackets for each:

   directly: ______
   boot disk (`--seconds 4`): ______
   ROM (`--seconds 1`): ______

2. The numbers of instructions are very different. Explain in two sentences why the boot disk run has so many more. ______

3. Change the greeting in `HELLO.ASM` to a text of your own and a different line and column. Which numbers do you change? ______

## Part B. The counter (30 minutes)

4. Run `counter.asm` bare for one second (`--seconds 1`). What does the screen show? ______ And after two seconds? ______

5. Boot it: `tern bootable counter.asm -o counter.tfs`, then `tern run counter.tfs --seconds 8`. What number? ______ Why is it smaller than 800? ______

6. Change the number of digits from 6 to 3. What happens when the count passes 999? ______

7. Make the counter count seconds, not hundredths: the screen number is `ticks / 100`. Which instruction do you add before the loop of the digits? ______ How many cycles does it add per update? ______

## Part C. First step of the project (25 minutes)

8. Read the project page. Choose your project and write down what the screen has to show, in one sentence. ______

9. Write the first 20 lines: the table of vectors, the timer, the screen cleared. Run it bare for 0.5 seconds. Which line of your program tells the processor where the table is? ______

10. Draw the memory map of your program (from address 1000): where are the code, the data, the table of vectors, the stack? Use `tern dis`. `tern asm` does not take `.org`, so make a copy of your program without its `.org` lines and the `JMP` under each, then `tern asm copy.asm -o copy.exe` and `tern dis copy.exe`. The offsets plus 1000 are the addresses; the table of vectors is where your `.org` put it. Hand in the drawing.

## Part D. Think (5 minutes)

11. Name three things that `counter.asm` would not do if the machine had a second program running at the same time. ______

## Hand in

The filled sheet, your plan of the project (8), and the drawing (10).
