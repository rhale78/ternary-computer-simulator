# 03. Assembler, executable format and Tern C

Two toolchains share this contract: the host one in C# (`src/TernarySim.Toolchain`, builds the ROM, kernel and shipped programs) and the native one in Tern C (`os/bin/asm`, `os/bin/cc`, runs inside TernDOS). A program accepted by one should be accepted by the other; native limits are listed at the end.

## Assembler

```asm
; comment
print:                          ; global label
        MOV   A, 42             ; form I
        MOV   X, buffer         ; address constant: form L with a relocation
        ADD   X, FP, -6         ; three operands with a constant
        ADD   A, B
        CMP   A, 10
        JLT   .small            ; local label, belongs to the last global label
        BR3   less, greater     ; zero falls through
.small: LD    A, [FP+4]
        LDT   A, [X]+
        STT   -[Y], A
        LD    A, [counter]      ; absolute: becomes LDA
        PUSH  A
        CALL  print
        CALL  [B]               ; through a register: CALL form R
        INT   33
        OUT   99, A
        MFS   A, EPC
        MTS   IVEC, A
        RET
```

- Mnemonics, registers, directives and macro names ignore case. Symbols keep it.
- A register name in an operand always means the register, so `x` is X. Write `@x` for the symbol `x`. The compiler puts `@` before every reference to a C name that is also a register name (in any case); label definitions, `.func` and `.equ` take the bare name. `@` before any other symbol is allowed and changes nothing.
- A comment starts with `;`. One label and one instruction per line; the label may stand alone.
- The assembler picks the shortest form: I when a known constant fits 9 trits, L otherwise and for every address. Relative branches start as I and grow to L when the offset does not fit. Suffix `.I` or `.L` forces a form. `[X]` is form R; a written offset, even `[X+0]`, uses form I or L.
- BR3 reaches 9,841 trytes each way. Beyond that use JLT and JGT.
- Expressions: `+ - * / %`, parentheses, unary `-`, `lo(x)`, `hi(x)`, `$` (address of this line), character constants and every literal form from 01-isa.md.
- Reaching a symbol plus or minus a constant is allowed. The distance between two labels, `end - start`, is a constant. In absolute builds addresses are plain numbers, so `lo(label)` works too. Anything else on an address is an error.

| Directive | Meaning |
|---|---|
| `.text` `.data` `.bss` | choose the section; they are laid out in that order |
| `.org a` | absolute builds only (ROM, boot sector, kernel) |
| `.equ name, expr` | constant. Repeating it with the same value is allowed, so a file of constants can be included twice; the same goes for macros |
| `.tryte e, "text", ...` | trytes; strings give one per character |
| `.word e, ...` | words, low tryte first; addresses get relocations |
| `.float e, ...` | words in the format of `float`; whole numbers are converted. A literal with a point or an exponent, `2.5` or `1e-3`, is such a word everywhere, but takes part in no calculation except unary `-` |
| `.tcd e, ...` | words in ternary-coded decimal, up to six digits (09-packed-text.md) |
| `.asciz "text"` | string plus a 0 tryte |
| `.pack [self,] [repeat,] packing, "text", e, ...` | packed text with its end (09-packed-text.md). With `self` the text names its packings, and further packings with their texts may follow |
| `.type [repeat,] kind [, count] [, kind [, count]] ...` | says what the data behind it is, for the memory view. It stores nothing and changes nothing. Kinds: below |
| `.space n` | n zero trytes |
| `.align n` | pad to a multiple of n from the section start |
| `.global name` | documentation only |
| `.include "file"` | insert a file |
| `.macro NAME a, b` / `.endm` | textual macro, arguments used as `\a`, but not inside quotes. Local labels defined in the body are new for each use |
| `.func name` / `.endfunc` | a block that is dropped when nothing kept refers to a label in it. It may switch sections; `.endfunc` returns to the section before it. `.func` does not define a label: write `name:` inside |
| `.line n "file.c"` | the next instructions come from this C source line |
| `.note "K text"` | a record for the debugger at this place: the letter K is one of `P E V W Y G`, see below. It stores nothing |

String escapes: `\n \r \t \b \a \e \0 \\ \" \'` and `\u{2550}` for a code point. Source files are UTF-8.

Errors read `file(line): error: message`. The assembler reports up to 20 and then stops.

## Executable file (.EXE)

Words unless noted. The header is 27 trytes, then the image, then the relocation table.

