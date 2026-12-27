# Tern C 2: the ternary parts, pointers and structs

**Level:** School to College (age 14 and up). The first three sections are for School.
**You need:** [Tern C 1](c-1-first-programs.md). For section 4 and 5 you should know what a pointer is; the section explains it again.

A binary computer asks questions with two answers: yes or no. A ternary computer has a third: *less*, *equal*, *greater*. Tern C gives the programmer the three-way answer directly. This chapter shows the new tools, then the pointers and structs that every C program uses.

## 1. Three-way compare and branch

```c
/* TERN.C - the three-way features of Tern C */
#include <stdio.h>

void compare(int a, int b)
{
    branch (a <=> b) {
        neg:  printf("%d is less than %d\n", a, b);
        zero: printf("%d equals %d\n", a, b);
        pos:  printf("%d is greater than %d\n", a, b);
    }
}

int main(void)
{
    trit t = 5;
    int n = 2026;

    compare(3, 5);
    compare(5, 5);
    compare(9, 5);
    printf("trit t = 5 holds %d\n", t);
    printf("%d in trits: %t, in base 27: %z\n", n, n, n);
    printf("sign of -50, 0, 77: %d %d %d\n", -50 ?? -1 : 0 : 1, 0 ?? -1 : 0 : 1, 77 ?? -1 : 0 : 1);
    printf("the biggest int plus one: %d\n", 193710244 + 1);
    return 0;
}
```

```text
H:\>CC TERN.C
TERN.EXE: 3065 trytes
H:\>TERN
3 is less than 5
5 equals 5
9 is greater than 5
trit t = 5 holds -1
2026 in trits: 10T10001, in base 27: 3U1
sign of -50, 0, 77: -1 0 1
the biggest int plus one: -193710244
```

| Piece | Meaning |
|---|---|
| `a <=> b` | The "spaceship": -1 if `a` is less, 0 if equal, +1 if greater. The result has the type `trit`. |
| `branch (x) { neg: ... zero: ... pos: ... }` | Go to the part for the sign of `x`. **One** part runs; there is no falling through to the next one. In `switch` you must write `break`; here you cannot forget it. |
| `t ?? a : b : c` | Like `?:`, but with three choices: `a` if `t` is negative, `b` if zero, `c` if positive. |
| `trit t` | A variable that holds one trit. Storing a bigger number keeps only its **lowest trit**: 5 is `1TT` (9 - 3 - 1), so `t` holds -1. |
| `%t`, `%z` | Print in balanced ternary and in base 27. 2026 is `10T10001`, which is `3U1` in base 27. |

The compiler turns `branch` into one comparison and a single instruction, `BR3`, which jumps to one of three places. A `switch` on the number of a comparison needs two jumps.

> **And in binary?** Every C compiler for a binary processor has the same problem when it sees `if (a < b) ... else if (a == b) ... else ...`: a comparison sets flags, and one jump looks at the flags for one answer. The three-way result needs two jumps, or a table. So C itself has no three-way compare; `strcmp` returns −, 0 or + as an int, and the C++20 operator `<=>` is the nearest cousin. Here the comparison *is* three-way, and `branch` costs one instruction. That is the cleanest gain of ternary in this book, and it is small: a jump is cheap on a modern processor, and the compiler that has the hardware to do the same with two jumps loses almost nothing. See [the compiler chapter](../5-inside/README.md) for how it does this.

The last line shows the wrap: the word has no room above 193,710,244, so adding 1 goes around to the lowest number.

## 2. The operators that work on trits

Some operators work on whole numbers. Others work trit by trit, each pair of trits alone.

```c
int a = 100;
int b = -40;
printf("a & b  = %4d  %t\n", a & b, a & b);
```

The real run of `OPS.C`:

