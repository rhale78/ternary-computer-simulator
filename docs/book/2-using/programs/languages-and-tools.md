# Programs for numbers and programs (chapter 9)

**Level:** `CALC` is Start level. The others are School.
**You need:** [chapter 4](../04-the-prompt.md), and for `CC` and `ASM` the [editor](../06-edit.md). The layout of each section is described in the [index](README.md).

This page covers the tools that turn your text into programs and let you look at them: the calculator, the two translators (compilers), the monitor `DEBUG` and the command line of `BASIC`. How to *write* programs in those languages is [Part 3](../../3-programming/README.md).

## CALC

**What it is for.** A calculator that writes its answer in decimal, in balanced ternary, and in base 27 (three trits per digit). It is the quickest way to learn how numbers look in this machine.

**Syntax.** `CALC [expression]`. Without an expression it asks for lines one after the other (`A` to `Z` are variables, `N = 7`; `ANS` is the last result).

| Operator | Meaning |
|---|---|
| `+ - * / %` | as usual. `/` drops the remainder |
| `<<` `>>` | times, or divided by, a power of 3. `>>` rounds to the nearest |
| `&` `\|` `^` `@` | trit by trit: smaller of the two, larger, sum without carry, product |
| `~` | turn every trit around (so it negates) |
| `<=>` | compare: -1, 0 or 1 |
| `( )` | brackets |
| `0t..` `0z..` `0x..` | numbers written in trits (`T` for minus), base 27, hexadecimal |

Quote an expression that has `&` or `|`, or the shell takes them for its own: `CALC "5 & -2"`.

**Example.**

```
C:\>CALC 0z2D
  decimal  67
  trits    000000000 00001T111     0t1T111
  base 27  00002D                  0z2D
  trytes   high 0, low 67
  letter   C
C:\>CALC "7 & -2"
  decimal  -2
  trits    000000000 0000000T1     0tT1
  base 27  00000Y                  0zY
  trytes   high 0, low -2
C:\>CALC "100 >> 2"
  decimal  11
  trits    000000000 00000011T     0t11T
  base 27  00000B                  0zB
  trytes   high 0, low 11
C:\>CALC "1 <=> 2"
  decimal  -1
  trits    000000000 00000000T     0tT
  base 27  00000Z                  0zZ
  trytes   high 0, low -1
C:\>CALC "~5"
  decimal  -5
  trits    000000000 000000T11     0tT11
  base 27  00000V                  0zV
  trytes   high 0, low -5
```

How to read the five lines of an answer:

| Line | Content |
|---|---|
| `decimal` | the number, as you write it |
| `trits` | the **word** of 18 trits as two trytes of 9 (high tryte first), then the short form `0t...` |
| `base 27` | six base-27 digits, then the short form `0z...`. The digits are `0`-`9`, `A`-`D`, and `M`-`Z` for the negative ones (`Z` is -1, `M` is -13) |
| `trytes` | the two trytes as numbers |
| `letter` | only when the value is a character code: 67 is `C` |

`>> 2` divides by 3² = 9 and rounds to the nearest whole number: 100 / 9 is 11.1, so 11. `&` of 7 and -2 is `-2`: the trits of 7 are `1T1`, those of -2 are `T1`; the smaller trit of each place is taken.

**What can go wrong.** A word has 18 trits: the numbers run from -193,710,244 to 193,710,244. Count one beyond and the result goes round, like an odometer:

```
C:\>CALC 193710244 + 1
  decimal  -193710244
  trits    TTTTTTTTT TTTTTTTTT     0tTTTTTTTTTTTTTTTTTT
  base 27  MMMMMM                  0zMMMMMM
  trytes   high -9841, low -9841
```

That is not a bug of the calculator but what the processor does, and [Part 1](../README.md) explains why.

## CC

**What it is for.** The Tern C compiler: C text into a program. It exists twice, once inside TernDOS (this one) and once as `tern cc` on your real computer. They compile the same language; the host one is for building the system and for testing.

