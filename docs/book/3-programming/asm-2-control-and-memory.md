# Assembly 2: memory, the stack, functions

**Level:** College.
**You need:** [Assembly 1](asm-1-first-instructions.md). Pointers from [Tern C 2](c-2-ternary-c.md) help.

This chapter is about the three things every program of any size needs: walking through memory, calling a piece of code and coming back, and handing work between C and assembly. The programs were run with `tern run --bare` (a bare machine with no operating system, so only registers and the screen show results) and on TernDOS.

## 1. Addresses, and the forms of `LD` and `ST`

Memory is a long row of trytes. An address is a whole word. Almost every instruction that touches memory uses one of these forms:

| Written | Meaning |
|---|---|
| `[X]` | the word at the address in register `X` |
| `[X+4]`, `[FP-6]` | the word at `X + 4`, `FP - 6`. For parameters of a function: `[SP+2]` |
| `[label]` | the word at a fixed address (the program's own variable) |
| `[X]+` | use `X`, **then** add the size of the access (2 for a word, 1 for a tryte) |
| `-[X]` | subtract the size **first**, then use `X` |

`LD` and `ST` work on whole words (two trytes). `LDT` and `STT` work on one tryte, for characters. The assembler picks the shortest form. A one-tryte instruction needs only registers; one that carries a number or an address is two or three trytes long.

`[X]+` and `-[X]` are the machine's way of walking through an array: one instruction loads and moves the pointer. Together with `DJNZ` (count down and jump back) they make the standard loop:

```asm
        MOV   X, table                  ; X points at the first word
        MOV   B, 10                     ; B counts how many are left
loop:   LD    C, [X]+                   ; take a word and move on
        ADD   A, C
        DJNZ  B, loop                   ; B = B - 1; again if it is not 0
```

`os/bare/SUM.ASM` is exactly this loop on ten numbers. Run it:

```text
$ tern run --bare os/bare/SUM.ASM
The program has ended after 35 instructions and 96 cycles.

A                43  000 000 000 000 0+- --+  00002P
```

3 + 14 + 15 - 9 + 26 + 5 - 35 + 8 + 9 + 7 = 43. ✓

## 2. Text

A character is one tryte. `.asciz "text"` stores the characters and a 0 at the end. To handle one character at a time, use `LDT` and `STT`. The program below turns a text into capitals and writes it on the screen. On a bare machine there is no system call; the screen is video memory, starting at address 1,594,323, with **two trytes for each place** (the character, then its colours).

```asm
; UPPER.ASM - turn a text into capital letters and put it on the screen (a bare program)
        .equ SCREEN, 1594323            ; upper left corner of the text screen
        .equ WHITE, 13 + 27 * -13       ; white letters on black

_start:
        MOV   X, text                   ; X walks over the text
        MOV   Y, SCREEN + 2 * (80 * 3 + 10)   ; line 3, column 10
.next:
        LDT   A, [X]+                   ; one character; X moves on by one tryte
        CMP   A, 0
        JEQ   .done                     ; a 0 ends the text
        CMP   A, 'a'
        JLT   .put
        CMP   A, 'z'
        JGT   .put
        SUB   A, 32                     ; 'a' is 97 and 'A' is 65
.put:
        STT   [Y], A
        ADD   Y, 2                      ; a place on the screen is two trytes
        JMP   .next
.done:
        HLT

text:   .asciz "balanced ternary needs no sign bit"
```

```text
$ tern run --bare UPPER.ASM
The program has ended after 365 instructions and 569 cycles.

Screen:
          BALANCED TERNARY NEEDS NO SIGN BIT
```

Notes:

- A name that starts with a dot, such as `.next`, is a **local label**: it belongs to the nearest ordinary label above it. Two functions can both have a `.loop`.
- `CMP A, 'a'` followed by `JLT` skips anything below `a`; `JGT` after `CMP A, 'z'` skips anything above `z`. Characters inside the range lose 32, the difference between small and capital letters.
- Writing with `STT` only the character leaves the colour tryte as it was. The screen after a reset is white on black.

## 3. The stack, and a function that calls itself

The **stack** is a region of memory that grows toward lower addresses. `SP` points at its top. `PUSH A` stores `A` below the top and moves `SP` down by 2; `POP A` takes it back. `CALL label` pushes the address of the next instruction and jumps; `RET` pops it into `PC`. That is all a function call is: a stack and two instructions.

A program that calls itself shows it best. Factorial: 7! = 7 × 6 × 5 × 4 × 3 × 2 × 1.

```asm
; FACT.ASM - 7! with a function that calls itself. The argument and the answer are in A.
_start:
        MOV   A, 7
        CALL  fact
        ST    [result], A
        HLT

fact:
        CMP   A, 1
        JLE   .base                     ; 1! is 1
        PUSH  A                         ; keep n on the stack
        SUB   A, 1
        CALL  fact                      ; A = (n - 1)!
        POP   B                         ; B = n
        MUL   A, B
        RET
.base:
        MOV   A, 1
        RET

result: .word 0
```

```text
$ tern run --bare FACT.ASM
The program has ended after 56 instructions and 288 cycles.

A             5,040  000 000 000 +-+ 0-+ -00  0007YR
B                 7  000 000 000 000 000 +-+  000007
```

`A` is 5,040 = 7!. `B` is 7, the last `n` that came off the stack. Follow the stack: `fact(7)` pushes 7 and calls `fact(6)`, which pushes 6 and calls `fact(5)`... down to `fact(1)`, which returns 1. Each returning `fact` pops its own `n` and multiplies. At the deepest point the stack held 13 words: seven return addresses (one for each call) and six saved values of `n` (`fact(1)` saves nothing).

The number of cycles, 288, is a lot for 56 instructions: each `MUL` takes about 20 cycles on its own. [Assembly 4](asm-4-the-pipeline.md) is about this.

## 4. The rules for a function that C can call

If you follow the rules, a C program can call your assembly function as if it were C. The rules of the **calling convention** for the TERN-1:

| Rule | Why |
|---|---|
| The caller pushes the arguments **last first**. So the **first** argument is at `[SP+2]` (above the return address), the second at `[SP+4]`, and so on. | variable argument lists such as `printf` need the first argument at a fixed place |
| Each argument takes two trytes. | one word each |
| The result goes back in `A`. | |
| `A`, `B`, `C`, `D`, `E` may be changed. `X`, `Y`, `FP`, `SP` must be as they were when the function returns. | the compiled code keeps its own values in them |
| The caller removes the arguments (`ADD SP, 2` per argument). | you saw this in the output of `CC -S` in [Tern C 1](c-1-first-programs.md) |

Here is a function that adds `n` words, and a C program that uses it:

```asm
; SUMW.ASM - int sum_words(int *p, int n): the sum of n words, for a C program
; The arguments are on the stack: the first at [SP+2] (above the return address), the second at [SP+4].
; A function may change A to E. It must give X, Y, FP and SP back as it found them, so X is pushed and popped,
; and after the PUSH the arguments are two trytes further away.
        .text
        .func sum_words
sum_words:
        PUSH  X
        LD    X, [SP+4]                 ; p
        LD    B, [SP+6]                 ; n
        MOV   A, 0
        TST   B
        JLE   .end                      ; nothing to add when n <= 0
.loop:  LD    C, [X]+
        ADD   A, C
        DJNZ  B, .loop
.end:   POP   X
        RET
        .endfunc
```

```c
/* USESUM.C - calls a function that is written in assembly */
#include <stdio.h>

int sum_words(int *p, int n);

int main(void)
{
    int list[5] = { 10, 20, 30, 40, -5 };

    printf("sum_words(list, 5) = %d\n", sum_words(list, 5));
    printf("sum_words(list, 0) = %d\n", sum_words(list, 0));
    return 0;
}
```

```text
H:\>CC USESUM.C SUMW.ASM
USESUM.EXE: 2882 trytes
H:\>USESUM
sum_words(list, 5) = 95
sum_words(list, 0) = 0
```

`CC` takes assembly files along with C files and links them. `.func` and `.endfunc` mark a function that the assembler may leave out of a program that never calls it. The `TST B` / `JLE` pair protects the loop: a `DJNZ` loop entered with `B` = 0 would count all the way around the 18 trits.

Because `X` was pushed first, everything that was at `[SP+2]` is now at `[SP+4]`. That is the commonest error in a first assembly function, and the symptom is a program that sums garbage.

## 5. System calls from assembly

`INT 33` with the number in `A`. The results come back in `A`. The calls you need first:

| Name | Number | Arguments |
|---|---|---|
| `EXIT` | 1 | `B` = exit code |
| `WRITE` | 15 | `B` = handle (1 is the screen), `C` = address, `D` = length in trytes |
| `READKEY` | 35 | `B` = 0 for an answer at once |

The whole list, with 108 calls and their errors, is [the system calls page](../../os/system-calls.md). A C program with `INT 33` hidden behind `dos_write` is the same machine, and `CC -S` shows you how.

## Exercises

1. In `UPPER.ASM`, where on the screen does the text begin?
2. Change `UPPER.ASM` so that it turns **capital** letters into small ones. Which lines change?
3. In `FACT.ASM`, what would happen if `.base` were taken at `CMP A, 0` instead of 1?
4. `sum_words(list, 5)` is called. Draw the stack at the moment `sum_words` starts, from `SP` up.
5. Why does the assembly function push `X` and not `A`?

**Answers**

1. At line 3, column 10 of the text screen (the 80-column grid; the address is `SCREEN + 2 * (80 * 3 + 10)`).
2. The two compare lines and the subtract: `CMP A, 'A'` / `JLT .put` / `CMP A, 'Z'` / `JGT .put`, and `ADD A, 32` instead of `SUB A, 32`.
3. The answer stays 5,040, but the function makes one more call (down to `fact(0)`, which returns 1) and one more multiplication by 1. A real run: 64 instructions and 328 cycles, against 56 and 288.
4. From `SP` upward: the return address (2 trytes), then the first argument, `list` (the address of the array), then the second argument, 5. So the first argument is at `[SP+2]` and the second at `[SP+4]`.
5. `X` is one of the registers that the function must hand back unchanged (`X`, `Y`, `FP`, `SP`). `A` is the result and may be changed freely.

Next: [Assembly 3: interrupts and big numbers](asm-3-interrupts-and-big-numbers.md).
