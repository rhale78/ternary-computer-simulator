# Final exam: assembly

**Kind:** Exam
**Level:** College.
**Time:** 120 minutes
**Points:** 100

You may use the page of the instruction set and a calculator. No machine.

1. Write -7 with the signs `T`, `0` and `1` (as in `0t...`). (4 points)

   ______

2. What is `A` at the end of each run? (6 points)

   ```asm
           MOV   A, 10
           MOV   B, 4
           CMP   A, B
           JGT   big
           MOV   A, 0
   big:    ADD   A, B
           HLT
   ```

   a) as written: ______
   b) with `MOV B, 12` in the second line: ______

3. Write a program that adds the five words of a table and leaves the sum in `A`. Use `[X]+` and `DJNZ`. Guard against a table of length 0. (8 points)

   ______
   ______
   ______
   ______
   ______
   ______

4. `SP` is 1000. The program runs `PUSH A`, `PUSH B`, `CALL f`. What is `SP` at the first instruction of `f`? What is at the address `SP` points to? (8 points)

   ______

5. Write a function `twice(n)` that follows the calling convention of the course: the argument is on the stack, the result is in `A`, and `X`, `Y`, `FP` and `SP` come back unchanged. Then write the three lines that call it with 21. (10 points)

   ______
   ______
   ______
   ______
   ______
   ______

6. A number has three words. Explain how you add two such numbers, with the instruction names and what the carry does. (6 points)

   ______
   ______

7. `SHL A, 2` and `MUL A, 9` give the same result. Which one do you prefer, and why? Give the cost in cycles that we measured. (6 points)

   ______
   ______

8. `IVEC` is 2187. (a) At which address is the slot of vector -3? (b) At which address is the slot of `INT 12`? (c) After a division by zero, `EPC` points at which instruction? What must the handler do if the program is to go on? (8 points)

   ______
   ______
   ______

9. The timer handler of a program ends with `RETI` but does not write to `PENDING`. Describe what happens and why. (8 points)

   ______
   ______

10. A TernDOS program wants to write the 5 characters at the address `msg` to the screen. Give the register contents before `INT 33`. What does `A` hold after the call if all went well? (8 points)

    ______
    ______

11. Name two things in this course that work exactly as on a binary processor, and two things that are different on this machine because of the three levels. For each of the two different things say whether it is an advantage or a disadvantage. (10 points)

    ______
    ______
    ______
    ______

12. Your program runs on an empty machine (`tern bootable`). Name four things it has to do itself before the main loop that counts ticks. (8 points)

    ______
    ______

13. A function in assembly pushes `X` at the start but never pops it. It is called from a C program. What do you expect to see, and why? (10 points)

    ______
    ______
