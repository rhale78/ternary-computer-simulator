# Week 9: Checks at run time

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

`t[i]` with `i` = 4 in an array of four. The compiler cannot know. The program does the wrong thing and says nothing. Unless the compiler makes the code **ask** first. This lesson adds that question, and measures what it costs.

> **Notes.** Reading: [Tern C](../../../toolchain/tern-c.md), "Index checks"; [Memory and protection](../../../book/5-inside/04-memory-and-protection.md), section on the heap. Lab: [Lab 9](../labs/09-checks-at-run-time.md).

## Try it first

This program writes ten, twenty, thirty, forty, and then fifty into an array of four. What happens?

```text
# writes one place too many
var t[4], i;
i = 0;
while (i <= 4) {
    t[i] = i * 10;
    i = i + 1;
}
print t[3];
```

```text
H:\>o1
30
H:\>
```

No message. The program "worked". What happened to the fifth number, and where is it now?

> **Notes.** The array is in a block of memory next to other variables (here `i`). Writing `t[4]` writes into whatever is after `t`: in this run it is likely `i` itself, or nothing important. That is the **worst** kind of fault: the program goes on and gives an answer. Do not say what exactly was overwritten unless you have looked at the layout.

## The same, with the check

```text
H:\>o2
line 5: index 4 is outside of the array: it has 4 elements, 0 to 3
H:\>
```

The message says which line, which index and what the size is. `-B` makes the code check **every** index before it is used.

## What the check looks like

```text
void bounds_check(int n, char *r)
{
    int bad = new_label();
    int good = new_label();

    printf("        CMP   %s, 0\n", r);
    printf("        JLT   .L%d\n", bad);
    printf("        CMP   %s, %d\n", r, size_of[nv[n]]);
    printf("        JLT   .L%d\n", good);
    printf(".L%d:\n", bad);
    printf("        MOV   X, %d\n", size_of[nv[n]]);
    printf("        PUSH  X\n");
    printf("        PUSH  %s\n", r);
    printf("        MOV   X, %d\n", nl[n]);
    printf("        PUSH  X\n");
    printf("        CALL  mini_bounds\n");
    printf(".L%d:\n", good);
}
```

In assembly, for `t[i]` with 4 elements:

1. `CMP r, 0` and `JLT bad`: below zero
2. `CMP r, 4` and `JLT good`: below the size
3. otherwise `bad:` call `mini_bounds` with the line, the index and the size; it prints and ends the program

Two compares and two jumps for each access.

> **Compare with binary.** A binary compiler can do both tests with **one** unsigned compare: a negative index, read as unsigned, is a huge number, larger than any size. TERN-1 has no unsigned numbers, so both Mini and the real compiler use two tests (below). This is a place where the number system costs a little.

## What it costs

```text
H:\>bo time
213001
cycles: 148863
H:\>mini -R -O -B bench.mini > bb.asm
H:\>cc rt.c bb.asm -o bb.exe
bb.exe: 3071 trytes
H:\>bb time
213001
cycles: 158950
H:\>
```

Both are the same program; the second checks the index each time it uses the table (`t[i]` is used 2,008 times). The cost went up by about **7 %** (the table is used once in each round of the long loop), and the program is a little bigger (see the sizes printed by `cc`).

The page on Tern C measured real programs: 4 to 9 % more cycles for the image program, and says that a tight loop that does little pays more. Ours is a short loop with one table access in each round. Compare the smallest of several runs: single runs differ by as much as the check costs.

The compile-time cost is nothing; the run-time cost is paid by every run, also by the ones where there is no bug. This is the trade: a check that is always there, against a bug that is found at once.

## What the real compiler does

```text
H:\>cc /B overrun.c
overrun.EXE: 4650 trytes
H:\>overrun
overrun.c(11): index 10 is outside of the array: it has 10 elements, 0 to 9
H:\>
```

`cc /B` (or `tern cc -B`) does the same. The message is the same in kind. The book says what is **not** checked: pointers and array parameters; the compiler knows the size only where it sees the array. The code that it makes for the index, from the start of `main` to the second test:

```text
main:
        PUSH  FP
        MOV   FP, SP
        SUB   SP, SP, 20
        MOV   B, 0
        ADD   C, FP, -20
.L1:
        MOV   A, B
        MUL   A, B
        TST   B
        JLT   .L6
        CMP   B, 10
        JGE   .L6
```

`TST B` and `JLT`: below zero. `CMP B, 10` and `JGE`: not below the size. The same two tests as in Mini, and the same cost. The real compiler puts the call that prints in **one place** at the end of the function, which Mini does not.

## What a check cannot find

| Mistake | Found? |
|---|---|
| `t[4]` when `t` has 4 | yes, with the check |
| a wrong **value** in range (`t[3]` where `t[2]` was meant) | no |
| an index that is right but the array has the wrong size | no |
| a pointer that is wrong | not by `-B` |
| `a / b` with `b` = 0 | by the processor, always (see below) |

## Division by zero: a check that is free

```text
H:\>dz
DZ was stopped: division by zero at offset 82
H:\>
```

The processor traps on `DIV` by 0 (trap -2, from the assembly course), and TernDOS ends the program with a message. The compiler had to do nothing. It is a check made by **hardware**, so it costs no instruction in the program.

> **Notes.** Ask: which checks could be done by hardware, if you could ask for a new instruction? (Index below the size: a compare-and-trap instruction. Some processors have one.) Keep to what exists on TERN-1: the page guard stops a stray pointer by hardware (OS course); `DIV` by zero too.

## What you can do now

- say what a run-time check is and what it costs in code and in cycles
- add a check to code that you generate
- say what a check finds and what not
- say which checks are free because the machine does them

Next week: the real compilers, and a look at all of it.