| Offset | Field |
|---|---|
| 0 | tryte `T` (84), tryte `X` (88) |
| 2 | format version, 1 |
| 4 | entry point, offset in the image |
| 6 | image size (text + data) |
| 8 | bss size |
| 10 | stack size, default 6561. A program chooses another one with `.equ __stack, n` (in C: `asm(".equ __stack, 19683");` in `main`) |
| 12 | number of relocations |
| 14 | text size |
| 16 | 1 for a trusted program, else 0. A program asks for it with `.equ __trusted, 1` (in C: `asm(".equ __trusted, 1");` in `main`) |
| 18 | 1 for a program with windows of its own, else 0. It comes with `gui_start()`, which contains `.equ __windows, 1`, or from using `gui_start` out of a shared library ([11-guest-windows.md](11-guest-windows.md)) |
| 20 | 1 for a program built with checks (`CC /B`, `tern cc -B`), else 0. It comes from `.equ __checked, 1`, which both compilers write. Nothing depends on it; `WHICH` shows it |
| 22 | reserved to offset 26, zero |

The image is linked at 0. Each relocation is the image offset of a word; the loader adds the load address to it. Code reaches code with relative jumps, so only data addresses need relocations.

**Memory of a running program:** image, bss, then the stack growing down from the top of the block. Heap memory comes from the kernel (`alloc`).

**Entry:** A = argc, B = argv (array of string pointers, NULL terminated, argv[0] is the program name). SP is at the top of the stack. `crt0` calls `main(argc, argv)` and exits with its result.

## Symbol file (.SYM), beside the .EXE

Text, one record per line, decimal numbers, offsets relative to the image:

```
F 1 hello.c
L 27 1 12          offset 27 starts line 12 of file 1; file 0 means no source from here on
S 27 main          symbol; functions and globals
T 60 3 char 10 word 1 float 1 pointer 1     data from offset 60: 3 times 10 characters, a word, a float and an address
```

