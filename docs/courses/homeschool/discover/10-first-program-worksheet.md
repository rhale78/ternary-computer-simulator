# Worksheet 10: What does the program say?

**Kind:** Worksheet
**Level:** Start (8 to 11).
**Time:** 15 minutes

Be the computer. Read each program and write what it prints. (The real machine writes a blank before every number; you may leave it out.)

Program for question 1:

```basic
PRINT "Hi"
FOR i = 1 TO 3
  PRINT i * 2
NEXT i
PRINT 3 + 4 * 2
```

1. What does the first program print? (As in school sums, the machine does `*` before `+`.) ______

Program for question 2:

```basic
FOR i = 1 TO 4
  PRINT "Ho";
NEXT i
PRINT
PRINT "Done"
```

2. What does the second program print? (A semicolon at the end of `PRINT` keeps the next word on the same line.) ______

3. Write a program that prints the word `Tern` five times, one under the other.

   *Room to write: 5 cm*

4. This line has a mistake: `PRNT "Hello"`. Find it and write the line right.

   ______

## Check-up

5. What does `INPUT n$` do? ______

6. Why do we write `*` and not `×`? ______

7. In `FOR i = 1 TO 3`, what is `i` the second time round? ______

## Answers

1. `Hi`, then 2, 4 and 6 on three lines, then 11. (3 + 4 × 2: times first.) The real machine prints ` 2`, ` 4`, ` 6` and ` 11`.
2. `HoHoHoHo` on one line, then `Done` on the next.
3. For example `FOR i = 1 TO 5`, then `PRINT "Tern"`, then `NEXT i`.
4. `PRNT` should be `PRINT`.
5. It waits for you to type something and keeps it in the box `n$`.
6. The keyboard has no `×`. The star means times in all programming languages.
7. 2.
