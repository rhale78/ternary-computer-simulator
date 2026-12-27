# Week 7: Decisions and loops

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

A program that only calculates is a calculator. `if` and `while` make it a program. In machine code both are a compare and a jump. Then the question that only a ternary machine asks: what if the compare gives three answers?

> **Notes.** Reading: [Tern C](../../../toolchain/tern-c.md), "The ternary features" (`<=>` and `branch`); [Optimising by hand](../../../toolchain/optimising-by-hand.md). Lab: [Lab 7](../labs/07-decisions-and-loops.md). Quiz 3 is this week or next, on weeks 7 and 8 (and week 6 if you like).

## Try it first

Here is a loop with a decision in it. What does it print? Say it before you run it.

```text
# the choice at the end of a loop, with a comparison and with a value
var n;
n = 3;
while (n) {
    if (n > 1) {
        print n;
    } else {
        print 0 - n;
    }
    n = n - 1;
}
```

```text
H:\>cc mini.c
mini.EXE: 11534 trytes
H:\>mini -R cond.mini > c.asm
H:\>cc rt.c c.asm -o c.exe
c.exe: 2886 trytes
H:\>c
3
2
-1
H:\>
```

> **Notes.** It prints 3, 2, then -1 (`0 - n` for n = 1). The loop ends when `n` is 0: the condition `while (n)` is true for any value that is not 0.

## `if` as code

```text
if (c) { A } else { B }
```

```text
        <code for c>, jump to ELSE when c is false
        <code for A>
        JMP   END
ELSE:   <code for B>
END:
```

The jump goes when the condition is **false**: that is the inverse of the comparison. `a < b` becomes `CMP a, b` and then `JGE else`.

| Mini says | Jump when false |
|---|---|
| `<` | `JGE` |
| `>` | `JLE` |
| `<=` | `JGT` |
| `>=` | `JLT` |
| `==` | `JNE` |
| `!=` | `JEQ` |

```text
char *jump_if_false(int op)
{
    if (op == T_LT) {
        return "JGE";
    }
    if (op == T_GT) {
        return "JLE";
    }
    if (op == T_LE) {
        return "JGT";
    }
    if (op == T_GE) {
        return "JLT";
    }
    if (op == T_EQ) {
        return "JNE";
    }
    return "JEQ";
}
```

## `while` as code

```text
TOP:    <code for c>, jump to END when c is false
        <code for the body>
        JMP   TOP
END:
```

Our loop, as made by `mini -R`:

```text
mini_main:
        MOV   A, 3
        ST    [v_n], A
.L1:
        LD    A, [v_n]
        CMP   A, 0
        JEQ   .L2
        LD    A, [v_n]
        MOV   B, 1
        CMP   A, B
        JLE   .L3
        LD    A, [v_n]
        PUSH  A
        CALL  mini_print
        ADD   SP, 2
        JMP   .L4
.L3:
        MOV   A, 0
        LD    B, [v_n]
        SUB   A, B
        PUSH  A
        CALL  mini_print
        ADD   SP, 2
.L4:
        LD    A, [v_n]
        MOV   B, 1
        SUB   A, B
        ST    [v_n], A
        JMP   .L1
.L2:
        MOV   A, 0
        RET
```

Find `TOP` and `END` in it. The labels are numbers (`.L1`, `.L2`): the compiler makes them up, a person would name them.

> **Notes.** A better compiler would put the test at the bottom, to save one jump in each round (the real compiler does: see its code in week 6, where the test `CMP B, 2000` is at the end and there is a single jump into the middle). Ask students to find that in the listing of week 6.

## A condition that is not a comparison

`while (n)` has no comparison. The compiler makes `CMP A, 0` itself: **a number is true when it is not zero**. Everything in a condition is a number; a comparison is a number that is 0 or 1 (`SETLT A` puts 1 into `A` when the compare said "less").

## Three answers in one compare

The processor's compare does not say "less or not". It says **less, equal or greater**, and one instruction can use all three: `BR3`. Tern C has `branch`. The same decision with two `if`s and with `branch`:

```text
int pick_if(int a, int b)
{
    if (a < b) {
        return -1;
    }
    if (a == b) {
        return 0;
    }
    return 1;
}

int pick_branch(int a, int b)
{
    branch (a <=> b) {
        neg:  return -1;
        zero: return 0;
        pos:  return 1;
    }
    return 9;
}
```

What the compiler made of them (default optimisation):

```text
$ tern cc pick.c -S
pick_if:
        LD    A, [SP+2]
        LD    B, [SP+4]
        CMP   A, B
        JGE   .L2
        MOV   A, -1
        RET
.L2:
        CMP   A, B
        JNE   .L4
        MOV   A, 0
        RET
.L4:
        MOV   A, 1
        RET

pick_branch:
        LD    A, [SP+2]
        LD    B, [SP+4]
        CMP   A, B
        BR3   .L2, .L4
        MOV   A, 0
        RET
.L2:
        MOV   A, -1
        RET
.L4:
        MOV   A, 1
        RET
```

Look at `pick_branch`: **one** `CMP`, one `BR3`. In `pick_if` the second `if` repeats the `CMP`.

> **Notes.** The zero case of `branch` is the one that falls through: the cheap way out, as the page on optimising by hand says.

Tern C has a second three-way form, for a value: `c ?? x : y : z` gives `x` when `c` is negative, `y` when it is zero and `z` when it is positive. So `return (a <=> b) ?? -1 : 0 : 1;` is `pick_branch` in one line.

## Is three-way faster?

100 calls each, three different answers, cycles from the machine:

```text
H:\>pickcost
             less  equal  greater
pick_if       3131   3431   3593
pick_branch   3329   3129   3380
H:\>
```

| The cheaper one in this run | less | equal | greater |
|---|---|---|---|
| | `pick_if`, by about 200 | `pick_branch`, by about 300 | `pick_branch`, by about 200 |

`branch` is **not** always faster. For "less" the `if` version is the cheaper in this measurement, since it needs one compare and one jump; for "equal", where `if` needs a second compare, `branch` wins by about a tenth. What `branch` buys is **evenness**, and shorter code. Now and then one figure of a run is about 1,300 cycles too high: the timer interrupt fell into that measurement. Run it several times and take the smallest.

> **Compare with binary.** A binary processor has flags and `jlt`, `jeq`, `jgt` too, but one compare usually gives a two-way jump; three-way needs two jumps after one compare, and compilers do that all the time. `BR3` is the same thing in one instruction. What is new is the **language** feature: `branch` in Tern C and `<=>`, which give the programmer the three-way result directly. The real compiler does not turn two `if`s into one `BR3` by itself (see `pick_if`).

## What you can do now

- write the code for `if`, `if`/`else` and `while` by hand, with the inverse jump
- say how a number becomes a condition
- say what `branch` and `BR3` give, and what they do not
- read a measurement that says "not always"

Next week: making the code faster.
