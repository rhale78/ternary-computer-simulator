# Week 10: The real compilers

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

Mini has five steps and one file. The compiler of Tern C has eleven phases and ten times the lines or more. This lesson puts them side by side, adds Tercet (a language that is compiled into C), and ends with how a compiler is tested.

> **Notes.** Reading: [How the compiler works](../../../toolchain/compiler-inside.md), "Overview" and "How it is tested"; [Tercet](../../../toolchain/tercet.md), "How it works inside". Lab: [Lab 10](../labs/10-the-real-compilers.md). Quiz 4 is this week. The project is due.

## Try it first

How big is Mini? How big is the compiler of Tern C? Count lines.

```text
mini.c (scanner, parser, checks, two code generators):  1009 lines
os/bin/cc (the compiler of Tern C that runs on TernDOS): 9344 lines
src/TernarySim.Toolchain/C (the compiler of Tern C on the host): 14632 lines
```

What does that tell you, and what does it not?

> **Notes.** Lines are a poor measure. Say so. They tell the size of the idea, not its worth. The compiler of Tern C is written in C# on the host; the copy inside TernDOS (`CC.EXE`) is written in Tern C and compiles itself.

## Mini beside Tern C

| Step | Mini | Tern C |
|---|---|---|
| scan | one function, 5 keywords | lexer; preprocessor (`#include`, `#define`) |
| parse | recursive descent, 5 statements | full grammar of C plus `branch`, `<=>`, `??` |
| checks | declared, array or number | types, conversions, scopes, `unsigned` refused, warnings |
| the tree | six arrays | a typed syntax tree |
| code | straight from the tree | **linear form** with virtual registers, then optimiser, then register allocation |
| output | text | text, with `.line` marks for the debugger |

The big difference is in the middle: Tern C turns the tree into a **linear form** of simple instructions on unlimited virtual registers. The optimiser works on that, not on the tree. Then the register allocator maps virtual registers to the real ones.

```mermaid
flowchart TD
    C[C source] --> L1[lexer]
    L1 --> L2[preprocessor]
    L2 --> L3[parser and expression builder: typed tree]
    L3 --> L5[lowering: linear form on virtual registers]
    L5 --> L6[optimiser]
    L6 --> L7[legalizer: what the machine can do]
    L7 --> L8[register allocator]
    L8 --> L9[code emitter and peephole]
    L9 --> A[assembly text]
```

> **Compare with binary.** This is the shape of nearly every compiler, binary or not. What is ternary is inside the boxes: the legalizer knows that `* 3` is a shift and that a compare gives three answers; the number parser knows `0t...`; the type table has no `unsigned`.

## What the optimiser has that Mini has not

| Mini `-O` | Tern C |
|---|---|
| constant folding | constant folding and identities (`x * 1`, `x + 0`) |
| number in the instruction | the same |
| `* 3`, `* 9` as `SHL` | the same, plus other constants |
| | variables kept in registers |
| | common sub-expressions, copy propagation |
| | dead code and known branches removed |
| | loops: constant code moved out, index changed to a pointer, counting down |
| | small repairs of the finished code (peephole) |

The page "How the compiler works" shows each of them with a before and after made by the compiler itself.

## A different way: Tercet is compiled to C

Tercet is a language with text, lists, maps, classes and three-valued truth. Its compiler does **not** make assembly. It makes C, and Tern C does the rest.

```text
let name = "Ada"
say "Hello, {name}!", 6 * 7
```

```text
int t_start();
int t_open();
int t_put();
int t_putc();
int t_put_int();
int t_say();
static int g_name;

static char s1[] = "\u{3}\0" "Ada";
static char s2[] = "\u{7}\0" "Hello, ";
static char s3[] = "\u{1}\0" "!";
static int *t_roots[] = { &g_name, 0 };
static char *t_files[] = { "demo.tct", 0 };

int main(int argc, char **argv)
{
    int t1;
    asm("        .equ __stack, 19683");
    t_start((int *)&argv + 1, t_roots, t_files);
    g_name = (int)s1;
    t1 = t_open(2), t_put((int)s2), t_put(g_name), t_put((int)s3), t_putc(' '), t_put_int((6 * 7)), t_say(t1);
    return 0;
}
```

and the program, run:

```text
H:\>demo
Hello, Ada! 42
H:\>
```

> **Notes.** `TCT /S` keeps the C program (`demo.C`). The point to make is that **one compiler can stand on another**: Tercet need not know the processor, because Tern C knows it. The price is a second compile and the speed of the intermediate language.

## How a compiler is tested

A compiler has an enormous number of correct programs and an even larger number of incorrect ones. Three kinds of tests are used:

1. **a program, its expected output**: the program is compiled, run, and the output compared. This course's `sum.mini` gives 15 0 -1 4 -9 16 -25 45.
2. **a program, its expected code**: for the optimiser, the assembly is compared with a stored copy.
3. **a wrong program, its expected message**: `bad1.mini` must give "this name has not been declared" with line 3.

A test of kind 1 for the optimiser must be run **both ways**: with and without `-O`. The answers must be the same.

```text
H:\>fc r1.txt r2.txt
The files are the same
H:\>
```

> **Notes.** `FC` compares two files. A real test suite does this for hundreds of programs after every change. Remind students that a compiler that is fast and wrong is worse than a slow one.

## What Mini leaves out

| Left out | Why it matters |
|---|---|
| functions | calls, the stack frame, the calling convention (assembly course, week 4) |
| text and floating point | strings, the library |
| more than one error at a time | a real compiler reports all it finds |
| a symbol file for the debugger | the `.line` marks of the real compiler |
| separate files and a linker | `tern cc a.c b.c` |
| real register allocation | week 6 |

## What you can do now

- say what Tern C has that Mini has not, in the middle of the pipeline
- say how Tercet stands on Tern C
- name three kinds of compiler test and write one of each for Mini
- say what the course left out

Next: the exam and the project.
