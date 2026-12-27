# Lab 1: your first programs

**Kind:** Worksheet
**Level:** College.
**Time:** 60 minutes
**You need:** the simulator running (the web page, or `tern` on the command line), and lesson 1.
**You will have:** four small programs that you wrote, ran and explained, and a table that shows the same number in three forms.

The programs of this lab are in `docs/courses/assembly/code/`. In the web page you can paste them into **Your own, without TernDOS**. On the command line, work in that folder.

## Part A. Run a program (15 minutes)

1. Run `first.asm` with the trace:

   ```text
   tern run --bare first.asm --trace
   ```

   How many instructions did it run, and how many cycles? ______ and ______

2. Before you look: `SUB A, 20` was run when `A` held 13. What does `A` hold afterwards? ______ Which trace line says it? ______

3. Open the program in the web page and step through it. Which register does the instruction `NEG C, A` change? ______ Does it change `A`? ______

## Part B. One number, three forms (10 minutes)

4. Fill the table. Use `MOV A, <number>` and `HLT` in a program of your own and read the registers table; the last column is the base 27 digits.

| Number | Trits of `A` (the six on the right) | Base 27 |
|---|---|---|
| 5 | | |
| -5 | | |
| 0t1T0 | | |
| 100 | | |

5. What do you notice about the trits of 5 and of -5? ______

6. Write `A` = 40 with the assembler's notation for trits, `0t...`. ______ Why is 40 a special number? (Think of 1 + 3 + 9 + 27.) ______

## Part C. Write programs (25 minutes)

7. Write a program that computes `3 * 7 - 5` with `MOV`, `ADD` and `SUB` only, no `MUL`, and leaves the answer in `A`. Write your program here:

   ```text
   ______
   ______
   ______
   ```

8. Write a program that swaps `A` and `B` with the help of `C`. Test it with `A` = 1 and `B` = 2. Which three instructions do you use? ______

9. Write a program that makes `A` equal to `|B - C|` (the absolute value of the difference) with `SUB` and `ABS` (`ABS A, B` puts the value of `B` without its sign into `A`). Test with `B` = 3, `C` = 10 and `A` should be 7. ______

10. `ADD A, A` doubles. Write the shortest program that makes `A` equal to 8 times `B` with one `MOV` and then only `ADD`. How many `ADD`s? ______

## Part D. Think (10 minutes)

11. A word has 18 trits. What is the largest number? ______ What is the smallest? ______ What is special about the two?

12. Run this program and say what happened to `A`:

    ```asm
    _start: MOV A, 193710244
            ADD A, 1
            HLT
    ```

    `A` = ______. In binary you know this as an overflow. What does the flag `C` (the carry, in the last line of the register list; lesson 2 has more about flags) show after the run? ______

## Hand in

The filled sheet, and your programs of questions 7 to 10.
