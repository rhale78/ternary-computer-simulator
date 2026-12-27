# Tern C 1: first programs

**Level:** School (age 12 to 17), after some BASIC. Readable from age 10 if someone helps with the words.
**You need:** [BASIC 1](basic-1-first-steps.md) (variables, loops, `IF`), and how to type at the prompt ([chapter 4](../2-using/04-the-prompt.md)).

Tern C is the C language, bent a little for a machine that counts in threes. This chapter is the plain C part: if you know C from another computer, most of it is old news, and [chapter 2](c-2-ternary-c.md) is where the differences are. Every program below was compiled by the real `CC` on the real TernDOS and run there.

## 1. From a text file to a program

A C program goes through three steps:

```text
FIRST.C  --CC-->  FIRST.EXE  --type FIRST-->  it runs
(you write it)   (the compiler)               (the machine)
```

You write `FIRST.C` in `EDIT` ([chapter 6](../2-using/06-edit.md)). `CC FIRST.C` turns it into `FIRST.EXE`. Typing `FIRST` runs it. Here is the program:

```c
/* FIRST.C - variables, a loop, and a decision */
#include <stdio.h>

int main(void)
{
    int sum = 0;
    int i;

    for (i = 1; i <= 10; i++) {
        sum += i;
    }
    printf("The sum of 1 to 10 is %d\n", sum);
    printf("In balanced ternary that is %t\n", sum);
    if (sum > 50) {
        puts("big");
    } else {
        puts("small");
    }
    return 0;
}
```

```text
H:\>CC FIRST.C
FIRST.EXE: 3188 trytes
H:\>FIRST
The sum of 1 to 10 is 55
In balanced ternary that is 1T001
big
```

Reading it:

| Piece | Meaning |
|---|---|
| `#include <stdio.h>` | Bring in the declarations for `printf` and `puts`. Without it the compiler does not know them. |
| `int main(void)` | Where the program starts. `void` means it takes nothing. |
| `int sum = 0;` | A box for a whole number. In Tern C an `int` is **18 trits** long. |
| `for (i = 1; i <= 10; i++)` | Start with 1; go on while `i` is at most 10; add 1 after each round. |
| `{ ... }` | A block. Always write the braces, even for one line. |
| `printf("%d", sum)` | Print a number in decimal. |
| `%t` | Tern C's own format: print in **balanced ternary**. 55 is `1T001`: 81 - 27 + 0 + 0 + 1. |
| `return 0;` | The program ends. 0 means "all went well". |

The compiler told us the size of the finished program: 3,188 trytes. Of those, most is the `printf` machinery; the program of the loop itself is small. A tryte is 9 trits, so a program of 3,188 trytes is about 29,000 trits, whatever that is in your favourite binary measure.

## 2. Functions, arrays and text

```c
/* FUNCS.C - functions, an array, a string */
#include <stdio.h>
#include <string.h>

int gcd(int a, int b)
{
    return b == 0 ? a : gcd(b, a % b);
}

int largest(int list[], int count)
{
    int best = list[0];
    int i;

    for (i = 1; i < count; i++) {
        if (list[i] > best) {
            best = list[i];
        }
    }
    return best;
}

int main(void)
{
    int numbers[6] = { 12, 7, 99, 42, 3, 64 };
    char word[20] = "ternary";
    int i;

    printf("gcd(84, 36) = %d\n", gcd(84, 36));
    printf("largest = %d\n", largest(numbers, 6));
    printf("%s has %d letters\n", word, strlen(word));
    for (i = strlen(word) - 1; i >= 0; i--) {
        putchar(word[i]);
    }
    putchar('\n');
    return 0;
}
```

```text
H:\>CC FUNCS.C
FUNCS.EXE: 3257 trytes
H:\>FUNCS
gcd(84, 36) = 12
largest = 99
ternary has 7 letters
yranret
```

