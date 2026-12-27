# Worksheet 18: What a line costs

**Kind:** Worksheet
**Level:** School (14 to 18).
**Time:** 25 minutes

1. `square(n)` compiled to `MOV A, E`, `MUL A, E`, `RET`. Write what `cube(n)` compiled to.

   ______

2. How many instructions would you expect for `n * n * n * n` (with the `RET`)? ______

3. List the usual steps of a compiler, in order.

   ______

4. A compiler is "a program that reads text and writes text". Which text does `CC` read? Which does it write with `-S`?

   ______

5. Why does `n * 3` need no `MUL` here? (Hint: unit 2, shortening.)

   ______

## Check-up

6. What does `.line` do in the assembly? ______

7. What does `CC -S` write? ______

8. Does the compiler run on the processor it makes programs for? ______

## Answers

1. `MOV A, E`, `MUL A, E`, `MUL A, E`, `RET`.
2. Five: one `MOV`, three `MUL`, and `RET`.
3. Words (tokens), structure (a tree), assembly, numbers.
4. It reads the C file; with `-S` it writes the assembly file.
5. A multiplication by 3 is a shift by one trit (`SHL A, E, 1`), a cheaper instruction than a full multiplication.
6. It marks which line of the C file the following instructions come from.
7. The assembly text (a `.ASM` file) instead of the finished program.
8. Here yes: `CC` runs on the machine, as a program of its own.
