# Lab 4: Names and kinds

**Kind:** Worksheet
**Level:** College.
**Time:** 90 minutes

Files: `code/mini.c`, `code/bad1.mini`, `code/bad3.mini`, `code/undecl.c`. Work in a copy of `mini.c`.

## 1. The messages

Run `mini -c` on `bad1.mini`, `bad3.mini`. Write for each the message and the line:

1. `bad1.mini`: ______
2. `bad3.mini`: ______

Write four small Mini programs of your own, each with one different mistake of meaning, and give the message for each:

3. a name declared twice: ______
4. an array with an index but declared as a single number: ______
5. a use of `t[1]` before `var t[4];` (the declaration comes after the use): ______
6. an array of size 0: ______ (which step gives the message: scanner, parser or check?) ______

## 2. The real compiler

Run `tern cc undecl.c -S`.

7. How many errors does it report? ______ How many does Mini report for a program with three mistakes? ______
8. What does the message about `unsigned` say, and why is it a message about the number system? ______

## 3. A new check

Add a check: `a / 0` and `a % 0` with the **number** 0 on the right are an error when the program is compiled.

9. Where in `mini.c` do you put it (function name)? ______ Write the lines: ______
10. A test with `print a / 0;`: the message ______
11. Does `print a / b;` with `b` = 0 at run time still compile? ______ What happens when it runs? ______ (This is week 9.)

## 4. Static or dynamic

12. For each, say whether the **compiler** can find it or only the **running program**: a name that is not declared ______ ; `t[i]` with `i` = 9 and a size of 4 ______ ; `t[9]` with a size of 4 ______ ; `a / b` with `b` = 0 ______

## Hand in

The sheet and your changed lines.
