# Week 6: Registers

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

A register is the fastest place there is. The stack code uses one of them. This lesson uses five, and finds out what happens when they run out.

> **Notes.** Reading: [How the compiler works](../../../toolchain/compiler-inside.md), "Where is each variable?" and the phase on registers. Lab: [Lab 6](../labs/06-registers.md). Quiz 2 is this week or next, on weeks 4 to 6.

## Try it first

The same line, once with the stack and once with registers. Count the instructions in each:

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

and with registers:

```text
mini_main:
        MOV   A, 2
        MOV   B, 3
        MOV   C, 4
        MUL   B, C
        ADD   A, B
        ST    [v_a], A
        LD    A, [v_a]
        PUSH  A
        CALL  mini_print
        ADD   SP, 2
        MOV   A, 0
        RET
```

How many instructions fewer? Why does the second one end up with `MUL B, C` and the first with a `PUSH`?

> **Notes.** Count together on the board. In the test run the line `a = 2 + 3 * 4` was 12 instructions with the stack and 6 with registers.

## The idea

Give every level of the tree **its own register**. The root's value goes into `A`, its right child into `B`, the next into `C`. No push, no pop.

```text
        if (use_registers && r < 4) {
            gen(na[n], r);
            gen(nb[n], r + 1);
            ...
```

`gen(n, r)` makes the value of `n` in register `r`. For `left + right`: left in `r`, right in `r + 1`, then `ADD r, r+1`. The registers below `r` are in use; the ones above are free.

## When they run out

There are five registers for values: `A B C D E`. An expression nested six deep needs more.

```text
# an expression that needs more registers than there are
var a, b, c;
a = 1;
b = 2;
c = 3;
print a + (b + (c + (a + (b + (c + (a + (b + c)))))));
print ((((a * b) * c) * 2) * 3) * 4;
```

```text
H:\>d
18
144
H:\>
```

The first expression is deeper than five registers allow. What does `mini` do? It **spills**: from the last register on, it goes back to the stack method for that part (`gen` with `r == 4`). The program still gives the right answer, which is the point: a compiler that runs out of registers must not give a wrong answer.

> **Notes.** The answers are 18 (1+2+3+1+2+3+1+2+3) and 144 (1×2×3×2×3×4). Let students check by hand. Ask what a spill costs (a `PUSH` and a `POP` and a move, as in week 5).

## What it gains

```text
H:\>bs time
213001
cycles: 343311
H:\>mini -R bench.mini > br.asm
H:\>cc rt.c br.asm -o br.exe
br.exe: 2942 trytes
H:\>br time
213001
cycles: 239678
H:\>
```

| | Through the stack (`-S`) | In registers (`-R`) |
|---|---|---|
| cycles for the loop | about 340,000 | about 240,000 |

Registers save about **30 %** here. Not more, because the program still loads and stores each variable every time it is used: a variable lives in memory, not in a register. A real compiler keeps a variable in a register across statements (**register allocation**); this is the largest single gain of an optimiser.

## What the real compiler does

The same loop in Tern C, once with global variables (as in Mini) and once with local ones. The loop of the second, as the compiler wrote it:

```text
.L4:
        MOD   A, B, 8
        ADD   A, A
        ADD   A, FP
        LD    A, [A-20]
        SHL   A, A, 2
        ADD   X, A
        SHL   A, B, 1
        MOD   A, A, 7
        ADD   X, A
        ADD   B, B, 1
        CMP   B, 2000
        JLT   .L4
```

`i` is in `B` and `s` in `X` for the whole loop: no `LD` and no `ST` for them. With **global** variables the same compiler loads `i` once in each round and stores `i` and `s` back, because a global may be seen by other code. Cycles of the two, from the machine:

```text
H:\>benchc
213001
cycles: 135799
H:\>cc benchl.c
benchl.EXE: 2864 trytes
H:\>benchl
213001
cycles: 110028
H:\>
```

> **Notes.** The first is the program with globals, the second with locals. Mini's variables are all globals, so Mini is on the first footing. Do not conclude "the real compiler is twice as good as Mini": compare like with like (globals, then locals).

> **Compare with binary.** Nothing in register allocation depends on the number system. What differs is the **number** of registers (here 9, of which 7 are free for the compiler) and what the instruction set lets you do with them: here `MUL A, A, 3` takes a number in the instruction, so a constant needs no register.

## What you can do now

- say what "every level of the tree has its own register" means
- say what a spill is, and why a compiler must do it
- measure what registers gain, and say what is still wasted
- find where the real compiler keeps a variable in a register

Next week: decisions and loops.
