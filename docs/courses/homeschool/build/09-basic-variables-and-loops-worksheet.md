# Worksheet 9: Boxes and loops

**Kind:** Worksheet
**Level:** School (11 to 14).
**Time:** 20 minutes

Program for question 1:

```basic
FOR n = 1 TO 4
  PRINT n * n
NEXT n
```

1. What does this program print? (The real machine puts a blank before each number; you may leave it out.)

   ______

2. Write each answer of question 1 with the signs `1`, `0` and `T`.

   ______

3. Write a program that prints the 3 times table from 3 × 1 to 3 × 5, one line each. Write the trits of the last answer.

   *Room to write: 5 cm*

4. What does `TRIT$(9)` print? (Hint: 9 is one nine and nothing else.) ______

5. In your own words, what is a **breakpoint**, and why would you set one?

   ______

## Check-up

6. What does `NEXT n` do? ______

7. What does a line that starts with `'` do? ______

8. Which key runs a program in `TB`? ______

## Answers

1. 1, 4, 9 and 16 on four lines.
2. 1 is `1`, 4 is `11`, 9 is `100`, 16 is `1TT1` (27 − 9 − 3 + 1).
3. For example: `FOR n = 1 TO 5`, `PRINT 3 * n`, `NEXT n`. The last answer is 15 = 27 − 9 − 3, so `1TT0`.
4. `+00`.
5. A place where the program stops by itself so that you can look at the boxes. You set one to see what a variable holds at that moment.
6. It goes back to the `FOR` line and takes the next value, or ends the loop when the last one is done.
7. It is a note for people; the computer skips it.
8. Shift+F5.