The C compilers add `P E V W Y G`: functions, their parameters and local variables with type, lines and place at every offset, structs with their members, and types of globals that `T` cannot say. Fields and places: [file-formats.md](../toolchain/file-formats.md#records-for-variables). They come from `.note`, which the compilers write only when they assemble the result themselves, not with `-S`. **A place is a promise:** where a compiler is not sure, it writes `-`. A reader takes any other letter for damage; a note whose text makes no sense is left out.

The kinds of data are `tryte char trit word pointer float tcd self`, then the packings of 09-packed-text.md: `base64dense base64 lower upper ascii unicode bytes digits symbols wide`. Word, pointer, float and tcd take two trytes each, the others one.

Where the `T` records come from:

- `.type` in front of the data. Both C compilers write it for every variable with its declared type: an array of structs has the repeat, a union is shown as trytes, and behind 19 groups the rest of a struct is trytes.
- Without `.type` the directive that stores the data: `.word` `.float` `.tcd` `.asciz` `.pack`, and `.tryte` with a text. Numbers in `.tryte` and room from `.space` give no record.
- Data of one kind in a row makes one record. The debugger splits it at names.

## Calling convention

- Arguments go on the stack, last one first, one word each. The caller removes them.
- The result is in A.
- A, B, C, D, E may be changed by a call. X, Y, FP and SP are preserved.
- Standard frame: `PUSH FP`, `MOV FP, SP`, `SUB SP, SP, n`. Then [FP] is the old FP, [FP+2] the return address, [FP+4] the first argument, [FP-2] and below the locals.
- C symbols have the same name in assembly.
- System calls: number in A, arguments in B, C, D, E, then `INT 33`; the result is in A and every other register is preserved.
- One calculation on the math chip: the two floats in A and B, the order for COMMAND ([02](02-machine.md), k=16) in C, then `INT 34`; the result is in A, STATUS in C, and every other register is preserved. C is 0 when the socket is empty or C was no order; then A means nothing.
- One calculation with 32 bits on the binary coprocessor: `INT 35`, see [04](04-os.md#the-binary-coprocessor-int-35).

## Tern C

C as in K&R second edition, with declarations anywhere in a block, `for (int i...)`, `//` comments, and these ternary parts.

**Types**

| Type | Size | Range |
|---|---|---|
| `char` | 1 tryte | ±9841, holds a Unicode code point |
| `trit` | 1 tryte | -1, 0, 1; storing keeps the lowest trit |
| `int` | 1 word (2 trytes) | ±193,710,244 |
| pointer | 1 word | |
| `struct`, `union`, `enum`, arrays, `typedef`, function pointers | | no padding is ever added |

`long`, `short` and `signed` mean `int`. `unsigned` is an error that explains there is no unsigned in balanced ternary. `const`, `volatile`, `register`, `static` and `extern` are accepted. `float` and `double` are one word: 4 trits of exponent and 14 trits of mantissa, value `m × 3^e` with `m` between a half and one and a half, no infinity and no NaN; the library does the arithmetic (added 2026-12-24).

**Operators that differ from binary C**

| Operator | Meaning |
|---|---|
| `a & b`, `a \| b` | tritwise minimum, maximum |
| `a ^ b` | tritwise sum modulo 3 |
| `~a` | invert every trit, which equals `-a` |
| `a @ b` | tritwise product, the way to mask: `x @ 0t111` keeps the low three trits. Same precedence as `&` |
| `a << n`, `a >> n` | multiply, divide by 3^n; `>>` rounds to nearest |
| `a <=> b` | -1, 0 or 1. Binds tighter than `<` |
| `t ?? n : z : p` | picks n, z or p by the sign of t |

`/` and `%` truncate toward zero as in C99. Comparisons give 1 or 0. Constant shift counts above 13 are split by the compiler.

**Three-way statement**, compiled to one BR3:

```c
branch (a <=> b) {
    neg:  puts("less");
    zero: puts("equal");
    pos:  puts("greater");
}
```

Parts may be missing. There is no fall-through.

**Literals:** all forms from 01-isa.md (`+` and `-` are digits only in a literal that starts with one, `0t+-0`, so that `0t11-1` stays a subtraction), `'x'`, `"text"` (one tryte per character, 0 terminated, adjacent strings join).

**Builtins:** `__in(port)`, `__out(port, value)`, `__syscall(n, b, c, d, e)`, `__trit(x, i)`, `__nti(x)`, `__pti(x)`, `__cons(a, b)`, `__dot(a, b)`, `__mulh(a, b)`, `__swap(address of a word, value)` (the instruction SWP; the result is the old word), `va_list`, `va_start`, `va_arg`, `va_end`, and `asm("one or more lines");` as a statement.

**Preprocessor:** `#include` (quotes and angle brackets), `#define` with and without arguments, `#undef`, `#if`, `#ifdef`, `#ifndef`, `#elif`, `#else`, `#endif`, `#error`, `__FILE__`, `__LINE__`, `__TERNDOS__`.

**Not supported:** struct arguments and results by value (struct assignment works), bit-fields, designated initialisers.

### Checks

With `CC /B` (host: `tern cc -B`) an index is checked wherever the compiler knows the number of elements: `a[i]` where `a` is an array and not a pointer or a parameter, in every dimension and inside of structs. An array of one element at the end of a struct has no known size (it is the usual way to write "as many as there is room for"). `*(a + i)` is not an index. `sizeof` evaluates nothing and checks nothing. `&a[n]`, one behind the end, is allowed; `a[n]` is not.

- A constant index that is wrong is an error of the compiler, with or without a way to get there.
- Any other one costs `TST i; JLT out; CMP i, n; JGE out`. The part that reports stands at the end of the function, so the good way has no jump. It calls `__bad_index(index, size, line, file)`, which runs the `atexit` functions, writes `file(line): index i is outside of the array: it has n elements, 0 to n-1` to handle 2 and ends the program with exit code 1.
- `#pragma bounds off` and `#pragma bounds on` hold from that line on, to the end of the file they stand in. `#pragma bounds off function` holds for the next function. `UNCHECKED(a[i])` holds for one expression. Without `/B` all three do nothing. With it, the compiler says in how many places the checks are off.
- Both compilers check the same places. The tests compare them for programs made at random.

A program built this way uses the functions of `heap.c` instead of those of `malloc.c` (`04-os.md`). On the host, the parts of the library that go into such a program are compiled with checks as well. On the machine they come from `LIBC.ASM`, which has none.

## From C to a program

The compiler writes assembly. `crt0.asm`, the program and the library sources it needs are assembled in one go, and `.func` blocks nobody refers to are dropped, so there is no separate linker.

Headers and library sources live in `os/lib` (on the disk: `C:\LIB`). The native compiler uses the ready-made `LIBC.ASM` that the host build puts there. Beside it stands `LIBC.IDX`, one line `name offset length` per label in ordinal order, so that ASM.EXE reads only the `.func` blocks a program needs; without it ASM reads the whole library.

## Native limits

The native tools may refuse what they cannot hold, with a clear message: 600 KT of source after preprocessing, 4,000 symbols, 31-character names, nesting depth 32, 29,524 lines in one C file.
