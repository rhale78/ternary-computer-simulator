# Week 8: Making the code faster

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

The code of week 6 is right and slow. An **optimiser** changes the program into one that gives the same answers in fewer cycles. This lesson adds three small optimisations to Mini, and measures each.

> **Notes.** Reading: [How the compiler works](../../../toolchain/compiler-inside.md), "Every optimisation, before and after" (read three of them); [Optimising by hand](../../../toolchain/optimising-by-hand.md). Lab: [Lab 8](../labs/08-making-code-faster.md). Quiz 3 is this week or next.

## Try it first

`2 + 3 * 4` is 14 and always will be. Does the processor have to calculate it each time the program runs?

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

and with `-O`:

```text
mini_main:
        MOV   A, 14
        ST    [v_a], A
        LD    A, [v_a]
        PUSH  A
        CALL  mini_print
        ADD   SP, 2
        MOV   A, 0
        RET
```

Where did the calculation go?

> **Notes.** With `-O` the compiler works out `2 + 3 * 4` while it compiles, and the program has `MOV A, 14`. That is **constant folding**.

## Rule of optimising

An optimisation must **not change the answer**. It may change how long it takes, and how much room the code takes. Three rules for a safe one:

1. it works for **all** programs, not only the one in front of you
2. it is easy to explain in one sentence
3. it is measured

## Optimisation 1: constant folding

If both sides of an operator are numbers, make the number now.

```text
void fold(int n)
{
    int a;
    int b;
    int v;

    if (n < 0) {
        ...
```

The work moves from the run of the program to the compile. A program that runs once gains nothing; a loop with a constant in it gains every round.

## Optimisation 2: the number goes into the instruction

`ADD A, 5` instead of `MOV B, 5` and `ADD A, B`: no register, one instruction fewer. The real compiler does this at every level (see `MUL A, A, 2` in week 1).

## Optimisation 3: `* 3` is a shift

On a ternary machine, `SHL A, 1` multiplies by 3, `SHL A, 2` by 9, and so on. In a loop a shift costs 1 cycle and `MUL` 20 on this machine (assembly course, week 5).

```text
int power_of_3(int v)
{
    int k = 0;

    if (v < 3) {
        return 0;
    }
    while (v % 3 == 0) {
        v = v / 3;
        k++;
    }
    return v == 1 ? k : 0;
}
```

> **Compare with binary.** On a binary machine the same trick is `x * 8` as `x << 3`, and every compiler does it. What is different: the numbers that profit are the powers of **3**, and `* 2` and `* 4` do not. A program full of `* 2` gains nothing here (the compiler turns `x * 2` into `x + x`, as in week 1).

> **Notes.** Do not apply the same idea to division. `x / 3` is **not** `SHR A, 1`: a shift right rounds, a division truncates toward zero, and for negative numbers they differ. The code of `power_of_3` is used for `*` only.

## What it gains

Variants of the same program (`bench.mini`), cycles from the machine, and the real compiler for comparison:

```text
H:\>bs time
213001
cycles: 343956
H:\>mini -R bench.mini > br.asm
H:\>cc rt.c br.asm -o br.exe
br.exe: 2942 trytes
H:\>br time
213001
cycles: 240162
H:\>mini -R -O bench.mini > bo.asm
H:\>cc rt.c bo.asm -o bo.exe
bo.exe: 2932 trytes
H:\>bo time
213001
cycles: 159406
H:\>cc benchc.c
benchc.EXE: 2902 trytes
H:\>benchc
213001
cycles: 134731
H:\>
```

| Variant | Cycles (about) |
|---|---|
| Mini `-S`, through the stack | 340,000 |
| Mini `-R`, registers | 240,000 |
| Mini `-R -O`, with the three optimisations | 150,000 to 160,000 |
| Tern C, optimised, globals | 127,000 to 136,000 |

The optimisations take about **a third** off the time of the `-R` version. Which of the three gives most? The lab asks you to switch them off one by one.

> **Notes.** The numbers move from run to run, by up to a tenth; take the smallest of several runs and do not read the third digit. Mini's figure includes printing the sum, the one of `benchc` does not. The exact `-O` figure is in the transcript above (take the one that was printed in your copy). Mini with `-O` and the real compiler land close together on this program. That is because the program is small and both have the same simple tools; it is not a statement about compilers in general.

## What an optimiser must never do

```text
x = 1 / 0;
```

Folding `1 / 0` at compile time would stop the compiler, and the program should stop when it **runs**, if it runs this line at all. So `fold` leaves a division by zero alone (look at the `nv[b] != 0` in its code).

## What you can do now

- say what constant folding and strength reduction are
- say why `* 3` is a shift on this machine and what is not
- say why an optimisation may not change the answer, with an example of the edge
- measure what an optimisation gains

Next week: checks at run time, which cost time on purpose.
