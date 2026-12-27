# Worksheet 11: Tern C

**Kind:** Worksheet
**Level:** School (14 to 18).
**Time:** 25 minutes

1. What does `printf("%d %t", 5, 5)` print? (Write 5 in trits first.) ______

2. What are the three values of `x <=> 0`? ______ What is `-7 <=> 0`? ______ And `0 <=> 0`? ______

3. Which one assembly instruction did the compiler use for `i <=> 0`? ______

4. In `square`, `return n * n;` gives two instructions. Write them.

   ______

5. Write a C function `int sign(int x)` that returns `x <=> 0`, and say what you expect for 12, 0 and −3.

   ______

## Check-up

6. What does a compiler do? ______

7. What does `PUSH` do? ______

8. Which option of `CC` writes the assembly? ______

## Answers

1. `5 1TT` (5 = 9 − 3 − 1 = `1TT`).
2. −1, 0 and 1. `-7 <=> 0` is −1. `0 <=> 0` is 0.
3. `SGN`.
4. `MOV A, E` and `MUL A, E` (the argument has been loaded into `E` before).
5. For example `int sign(int x) { return x <=> 0; }`. It gives 1, 0 and −1.
6. It translates a program written in a language like C into instructions of the machine.
7. It puts a value on the stack.
8. `-S`.
