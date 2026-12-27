# Week 4: The stack and calls

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

One piece of code, used from many places, and always coming back to the right one. That needs a place to remember where you came from. That place is the stack.

> **Notes.** Reading: [Assembly 2](../../../book/3-programming/asm-2-control-and-memory.md), sections 3 and 4. Lab: [Lab 4](../labs/04-the-stack-and-calls.md). Quiz 2 covers weeks 3 and 4.

## Try it first

Run `calls.asm` with `--trace`. Look at the column `SP` in the lines for `CALL` and `RET`.

What does `CALL` store, and where? What does `RET` do with it?

> **Notes.** `CALL` stores the address of the next instruction at the new top of the stack; `RET` takes it back into `PC`. Let them find the 1004 and the 1009.

## The stack

`SP` holds the address of the top. The stack **grows toward lower addresses**.

| Instruction | What it does |
|---|---|
| `PUSH A` | `SP` goes down by 2, then `A` is stored there |
| `POP A` | `A` is loaded from `SP`, then `SP` goes up by 2 |
| `CALL label` | pushes the address of the next instruction, then jumps |
| `RET` | pops that address into `PC` |

```text
$ tern run --bare calls.asm --trace
    1000  _start        MOV A, 5                 A 0 to 5
    1002  _start+2      CALL triple              SP 1000 to 998, [998] = 1004
    1011  triple        SHL A, 1                 A 5 to 15, S 0 to +
    1013  triple+2      RET                      SP 998 to 1000
    1004  _start+4      MOV B, A                 B 0 to 15
    1005  _start+5      MOV A, 4                 A 15 to 4
    1007  _start+7      CALL triple              SP 1000 to 998, [998] = 1009
    1011  triple        SHL A, 1                 A 4 to 12
    1013  triple+2      RET                      SP 998 to 1000
```

> **Notes.** `SP` starts at 1000 (just below the program) in the bare machine. In TernDOS each program gets its own stack somewhere else.

## Why a stack

A function may call another, which may call another. Every one must find its own way back. The last one called is the first to return: that is the shape of a stack, and nothing else has it.

```mermaid
flowchart LR
    M[main] -->|CALL| F[fact 3]
    F -->|CALL| G[fact 2]
    G -->|CALL| H[fact 1]
    H -->|RET| G
    G -->|RET| F
    F -->|RET| M
```

> **Compare with binary.** Every processor with calls has this. The T18 does it with the same two instructions as a binary one. Nothing about ternary changes here, and the course says so on purpose: most of assembly is the same on every machine.

## A function that calls itself

```asm
; fact.asm - 7! with a function that calls itself. The argument and the answer are in A.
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
$ tern run --bare fact.asm
The program has ended after 56 instructions and 288 cycles.

A             5,040  000 000 000 +-+ 0-+ -00  0007YR
B                 7  000 000 000 000 000 +-+  000007
```

`A` is 5,040 = 7!. `B` is the last `n` that came off the stack. 56 instructions, 288 cycles; each `MUL` costs many cycles.

> **Notes.** Draw the stack on the board for `fact(3)`: return address, saved 3, return address, saved 2, return address. Note that `fact` saves nothing for n = 1.

## The rules, so that others can call you

| Rule | Why |
|---|---|
| the caller pushes the arguments, last argument first | so the first one is always at `[SP+2]` on entry |
| each argument is one word | |
| the result is in `A` | |
| `A`, `B`, `C`, `D`, `E` may be changed; `X`, `Y`, `FP`, `SP` must come back as they were | |
| the caller removes the arguments (`ADD SP, 2` for each) | |

This is the **calling convention** of TERN-1. A C function that the compiler made follows it, so you can call it from assembly.

> **Notes.** Binary systems have the same idea with different names for the registers. What is the cost of a rule? A function that needs more than five registers has to save some, and every call is a little slower.

## Calling what the C compiler made

```c
/* add3.c - what a compiler makes of a small function */
int add3(int a, int b, int c)
{
    return a + b + c;
}
```

```text
$ tern cc add3.c -S
; compiled from add3.c

        .func add3
        .text
        .line 2 "add3.c"
add3:
        LD    A, [SP+2]
        LD    B, [SP+4]
        LD    C, [SP+6]
        .line 4 "add3.c"
        ADD   A, B
        ADD   A, C
        RET
        .endfunc
```

The compiler finds the arguments at `[SP+2]`, `[SP+4]`, `[SP+6]`, as the rules say. Without optimisation (`-O0`) it builds a frame with `FP` first, and the arguments are at `[FP+4]` and up: the same thing, with one more register in use.

## Calling it yourself

```asm
; usec.asm - call the function add3 that the C compiler made: arguments pushed last first
_start:
        MOV   A, 30
        PUSH  A                         ; c
        MOV   A, 20
        PUSH  A                         ; b
        MOV   A, 10
        PUSH  A                         ; a: the first argument ends up at [SP+2]
        CALL  add3
        ADD   SP, 6                     ; the caller takes the three arguments away
        HLT
```

```text
$ tern cc add3.c -S -o add3.asm
$ tern asm usec.asm add3.asm -o usec.exe
$ tern run --bare usec.exe --trace
    1000  _start        MOV A, 30                A 0 to 30
    1002  _start+2      PUSH A                   SP 1000 to 998, [998] = 30
    1003  _start+3      MOV A, 20                A 30 to 20
    1005  _start+5      PUSH A                   SP 998 to 996, [996] = 20
    1006  _start+6      MOV A, 10                A 20 to 10
    1008  _start+8      PUSH A                   SP 996 to 994, [994] = 10
    1009  _start+9      CALL add3                SP 994 to 992, [992] = 1011
    1014  add3          LD A, [SP+2]
    1016  add3+2        LD B, [SP+4]             B 0 to 20
    1018  add3+4        LD C, [SP+6]             C 0 to 30
    1020  add3+6        ADD A, B                 A 10 to 30, S 0 to +
    1021  add3+7        ADD A, C                 A 30 to 60
    1022  add3+8        RET                      SP 992 to 994
    1011  _start+11     ADD SP, 6                SP 994 to 1000
```

After `CALL`, `SP` is 992. The return address 1011 is at 992, then the arguments 10, 20, 30 above it. `LD B, [SP+4]` takes the 20.

> **Notes.** The most common mistake: the function pushes a register first (like `PUSH X`) and forgets that every argument is now two trytes further away. The book chapter has that case.

## And from C

The other way round is the same rules: [Assembly 2](../../../book/3-programming/asm-2-control-and-memory.md) has `sum_words`, a function in assembly that a C program calls. On TernDOS:

```text
H:\>cc usesum.c sumw.asm
usesum.EXE: 2882 trytes
H:\>usesum
sum_words(list, 5) = 95
sum_words(list, 0) = 0
H:\>
```

## What you can do now

- say what `CALL`, `RET`, `PUSH` and `POP` do to `SP`
- write a function that calls itself
- follow the calling convention, and read it in the compiler's output
- call a C function from assembly, and the reverse

Next week: arithmetic. The tools of a ternary machine, numbers bigger than a word, and the cost of each in cycles.
