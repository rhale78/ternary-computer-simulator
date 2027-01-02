# Tern C

Tern C is the C-like language of the TERN-1 computer. It is "C as in K&R, second edition" with a few additions for balanced ternary arithmetic and some deliberate omissions. This page is a reference for someone who knows a little C. How the compiler turns a program into instructions is on [compiler-inside.md](compiler-inside.md); the library functions (`printf`, `malloc`, ...) are in [../os/c-library.md](../os/c-library.md).

Contents: [Running the compiler](#running-the-compiler) · [Types](#types) · [Literals](#literals) · [Operators](#operators) · [Statements](#statements) · [The ternary features](#the-ternary-features) · [Declarations](#declarations) · [Built-in functions](#built-in-functions) · [Inline assembly and mixing with assembly](#inline-assembly-and-mixing-with-assembly) · [The preprocessor](#the-preprocessor) · [Differences from C](#differences-from-c) · [Messages](#messages) · [Limits](#limits)

Every program on this page was compiled with `tern cc` and run on TernDOS; the output shown is the output of that run. The shell lines assume a folder `share` that is given to the machine as drive `H:` (`tern run --share share --type 'H:\NAME'`, see [assembler.md](assembler.md#running-it)).

## Running the compiler

There are two compilers for the same language: `tern cc` on the host (C#) and `CC.EXE` in TernDOS (Tern C itself). They accept the same programs.

| | `tern cc` (host) | `CC.EXE` (inside TernDOS) |
|---|---|---|
| Call | `tern cc in.c [more.c more.asm ...] [-o out.exe] [-S] [-B] [-O0 \| -O2] [--lib folder]` | `CC file.c [more.c ...] [-S] [/B] [-o name.exe] [-I folder] [-D name=value]` |
| `-S` | stop at the assembly of one source: write it to `-o`, or to the screen | stop at assembly |
| `-N name` | none | labels that other files do not see end with `__name`. `TCT` uses it for [files in C beside a Tercet program](tercet.md#functions-in-c-and-assembly) |
| `-O0` | no optimisation: code that follows the source line by line | none; by reading `os/bin/cc/main.c`, `-O0` would be taken as `-o` with the name `0` |
| `-O2` | faster code that is harder to follow: tiny functions are written where they are called, a last call becomes a jump ([how](compiler-inside.md#the-level--o2)) | none |
| Checks | `-B`: see [index checks](#index-checks) | `/B` or `-B`, the same |
| Output | the first source with `.exe`, plus `.sym` beside it | `NAME.EXE` in the folder of the first source |
| When there are mistakes | nothing is written; the program from before stays | the program from before stays. The same holds for `NAME.ASM` with `-S` |
| Sources | `.c` and `.asm`, any number | up to 27, `.C` or `.ASM` |

`tern cc` has no `-I` or `-D`; use `#include` and `#define`. There is no separate linker. The compiler compiles the C files (in parallel), adds `crt0.asm` and the parts of the C library the program uses, and assembles everything as one unit ([compiler-inside.md](compiler-inside.md#from-source-to-program)). The program starts at `main`; `argc` and `argv` arrive as usual.

```text
$ tern cc hello.c -o share/hello.exe
share/hello.exe: 2560 trytes, text 2176, data 245, bss 88
```

The sizes are the whole file in trytes, then the three sections.

## Types

| Type | Size in trytes | Values | Notes |
|---|---|---|---|
| `char` | 1 | -9,841 .. 9,841 | One tryte. It holds a Unicode code point, so text is one character per tryte |
| `trit` | 1 | -1, 0, +1 | Storing a number keeps its **lowest trit**: `trit t = 5;` holds -1, because 5 is `1TT` |
| `int` | 2 | -193,710,244 .. 193,710,244 | One word. `long`, `short` and `signed` mean `int`. `long long` is accepted and also means `int` |
| `float`, `double` | 2 | ±1.8236494e19, smallest above zero 4.1e-20 | One word, six decimal digits. Both names mean the same type. See [Floating point](#floating-point) |
| pointers | 2 | an address | |
| `void`, `struct`, `union`, `enum`, arrays, function pointers | | | as in C |

`sizeof` counts **trytes**. There is no `unsigned`: the compiler stops with `there is no 'unsigned' in balanced ternary: every number carries its sign in its own trits, and a word reaches from -193710244 to 193710244. Use int`. `const`, `register` and `auto` are accepted and ignored; `volatile`, `static`, `extern` and `typedef` work. Narrowing a value to `char` keeps its low 9 trits; narrowing to `trit` keeps its lowest trit.

A number that leaves its range **wraps around zero**, not around a power of two: `INT_MAX + 1` is `-193710244`, and a `char` 9841 plus 1 is -9841.

```c
#include <stdio.h>

int main(void)
{
    char c = 9841;
    trit t = 5;
    int big = 193710244;

    printf("sizeof: char %d, trit %d, int %d, pointer %d\n", sizeof(char), sizeof(trit), sizeof(int), sizeof(char *));
    printf("char 9841 + 1 = %d\n", ++c);
    printf("trit t = 5 holds %d\n", t);
    printf("int 193710244 + 1 = %d\n", big + 1);
    printf("-big = %d\n", -big);
    printf("'A' = %d, '\\n' = %d, '\\u{2550}' = %d\n", 'A', '\n', '\u{2550}');
    printf("42 = %d, 0t1T0 = %d, 0z01M = %d, 0x1F = %d, 0t+-0 = %d\n", 42, 0t1T0, 0z01M, 0x1F, 0t+-0);
    return 0;
}
```

```text
$ tern cc types.c -o share/types.exe
share/types.exe: 2628 trytes, text 2090, data 393, bss 88
$ tern run --share share --type 'H:\TYPES'
sizeof: char 1, trit 1, int 2, pointer 2
char 9841 + 1 = -9841
trit t = 5 holds -1
int 193710244 + 1 = -193710244
-big = -193710244
'A' = 65, '\n' = 10, '\u{2550}' = 9552
42 = 42, 0t1T0 = 6, 0z01M = 14, 0x1F = 31, 0t+-0 = 6
```

## Literals

| Literal | Examples | Notes |
|---|---|---|
| decimal | `42` | The suffix `l` or `L` is accepted and ignored (`5L`). A `u` suffix is an error |
| ternary | `0t1T0`, `0t+-0` | Digits `T`, `0`, `1`, or `-`, `0`, `+`; highest trit first |
| base 27 | `0z01M` | Three trits per digit: `M N P Q R S T U V W X Y Z` for -13 to -1, `0`-`9`, `A B C D` for 10 to 13 |
| hexadecimal | `0x1F` | There is no octal |
| character | `'A'`, `'\n'`, `'\u{2550}'` | The Unicode code point. A constant with two characters is an error: `a character constant holds exactly one character; use "..." for text` |
| text | `"hello"` | An array of `char`, ending with a tryte 0 |

Escapes: `\n \r \t \b \a \e \0 \\ \" \'` and `\u{2550}` (any code point, in hexadecimal).

## Operators

Highest precedence first. All binary operators associate to the left. The numbers are the values of `Parser.Precedence` in the compiler, for the binary operators; the rest are as in C.

| Level | Operators | Meaning on this machine |
|---|---|---|
| postfix, prefix | `() [] . -> ++ -- ! ~ - + * & sizeof (type)` | `~x` is the same as `-x`: it turns every trit around. `*` and `&` are pointer operators |
| 11 | `* / %` | `/` and `%` truncate toward zero, like C99: `-7 / 2` is -3, `-7 % 2` is -1, `7 % -2` is 1 |
| 10 | `+ -` | wrap around zero |
| 9 | `<< >>` | **times and divide by 3^n**. `>>` **rounds to the nearest whole number**: `7 >> 1` is 2, `-7 >> 1` is -2, `100 >> 2` is 11 |
| 8 | `<=>` | three-way compare, type `trit`: -1, 0 or +1 |
| 7 | `< > <= >=` | 0 or 1 |
| 6 | `== !=` | 0 or 1 |
| 5 | `&` and `@` | `a & b` is the **tritwise minimum**; `a @ b` is the **tritwise product** |
| 4 | `^` | tritwise sum modulo 3 (no carry) |
| 3 | `\|` | the **tritwise maximum** |
| 2 | `&&` | logical and, short-circuit |
| 1 | `\|\|` | logical or, short-circuit |
| | `?:` and `??` | see below; right to left |
| | `= += -= *= /= %= <<= >>= &= \|= ^=` | assignment |
| | `,` | sequence |

Note that `<=>` binds tighter than the comparisons, so `a <=> b < 0` means `(a <=> b) < 0`. The precedence of `&`, `^` and `|` is as in C, which means that, as in C, they bind **looser** than `==`: `x & 1 == 0` does not do what it seems to.

Every operator below was run on `a = 0t11T` (11) and `b = 0t1T1` (7). `%t` prints a number in ternary (see the library page):

```c
#include <stdio.h>

int main(void)
{
    int a = 0t11T;     /*  9 + 3 - 1 = 11 */
    int b = 0t1T1;     /*  9 - 3 + 1 =  7 */

    printf("a = %d (%t), b = %d (%t)\n", a, a, b, b);
    printf("a & b  = %3d (%t)   tritwise minimum\n", a & b, a & b);
    printf("a | b  = %3d (%t)   tritwise maximum\n", a | b, a | b);
    printf("a ^ b  = %3d (%t)   sum of each pair of trits, modulo 3\n", a ^ b, a ^ b);
    printf("a @ b  = %3d (%t)   tritwise product\n", a @ b, a @ b);
    printf("~a     = %3d (%t)   every trit inverted\n", ~a, ~a);
    printf("a << 2 = %3d, a >> 1 = %d, -a >> 1 = %d\n", a << 2, a >> 1, -a >> 1);
    printf("-7 / 2 = %d, -7 %% 2 = %d, 7 %% -2 = %d\n", -7 / 2, -7 % 2, 7 % -2);
    printf("5 & 1 = %d, 5 %% 2 = %d\n", 5 & 1, 5 % 2);
    printf("a <=> b = %d, b <=> a = %d, a <=> a = %d\n", a <=> b, b <=> a, a <=> a);
    printf("a < b = %d, a > b = %d, a == a = %d\n", a < b, a > b, a == a);
    printf("(b - a) ?? -100 : 0 : 100 = %d\n", (b - a) ?? -100 : 0 : 100);
    printf("x @ 0t111 keeps the low three trits: 1000 @ 0t111 = %d (%t of %t)\n", 1000 @ 0t111, 1000 @ 0t111, 1000);
    return 0;
}
```

```text
$ tern cc ops.c -o share/ops.exe
share/ops.exe: 3029 trytes, text 2172, data 700, bss 88
$ tern run --share share --type 'H:\OPS'
a = 11 (11T), b = 7 (1T1)
a & b  =   5 (1TT)   tritwise minimum
a | b  =  13 (111)   tritwise maximum
a ^ b  =  -9 (T00)   sum of each pair of trits, modulo 3
a @ b  =   5 (1TT)   tritwise product
~a     = -11 (TT1)   every trit inverted
a << 2 =  99, a >> 1 = 4, -a >> 1 = -4
-7 / 2 = -3, -7 % 2 = -1, 7 % -2 = 1
5 & 1 = -4, 5 % 2 = 1
a <=> b = 1, b <=> a = -1, a <=> a = 0
a < b = 0, a > b = 1, a == a = 1
(b - a) ?? -100 : 0 : 100 = -100
x @ 0t111 keeps the low three trits: 1000 @ 0t111 = 1 (1 of 1101001)
```

Read the output once, trit by trit. `11T` and `1T1` give `1TT` for `&` (the smaller trit of each pair: `1,1 → 1`, `1,T → T`, `T,1 → T`), `111` for `|` (the larger), and `T00` for `^` (`1+1 = 2 = T` with the carry dropped, `1+T = 0`, `T+1 = 0`). `a @ b` multiplies pair by pair; for these two numbers it equals the minimum, but for numbers with `T` in both places it differs: `T @ T` is 1, while `T & T` is T. `5 & 1` is -4, not 1: **to test whether a number is odd, use `x % 2`**, not `x & 1`. The mask idiom is `x @ 0t111`, which keeps the low three trits (`1000 @ 0t111` is 1 here: 1000 is `1101001`, and its low three trits are `001`).

### Evaluation order

Function arguments are evaluated **right to left**, because they are pushed last first. `printf("%d %d", next(), next())` prints the second call's value first. Other operands have no defined order, as in C.

## Statements

`if`, `else`, `while`, `do`, `for` (the first part may declare a variable: `for (int i = 0; ...)`), `switch`, `case`, `default`, `break`, `continue`, `goto` and labels, `return`, blocks, and expression statements are as in C. `switch` becomes a jump table when its cases lie close together, a few compares when there are few, and otherwise a tree of three-way compares. The one new statement is `branch`.

## The ternary features

Balanced ternary has three signs, and the processor sets `S` to -1, 0 or +1 after a comparison. Tern C gives you that three-way result directly.

### `<=>`

`a <=> b` is -1 if `a < b`, 0 if equal, +1 if `a > b`. Its type is `trit`.

### `branch`

```c
branch (expression) {
    neg:  statements
    zero: statements
    pos:  statements
}
```

The expression is evaluated once, and the program continues in the part for its sign. The parts are optional and may come in any order; each ends where the next begins, and **there is no fall through**. A repeated part is an error (`the part neg: appears twice`). The compiler turns it into a compare and one `BR3` instruction, which decides among three targets in one step. `t ?? a : b : c` compiles the same way, with `TST` instead of `CMP`. Compiled with `tern cc -S`:

```c
int pick(int a, int b) { branch (a <=> b) { neg: return -1; zero: return 0; pos: return 1; } return 9; }
int sel(int t) { return t ?? 10 : 20 : 30; }
```

```asm
pick:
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
sel:
        LD    A, [SP+2]
        TST   A
        BR3   .L1, .L3
        MOV   A, 20
        RET
.L1:
        MOV   A, 10
        RET
.L3:
        MOV   A, 30
        RET
```

The zero case falls through, which is the cheap way out of `BR3` ([optimising-by-hand.md](optimising-by-hand.md)).

### `??`

`t ?? negative : zero : positive` picks one of three expressions by the sign of `t`, only one of them being evaluated. It is the three-way form of `?:`.

### `@` and the `trit` type

`@` is the tritwise product. With a mask of trits, it keeps (`1`), clears (`0`) or negates (`T`) each trit of the other operand. The type `trit` holds one trit. Arithmetic on trits is done in words; the result is narrowed when it is stored.

```c
#include <stdio.h>

void compare(int a, int b)
{
    branch (a <=> b) {
        neg:  printf("%d is less than %d\n", a, b);
        zero: printf("%d equals %d\n", a, b);
        pos:  printf("%d is greater than %d\n", a, b);
    }
}

/* Parts may be missing: nothing happens for a missing part. */
void only_neg(int x)
{
    branch (x) {
        neg: printf("%d is negative\n", x);
    }
}

int sign3(int x)
{
    return x ?? -1 : 0 : 1;
}

int main(void)
{
    trit t = -1;
    compare(3, 5);
    compare(5, 5);
    compare(9, 5);
    only_neg(-4);
    only_neg(4);
    printf("sign3: %d %d %d\n", sign3(-50), sign3(0), sign3(77));
    printf("trit t = %d, t + 1 = %d, (trit)7 = %d\n", t, t + 1, (trit)7);
    printf("__trit(1000, 0..6): %d %d %d %d %d %d %d\n", __trit(1000, 0), __trit(1000, 1), __trit(1000, 2), __trit(1000, 3), __trit(1000, 4), __trit(1000, 5), __trit(1000, 6));
    printf("__cons(0t11T, 0t1T1) = %t, __nti(1) = %d, __pti(1) = %d\n", __cons(0t11T, 0t1T1), __nti(1), __pti(1));
    printf("__mulh(100000, 100000) = %d\n", __mulh(100000, 100000));
    return 0;
}
```

```text
$ tern cc branch.c -o share/branch.exe
share/branch.exe: 2792 trytes, text 2209, data 434, bss 88
$ tern run --share share --type 'H:\BRANCH'
3 is less than 5
5 equals 5
9 is greater than 5
-4 is negative
sign3: -1 0 1
trit t = -1, t + 1 = 0, (trit)7 = 1
__trit(1000, 0..6): 1 0 0 1 0 1 1
__cons(0t11T, 0t1T1) = 100, __nti(1) = -193710244, __pti(1) = 193710242
__mulh(100000, 100000) = 26
```

The part of the program that does not print anything is `only_neg(4)`: 4 is not negative and the `branch` has no other part. `__trit(1000, 0..6)` is explained below.

## Declarations

Declarations are as in C: variables, arrays, `struct`, `union`, `enum`, `typedef`, function pointers, initialisers with braces, and `static`, `extern` and `volatile`. A variable is stored in memory; with optimisation, a local that does not need an address lives in a register. Structs have **no padding**: `sizeof(struct point)` for two ints and a char is 5.

The next program uses most of them: a macro with `##` and `#`, an `enum`, a `struct`, a `union`, an array of function pointers, a function with a variable argument list, and inline assembly.

```c
#include <stdio.h>
#include <stdarg.h>

#define SQUARE(x)   ((x) * (x))
#define JOIN(a, b)  a##b
#define SHOW(x)     printf(#x " = %d\n", x)
#define LOG(...)    printf("[" __FILE__ ":%d] ", __LINE__), printf(__VA_ARGS__)

#ifdef __TERNDOS__
#define SYSTEM "TernDOS"
#else
#define SYSTEM "unknown"
#endif

#if SQUARE(3) == 9 && defined(SHOW)
#define CHECKED 1
#else
#define CHECKED 0
#endif

int cycles_at_start;
int answer;

enum shade { LOW, MID = 5, HIGH };
struct point { int x; int y; char tag; };
union word { int whole; char part[2]; };
typedef int (*binary)(int, int);

int add(int a, int b) { return a + b; }
int mul(int a, int b) { return a * b; }

int total(int count, ...)
{
    va_list ap;
    int sum = 0;
    va_start(ap, count);
    while (count-- > 0) {
        sum += va_arg(ap, int);
    }
    va_end(ap);
    return sum;
}

int main(void)
{
    int JOIN(my, var) = 7;
    struct point p = { 3, 4, 'q' };
    union word w;
    binary ops[2] = { add, mul };
    int i;

    asm("MOV   A, 42\n        ST    [answer], A");      /* a C global is visible to the assembler */
    SHOW(answer);
    SHOW(SQUARE(myvar));
    LOG("system %s, checked %d\n", SYSTEM, CHECKED);
    printf("sizeof(struct point) = %d (no padding), HIGH = %d\n", sizeof(struct point), HIGH);
    w.whole = 0t1T0T1T0T;
    printf("union: whole %d, low tryte %d, high tryte %d\n", w.whole, w.part[0], w.part[1]);
    for (i = 0; i < 2; i++) {
        printf("ops[%d](6, 7) = %d\n", i, ops[i](6, 7));
    }
    printf("total(4, 1, 2, 3, 4) = %d\n", total(4, 1, 2, 3, 4));
    switch (p.x) {
    case 1: printf("one\n"); break;
    case 3: printf("three\n"); break;
    default: printf("other\n");
    }
    return 0;
}
```

```text
$ tern cc asmpp.c -o share/asmpp.exe
$ tern run --share share --type 'H:\ASMPP'
answer = 42
SQUARE(myvar) = 49
[asmpp.c:55] system TernDOS, checked 1
sizeof(struct point) = 5 (no padding), HIGH = 6
union: whole 1394, low tryte 1394, high tryte 0
ops[0](6, 7) = 13
ops[1](6, 7) = 42
total(4, 1, 2, 3, 4) = 10
three
```

Things in the output to notice: `sizeof(struct point)` is 5 (2 + 2 + 1). In the union, `w.whole` is 1394 and `w.part[0]` is 1394: the word is stored low tryte first, and the number 0t1T0T1T0T (1394) fits in one tryte, so the high tryte is 0. The first `printf` shows `__FILE__` (the name given on the command line), `__LINE__` and the predefined macro `__TERNDOS__`.

Two more programs show `static` locals, linked structures, `do`/`while` with `continue`, `goto`, text arrays, `long`, `__in` and more `printf` formats. Note the order of the three `next_id()` values: arguments are evaluated from the right.

```c
#include <stdio.h>

static int counter;                      /* static: private to this file */
volatile int ticks;                      /* volatile: the compiler must not cache it */

struct node { int value; struct node *next; };

int next_id(void)
{
    static int id = 100;                 /* a static local keeps its value between calls */
    return id++;
}

int sum_list(struct node *n)
{
    int total = 0;
    for (; n; n = n->next) {
        total += n->value;
    }
    return total;
}

int main(void)
{
    struct node c = { 3, 0 };
    struct node b = { 2, &c };
    struct node a = { 1, &b };
    char text[] = "ternary";
    int i = 0;
    long big = 5L;

    printf("clock port 103 = %d kHz\n", __in(103));
    printf("sum_list = %d, ids %d %d %d\n", sum_list(&a), next_id(), next_id(), next_id());
    printf("text = %s, length %d chars, %d trytes\n", text, sizeof(text) - 1, sizeof(text));
    do {
        i += 3;
        if (i == 6) {
            continue;
        }
        counter += i;
    } while (i < 12);
    printf("counter = %d, long = %d\n", counter, big);
    i = 0;
again:
    if (++i < 3) {
        goto again;
    }
    printf("goto loop ended with i = %d\n", i);
    printf("%d %d %d\n", 7 / 2, -7 / 2, 7 % -2);
    printf("%%t: %t, %%z: %z, %%x: %x, %%c: %c\n", 100, 100, 255, 'Z');
    return 0;
}
```

```text
$ tern cc misc.c -o share/misc.exe
share/misc.exe: 2745 trytes, text 2202, data 380, bss 90
$ tern run --share share --type 'H:\MISC'
clock port 103 = 5000 kHz
sum_list = 6, ids 102 101 100
text = ternary, length 7 chars, 8 trytes
counter = 24, long = 5
goto loop ended with i = 3
3 -3 1
%t: 11T01, %z: 4S, %x: ff, %c: Z
```

Not available: structs as arguments or return values (assignment of structs works), compound literals, bit-fields, designated initialisers, `unsigned`. Each gives a specific error; see [Messages](#messages).

## Floating point

A `float` is one word of 18 trits: the upper 4 are the exponent `e` (-40 to 40), the lower 14 the mantissa `m`, and the value is `m × 3^e`. The mantissa lies between a half and one and a half, and its sign is in its own trits, so there is no sign trit and no bias. Every value has exactly one spelling, and 0.0 is the word 0. That is why `==` and `if (x)` compare whole words and need no library.

| | Binary `float` | Tern C `float` |
|---|---|---|
| Exact | 0.5, 0.25, 3.0 | 1.0/3, 1.0/9, 3.0 |
| Not exact | 0.1, 1.0/3 | 0.1, 0.5 (stored as 0.4999999) |
| Rounding | a rule for halves | dropping the lower trits is rounding to the nearest |
| Too large, `x / 0` | infinity | the largest number, `FLT_MAX`, with the sign |
| `0 / 0`, `sqrt(-1)` | NaN | 0 |
| Too small | denormals, then 0 | 0 |

- `1.5`, `.5`, `5.`, `1e3` and `2.5e-3` are floats; an `f` or `l` behind the number is accepted.
- A `float` and an `int` together give a `float`. Going back to `int` cuts the fraction off: `(int)-9.99` is -9. A constant that would lose its fraction without a cast gives a warning.
- An `int` of more than 14 trits (above 2,391,484) is rounded when it becomes a `float`.
- `%`, the shifts, `&`, `|`, `^`, `@`, `~`, `switch`, `case`, array lengths and `#if` need whole numbers. `<=>`, `??` and `branch` work on floats.
- `printf` knows `%f`, `%e` and `%g`, `sscanf` reads them, and `math.h` has the usual functions; see [the C library](../os/c-library.md#mathh).

The compiler turns each operation into a call of a function, and computes constants itself. The functions for `+ - * /` use the [math chip U25](../hardware/math-chip.md) when it is in its socket, and `os/lib/float.c` when it is not. The results are the same in every trit. Measured on the machine, one operation takes about this many cycles more than an empty loop:

| Operation | `int` | `float`, with the chip | `float`, software |
|---|---|---|---|
| `+`, `-` | 6 | 60 | 150, 190 |
| `*` | 26 | 76 | 152 |
| `/` | 26 | 97 | 375 |
| `<` | | | 40 |
| from `int`, to `int` | | | 100, 40 |
| `sqrt`, `sin` of 2.345 | | 1,400, 2,000 | 3,900, 4,100 |
| `log`, `exp` of 2.345 | | 2,100, 3,200 | 5,200, 8,100 |

For a picture with a calculation in every pixel, scaled whole numbers are still the faster way; `C:\SAMPLES\MANDEL.C` shows how. `C:\SAMPLES\FLOATS.C` prints the trits of any float.

## Built-in functions

These names begin with two underscores and are part of the compiler, not of a library. They map to one or a few instructions.

| Function | Meaning | Instruction |
|---|---|---|
| `__in(port)` | read a port | `IN` |
| `__out(port, value)` | write a port | `OUT` |
| `__syscall(n, a, b, c, d)` | system call number `n` with up to four arguments (1 to 5 arguments in all); returns `A` | `INT 33` |
| `__trit(x, i)` | trit `i` of `x` (0 is the lowest), `i` a constant. It is compiled as `(x >> i) @ 1` | `SHR`, `MSK` |
| `__nti(x)` | negative inverter on all 18 trits: `+` where `x` has `-`, else `-` | `NTI` |
| `__pti(x)` | positive inverter: `-` where `x` has `+`, else `+` | `PTI` |
| `__cons(a, b)` | tritwise consensus: the trit where both agree, else 0 | `CNS` |
| `__dot(a, b)` | the sum of the 18 products, trit by trit, -18 to 18: a sum with weights of -1, 0 and +1 | `DOT` |
| `__mulh(a, b)` | the high word of the 36-trit product | `MULH` |
| `__swap(&x, v)` | puts `v` into the word `x` and returns what was there, in one step that no interrupt can split. `x` is any type of two trytes: an `int`, a `float` or a pointer | `SWP` |
| `va_start`, `va_arg`, `va_end` | variable argument lists, as in `<stdarg.h>` | |

Results from the program above: `__in(103)` is 5000 (the clock port, in kHz), `__trit(1000, 0..6)` is `1 0 0 1 0 1 1` (1000 in ternary is `1101001`, read from the low end), `__cons(0t11T, 0t1T1)` is `100`, `__nti(1)` is -193710244 and `__pti(1)` is 193710242, `__mulh(100000, 100000)` is 26.

**A lock from `__swap`.** With `int door;`, `while (__swap(&door, 1)) { thread_yield(); }` goes in when the door was open and closes it in the same step; `door = 0;` opens it again. The sample `SPIN.C` compares it with a lock in two steps, which fails.

## Inline assembly and mixing with assembly

`asm("text");` places assembly text in the function. Separate lines with `\n`. A C **global** variable is visible in the text under its own name (`ST [answer], A` stored into the C variable `answer` in the program above). The compiler cannot see into the text, so do not rely on registers holding a value across it, and do not touch the registers `X`, `Y`, `FP` and `SP`. In optimised code, locals live in registers, so assembly cannot reach them by name; use globals, or pass values through arguments and a separate `.asm` function instead.

Two lines of assembly in `main` do not generate code but tell the loader something: `asm(".equ __stack, 19683");` asks for a bigger stack, and `asm(".equ __trusted, 1");` marks the program as trusted, so that TernDOS lets it use `IN`, `OUT`, `EI`, `DI`, `MTS` and all memory (see [../os/writing-programs.md](../os/writing-programs.md)). Without the second line a program that uses one of them is stopped with `forbidden instruction`, except for a few harmless ports that the kernel reads or writes for it.

For anything larger, write the function in a separate `.asm` file and give it to `tern cc` together with the C files, which is what the tutorial in [assembler.md](assembler.md#3-a-function-that-c-can-call) does. The calling convention:

- Arguments are pushed **last one first**, two trytes each, so the first argument is nearest the top of the stack.
- The result is returned in `A`.
- `A` to `E` may be changed by the called function; `X`, `Y`, `FP` and `SP` must come back unchanged.
- Variable argument lists work because of this order: the first argument is always at a fixed place.
- A struct cannot be passed or returned by value.

System calls use `INT 33` with the call number in `A` and arguments in `B` to `E`: `EXIT` is 1, `WRITE` is 15, `READKEY` is 35 ([../os/system-calls.md](../os/system-calls.md)).

## The preprocessor

| Directive | Notes |
|---|---|
| `#define NAME value`, `#define F(a, b) ...` | Object-like and function-like macros; `#` makes text, `##` joins tokens, `...` with `__VA_ARGS__` takes a variable number of arguments |
| `#undef` | |
| `#include "file"`, `#include <file>` | Nesting up to 40 deep. The library headers are in `os/lib` |
| `#if`, `#ifdef`, `#ifndef`, `#elif`, `#else`, `#endif` | `defined(NAME)` and macro calls are allowed in `#if` expressions |
| `#error`, `#warning` | Print a message; `#error` stops the build |
| `#pragma once` | Include a file only once |
| `#pragma bounds off`, `on`, `off function` | [Index checks](#index-checks) off and on again, or off for the next function |
| `#line` | Accepted and ignored |
| `__FILE__`, `__LINE__`, `__TERNDOS__` | Predefined |

## Index checks

C does not notice an index that is too large. The program writes over whatever lies behind the array and goes on, and the mistake shows up somewhere else, or never. Build with `/B` (on the host `tern cc -B`), and the program stops at the mistake:

```text
C:\W>CC /B TABLE.C
C:\W>TABLE
TABLE.C(9): index 8 is outside of the array: it has 8 elements, 0 to 7
```

The exit code is 1. Functions given to `atexit` still run, so a program with windows gives the screen back first. A wrong index that is a constant is found while compiling.

**What is checked:** every `a[i]` where the compiler knows how many elements `a` has. That means global and local arrays, arrays inside of structs, and each index of `a[i][j]`.

**What is not:**

| Not checked | Why |
|---|---|
| a pointer or a parameter, `p[i]` | a pointer does not know how much it points to. `int a[8]` as a parameter is a pointer, too |
| `*(a + i)` | that is a pointer |
| `char text[1]` at the end of a struct | the usual way to say "as many as `malloc` gave" |
| `sizeof(a[i])` | nothing is read |
| `&a[8]` with 8 elements | allowed: it is the end, for a loop to compare with. `&a[9]` is reported |
| the C library, in a program built on the machine | it comes ready-made from `LIBC.ASM`. `tern cc -B` compiles the library with checks as well |

For memory from `malloc`, `/B` also switches on the [checked heap](../os/c-library.md#heaph). It finds what is written behind a block.

**What it costs.** Two comparisons for each index. Measured on 2026-12-26: `IMAGE` gets 18 % larger and takes 4 to 9 % more cycles, laying out a page in `BROWSE` takes 4 % more time. `WIN`, where Paint and the library are checked, passes a key to a program 12 % slower. A tight loop that does little else than look into tables costs most: unpacking a picture that hardly shrinks took half as long again until three checks were switched off. A program built without `/B` is the same as before, to the tryte.

**Switching it off** where it costs too much and the index was already looked at:

```c
#pragma bounds off function        /* the next function */
static void copy_row(int from) { ... }

#pragma bounds off                 /* from here ... */
#pragma bounds on                  /* ... to here, or to the end of the file */

sum += UNCHECKED(row[x]);          /* one expression */
```

Write down beside it where the index was checked. The compiler reports the number, so that it is not forgotten: `CC: index checks are switched off in 3 places.`

`WHICH IMAGE` shows whether a program was built with checks. In TernDOS these are the programs that open files and pages that strangers have made:

- `BROWSE`, `WEB`, `VIEW`, `IMAGE`, `FTP`, and Paint in `WIN`

Three indexes in them are not checked, all in `inflate.c`, and a comment at each says where it was looked at.

The sample `OVERRUN.C` makes the same mistake in four ways, and shows what notices it.

## Differences from C

| Topic | C on binary hardware | Tern C | Why |
|---|---|---|---|
| number representation | two's complement, one more negative value | balanced ternary, symmetric: `INT_MIN` is `-INT_MAX` | The hardware has no other form; negation is inverting trits |
| `unsigned` | exists | an error | No sign bit to give up: unsigned has no meaning |
| overflow | wraps modulo 2ⁿ | wraps modulo 3¹⁸ around zero | The adder wraps its 18 trits |
| `>>` | rounds toward minus infinity | rounds to the nearest | Dropping low trits of a balanced number is rounding to nearest; no bias is needed |
| `&`, `\|`, `^` | bit operations | trit by trit minimum, maximum and sum modulo 3 | They are the natural trit operations |
| `~` | bit complement | the same as unary `-` | Inverting every trit is negation |
| `@`, `<=>`, `??`, `branch`, `trit` | none | added | They use the three-way sign and `BR3` |
| `char` | 8 bits | 9 trits, a Unicode code point | The tryte is the unit of memory |
| `sizeof` | bytes | trytes | |
| `EOF` | -1 | -9842 (library) | -1 is a valid `char` here |
| `float` | 32 bits, base 2, with infinity and NaN | 18 trits, base 3, without them | A word is the natural size. The T18 has no floating-point unit, so the library does the work |
| evaluation of arguments | unspecified | right to left | Arguments are pushed last first |
| `printf` extras | | `%t` ternary, `%z` base 27, `%b` binary | |

## Messages

The compiler prints `file(line): error: text` or `warning: text`. At most 20 errors are shown, and then `too many errors; the rest is not shown`. Errors in the preprocessor and parser stop the build; warnings do not. These are real messages, from running the compiler on small broken programs.

| Mistake | Message |
|---|---|
| `unsigned int u;` | `there is no 'unsigned' in balanced ternary: every number carries its sign in its own trits, and a word reaches from -193710244 to 193710244. Use int` |
| `x % 2` with a `float` | `'%' needs whole numbers, not 'float' and 'int'; fmod(a, b) works on floats` |
| `float f = 1e20;` | `'1e20' is too large for a float (at most 1.8e19)` |
| `int n = 1.5;` | warning `initialiser: the fraction of this number is cut off; add a cast if that is meant` |
| `int a : 3;` | `Tern C has no bit-fields; use a trit member, or mask with @` |
| struct argument | `structs cannot be passed by value in Tern C; use a pointer` |
| struct result | `a function cannot return a struct or an array in Tern C; let the caller pass a pointer to the result` |
| `[2] = 5` | `designated initialisers are not part of Tern C; list the values in order` |
| `0t12` | `'0t12' is not a number that fits a word (at most 193710244), or it has a wrong digit` |
| `'ab'` | `a character constant holds exactly one character; use "..." for text` |
| `5 / 0` | `division by zero` |
| undeclared name | `'undeclared' is not declared` |
| undeclared function | `function 'undefined_fn' is not declared; add its #include or a prototype such as int undefined_fn(int x);` |
| `x` declared twice | `'x' is already declared in line 6` |
| `printf("%d\n", x, );` | `an expression was expected, found ')'` |
| missing semicolon | `';' expected after the statement, found 'return'` |
| `a = 5;` with `int a[3]` | `= does not work on a whole array; copy it element by element or with memcpy` |
| `neg:` twice in a `branch` | `the part neg: appears twice` |
| stray `break` | `break outside a loop or switch` |
| bad `goto` | `goto to 'nowhere', but there is no such label in this function` |
| missing include | `cannot find the include file "nothere.h"` |
| `#error text` | `#error text` |
| wrong macro call | `macro TWICE takes 1 argument, not 2` |
| unterminated comment | `this /* comment never ends; add */` |
| missing brace | `this { has no closing }` |
| warning | `this condition assigns with =; use == to compare, or put a second pair of parentheses around it if the assignment is meant` |
| warning | `this statement does nothing with its value` |
| warning | `return without a value in 'f', which promises 'int'` |
| warning | `variable 'unused' is never used` |
| warning | `function 'g' can end without return and a value` |
| warning | `initialiser: a number is used as the pointer 'int *'; add a cast if that is meant` |
| warning | `initialiser: 'int *' used as 'char *'; add a cast if that is meant` |
| warning | `initialiser: the pointer 'int *' is used as a number; add a cast if that is meant` |

## Limits

- At most 20 errors are reported.
- `#include` nests up to 40 deep.
- The host compiler and the host assembler (`src/TernarySim.Toolchain/Limits.cs`) take these sizes. Beyond a limit there is a message with the file and line:

  | Limit | Value | Largest in TernDOS |
  |---|---|---|
  | Statements, expressions, declarations inside each other; `else if` chains do not count | 1,000 | |
  | Pointers, arrays and parameters in one type | 1,000 | |
  | Tokens after all includes and macros | 1,000,000 | 12,236 |
  | Files included, repeats counted | 2,000 | |
  | One function: values and jump targets | 10,000 | 442 |
  | One function: instructions before the last phases | 50,000 | 1,012 |
  | Assembly text after all includes and macros | 10,000,000 characters | about 950,000 |

- One expression can add up the results of more than 100 function calls, but not of 200 (`uses too many values at the same time`).
- The compiler inside TernDOS (`CC.EXE`) has its own limits (`docs/spec/03-toolchain.md`: 600 kilotrytes of source after preprocessing, 4,000 symbols, names of 31 characters, nesting depth 32). It also reports `blocks are nested more than 128 deep`, `this line is too long` and `too much is nested here; split it into several functions or statements` when its tables are full. Parentheses nest; a long line of operators (`a + b + c ...`, `&&`, `||`, commas) does not and may have thousands of terms. A test with a 40-deep block nest and a 37-character name compiled and ran on `CC.EXE`: the limits are not checked tightly.
- Source files: `CC.EXE` takes at most 27, 8 `-I` folders and 27 `-D` definitions.

## Where to go next

- [compiler-inside.md](compiler-inside.md): the phases of the compiler, with the intermediate results of one function.
- [optimising-by-hand.md](optimising-by-hand.md): writing C so that it compiles to fast code.
- [../os/c-library.md](../os/c-library.md): the library.
