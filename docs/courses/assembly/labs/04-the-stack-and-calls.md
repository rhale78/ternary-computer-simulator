# Lab 4: follow the stack

**Kind:** Worksheet
**Level:** College.
**Time:** 90 minutes
**You need:** lesson 4, and `calls.asm`, `fact.asm`, `add3.c`, `usec.asm`, `sumw.asm` and `usesum.c` from `docs/courses/assembly/code/`.
**You will have:** a drawing of the stack in your own hand, a function of your own, and a C program that calls it.

## Part A. The stack, step by step (25 minutes)

1. Run `calls.asm` with `--trace`. Fill in the table: the value of `SP` and the word on top of the stack after each instruction.

| After the instruction | `SP` | Top of the stack |
|---|---|---|
| `CALL triple` (the first time) | | |
| `RET` (the first time) | | |
| `CALL triple` (the second time) | | |
| `RET` (the second time) | | |

2. Why is the same address, 1011, the place of `triple` in both calls, but the return addresses are different? ______

3. Run `fact.asm` with `A` = 4 instead of 7 (change `MOV A, 7`). What is `A` at the end? ______ How many instructions? ______

4. At the deepest point of `fact` for 4, how many words are on the stack? ______ Draw the stack here, from `SP` upwards (write what each word is):

   ```text
   ______
   ______
   ______
   ______
   ```

## Part B. Calling a C function (25 minutes)

5. Compile `add3.c` with `tern cc add3.c -S` and again with `-S -O0`. Which registers does each version use for the three arguments? ______

6. Build and trace `usec.asm`: `tern cc add3.c -S -o add3.asm`, then `tern asm usec.asm add3.asm -o usec.exe`, then `tern run --bare usec.exe --trace`. At the `CALL`, `SP` goes from 994 to 992. What is stored at 992? ______ What are the words at 994, 996 and 998? ______

7. Change `usec.asm` so that it calls `add3(1, 2, 3)`. In which order do you push? ______ What is `A` at the end? ______

8. Remove the line `ADD SP, 6` from `usec.asm` and run it. What is `SP` at the end? ______ Why is that a bug even though the answer in `A` is right? ______

## Part C. Write a function (30 minutes)

Questions 10 to 12 run on TernDOS, the operating system of the machine (lesson 6 is all about it). Put your files into one folder. In the web page, share that folder with the machine as drive H and type `H:` at the prompt. On the command line: `tern build os -o <folder of the disk>` once, then `tern run <folder of the disk>/disk.tfs --share <your folder> --type "h:" --type "cc usemax.c maxw.asm" --type "usemax"`, with one `--type` for each line you want to type.

9. Write `maxw.asm`: a function `maxw(a, b)` that returns the larger of two words in `A`, following the rules of the course (arguments on the stack, result in `A`). Write a `_start` that calls it with 17 and 42 and halts. Your function:

   ```text
   ______
   ______
   ______
   ______
   ______
   ```

10. Write a C program that calls your `maxw` (as in `usesum.c`) and prints the answer for `maxw(3, 8)` and `maxw(-5, -9)`. Compile with `cc usemax.c maxw.asm` on TernDOS. The two lines it prints: ______

11. In `sumw.asm` replace the line `POP X` by `NOP` (keep the label `.end:`), compile `cc usesum.c sumw.asm` and run `usesum`. What does TernDOS say? ______ Why does a missing `POP` end in that, and not in a wrong sum? ______

## Part D. Think (10 minutes)

12. The stack grows toward lower addresses. A program calls itself without end. What happens, on TernDOS? Try it with a small C function (`int f(int n) { return f(n + 1); }`). ______

## Hand in

The filled sheet, `maxw.asm` and `usemax.c`.
