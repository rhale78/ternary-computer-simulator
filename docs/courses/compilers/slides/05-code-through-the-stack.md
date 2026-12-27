# Week 5: Code through the stack

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

Now the compiler makes code. The simplest way to do it needs no thinking about registers: every value goes through the stack. It is slow, and it is right.

> **Notes.** Reading: [The compiler](../../../book/5-inside/09-compiler.md), section 3 "The result without optimisation". Lab: [Lab 5](../labs/05-code-through-the-stack.md). The students know the stack and `PUSH`, `POP`, `CALL` from the assembly course (week 4).

## Try it first

What instructions would you write for `a = 2 + 3 * 4;`? Write them, then compare with the compiler (`-S` means: everything through the stack):

```text
mini_main:
        MOV   A, 2
        PUSH  A
        MOV   A, 3
        PUSH  A
        MOV   A, 4
        MOV   X, A
        POP   A
        MUL   A, X
        MOV   X, A
        POP   A
        ADD   A, X
        ST    [v_a], A
        LD    A, [v_a]
        PUSH  A
        CALL  mini_print
        ADD   SP, 2
        MOV   A, 0
        RET
```

> **Notes.** The program is `var a; a = 2 + 3 * 4; print a;`. The students' version will use registers directly; the compiler's pushes and pops. Do not say which is better yet.

## The idea

Every piece of the tree leaves its **value in `A`**. To do `left + right`:

1. make the value of `left` in `A`
2. push it
3. make the value of `right` in `A`
4. move it to `X`, pop the left value back into `A`
5. `ADD A, X`

The left value waits on the stack while the right side is made. The right side may be as deep as it likes: it uses `A`, pushes and pops, and gives back the stack as it found it.

```text
void gen(int n, int r);

/* leaves the value of n in register r (0 is A, 1 is B ...). Registers below r are in use. */
void gen(int n, int r)
{
    int k;
    int op;

    if (nk[n] == N_NUM) {
        printf("        MOV   %s, %d\n", reg_name[r], nv[n]);
    } else if (nk[n] == N_VAR) {
        printf("        LD    %s, [v_%s]\n", reg_name[r], names[nv[n]]);
    } else if (nk[n] == N_ELEM) {
        gen(na[n], r);
        element_address(n, reg_name[r]);
        printf("        LD    %s, [X]\n", reg_name[r]);
    } else if (nk[n] == N_NEG) {
        gen(na[n], r);
        printf("        NEG   %s\n", reg_name[r]);
    } else {                                                /* a binary operator */
        ...
```

This is a **tree walk**: `gen` calls itself for the children, and the code comes out in the order of the calls.

## A rule that is easy to check

After the code for any piece, two things are true:

- the value is in `A`
- the stack is as it was before

No piece needs to know what is inside another. This is why the method is so easy to write and so easy to get right.

> **Compare with binary.** This is the code of a **stack machine** compiler, the first thing taught on every architecture. Some processors are made to run it well (an instruction `ADD` that takes both numbers from the stack). TERN-1 is a register machine, so it needs `PUSH`, `POP` and a move for each operation.

## Statements

| Mini | Code |
|---|---|
| `a = e;` | code for `e`, then `ST [v_a], A` |
| `print e;` | code for `e`, `PUSH A`, `CALL mini_print`, `ADD SP, 2` |
| `t[i] = e;` | value in `A`, `PUSH A`, index in `B`, address in `X`, `POP A`, `ST [X], A` |
| `while`, `if` | week 7 |

`mini_print` is a function in the small C file `rt.c`. The call follows the calling convention of the assembly course: argument pushed, caller removes it.

```text
void mini_print(int value)
```

## The whole way, and the size

```text
H:\>cc rt.c bs.asm -o bs.exe
bs.exe: 2978 trytes
H:\>bs time
213001
cycles: 343154
H:\>
```

The program (`bench.mini`) adds up numbers in a loop of 2,000 rounds. The line `cycles:` is the time of `mini_main` read from the cycle counter of the machine.

> **Notes.** The numbers differ by a few percent from run to run: the timer interrupt and the other processes run in between. Never claim an exact count of cycles. The size is the whole program, including the run-time part.

## What the stack costs

Each binary operation needs: one `PUSH`, one `POP`, one `MOV`. A tree with 10 operations has 30 instructions that do not compute anything. A value made once is still stored and loaded: `ST [v_a], A` then `LD A, [v_a]`.

Next week the values stay in registers.

## What you can do now

- say how a binary operation is made with the stack
- say why this method is simple and what makes it slow
- read the assembly that `mini -S` writes
- build and run a Mini program on the machine

Next week: registers.
