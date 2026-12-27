# Worksheet 9: First programs

**Kind:** Worksheet
**Level:** School (14 to 18).
**Time:** 25 minutes

Use `HI.ASM` of the unit.

1. What does `.equ WRITE, 15` do? ______

2. Which register holds the number of the service? ______ Which holds the address of the text? ______ Which holds its length? ______

3. The text is `"Three places!\n"`. `\n` is one character. How many trytes does the text need, and what is `end - text`? ______

4. What would happen if `D` were 0? ______

5. Write the lines that end a program with the code 0.

   ______

## Check-up

6. What does a label name? ______

7. What is `INT 33`? ______

8. What does the assembler give you when a line is wrong? ______

## Answers

1. It gives the name `WRITE` to the number 15, so that `MOV A, WRITE` is the same as `MOV A, 15`.
2. `A`; `C`; `D`.
3. 14 characters: "Three places!" has 13 and the line end is the 14th. So `end - text` is 14.
4. Nothing is written: a length of 0 means no characters.
5. `MOV A, EXIT` and `MOV B, 0` and `INT 33`.
6. An address in the program.
7. A call of the system: `A` says what to do.
8. A message with the file, the line, and what is wrong; often what to write.
