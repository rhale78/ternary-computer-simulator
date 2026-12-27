# BASIC 2: going deeper

**Level:** School (age 12 to 17). The first two sections are readable from age 10.
**You need:** [BASIC 1](basic-1-first-steps.md): variables, `PRINT`, `INPUT`, `FOR`, `IF`, `WHILE`.

This chapter adds the things that make a program longer than a page possible: your own commands (`SUB`), your own calculations (`FUNCTION`), lists of values (arrays), files, three-way choices, pictures and sound. All outputs below were printed by the real machine.

## 1. Your own commands: SUB and FUNCTION

A `SUB` is a piece of program with a name. You give it a list of things to work on, and you start it with `CALL`. A `FUNCTION` is the same, but it gives an answer back, like `LEN` or `SQR`.

```basic
' SUBS1.BAS - a SUB and a FUNCTION
FUNCTION Fact(n)
  IF n <= 1 THEN
    Fact = 1
  ELSE
    Fact = n * Fact(n - 1)
  END IF
END FUNCTION

SUB Stars(count)
  PRINT STRING$(count, "*")
END SUB

FOR k = 1 TO 5
  CALL Stars(k)
NEXT
FOR k = 1 TO 6
  PRINT k; "! ="; Fact(k)
NEXT
```

```text
H:\>BASIC SUBS1.BAS
*
**
***
****
*****
 1 ! = 1
 2 ! = 2
 3 ! = 6
 4 ! = 24
 5 ! = 120
 6 ! = 720
```

Three things to see:

- A function gets its answer back by **assigning to its own name**: `Fact = 1`.
- `Fact` calls itself with a smaller number. That is called **recursion**. `Fact(5)` is 5 times `Fact(4)`, and so on down to `Fact(1)`, which is 1 and stops the chain.
- You do not need a `DECLARE` line before using a `SUB`. BASIC reads the whole file first.

## 2. Lists: arrays, DATA and READ

An array is a row of boxes with one name and a number for each box. `DIM a%(7)` makes boxes 0 to 7, eight in all. A `DATA` line holds values, and `READ` takes the next one each time.

```basic
' ARR1.BAS - an array, sorted by bubbles
DIM a%(7)
DATA 42, 7, 19, 3, 88, 25, 61, 1
FOR i% = 0 TO 7
  READ a%(i%)
NEXT
FOR pass% = 0 TO 6
  FOR i% = 0 TO 6 - pass%
    IF a%(i%) > a%(i% + 1) THEN SWAP a%(i%), a%(i% + 1)
  NEXT
NEXT
FOR i% = 0 TO 7
  PRINT a%(i%);
NEXT
PRINT
```

```text
H:\>BASIC ARR1.BAS
 1  3  7  19  25  42  61  88
```

This is a **bubble sort**. In each pass, neighbours that are in the wrong order trade places (`SWAP`), so the biggest number "bubbles" to the end. After pass 0 the 88 is last, after pass 1 the 61 is next to last, and so on. The `%` at the end of a name says "whole number"; it makes the program smaller and faster.

For eight numbers the sort makes at most 28 comparisons. For a thousand numbers it makes up to 499,500. A bubble sort is slow when the list is long. The sample `C:\SAMPLES\SORTS.C` ([the samples tour](samples.md)) races better methods against each other.

## 3. Files

A program that cannot keep anything is a toy. Files make it last.

```basic
' FILE1.BAS - write a file, read it back
OPEN "SQUARES.TXT" FOR OUTPUT AS #1
FOR i = 1 TO 5
  PRINT #1, i; i * i
NEXT
CLOSE #1
OPEN "SQUARES.TXT" FOR INPUT AS #1
WHILE NOT EOF(1)
  LINE INPUT #1, line$
  PRINT "read: "; line$
WEND
CLOSE #1
KILL "SQUARES.TXT"
```

```text
H:\>BASIC FILE1.BAS
read:  1  1
read:  2  4
read:  3  9
read:  4  16
read:  5  25
```

- `OPEN ... FOR OUTPUT AS #1` makes the file and calls it "channel 1". `PRINT #1` writes there instead of to the screen.
- `EOF(1)` becomes true at the end of the file. `LINE INPUT #1` reads a whole line into a text box.
- `KILL` deletes the file. The program above leaves nothing behind.

Run from drive `H:` and the file would be made in your own computer's shared folder; run from `C:` and it is made on the machine's own disk.

## 4. The third choice

This is what a ternary BASIC can do and a binary one cannot do so neatly. `BRANCH` looks at a number and has **three** ways, one for each sign.

```basic
' TRIT1.BAS - the three-way choice
FOR n = -2 TO 2
  BRANCH n
    NEGATIVE: PRINT n; "is negative; its trits are "; TRIT$(n)
    ZERO: PRINT n; "is zero"
    POSITIVE: PRINT n; "is positive; its trits are "; TRIT$(n)
  END BRANCH
NEXT
PRINT TRIT$(100), TRIT(100, 0), BASE27$(100)
```

```text
H:\>BASIC TRIT1.BAS
-2 is negative; its trits are -+
-1 is negative; its trits are -
 0 is zero
 1 is positive; its trits are +
 2 is positive; its trits are +-
++-0+          1            4S
```

