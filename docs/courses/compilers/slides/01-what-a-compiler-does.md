# Week 1: What a compiler does

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

A compiler takes text that a person can read and makes text that a processor can run. This course builds a small one, step by step, for a small language called Mini, and then compares it with the two real compilers of the TERN-1: Tern C and Tercet.

> **Notes.** Reading: [The compiler](../../../book/5-inside/09-compiler.md), sections 1 to 3. Lab: [Lab 1](../labs/01-what-a-compiler-does.md). The course assumes the [assembly course](../../assembly/README.md): students must be able to read a few lines of TERN-1 assembly. A first course in C helps; the compiler that students read is written in Tern C.

## Try it first

Here is one line of C. What should the processor do?

```c
return x * 2 + 1;
```

Now see what the real compiler made of it, twice: once with no optimising, once with the default.

```text
$ tern cc twice.c -S -O0
; x is at [FP+4]
; int twice(int x)
twice:
        PUSH  FP
        MOV   FP, SP
; return x * 2 + 1;
        LD    A, [FP+4]
        MUL   A, A, 2
        ADD   A, A, 1
; }
        POP   FP
        RET
```

```text
$ tern cc twice.c -S
twice:
        LD    A, [SP+2]
        ADD   A, A
        ADD   A, A, 1
        RET
```

Which is shorter? Which would you like to have written by hand?

> **Notes.** The first has a frame (`PUSH FP`, `MOV FP, SP`) and `MUL A, A, 2`; the second has no frame and replaced `x * 2` by `ADD A, A`. Do not explain yet: the course explains every line. Ask students to say what each line does, from the assembly course.

## What a compiler is, and is not

| It does | It does not |
|---|---|
| read the whole program before it makes anything | run the program |
| refuse a program it cannot understand, with a line number | guess what you meant |
| make code that gives the same answer as the source | make code that is the best possible |

A compiler is a **translator** with a **checker** inside. The answers must be the same; the cost is the compiler's business.

## The steps

```mermaid
flowchart LR
    S[source text] --> T[scanner: tokens]
    T --> P[parser: syntax tree]
    P --> C[checks: names and kinds]
    C --> G[code generator: assembly]
    G --> A[assembler: program]
```

The real Tern C compiler has eleven phases (the page "How the compiler works" draws them); Mini has five. Each step takes **one kind of thing** and gives **another kind**: characters, tokens, tree, checked tree, text.

## The language Mini

```text
# the sum of 1 to n, and a table of squares
var n, total, i, sq[6];

n = 5;
while (n > 0) {
    total = total + n;
    n = n - 1;
}
print total;

i = 0;
while (i < 6) {
    sq[i] = i * i;
    i = i + 1;
}
i = 0;
while (i < 6) {
    if (sq[i] % 2 == 0) {
        print sq[i];
    } else {
        print 0 - sq[i];
    }
    i = i + 1;
}
print (2 + 3) * 9;
```

Integers, variables, arrays, `+ - * / %`, comparisons, `print`, `while`, `if`. Nothing else: no functions, no text. That is enough to see every step of a compiler.

> **Compare with binary.** A compiler for a binary machine has the same five steps. What differs is the last one: which instructions exist, and what they cost. On the TERN-1 a comparison gives three answers (less, equal, greater), `*` by 3 is a shift, and the numbers have no unsigned type. The course points at each place.

## The tools

Mini is written in Tern C, in one file, and runs on TernDOS. To build and use it:

```text
H:\> cc mini.c                          the compiler of Mini, made by the compiler of Tern C
H:\> mini sum.mini > sum.asm            Mini to assembly
H:\> cc rt.c sum.asm -o sum.exe         the assembler, with a small run-time part
H:\> sum                                run it
```

```text
H:\>sum
15
0
-1
4
-9
16
-25
45
H:\>
```

The numbers are the sum of 1 to 5, then squares with the sign of their parity, and `(2 + 3) * 9`.

> **Notes.** A compiler written in the language it runs on is a good place for a joke ("who compiles the compiler?"). Here the first one, `CC.EXE`, is itself made by the C# compiler on the host: the book says so. Keep it short.

## What the course covers

| Week | Step |
|---|---|
| 2 | the scanner |
| 3 | the parser |
| 4 | names and kinds |
| 5 | code through the stack |
| 6 | code in registers |
| 7 | decisions and loops, and the three-way compare |
| 8 | making the code faster |
| 9 | checks at run time |
| 10 | the real compilers, and what we left out |

## What you can do now

- say what a compiler takes, gives and checks
- name the five steps of Mini and say what each takes and gives
- build Mini and run a Mini program on the machine
- read the output of `tern cc -S` for a small function

Next week: the first step, the scanner.
