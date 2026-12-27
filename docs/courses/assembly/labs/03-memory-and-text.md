# Lab 3: tables and letters

**Kind:** Worksheet
**Level:** College.
**Time:** 75 minutes
**You need:** lesson 3 and the programs `reverse.asm`, `upper.asm`, `trytes.asm` and `table.asm`.
**You will have:** a program that searches a table, one that writes a text, and a picture of how the machine stores a word.

## Part A. How a word is stored (15 minutes)

1. Run `trytes.asm`. What do `B` and `C` hold at the end? ______ and ______ (Look at the program: `C` is the high tryte times 19,683 plus `B`.)

2. Change `MOV A, 20000` to `MOV A, 40000` and run again. The low tryte is now ______ and the high tryte is ______. Check: low + high × 19,683 = ______

3. Change it to `MOV A, -20000`. What are the two trytes now? ______ ______

4. Why is a **negative** number stored with a negative low tryte, and not with a "carry" as in two's complement? (One sentence.) ______

## Part B. Search a table (25 minutes)

5. Write `find.asm`: a table of 8 words, a number to look for in `D`. At the end `A` must be the **index** (0 to 7) of the first word that equals `D`, or -1 if there is none. Use `[X]+` and a counter. Test: table `7, 3, 9, 3, 0, -4, 8, 1` with `D` = 3 (answer 1), `D` = -4 (answer 5), `D` = 6 (answer -1). Your program:

   ```text
   ______
   ______
   ______
   ______
   ______
   ______
   ```

6. How many instructions does your program run for `D` = 6? ______ (the trace says)

7. Which instruction would you change to count from the end instead? ______

## Part C. Letters (25 minutes)

8. Run `upper.asm` and look at the screen line. Change the text to contain digits and a comma. Do they stay the same? ______ Which lines of the program make sure they do? ______

9. Write `count_a.asm`: counts the letters `a` in a text of your own (end with `.asciz`) and leaves the count in `A`. The text `"banana bread"` should give 4. ______

10. Write `lower.asm`: the opposite of `upper.asm`. Which two lines change? ______

11. In `table.asm` change the index to 6 and the entries to the full names of the days (`"Monday"` and so on, each in 10 trytes with `.asciz` and padding). What do you have to change in the program? ______

## Part D. Think (10 minutes)

12. `LD A, [X]` with `X` = 1001 reads a word at an odd address. Many binary processors refuse this. What does TERN-1 do? (Try it.) ______ Is that an advantage? ______

## Hand in

The filled sheet and the programs of questions 5, 9, 10.
