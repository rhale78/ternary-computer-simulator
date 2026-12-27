# Lab 5: Memory and protection

**Kind:** Worksheet
**Level:** College.
**Time:** 90 minutes

Files: `code/nullptr.c`, `code/overrun.c`, `code/rec.c`.

## 1. The map

Type `mem`.

1. How many trytes are free in all? ______
2. How big is the kernel's part (the book or `MEM` says)? ______
3. Start `burn 3000000 &` and type `mem` again. What changed? ______
4. Where did the program's block go: in RAM or in upper RAM? ______

## 2. Three ways to stop

Compile and run `nullptr.c`, `rec.c`, and `overrun.c` (first with `cc overrun.c`, then with `cc /B overrun.c`).

5. The message of the kernel for each: ______
6. Which of these did the **processor** notice (a trap), and which did the **compiler** put in (a check in the program)? ______
7. Without `/B`, `overrun` printed `a[9] = 81` and ended well. What did the extra write do? Where did it go? ______
8. Size of the program with and without `/B` (the compiler prints it): ______ ______ What does the check cost in size? ______

## 3. The page guard

9. A page is how many trytes? ______ How many pages is a program of 2,800 trytes? ______
10. The guard has 27 entries. What does a program that uses more pages than that need? (Read the book chapter.) ______
11. Trap -4 and trap -5: which is "no entry" and which is "read-only"? ______
12. Why is the code of a program read-only? What bug does that find? ______

## 4. Protection is not security

13. Write one thing a trusted program can do that an ordinary one cannot. ______
14. Who decides that a program is trusted in TernDOS? ______ Why does that make the guard no protection against a bad program? ______
15. What would a real system add? ______

## Hand in

The sheet.
