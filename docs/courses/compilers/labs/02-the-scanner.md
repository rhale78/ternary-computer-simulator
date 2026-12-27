# Lab 2: The scanner

**Kind:** Worksheet
**Level:** College.
**Time:** 90 minutes

Files: `code/mini.c`, `code/tok.mini`, `code/badchar.mini`. Work in a copy of `mini.c`.

## 1. Tokens by hand

Write the tokens of `print (a + 12) * b[3];` as a list of kinds (`print`, `(`, `name a`, ...).

1. The list: ______
2. How many tokens (without the end marker)? ______ Check with `mini -t` after you have put the line in a file.

## 2. Longest match

3. What does the scanner give for `a<=b`? For `a< =b`? ______
4. What does it give for `a=====b`? ______ Check with `mini -t`. Is the result what you expected? ______
5. A name may be 11 letters. What does `mini -t` give for a name of 20 letters? ______ Is that good? ______

## 3. Errors

Run `mini -t badchar.mini`.

6. The message: ______
7. Which line number? ______ Why is there no column? ______

## 4. A second kind of comment

Mini has comments that begin with `#`. Change `mini.c` so that `//` also begins a comment.

8. Which function and which line did you change? ______
9. Write the new line: ______
10. A test program `slash.mini` with a `//` comment on the first line, and a `#` comment after a statement. The output of `mini -c`: ______
11. What does `a = 6 / 2;` give now? ______ (This must still work.)

## Hand in

The sheet and your changed lines.
