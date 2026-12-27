# Worksheet 14: Instructions

**Kind:** Worksheet
**Level:** School (11 to 14).
**Time:** 20 minutes

1. A tiny program: `MOV A, 5`, `MOV B, 3`, `ADD A, B`. What is in `A` at the end? ______ And in `B`? ______

2. Write the number in `A` of question 1 with `1`, `0` and `T`. ______

3. In the listing of `HI.ASM`, `MOV A, WRITE` became `405 15`. Count the numbers in the three lines `MOV A, WRITE`, `MOV B, SCREEN`, `INT 33`: how many numbers in all?

   ______

4. Why must a program be made of numbers to run in a computer?

   ______

5. Put the steps in order: (a) the processor does it; (b) the processor reads the instruction; (c) the processor goes to the next instruction.

   ______

## Check-up

6. What does `INT 33` ask for? ______

7. How many trits are in a tryte? ______

8. Name the three answers of a compare. ______

## Answers

1. `A` is 8 (5 + 3), `B` is still 3.
2. 8 = `10T`.
3. Six: two numbers in each of the three lines (`405 15`, `414 1`, `243 33`).
4. Memory holds only numbers, so the instructions have to be numbers; the processor reads them one after another.
5. (b), (a), (c).
6. A service of the system. The number in `A` says which one.
7. Nine.
8. Less, equal, greater.