```text
H:\>OPS
a      =  100  11T01
b      =  -40  TTTT
a & b  =  -40  TTTT   smaller trit of each pair
a | b  =  100  11T01   larger trit of each pair
a ^ b  =   87  101T0   sum of each pair, no carry
~a     = -100  TT10T   every trit turned around
a << 2 =  900  11T0100   shifted two trits up
a >> 2 =   11  11T   shifted two trits down
-a == ~a: 1
```

Write the numbers under each other, `T` for -1, and pad with zeros on the left:

```text
a    =  1 1 T 0 1
b    =  0 T T T T
a & b:  0 T T T T      the smaller trit of each column: min(1,0)=0, min(1,T)=T ...
a | b:  1 1 T 0 1      the larger:                      max(1,0)=1, max(1,T)=1 ...
a ^ b:  1 0 1 T 0      the sum, wrapped into -1..1:     1+0=1, 1+T=0, T+T=-2 -> 1 ...
```

Things to take away:

- **Negation is free.** `-a` and `~a` are the same: turn every trit around. Both give -100 here. No "add one" step as in two's complement.
- **Shifts multiply by 3.** `a << 2` is `a * 9` (900), `a >> 2` divides by 9 and **rounds to the nearest**: 100 / 9 is 11.1, so 11.
- `&` and `|` are the minimum and the maximum, so on trits that are only 0 and 1 they act like the binary AND and OR.

