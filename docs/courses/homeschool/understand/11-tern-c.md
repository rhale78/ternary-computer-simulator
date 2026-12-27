# Unit 11: Tern C, and what the compiler makes of it

**Level:** School (14 to 18).
**Time:** about 70 minutes, then 25 minutes for the worksheet.
**You need:** unit 10, a little C or the book chapter [Tern C 1](../../../book/3-programming/c-1-first-programs.md).
**You will have:** a student who writes a small C program with the three-way compare `<=>`, prints a number in trits with `%t`, and reads the assembly the compiler made.

```mermaid
flowchart LR
    A[SQUARES.C] -->|CC| B[assembly]
    B -->|ASM| C[SQUARES.EXE]
    C --> D[the screen]
```

*Figure 1: `CC` is a compiler: C text in, assembly out, then the assembler as in unit 9.*

## The aim

C is a language that sits one step above assembly. A **compiler** turns each line into instructions. Tern C is C with a few ternary additions. The student sees both, side by side.

## What to say and do

**1.** Type `SQUARES.C`:

```c
/* SQUARES.C - a function, a loop, and the three-way compare */
#include <stdio.h>

int square(int n)
{
    return n * n;
}

int main(void)
{
    int i;

    for (i = -2; i <= 2; i++) {
        printf("%d squared is %d (%t), and %d <=> 0 is %d\n", i, square(i), square(i), i, i <=> 0);
    }
    return 0;
}
```

Two things are new to a C programmer: `%t` prints a number in balanced ternary, and `<=>` is a three-way compare. It gives −1, 0 or 1.
**2.** Compile and run:

   ```text
   H:\>CC SQUARES.C
SQUARES.EXE: 2836 trytes
H:\>SQUARES
-2 squared is 4 (11), and -2 <=> 0 is -1
-1 squared is 1 (1), and -1 <=> 0 is -1
0 squared is 0 (0), and 0 <=> 0 is 0
1 squared is 1 (1), and 1 <=> 0 is 1
2 squared is 4 (11), and 2 <=> 0 is 1
   ```

   `(11)` after the number 4 is the trits `11` (3 + 1). At the end of each line stands the result of `i <=> 0`.
**3.** Ask for the assembly the compiler made: `CC -S SQUARES.C` writes `SQUARES.ASM`. Look at the part for `i <=> 0`:

```text
	.line	14 "SQUARES.C"
	SGN	A, X
```

The whole three-way compare became **one instruction**, `SGN A, X`: it puts −1, 0 or 1 in `A` for the sign of `X`. On a binary machine such a compare usually takes more than one instruction.
4. Read the rest with the student.

   | Instruction | What it does here |
   |---|---|
   | `PUSH X`, `PUSH A` | put a value on the **stack**, the memory used for arguments |
   | `CALL square` | jump to the function and remember where to come back |
   | `ADD SP, 2` | take the argument off the stack again |
   | `MUL A, E` | the product `n * n`, inside `square` |
   | `RET` | return |

   The call `printf(...)` pushes its six arguments, last first. After it, `ADD SP, 12` removes them. That is the rule: the caller cleans the stack.
5. Ask: "How big is each stage?" `DIR SQUARES.*` said: `SQUARES.C` 308 trytes, `SQUARES.ASM` 643, `SQUARES.EXE` 3,015. The text grows when it is translated, and the finished program is bigger again.

> **Compare with binary.** Every C compiler does this. What is particular here is `SGN` and `<=>`, and `%t`. The C of this machine also checks array indexes when you ask (`CC /B`, unit 15), which a standard C compiler does not do by default.

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| A compiler message | A typing mistake | Read the line number and the message |
| `%t` shows nothing | Not enough arguments for the format | Count the `%` and the arguments |
| The student wants to read all of the `.ASM` | It is long | Look at one line of C and the lines marked `.line` for it |

## How to see that it was understood

Ask: "Which line of the assembly belongs to `return n * n;`?" The `MOV A, E` and `MUL A, E` in `square`, each marked with `.line 6`.

**Next:** [worksheet 11](11-tern-c-worksheet.md), then [unit 12, review](12-review-3.md).
