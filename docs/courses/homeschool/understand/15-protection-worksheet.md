# Worksheet 15: Protection

**Kind:** Worksheet
**Level:** School (14 to 18).
**Time:** 25 minutes

1. `OUTSIDE` first printed a number from its own variable and then stopped. Why was the first read allowed and the second not?

   ______

2. `OVERRUN 1` printed `Annabelle is 101 years old. She was 42.` Which part is wrong, and why was the program not stopped?

   ______

3. What does `/B` do when you compile a C program? What is the price?

   ______

4. A friend says: "A guard makes a program safe". Give one thing the guard of this machine does not check.

   ______

5. Draw the path of an address from the processor through the guard to memory. Mark where the trap happens.

   *Room to draw: 5 cm*

## Check-up

6. What does the system do with a program that touches memory not its own? ______

7. Which language of this course checks array indexes always? ______

8. Is the overrun of `OVERRUN 1` a ternary problem? ______

## Answers

1. The first address was in the memory the system gave to the program; the second was not.
2. The age is wrong: 101 instead of 42. The write ran past one variable into the next, but that memory belonged to the program itself, so the guard saw nothing wrong.
3. It adds a test of every array index. The price is time (and code), and you must ask for it.
4. Mistakes inside the program's own memory, like an overrun into the neighbouring variable.
5. Processor → guard → memory; the arrow from the guard to the system, marked *trap*, for an address outside.
6. Stops it, and says so; the rest goes on.
7. BASIC and Tercet.
8. No. It happens in any computer with C.