There is a fourth trit operator, `@`, the product of trits: with a mask of ones and zeros it keeps or clears trits. `x @ 0t111` keeps the lowest three trits of `x`. It is the way to take a field out of a number. The reference page [Tern C](../../toolchain/tern-c.md#operators) has the table of all of them, with the precedence.

## 3. Reading a trit: `__trit`

`__trit(x, i)` is trit number `i` of `x`, counting from 0 at the right. It is a *built-in*: a name with two underscores that the compiler knows. The index must be a constant. `__trit(1000, 0..6)` gives `1 0 0 1 0 1 1`: 1000 in balanced ternary is `1101001`, read from the right. The other built-ins (`__in`, `__out` for ports, `__syscall`, `__nti`, `__pti`, `__cons`, `__mulh`) are listed in the reference. Chapter [Tern C 4](c-4-hardware.md) uses `__in` and `__out`.

## 4. Pointers, structs and memory

A **pointer** holds the address of something. `&x` is "the address of x". `*p` is "what is at the address in p". On the TERN-1 an address is a whole word, so a pointer is 2 trytes.

A **struct** groups different pieces. A list node is the favourite example:

```c
/* LIST.C - a struct, pointers, and memory from malloc */
#include <stdio.h>
#include <stdlib.h>

struct node {
    int value;
    struct node *next;
};

struct node *push(struct node *head, int value)
{
    struct node *n = malloc(sizeof(struct node));

    n->value = value;
    n->next = head;
    return n;
}

int main(void)
{
    struct node *head = NULL;
    struct node *p;
    int i;

    for (i = 1; i <= 5; i++) {
        head = push(head, i * i);
    }
    for (p = head; p != NULL; p = p->next) {
        printf("%d ", p->value);
    }
    printf("\nsizeof(struct node) = %d trytes\n", (int)sizeof(struct node));
    while (head != NULL) {
        p = head->next;
        free(head);
        head = p;
    }
    return 0;
}
```

```text
H:\>LIST
25 16 9 4 1
sizeof(struct node) = 4 trytes
```

- `push` makes a new node with `malloc`, puts the value in it and hooks it **in front of** the old list. So the last square pushed (25) is first.
- A node is 4 trytes: two for the number, two for the pointer. There is no padding, so nothing is wasted between the pieces of a struct.
- `free` gives the memory back. The last loop walks the list and frees each node. It saves `head->next` before freeing, because after `free` the node must not be touched.

Look closer: a C program can write over its own memory by mistake. On TernDOS the processor's **page guard** stops a program that reaches into memory that is not its own, and the system prints `X was stopped: memory that is not its own at offset N`. That was seen in [Part 2](../2-using/11-troubleshooting.md); the way it works is in [Part 5](../5-inside/README.md).

The page guard protects **other** memory. It does not protect the variable next to yours: a name of nine letters copied into room for eight writes over whatever comes after it, and the guard sees nothing wrong, because the memory is the program's own. Two helpers catch more, and both are switched on by the programmer:

| Helper | Catches | Does not catch |
|---|---|---|
| `CC /B` (index checks) | `a[i]` where the compiler knows how many elements `a` has: arrays, also inside structs, every index of `a[i][j]` | **pointers**: `p[i]`, `*(p + i)`, `strcpy`, `sprintf`. And an **array that is a parameter**, because `int a[8]` in a parameter list is a pointer, too |
| the checked heap (`<heap.h>`; `SET HEAP=STRICT` gives the strict kind to every program built with `/B`) | something written just before or behind a block of `malloc`, found when it is freed, or in the strict kind at that very instruction | a write far away from any block, and a write into a block that is still inside its limits |

A mistake can therefore still hide in plain sight, and the sample `OVERRUN` ([the tour](samples.md#overrun-one-mistake-seen-in-four-ways)) shows all four ways of meeting the same mistake. Costs, measured on 2026-12-26: index checks cost 4 to 12 percent of the time in the programs that were measured (a tight loop over tables can cost more), and a program built without `/B` is the same as before, to the tryte. C trusts the programmer; these two helpers only make that trust cheaper to test.

## 5. The exact rules, for the careful

- A `trit` is stored in one tryte. Arithmetic on trits is done in whole words, and the result is cut to a trit only when stored.
- `int` and pointers are 2 trytes, `char` and `trit` one tryte. `sizeof` counts trytes.
- `/` and `%` truncate toward zero: `-7 / 2` is -3 and `-7 % 2` is -1. `>>` rounds to the nearest, so `x >> 1` is **not** the same as `x / 3` for negative or large `x` (one is truncated, the other rounded). The compiler corrects for this when it turns a division by a constant into shifts.
- `<=>` binds tighter than the comparisons: `a <=> b < 0` means `(a <=> b) < 0`.
- `&`, `^`, `|` bind **looser** than `==` as in standard C: `x & 1 == 0` means `x & (1 == 0)`. Write the brackets.

The full precedence table and the type table are in [the Tern C reference](../../toolchain/tern-c.md).

## Exercises

1. What does `compare(7, 7)` print?
2. `trit t = 4;`. What does `t` hold? (4 is `11`.)
3. What is `-9 ?? 1 : 2 : 3`?
4. Take `a = 5` (`1TT`) and `b = 13` (`111`). Work out `a & b`, `a | b` and `a ^ b` in trits and in decimal, then check with a program.
5. Why does `free(head)` come after `p = head->next` in `LIST.C`?
6. How many trytes does `struct { char c; int n; }` take? Would a binary C give the same?

**Answers**

1. `7 equals 7`.
2. `1`. The lowest trit of `11` is 1.
3. `1`: -9 is negative, so the first of the three choices.
4. `a & b`: columns `1,1 -> 1`, `T,1 -> T`, `T,1 -> T`, so `1TT` = 5. `a | b`: `1,1->1`, `T,1->1`, `T,1->1` gives `111` = 13. `a ^ b`: `1+1=2=T`, `T+1=0`, `T+1=0` gives `T00` = -9. A real run printed `5 1TT`, `13 111` and `-9 T00` for these three.
5. After `free(head)` the memory may be reused, so `head->next` could be garbage. The program reads it first.
6. 3 trytes: 1 for `c` and 2 for `n`, with no padding. The size 3 was checked with a real run. Many binary C compilers add padding so `n` starts on an even or a 4-byte address, which would give a larger size.

Next: [Tern C 3: files, programs and threads](c-3-files-and-the-system.md).