- `gcd` is Euclid's method for the greatest common divisor, written the way he thought of it: the gcd of `a` and `b` is the gcd of `b` and the leftover of `a / b`, until the leftover is 0. A function that uses itself is **recursive**.
- An array `numbers[6]` has places 0 to 5. Counting from 0 is the rule in C.
- A text is an array of `char`, ended by a 0. `strlen` counts up to that 0. On this machine a `char` is **one tryte**, not 8 bits, so a character can be one of 19,683 values and a letter like `é` fits.
- `strlen` gives the number of characters before the 0. The loop at the end counts `i` down from the last letter to the first and prints them one by one: the word backwards.

## 3. What the compiler really made

`CC -S` stops before the end and keeps the assembly text. For this tiny program:

```c
int twice(int x)
{
    return x * 2;
}

int main(void)
{
    return twice(21);
}
```

```text
H:\>CC -S TWICE.C
H:\>TYPE TWICE.ASM

	.func	twice
	.text
	.line	1 "TWICE.C"
twice:
	LD	E, [SP+2]
	.line	3 "TWICE.C"
	MOV	A, E
	ADD	A, A
	RET
	.endfunc

	.func	main
	.text
	.line	6 "TWICE.C"
main:
	.line	8 "TWICE.C"
	MOV	A, 21
	PUSH	A
	CALL	twice
	ADD	SP, 2
	RET
	.endfunc
```

Read it like a story:

1. `main` puts 21 into register `A`, pushes it on the stack and calls `twice`.
2. `twice` loads its argument from the stack (`[SP+2]`: above the return address) into `E`, then moves it into `A`. "Times 2" became `ADD A, A`: the compiler knows adding a number to itself is cheaper than a multiplication.
3. The answer comes back in `A`. `main` removes the pushed argument (`ADD SP, 2`) and returns it. The number 42 becomes the exit code:

```text
H:\>TWICE
H:\>ECHO %ERRORLEVEL%
42
```

The assembly is explained in [Assembly 1](asm-1-first-instructions.md). The compiler's whole method is in [Part 5](../5-inside/README.md).

## 4. When the compiler says no

The compiler writes the file name, the line, and what is wrong. A real message, from a program that included a header that does not exist:

```text
H:\>CC PARENT.C
PARENT.C(4): error: cannot find the include file "process.h"
PARENT.C(10): error: function 'spawnl' is not declared; add its #include or a pr
ototype such as int spawnl(int x);
PARENT.C(10): error: 'P_WAIT' is not declared
```

Read the **first** error first. The other two came from the first: with no header, the compiler did not know `spawnl` or `P_WAIT` either. The cure was to use `dos.h`, which has them. When there are several errors, fix one, compile again.

`CC` reports at most 20 errors. The full list of options and limits is in [the Tern C reference](../../toolchain/tern-c.md).

## 5. The rules that are different here

| In other C | On the TERN-1 |
|---|---|
| `int` is 16 or 32 bits | `int` is 18 trits, from -193,710,244 to 193,710,244 |
| `char` is 8 bits | `char` is one tryte (9 trits) |
| `unsigned` exists | There is **no `unsigned`**. The compiler says so and explains why: a number carries its sign in its own trits |
| a number that is too big wraps at a power of two | it wraps around **zero**: 193,710,244 + 1 is -193,710,244 |
| structs have padding | structs have none; `sizeof` counts in trytes |

## Exercises

1. In `FIRST.C`, change the loop to add 1 to 100. What does it print for `%d`, and does the answer equal the BASIC chapter's?
2. `gcd(84, 36)`: write down the steps the function takes.
3. In `FUNCS.C`, what would `for (i = strlen(word) - 1; i > 0; i--)` print instead? (Look at the last test.)
4. `CC` says `FIRST.EXE: 3188 trytes`. How many trits is that? (A tryte is 9 trits.)
5. What does `printf("%t", 4)` print?

**Answers**

1. It prints `5050` for `%d`. The same number that BASIC found.
2. `gcd(84, 36)` calls `gcd(36, 12)` (84 divided by 36 leaves 12), then `gcd(12, 0)` (36 divided by 12 leaves 0), and `b` is 0, so the answer is 12.
3. `yranre`: the test `i > 0` stops before the letter at place 0, so the first letter, `t`, is left out.
4. 3,188 times 9 is 28,692 trits.
5. `11`, which is 3 + 1.

Next: [Tern C 2: the ternary parts](c-2-ternary-c.md).
