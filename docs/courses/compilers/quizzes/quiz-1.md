# Quiz 1: weeks 1 to 3

**Kind:** Exam
**Level:** College.
**Time:** 15 minutes
**Points:** 8

1. Which step of Mini turns a list of tokens into a tree? (1 point)
   - a) the scanner
   - b) the parser
   - c) the checks
   - d) the assembler
2. How many tokens has `a >= 10;` (without the end marker)? (1 point)
   - a) 3
   - b) 4
   - c) 5
   - d) 6
3. Why does the scanner look one character ahead? (1 point)
   - a) to know if `=` is alone or part of `==`
   - b) to skip spaces
   - c) to find the line number
   - d) to check the names
4. In `2 + 3 * 4`, which node is deeper in the tree? (1 point)
   - a) `+`
   - b) `*`
   - c) both are at the same depth
   - d) the number 2
5. What does `parse_sum` call for the two sides of a `+`? (1 point)
   - a) `parse_expr`
   - b) `parse_term`
   - c) `parse_primary`
   - d) `scan`
6. The line number in "I expected ; here" is the line of... (1 point)
   - a) the last `;`
   - b) the token after the place where the `;` is missing
   - c) the first line of the file
   - d) the declaration
7. Which does a compiler **not** do? (1 point)
   - a) refuse a program it cannot understand
   - b) run the program
   - c) make code with the same answers as the source
   - d) report a line number for a mistake
8. `tern cc twice.c -S` (default) gave four instructions and `-O0` gave seven for `x * 2 + 1`. The three that are gone are... (1 point)
   - a) the frame (`PUSH FP`, `MOV FP, SP`, `POP FP`)
   - b) the `RET`
   - c) the `LD`
   - d) the two `ADD`s
