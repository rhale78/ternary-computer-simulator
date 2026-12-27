# Examples: the same task in five languages

**Level:** School. You should have typed a program once ([first hour](first-hour.md), step 5).
**Time:** 20 minutes
**You need:** TernarySim running, and a folder to write in. The examples use drive H, the folder of your real computer: type `H:` first. Drive C works as well.
**You will have:** the same small program in BASIC, TB, Tern C, assembly and Tercet, and one larger program, all tried on the machine.

## The task

Add up the numbers 1 to 10, and say the result: **55**.

Type each program into a file with `EDIT`, or with `COPY CON NAME.EXT` (end with Ctrl+Z on an empty line).

## 1. BASIC

`SUM.BAS`:

```basic
total% = 0
FOR n% = 1 TO 10
  total% = total% + n%
NEXT n%
PRINT "The sum of 1 to 10 is"; total%
```

```text
H:\>BASIC SUM.BAS
The sum of 1 to 10 is 55
```

BASIC runs the text line by line. There is nothing to translate. The `%` says "whole number".

## 2. TB: the same BASIC, with windows

The same file, `SUM.BAS`, in the editor with a debugger:

```text
TB SUM.BAS
```

Press F5 to run it (the line at the bottom shows the keys), F9 to put a breakpoint on a line, F8 to go on by one statement, F6 for the immediate window where you can type `PRINT total%`. `TB /RUN SUM.BAS` runs it at once, shows the result and waits for a key.

## 3. Tern C

`SUM.C`:

```c
#include <stdio.h>

int main(void)
{
    int total = 0;
    int n;
    for (n = 1; n <= 10; n = n + 1) {
        total = total + n;
    }
    printf("The sum of 1 to 10 is %d\n", total);
    return 0;
}
```

```text
H:\>CC SUM.C
SUM.EXE: 2804 trytes
H:\>SUM
The sum of 1 to 10 is 55
```

`CC` translates the text into a program, `SUM.EXE`. The program runs by itself afterwards. Tern C is C with extras for threes; this program uses none of them. (In the editor, F5 does both steps.)

Add `/B` (`CC /B SUM.C`) and the program also checks every index of an array, and stops at a wrong one instead of writing where it should not.

## 4. Assembly

`SUM.ASM`:

```asm
; SUM.ASM - adds 1 to 10 and gives the sum back as the exit code
        .equ  EXIT, 1

        .text
_start:
        MOV   B, 0                      ; B is the total
        MOV   C, 10                     ; C counts down from 10
again:
        ADD   B, C
        DJNZ  C, again                  ; C = C - 1, and back while C is not 0
        MOV   A, EXIT                   ; exit(total)
        INT   33
```

```text
H:\>ASM SUM.ASM
SUM.EXE: 11 trytes
H:\>SUM
H:\>ECHO %ERRORLEVEL%
55
```

It is 11 trytes long, against 2,804 for the C program (that one carries the code of `printf`). This program does not print: writing a number as text takes a routine of about twenty lines, and so the sum leaves as the exit code of the program. `INT 33` asks TernDOS for a service; the number in `A` says which. Chapter 1 of [assembly in the book](../book/3-programming/asm-1-first-instructions.md) goes through the instructions.

## 5. Tercet

`SUM.TCT`:

```text
var total = 0
for n in 1..10
    total = total + n
end for
say "The sum of 1 to 10 is {total}"
```

```text
H:\>TCT /R SUM.TCT
The sum of 1 to 10 is 55
```

`TCT` translates Tercet into Tern C and then into a program; `/R` runs it. `let` makes a name that never changes. The program needs `var`, because `total` does. If you write `let`, the translator says: `total was made with 'let' in line 1 and does not change; 'var' makes one that does`.

## Side by side

| | BASIC | Tern C | Assembly | Tercet |
|---|---|---|---|---|
| size of the program | none: the text runs | 2,804 trytes | 11 trytes | 3,454 trytes |
| prints the number | yes | yes | no | yes |
| where it is best | first steps | the system, speed, control | seeing what the machine does | programs that watch and react |

The last row is the plain opinion of the author, not a test of this program. Tercet's own book ([part 3](../book/3-programming/tercet/README.md)) shows what it is for.

## One larger program: primes

The sieve of Eratosthenes: write down the numbers from 2 up, and cross out all multiples of each number that is not crossed out yet. What is left is prime. `PRIMES.C`:

```c
#include <stdio.h>

#define LAST 100

int main(void)
{
    char crossed[LAST + 1];
    int count = 0;
    int p;
    int m;
    for (p = 0; p <= LAST; p = p + 1) {
        crossed[p] = 0;
    }
    for (p = 2; p <= LAST; p = p + 1) {
        if (crossed[p] == 0) {
            count = count + 1;
            printf("%d ", p);
            for (m = p * p; m <= LAST; m = m + p) {
                crossed[m] = 1;
            }
        }
    }
    printf("\n%d primes up to %d\n", count, LAST);
    return 0;
}
```

```text
H:\>CC PRIMES.C
PRIMES.EXE: 2868 trytes
H:\>PRIMES
2 3 5 7 11 13 17 19 23 29 31 37 41 43 47 53 59 61 67 71 73 79 83 89 97
25 primes up to 100
```

Things to try:

- Change `LAST` to 1000. How many primes? (168; run it and check.)
- Why does the inner loop start at `p * p`? The smaller multiples were crossed out by smaller primes already.
- Look at the same program in BASIC: `C:\SAMPLES\PRIMES.BAS`, and press F5 in `TB`. It also prints how long it took.
- Run it with the machine slowed down, and watch the loop in the **Code** view ([first hour](first-hour.md), step 6).

## Where next

[Part 3 of the book](../book/3-programming/README.md) teaches each language from the start. `C:\SAMPLES` has more than 60 programs to read and change.