**Syntax.** `CC file.c [more.c ...] [/B] [-S] [-o name.exe] [-I folder] [-D name=value]`

| Option | Meaning |
|---|---|
| `-o name` | the name of the result. Without it, `NAME.EXE` is made **in the folder of the first source** (`CC C:\SAMPLES\HELLO.C` writes `C:\SAMPLES\HELLO.EXE`) |
| `/B` | **checks** indexes and memory: a wrong index stops the program and says where; what is written behind a block of `malloc` is found. [Below](#bounds-checks-cc-b) |
| `-S` | stop at the assembly text; the result is `NAME.ASM` |
| `-I folder` | one more place for `#include` |
| `-D name=value` | define a macro, as `#define` would |

Sources may be `.C` or `.ASM`; several files become one program. A name without ending gets `.C`. The C library is looked up in `C:\LIB`. Next to `NAME.EXE`, the compiler writes `NAME.SYM`, the names for debuggers.

**Example.**

```
C:\>CC C:\SAMPLES\HELLO.C -o C:\H1.EXE
C:\H1.EXE: 3150 trytes
C:\>CC C:\SAMPLES\HELLO.C -S -o C:\H2.S
C:\>TYPE C:\H2.S

	.func	main
	.text
	.line	8 "C:\\SAMPLES\\HELLO.C"
main:
	.line	10 "C:\\SAMPLES\\HELLO.C"
	MOV	A, __str_hello_1
	PUSH	A
	CALL	puts
	ADD	SP, 2
	.line	11 "C:\\SAMPLES\\HELLO.C"
	MOV	A, 2026
	PUSH	A
	MOV	A, __str_hello_2
	PUSH	A
	CALL	printf
```

(The listing goes on; this is its beginning.) The program in `C:\SAMPLES\HELLO.EXE` is 3,344 trytes: the system disk is built with the compiler of the real computer, and its output is not identical to the one on the machine.

### Bounds checks: `CC /B`

C does not look. If you write `a[8]` into an array of eight, the program writes into whatever lies behind it, and goes on as if nothing had happened. That is how a whole class of mistakes starts, and a lot of real-world security holes with it. With `/B` the compiler adds a check at every index, and the program stops at the wrong one.

The sample `OVERRUN.C` shows one mistake four ways. Build it with the checks and run it:

```text
C:\>CC /B C:\SAMPLES\OVERRUN.C -o C:\OV.EXE
C:\>C:\OV 1
Annabelle is 101 years old. She was 42.
C:\>C:\OV 2
C:\SAMPLES\OVERRUN.C(40): index 8 is outside of the array: it has 8 elements, 0
to 7
C:\>C:\OV 3
Copied: Annabelle
heap: the block of 9 trytes, made at offset 137 was written behind its end
heap: free at offset 160 has found it
C:\>SET HEAP=STRICT
C:\>C:\OV 4
OV was stopped: memory that is not its own at offset 7
```

| Run | What happens | Why |
|---|---|---|
| `OV 1` | nobody notices, and another variable is wrong (Annabelle is 101 years old, and was 42) | the text is copied by a pointer, and a pointer does not know how much room there is |
| `OV 2` | the check stops the program **before** it writes | an index into an array that the compiler knows |
| `OV 3` | the marks around a block of `malloc` show it afterwards, when the block is freed | `heap.h` puts marks before and after each block |
| `OV 4` | with `SET HEAP=STRICT` the program stops at the instruction that goes behind a block | a block ends at forbidden memory |

Built without `/B`, `OV 2` does not notice either. A program can switch the checks off where it must (`UNCHECKED(a[i])`, `#pragma bounds off` and `on`, or `#pragma bounds off function` before one function); a check costs time, and a loop that is known to be right may not want it. What the checks do not reach: a pointer, and an array that is handed to a function, because there the compiler does not know the length. I have not tried these cases on the machine, so do not rely on `/B` for them. For memory from `malloc` the marks and `SET HEAP=STRICT` above are the help.

**What can go wrong.** A mistake is printed as `file(line): error: text`, and the exit code is 1:

```
C:\>CC BAD.C
BAD.C(4): error: ';' expected after the statement, found 'return'
```

If a program stops with `forbidden instruction`, it uses an instruction that is only for trusted programs (`IN`, `OUT`, `EI`, `DI`, `MTS`, all memory). A program that really needs them says so in `main`: `asm(".equ __trusted, 1");`. See [Tern C, ports](../../3-programming/c-4-hardware.md).

## ASM

**What it is for.** The assembler: text with the machine's own instructions into a program. It is used by `CC` as a second step, and you use it for programs in assembly ([Part 3, assembly](../../3-programming/asm-1-first-instructions.md)).

**Syntax.** `ASM file.asm [more.asm ...] [-o name.exe] [-l name.lst] [-q]`

| Option | Meaning |
|---|---|
| `-o name` | name of the result. Without it, `NAME.EXE` in the folder of the first source |
| `-l name` | a **listing**: every line with its address and its trytes |
| `-q` | prints nothing unless there is an error |

Names that are not in your files are taken from the C library in `C:\LIB`. The program starts at `_start`, or at `main` as in C.

**Example.** The first program in assembly, listed:

```
C:\>ASM C:\SAMPLES\HI.ASM -o C:\HI3.EXE -l C:\HI3.LST
C:\HI3.EXE: 39 trytes
C:\>TYPE C:\HI3.LST
C:\SAMPLES\HI.ASM

                                   1  ; HI.ASM - the first program in assembly.
...
                                   8          .equ  EXIT, 1
                                   9          .equ  WRITE, 15
                                  10          .equ  SCREEN, 1                 ; handle 1 is where a program writes its results
                                  11
                                  12          .text
                                  13  _start:
000000   405    15                14          MOV   A, WRITE                  ; write(SCREEN, text, length)
000002   414     1                15          MOV   B, SCREEN
000004  6984    18     0          16          MOV   C, text
000007  6993    21     0          17          MOV   D, end - text             ; the assembler works out the length
000010   243    33                18          INT   33
000012   405     1                20          MOV   A, EXIT                   ; exit(0)
000014   414     0                21          MOV   B, 0
000016   243    33                22          INT   33
                                  23
                                  24          .data
000018    72   101   108   108+   25  text:   .tryte "Hello from assembly!\n"
                                  26  end:
```

(Lines 1 to 7, which are only comments, are left out.) Read the left part: an address (in trytes from the start of the program), then the trytes the instruction became. `MOV A, WRITE` is the two trytes `405 15`; the first says "move a number into A", the second is the number 15. `INT 33` is the instruction that calls TernDOS: the number of the service goes into `A`, the arguments into `B`, `C`, `D`. `HI.EXE` is only 39 trytes long. [Assembly chapter 1](../../3-programming/asm-1-first-instructions.md) goes through this program line by line.

**Exit code.** 0, or 1 if the assembler found mistakes.

## DEBUG

**What it is for.** A monitor: look at memory, read machine code, and calculate. It loads a program without starting it. It is a *trusted* program, so nothing stops it: it can look anywhere, and `E` can crash the machine. Nothing on the disk changes, so a restart repairs everything.

**Syntax.** `DEBUG [program]`

| Command | Meaning |
|---|---|
| `D [address [count]]` | dump memory |
| `U [address [lines]]` | unassemble: read machine code as assembly |
| `E address value ...` | enter trytes |
| `F address count value` | fill |
| `S address count value` | search |
| `L program` | load a program |
| `P` | list programs |
| `? expression` | calculate |
| `Q` | quit |

`BASE` and `ENTRY` stand for the first address of the program and its first instruction. `HERE` is where `D` or `U` stopped. A negative value is written with a comma in front.

**Example.**

```
C:\>DEBUG CALC
  C:\BIN\CALC.EXE: 7067 trytes at BASE = 17142, starts at ENTRY = 17142,
  code 6232, variables 989, stack 6561
DEBUG: ? shows the commands, Q ends.
-U ENTRY 4
    17142  N35           PUSH  B
    17143  N3W           PUSH  A
    17144  Z90 733       CALL  22333
    17146  N3W           PUSH  A
-D BASE 6
    17142  -8662 -8671  -486  5187 -8671 -8635                    ······
-? 3+4
  7   0t1T1   0z7
-? 0t1T0
  6   0t1T0   0z6
-Q
```

The `U` lines are: address, the instruction's trytes in base 27, and what it means. `PUSH B`, `PUSH A` save two registers on the stack; `CALL 22333` calls a function. The numbers belong to this build of `CALC`: yours will differ. For running the program step by step, the web page's **Code** view is better; `DEBUG` is for looking at something fast, for editing memory by hand, and for the machine that is not the browser.

## BASIC

**What it is for.** BASIC is a language that runs without a compiler: the text is read and carried out. This is the quickest way to try a program. [Part 3](../../3-programming/basic-1-first-steps.md) teaches it.

**Syntax.** `BASIC [/C] [file.BAS]`. A file: runs it. Without a file: a prompt, where a line *with a number* is stored in the program and any other line runs at once. `/C` only looks for mistakes. Ctrl+C stops a program.

**Example.**

```
C:\>ECHO PRINT 6*7 > Q.BAS
C:\>BASIC Q.BAS
 42
C:\>BASIC C:\SAMPLES\PRIMES.BAS
    2    3    5    7   11   13   17   19   23   29   31   37   41   43   47   53
   59   61   67   71   73   79   83   89   97  101  103  107  109  113  127  131
  137  139  149  151  157  163  167  173  179  181  191  193  197  199  211  223
  227  229
There are 303 primes up to 2000
That took  0.55 seconds.
```

(We folded the long line at 80 columns, the way the screen does.) The BASIC samples in `C:\SAMPLES` are `PRIMES`, `HANOI`, `GUESS`, `DRAW`, `SINE`, `TABLE`, `WEIGH`, `WORDS`, `CHAT`, `CHIMES`, `FINDBUG`, `GARDEN`, `PANTRY`, `ROSES`, and the small games `TILES`, `CARAVAN` and `MOLES`. In the editor, F5 on a `.BAS` file checks and runs it.

## Exercises

1. Use `CALC` to find the number whose base 27 form is `0z100`. How many trytes is it?
2. Work out `0t1T0T` by hand (the places from the right are worth 1, 3, 9, 27). Check it with `CALC`.
3. Write `T.C` with `main` that prints `hi`, compile it with `-S` and read the assembly. Which function does the output call?
4. Assemble `C:\SAMPLES\STALLS.ASM` with `-l` into a listing. How many trytes is the program?
5. In `DEBUG`, load `HELLO` and search for the text `Hello` with `S BASE 3200 "Hello"`. Where is it, and how far from `BASE`?

## Answers

1. 729, `CALC 0z100`: 27 squared. It fits one tryte (limit 9,841): the line `trytes` says `high 0, low 729`.
2. The digits `1 T 0 T` from the left are worth 27, -9, 0 and -1: 27 - 9 - 1 = 17. `CALC` says `decimal  17`, and `0z1Q` in base 27.
3. `puts`. The compiler turns `puts("hi")` into `PUSH` of the address of the text and `CALL puts`, as in the `HELLO` output above.
4. `C:\ST.EXE: 152 trytes` was printed when we assembled it. (The label names inside depend on the file; open the listing with `MORE`.)
5. We got one hit, `20043`. `HELLO.EXE` has `BASE = 17142` and `code 2901`, and 17142 + 2901 = 20043: the text is the first thing in the data, right behind the code.
