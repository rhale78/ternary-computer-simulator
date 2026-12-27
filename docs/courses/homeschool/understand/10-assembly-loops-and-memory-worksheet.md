# Worksheet 10: Loops

**Kind:** Worksheet
**Level:** School (14 to 18).
**Time:** 25 minutes

The table is `5, -3, 0, 12, -7, 0, 0, 9, -1, -20`.

1. How many numbers are below zero? ______ Above zero? ______ Zero? ______

2. Where does `BR3 below, again` go for the number 12? ______ For −7? ______ For 0? ______

3. `DJNZ B, next` with `B` = 10 at the start. How many times does the loop body run? ______

4. Change the program to count the numbers *above* zero. Which line changes? What is the answer?

   ______

5. Why does the program add 48 before it writes?

   ______

## Check-up

6. What does `TST E` do? ______

7. What does `[X]+` mean in `LD E, [X]+`? ______

8. Which instruction has three ways out? ______

## Answers

1. Below: 4 (−3, −7, −1, −20). Above: 3 (5, 12, 9). Zero: 3 (0, 0, 0).
2. 12 goes to `again` (above zero, the jump on `+`). −7 goes to `below`. 0 does not jump: the next line `JMP again` takes it to `again`.
3. 10 times.
4. Swap the two labels, `BR3 again, below`: then `+` goes to `below` and `-` to `again`. The answer is 3. (The label `below` is then a misleading name; rename it.)
5. The system writes characters, and the character for the digit 0 is the number 48. The count 4 plus 48 gives the character `4`.
6. It sets the flag `S` to `-`, `0` or `+` by the value in `E`.
7. Use the address in `X`, and then move `X` on to the next word.
8. `BR3`.