`TRIT$(n)` is the number written with its trits: `-` is minus one, `0` is zero, `+` is plus one. `-2` is `-+`, which means -3 + 1. The last line shows 100 in three ways: as trits (`++-0+`, which is 81 + 27 - 9 + 0 + 1), `TRIT(100, 0)` the lowest trit alone (1), and `BASE27$(100)` as base 27 (`4S`: 4 times 27 is 108, and `S` stands for -8).

Look closer: base 27 is the writing that fits the machine. Three trits make one base-27 digit, so a person can read a long ternary number without counting trits. [Chapter 12 of Part 2](../2-using/12-quick-reference.md) lists the digit letters.

## 5. Pictures

`SCREEN 1` switches to the picture screen: 243 dots across and 162 down. `PSET` sets a dot, `LINE` draws a line or a box, `CIRCLE` a circle. `RGB(r, g, b)` makes a colour; each of the three amounts goes from -13 (none) to 13 (full). For pictures that move there is `FLIP`: after the first one you draw out of sight, and each one after it shows what is finished.

The picture itself is on the graphics screen, which this book cannot show as text. So the program below draws a box and a circle, then **reads the dots back** with `POINT` and prints a coarse map of them: `#` where the dot is red, `.` where it is not. That is a real picture of what is on the screen.

```basic
' DRAW2.BAS - draw a box and a circle, then read the picture back as text
DIM row$(16)
SCREEN 1
red = RGB(13, -13, -13)
LINE (9, 8)-(109, 72), red, B
CIRCLE (59, 40), 28, red
FOR r% = 0 TO 16
  line$ = ""
  FOR c% = 0 TO 55
    IF POINT(c% * 2 + 5, r% * 4 + 8) = red THEN
      line$ = line$ + "#"
    ELSE
      line$ = line$ + "."
    END IF
  NEXT
  row$(r%) = line$
NEXT
SCREEN 0
FOR r% = 0 TO 16
  PRINT row$(r%)
NEXT
```

```text
C:\>H:
H:\>BASIC DRAW2.BAS
..###################################################...
..#......................#####......................#...
..#.................#.............#.................#...
..#..............#...................#..............#...
..#.................................................#...
..#.................................................#...
..#.................................................#...
..#..........#...........................#..........#...
..#..........#...........................#..........#...
..#..........#...........................#..........#...
..#.................................................#...
..#.................................................#...
..#.................................................#...
..#..............#...................#..............#...
..#.................#.............#.................#...
..#......................#####......................#...
..###################################################...
```

The map is sampled every second dot across and every fourth dot down, so the circle shows as a ring of separate marks, not a solid curve. The box is drawn from (9, 8) to (109, 72), and its edges fall on the sampled columns and rows. The whole thing fits in a text screen, so a picture can be tested by a program.

## 6. Sound

`SOUND frequency, length` plays one note. The frequency is in hertz, the length in milliseconds. `READ` can take the notes from a `DATA` line, so a tune is a list.

```basic
' TUNE1.BAS - three notes
FOR n = 0 TO 2
  READ f
  SOUND f, 200
NEXT
DATA 262, 330, 392
PRINT "played"
```

```text
H:\>BASIC TUNE1.BAS
played
```

262, 330 and 392 hertz are C, E and G: a C major chord played note by note. This book can print the word `played`, but not the sound. To hear it, run the program in the [web page](../2-using/02-the-web-page.md) with sound on.

`PLAY "O3 L8 C E G"` takes the notes as a text. With `MB` in front (`PLAY "MB O3 L8 C E G"`) the program does not wait: it goes on while the [music plays behind it](../../os/basic.md#music-behind-the-program).

## 7. Where to go from here

- The programs in `C:\SAMPLES` are all complete BASIC programs with no line numbers: `DRAW`, `GUESS`, `HANOI`, `PRIMES`, `SINE`, `TABLE`, `WEIGH`, `WORDS`. [The samples tour](samples.md) says what each one teaches.
- The whole language, with every statement and every error message, is the reference page [BASIC](../../os/basic.md).
- When a BASIC program is too slow, the next step is [Tern C](c-1-first-programs.md).

## Exercises

1. In `SUBS1.BAS`, the call `CALL Stars(k)` is used. What does `Fact(0)` give, and why?
2. In `ARR1.BAS`, which number is in `a%(0)` after the first pass of the sort? After the last?
3. Make `FILE1.BAS` write the squares 1 to 10 instead of 1 to 5. Which line changes?
4. `BRANCH n` with `n = 40`: which of the three ways runs?
5. What does `PRINT TRIT$(4)` show? (4 = 3 + 1.)

**Answers**

1. `Fact(0)` is 1. The test `n <= 1` is true for 0, so the function answers 1 without calling itself again. (Mathematically 0! is 1 as well.)
2. After the first pass `a%(0)` is still 7: the first comparison swapped 42 and 7, so 7 moved to place 0, and nothing smaller came by. After the last pass it is 1, the smallest, because the sort ends with the list in order, as the output shows.
3. The line `FOR i = 1 TO 5`: write `10` in place of `5`.
4. The `POSITIVE` way, since 40 is above zero.
5. `++`, because 4 is 1 times 3 plus 1 times 1.

Next: [Tern C 1: first programs](c-1-first-programs.md).
