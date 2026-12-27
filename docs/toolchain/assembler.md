# The assembler

The assembler turns assembly text into an `.EXE` program. This page covers the language (lines, labels, expressions, directives, macros), the way the tool works, the messages it prints, and three programs built step by step, each assembled and run. Which instruction does what is on [instruction-set.md](instruction-set.md); the file it writes is described in [file-formats.md](file-formats.md).

Contents: [Running it](#running-it) · [Lines and labels](#lines-and-labels) · [Operands](#operands) · [Constants and expressions](#constants-and-expressions) · [Directives](#directives) · [Macros](#macros) · [What the assembler does with your program](#what-the-assembler-does-with-your-program) · [Listings](#listings) · [Messages](#messages) · [Tutorial](#tutorial)

## Running it

There are two assemblers that read the same language: the one in `tern` on the host computer (written in C#) and `ASM.EXE` inside TernDOS (written in Tern C). A program that one accepts, the other should accept; the contract is `docs/spec/03-toolchain.md`.

| | `tern asm` (host) | `ASM.EXE` (inside TernDOS) |
|---|---|---|
| Call | `tern asm in.asm [more.asm ...] [-o out.exe] [--runtime] [--lib folder]` | `ASM file.asm [more.asm ...] [-o name.exe] [-l name.lst] [-q]` |
| Output | the first source with `.exe`, or `-o`; the symbols go beside it as `.sym` | `NAME.EXE` of the first source, in the folder of that source; `NAME.SYM` beside it |
| When there are mistakes | nothing is written; the program from before stays | the same: the program from before and its symbols stay, and can be run, until both new files are complete |
| Listing | none: use `tern dis` | `-l name.lst` |
| C library | `--runtime` adds `crt0` and the C library, for a program that starts at `main` | found through the environment variable `LIB` when the source uses it |
| Limits | | up to 27 source files; 600 kilotrytes of source, 4,000 symbols, names of 31 characters and nesting depth 32 (`docs/spec/03-toolchain.md`) |

`tern asm` prints one line when it succeeds. This is the program from the first tutorial below:

```text
$ tern asm hello.asm -o share/hello.exe
share/hello.exe: 74 trytes, text 18, data 27, bss 0
```

`text`, `data` and `bss` are the sizes of the three sections in trytes (see [Directives](#directives)); the 74 is the whole file, 27 trytes of header and relocations included. To run the program, put it in a folder, give that folder to the machine as drive `H:` and type its name:

```text
$ tern run --share share --type 'H:\HELLO'
...
C:\>H:\HELLO
Hello, three-valued world!
C:\>
```

`tern run` prints the whole screen of the machine; the lines above are the part that matters (the `...` stands for the start-up text). Without `--until` it runs for `--seconds` of machine time (default 20, on the 5 MHz clock of the machine) and about 4 s of real time for a short program. The other ways to run a program are in [../os/writing-programs.md](../os/writing-programs.md); `tern help run` lists the options.

A program with several parts is assembled together: `tern asm main.asm util.asm -o out.exe`. There is no linker: every file of the build is read into one unit and labels are visible in all of them (see [What the assembler does](#what-the-assembler-does-with-your-program)). To mix C and assembly, give both to `tern cc`, which assembles the whole thing ([tern-c.md](tern-c.md#inline-assembly-and-mixing-with-assembly)).

## Lines and labels

A line is a label, an instruction, a directive, a macro call, or empty, each optionally followed by a `;` comment. A label ends with a colon and may stand alone or in front of an instruction:

```asm
_start:                         ; global label
        MOV   A, 42             ; instruction with two operands
loop:   ADD   A, 1              ; label and instruction on one line
        JMP   .skip             ; .skip is a local label
.skip:  NOP
```

- Mnemonics and register names are case-insensitive: `mov a, 5` and `MOV A, 5` are the same line.
- A name that starts with a dot is a **local label**. It belongs to the nearest global label above it, so two functions can both have `.loop`. A name without a dot is global. All global labels of all files are visible everywhere, and `.global name` is accepted and does nothing (the assembler parses it and ignores it).
- `$` stands for the address of the line it is written on: `MOV B, $` loads the address of that instruction (16 in the test program below).
- A program starts at the label `_start`. Without one the assembler warns, `There is no label _start, so the program starts at its first instruction.`

## Operands

| Operand | Written | Notes |
|---|---|---|
| register | `A B C D E X Y FP SP` | Any case |
| constant | `42`, `0t1T0`, `'A'`, `size * 2`, `end - start` | See below |
| address | `[X]`, `[X+4]`, `[FP-6]`, `[label]`, `[label+2]` | See [instruction-set.md](instruction-set.md#memory-and-addressing) |
| address with step | `[X]+` after, `-[X]` before | The step is the size of the access |
| special register | `FLAGS EPC EFL IVEC CFG CYC CAUSE SCR0 SCR1` | `MFS` and `MTS` only |
| port | `OUT 99, A`, `IN A, [B]` | A constant or a register in brackets |
| jump target | `label`, `[B]` | A label is relative; `[B]` jumps to the address in `B` |

The assembler chooses the **form** (R, I or L) of each instruction from the operands. `MOV A, B` is one tryte, `MOV A, 5` is two, `MOV A, 100000` is three. A jump to a label starts as the short form and is **made longer when the target is too far**. It is never made shorter again. You can force a form with a suffix on the mnemonic: `JMP.I target` (two trytes) or `JMP.L target` (three). If the target does not fit, the assembler tells you: `The target is 12000 trytes away, but this form reaches 9841. Leave out the suffix .I.`

The three-operand arithmetic forms need a constant as the last operand: `ADD A, B, 5` is `A = B + 5`. Three registers are an error, with advice: `ADD with three registers needs a constant as the last one. For three registers write MOV first`.

`BR3 less, greater` jumps to the first label when `S` is -1, to the second when `S` is +1, and falls through when `S` is 0. Both labels must be within 9,841 trytes; if not, the assembler says `Use JLT and JGT, which reach everything.`

## Constants and expressions

Where an instruction or directive wants a number, you can write an expression.

| Element | Meaning |
|---|---|
| numbers | `42`, `0t1T0`, `0z01M`, `0x1F`, `'A'`; see [instruction-set.md](instruction-set.md#numbers) |
| `3.14`, `1e-5`, `6.02E13` | A `float` of Tern C in one word ([its format](tern-c.md#floating-point)). It stands alone, with a `-` at most: `MOV A, -2.5`. Calculating with it is an error, `The assembler calculates with whole numbers only.` `.equ half, 0.5` works when it stands before its use |
| `+ - * / %` and unary `-` | The usual precedence; `/` and `%` truncate like C. Division by zero is an error: `The expression divides by zero.` |
| `( )` | Grouping, to depth 32 in the native assembler |
| symbols | A label or an `.equ` constant. A name equal to a register name needs an `@` in front: `@a` |
| `$` | The address of the current line |
| `lo(x)`, `hi(x)` | The low and the high tryte of the word `x`: `lo(100000) + hi(100000)` is 1585 + 5 |
| `bits(n)` | The binary digits of `n`, one in each trit: `bits(5)` is `0t101`. For -131,072 to 262,143, known at this line. See [binary logic](#binary-logic-and-large-numbers) |
| `label - label` | The distance between two labels of one file: a plain number, so it needs no relocation (`end - message` in the first tutorial) |

The assembler works out every expression it can at assembly time. A label is a **relocatable address**: the loader decides where the program goes, so you may add a constant to an address (`table + 4`, `buffer + TRITS`), subtract two addresses, but nothing else. `lo(table)` or `table * 2` is an error: `Only a constant can be added to or subtracted from an address, because the loader decides where the program goes.` An address constant in an instruction is always form L and is recorded in the relocation table of the `.EXE` ([file-formats.md](file-formats.md)).

Text in quotes is allowed only in `.tryte`, `.asciz` and `.pack`. A character constant (`'A'`) is one character; two are an error (`A character constant holds one character`).

Escapes in text and characters: `\n \r \t \b \a \e \0 \\ \" \'` and `\u{2550}` for any Unicode code point in hexadecimal. A character is one tryte, so text takes one tryte per character, not one byte.

## Directives

There are 20. Each starts with a dot and is case-insensitive.

| Directive | Meaning |
|---|---|
| `.text`, `.data`, `.bss` | Switch to a section. `.text` holds code, `.data` initialised data, `.bss` only reserved space |
| `.equ name, value` | Define a constant. The value may be an expression; a constant defined by itself is an error (`The constant 'q' is defined by itself.`). Two names are read by the assembler and written into the header of the `.EXE` file: `__stack`, the size of the stack in trytes, and `__trusted`, 1 for a program that needs instructions or memory that TernDOS keeps from ordinary programs (see `file-formats.md`) |
| `.tryte v, v, ...` | Store trytes. A value is a number from -9,841 to 9,841 or text: `.tryte "Hello\n"` stores one tryte per character. A larger number gives `20000 does not fit in a tryte (-9841 to 9841). Use .word for larger numbers.` |
| `.word v, v, ...` | Store words, low tryte first. A label gives an address word and a relocation. Text is an error: `Text goes into .tryte or .asciz` |
| `.float v, v, ...` | Store numbers of the type `float`, one word each. A whole number is converted, so `.float 7` is 7.0. The value must be known at this line |
| `.tcd v, v, ...` | Store whole numbers from -999,999 to 999,999 as ternary-coded decimal, one word each: `.tcd 123456` is `.word 0z123456`. Put `DAA` or `DAS` behind an `ADD`, see below |
| `.asciz "text"` | Text followed by a tryte 0 |
| `.pack packing, "text", v, ...` | Store a text with several characters per tryte, and its end. See below |
| `.type [repeat,] kind [, count], ...` | Say what the data behind it is, so that the debugger shows it that way: `.type 5, char, 10, word` in front of `.space 60` is five records of ten characters and a word. It stores nothing. The other data directives say it themselves, so it is useful before `.space` and for mixed records. Kinds: `tryte char trit word pointer float tcd self` and the packings of `.pack` |
| `.space n` | Reserve `n` trytes (0 to 1,594,323), zero in `.data`, not stored in the file in `.bss` |
| `.align n` | Align the next item to a multiple of `n` trytes (`n` from 1 to 1,594,323) |
| `.org addr` | Place the next item at an absolute address. Only in absolute builds (ROM, boot sector, kernel); in a program it is an error because the loader decides where the program goes. `.org` cannot go backwards |
| `.global names` | Accepted and ignored |
| `.include "file"` | Read another file here. At most 32 deep in the host assembler, and 10,000,000 characters with all macros and includes |
| `.macro`, `.endm` | Define a macro, see below |
| `.func name`, `.endfunc` | A block the assembler may leave out if nothing refers to it (see below) |
| `.line n "file"` | Pretend the next instructions come from line `n` of `file`. The C compiler writes these so that the debugger can show C lines |
| `.note "K text"` | Put a record for the debugger into the `.SYM` file, at this offset. The C compilers say with it where each local variable is ([file-formats.md](file-formats.md#records-for-variables)). It stores nothing |

`.bss` holds no values: `The .bss section holds no values, only .space.` and `Instructions cannot stand in .bss.`

### `.pack`: several characters in one tryte

You choose the packing. The more characters fit, the smaller the set, or the longer it takes to unpack.

| Packing | Characters | Per tryte |
|---|---|---|
| `lower`, `upper` | blank and 26 letters | 3 |
| `symbols` | blank, digits, `+ - . , : ; / * = ( ) % $ # & E` | 3 |
| `digits` | 0 to 9 | 4 |
| `ascii` | 1 to 127 | 2 |
| `base64`, `base64dense` | A-Z a-z 0-9 + / | 2, and 7 in three trytes |
| `bytes` | 0 to 255 | 7 in four trytes |
| `unicode`, `wide` | up to U+2671, and all | 1, and one per word |

```asm
        .data
name:   .pack upper, "TERNARY SIMULATOR"          ; 6 trytes and the end, not 18
line:   .pack repeat, ascii, "----------------"   ; equal groups are counted: 3 trytes
mixed:  .pack self, upper, "ROOM ", digits, "42"  ; the text names its packings itself
```

- Texts and character numbers can be mixed: `.pack ascii, "Hello", 13, 10`.
- `self` goes first and writes a mark with the packing in front of each part. A reader then needs to know nothing about the text. Only such a text can change its packing.
- `repeat` writes a group that stands there several times once, with a count. It has no effect in `lower`, `upper`, `symbols`, `unicode` and `wide`, which have no codes left for marks.
- Three blanks that fall into one tryte make it 0 and would end the text; then the assembler asks for `self`. Blanks at the very end of a text in letters are lost without `self`.

To read such a text, call `unpack` of `pack.h`: push the arguments as for any C function ([calling convention](#3-a-function-that-c-can-call)). The format, trit by trit, is in [09-packed-text.md](../spec/09-packed-text.md).

### Binary logic and large numbers

**Binary logic.** `AND` and `OR` take the smaller and the larger trit. When a word holds one bit per trit, 0 or 1, they are exactly the binary operations, 18 bits at a time. Only XOR and NOT need a second step:

```asm
        AND   A, bits(0x1F)             ; keep five bits
        OR    A, bits(0x20)             ; set one
        SHL   A, 1                      ; * 2; SHR by n is / 2 n times, and never rounds up here
        XOR   A, B                      ; A xor B, for two such words:
        OR    A, 0                      ;   1 with 1 gave -1, and now 0
```

`XOR` alone adds modulo 3 and is not the binary one: 1 with 1 gives -1, which the `OR` turns into 0. To change numbers into this form and back at run time, call `bits` and `bits_int` of `bits.h`.

**A part of a word.** `SHR` never disturbs the trits that stay, and `MSK` with ones keeps what is under them. So two instructions take any field out of a word:

```asm
        LD    A, [price]                ; .tcd 123456
        SHR   A, 6                      ; three trits per digit: drop 5 and 6
        MSK   A, 13                     ; 0t111: keep one digit, 4. 0t111111111 would keep a tryte
```

For a part of a packed text call `unpack_part` or `unpack_word` of `pack.h`.

**Decimal sums.** `DAA` puts the digits right after an `ADD` or `ADC` of two numbers with the same sign, `DAS` after an `ADD` with different signs or a `SUB` with the same sign. Both read the sign flag of that instruction, so they come right after it:

```asm
        LD    A, [price]                ; .tcd 1999
        ADD   A, 0z000501
        DAA   A                         ; 0z002500
        SUB   A, 0z000001
        DAS   A                         ; 0z002499; C is the seventh digit, here 0
```

`tcd_add` of `tcd.h` looks at the signs itself.

**Numbers of several words.** `ADC` and `SBB` add the carry of the instruction before, so two instructions add numbers of 36 trits, up to 7.5 * 10^16:

```asm
        ADD   A, C                      ; low words
        ADC   B, D                      ; high words and the carry
```

A small number becomes a wide one by setting the higher words to 0, also when it is negative. `wide.h` has sums, products, quotients and decimal text for 2 to 8 words.

### `.func`: code that is left out when unused

The C compiler writes each C function between `.func name` and `.endfunc`. Before it lays out the program, the assembler follows the references from the entry point and **drops every `.func` block that nothing reaches**. This is how a program that includes a large library only carries the library functions it calls. You can use it yourself:

```asm
        .func unused_helper
unused_helper:
        MOV   A, 1
        RET
        .endfunc
```

In the test program of this section the helper was written but never called, and the program's text came out 36 trytes long without it.

## Macros

A macro is text with holes. It is defined once and expanded where it is used:

```asm
        .macro fill reg, value, count   ; fill count words at [X] with value
        MOV   \reg, \count
.again: ST    [X]+, \value
        DJNZ  \reg, .again              ; .again is local to each use of the macro
        .endm

        .macro twice instr, reg
        \instr  \reg, \reg
        .endm

        fill  C, A, 3
        fill  D, A, 2                   ; a second use: no clash of .again
        twice ADD, A
```

- `\name` inserts the argument of that name. A dot ends the name, so `\op.L` and `\name.x` work.
- Labels that start with a dot inside the macro are **local to each use**; the assembler renames them for every expansion. The two uses of `fill` above both have an `.again`.
- Arguments are split at commas outside quotes and brackets, so `[X+4]` and `"a, b"` are single arguments.
- A macro is called like an instruction, with the arguments separated by commas. A wrong number gives `Macro M takes 2: a, b, but got 1.`; a missing `.endm` gives `Macro Z is not closed. Add .endm after it.`
- Errors inside an expansion say where the line came from: `(line N of macro X)`.

The two macros above, assembled (`tern asm` then `tern dis`; the line `fill C, A, 3` produced three instructions, the second use two):

```text
; feat.asm:19
      5  1PR 003      MOV C, 3
      7  N9Z          ST [X]+, A
      8  Z1R 00X      DJNZ C, 7
; feat.asm:20
     10  1P0 002      MOV D, 2
     12  N9Z          ST [X]+, A
     13  Z10 00X      DJNZ D, 12
; feat.asm:21
     15  SR0          ADD A, A
```

Columns: the offset in trytes, the trytes in base 27, the instruction. Base-27 digits are explained in [instruction-set.md](instruction-set.md#numbers).

## What the assembler does with your program

The assembler works in phases (`src/TernarySim.Toolchain/Asm`):

```mermaid
flowchart LR
    S[source text] --> L[Lexer]
    L --> P[Parser]
    P --> R[Reachability]
    R --> Y[Layout]
    Y --> V[Evaluator]
    V --> E[Emitter]
    E --> X[".EXE + .SYM"]
    M[macros, .include] -.-> P
```

| Phase | What it does |
|---|---|
| Lexer | Cuts a line into names, numbers, text and marks. It creates no objects for ordinary code. Messages for bad numbers come from here (`'0t12' is not a number`) |
| Parser | Reads lines into items (instructions, data, labels) and expressions in postfix order. Expands macros and includes. Reports errors; after 20 errors it stops (`TooManyErrorsException`), and warnings are also capped at 20 |
| Reachability | Drops `.func` blocks that nothing refers to |
| Layout | Gives every item an offset. Starts with the shortest form of every jump and **relaxes**: if a target is too far for form I, the jump becomes form L, which moves everything after it, so the pass repeats until nothing changes. A jump never shrinks again, so the process ends |
| Evaluator | Works out every expression, with the final offsets |
| Emitter | Writes the trytes, builds the relocation list and the `.SYM` data (line and symbol tables) |

Errors found in the layout phase stop the build before the emit phase, so a second kind of error can appear only after you fix the first. Messages that come from the phases carry the file and line. Where a line came from a macro the message says `(line N of macro X)`; for code written by the C compiler it says `(line N of the generated assembly F)`.

When a name is unknown, the assembler offers the nearest known one (`Did you mean ...?`), for instructions, directives and symbols.

## Listings

The host assembler has no listing option. Two other tools give the same information:

- `tern dis file.exe` prints the header and every instruction with its offset, its trytes in base 27 and the source line (taken from the `.sym` file). This is the output shown in the macro section above.
- `tern cc -S file.c` prints the assembly the C compiler writes ([tern-c.md](tern-c.md)).

`ASM.EXE` inside TernDOS does write a listing: `ASM H:\HELLON.ASM -l H:\HELLON.LST`. Each source line gets the address and up to four trytes of what it produced (the trytes are read back from the finished program, so the listing shows what runs; a `+` after the fourth tryte means more follow). This is the real listing of the first tutorial program:

```text
H:\HELLON.ASM

                                   1  ; hello.asm - the smallest useful TernDOS program
                                   2          .equ  EXIT, 1                   ; system call numbers (see docs/os/system-calls.md)
                                   3          .equ  WRITE, 15
                                   4          .equ  SCREEN, 1                 ; handle 1 is where a program writes its results
                                   5
                                   6          .text
                                   7  _start:
000000   405    15                 8          MOV   A, WRITE                  ; write(SCREEN, message, length)
000002   414     1                 9          MOV   B, SCREEN
000004  6984    18     0          10          MOV   C, message
000007  6993    27     0          11          MOV   D, end - message          ; the assembler works out the length
000010   243    33                12          INT   33                        ; call the operating system
                                  13
000012   405     1                14          MOV   A, EXIT                   ; exit(0)
000014   414     0                15          MOV   B, 0
000016   243    33                16          INT   33
                                  17
                                  18          .data
000018    72   101   108   108+   19  message: .tryte "Hello, three-valued world!\n"
                                  20  end:
```

The first tryte of the first instruction is 405 and is explained digit by digit in [instruction-set.md](instruction-set.md#instruction-formats). The `MOV C, message` line shows 6984, 18, 0: the first tryte, then the address 18 as the two trytes of a word. The address is stored relative to the start of the program; the loader adds the load address to it, which is why the file lists this word in its relocation table.

`ASM.EXE` printed `H:\HELLON.EXE: 45 trytes` for this run: it reports the size of the image (text plus data, 18 + 27), where `tern asm` reports the size of the whole file (74). The same program assembled by `ASM.EXE` with the listing option and by `tern asm` gave byte-identical `.EXE` files (compared with `cmp`), and the `.SYM` files differed only in the file name on the `F` line.

## Messages

All messages are plain sentences with the file and line in front, `file.asm(line): error: text`. These are real messages, taken from running the assembler on small broken programs.

| Mistake | Message (shortened where long) |
|---|---|
| a name from another processor | `Unknown instruction INC. Here it is ADD A, 1.` or, for a typing error, `Did you mean ...?` |
| three registers | `ADD needs a constant as the last one. For three registers write MOV first` |
| not a register | `a register (A B C D E X Y FP SP) was expected` |
| undefined name | `'x' is not defined` |
| defined twice | `'loop' is already defined at e2.asm(3)` |
| macro called with the wrong number | `Macro M takes 2: a, b, but got 1.` |
| macro never closed | `Macro Z is not closed. Add .endm after it.` |
| `.endm` alone | `.endm without a .macro before it.` |
| missing file | `Cannot find the file` |
| bad number | `'0t12' is not a number` |
| too large | `5000000000 does not fit in a word; the largest number is 193710244.` |
| text in an expression | `Text cannot be used here. Put it in .data with .asciz and use its label, or write one character as 'A'.` |
| register in an expression | `A is a register and cannot be part of a constant. For a symbol with this name write @a.` |
| indirect jump written wrongly | `To jump to the address in a register write JMP [A]` |
| bad bracket | `JMP: a closing ] was expected, but found '+'. Write JMP label or JMP [B].` |
| memory operand without brackets | `LD: an address in [ ] was expected, but found '5'. Write LD A, [X] or [X+4] or [label] or [X]+ or -[X].` |
| extra operand | `MOV: found ',' after the last operand. Write MOV A, B or MOV A, 5.` |
| `.org` in a program | `.org only works in absolute builds (ROM, boot sector, kernel). The loader decides where a program goes.` |
| value in `.bss` | `The .bss section holds no values, only .space.` |
| instruction in `.bss` | `Instructions cannot stand in .bss.` |
| tryte too large | `20000 does not fit in a tryte (-9841 to 9841). Use .word for larger numbers.` |
| `INT` out of range | `INT takes a vector from 1 to 40, not 99.` |
| address in `.tryte` | `An address takes a word. Use .word.` |
| arithmetic on addresses | `Only a constant can be added to or subtracted from an address...` |
| jump out of range | `The target is 12000 trytes away, but this form reaches 9841. Leave out the suffix .I.` |
| `.space` size | `.space takes 0 to 4782969 trytes, not -1.` |
| circular constant | `The constant 'q' is defined by itself.` |
| two characters in `'...'` | `A character constant holds one character` |
| warning: no entry | `There is no label _start, so the program starts at its first instruction.` |
| warning: shift count | `SHL only looks at the low three trits of the count, so 20 means -7.` (`SHR`, `ROL` alike) |

## Tutorial

Three programs, each assembled with `tern asm` and run on TernDOS. All three are in the chapter's test folder; the commands assume you work in a folder with a `share` subfolder, and that the system image has been built (`tern run` builds it in memory when no image is given).

### 1. Hello

The program uses two system calls through `INT 33`. The number of the call goes in `A`, the arguments in `B`, `C`, `D`, `E`. `WRITE` is 15 (`B` is the handle, `C` the address of the text, `D` the length in trytes) and `EXIT` is 1 (`B` is the exit code). Handle 1 is the screen. The full list is in [../os/system-calls.md](../os/system-calls.md).

```asm
; hello.asm - the smallest useful TernDOS program
        .equ  EXIT, 1                   ; system call numbers (see docs/os/system-calls.md)
        .equ  WRITE, 15
        .equ  SCREEN, 1                 ; handle 1 is where a program writes its results

        .text
_start:
        MOV   A, WRITE                  ; write(SCREEN, message, length)
        MOV   B, SCREEN
        MOV   C, message
        MOV   D, end - message          ; the assembler works out the length
        INT   33                        ; call the operating system

        MOV   A, EXIT                   ; exit(0)
        MOV   B, 0
        INT   33

        .data
message: .tryte "Hello, three-valued world!\n"
end:
```

Step by step:

1. `.equ` gives names to numbers. They take no space in the program.
2. `.text` starts the code section; `_start:` is where the program begins.
3. `MOV C, message` puts the address of `message` into `C`. Because the loader decides where the program goes, the assembler writes the address as an offset and records it in the relocation table (the file has one relocation).
4. `end - message` is the length of the text, 27 trytes: 26 characters and the newline. Both labels are in the same file, so the difference is an ordinary number.
5. `INT 33` makes the call. The system is in charge until it returns.
6. The text lives in `.data`, which comes after the code in the file.

```text
$ tern asm hello.asm -o share/hello.exe
share/hello.exe: 74 trytes, text 18, data 27, bss 0
$ tern run --share share --type 'H:\HELLO'
Hello, three-valued world!
```

(The second command prints the whole screen; this is the line the program wrote.) The numbers: text 18 trytes (`MOV` forms and `INT` instructions: 2 + 2 + 3 + 3 + 2, then 2 + 2 + 2 = 18), data 27 trytes (the text), 27 trytes of header and 1 relocation word pair (2 trytes). 27 + 18 + 27 + 2 = 74.

### 2. Adding numbers and printing them in balanced ternary

A system call writes text, so a number has to be turned into characters first. The natural way on this machine uses the properties of balanced ternary: `SHR A, 1` divides by three and rounds to the nearest whole number, so `A - 3 * (A >> 1)` is the lowest trit of `A`, always -1, 0 or +1. Repeat nine times and you have nine trits, which are enough for any number up to 9,841 (5,050 is the total of 1 to 100). The trit is turned into a character by looking it up in a three-character table, `T01`.

```asm
; sum.asm - add 1 to 100 and print the total in balanced ternary

        .equ  EXIT, 1
        .equ  WRITE, 15
        .equ  SCREEN, 1
        .equ  LAST, 100                 ; the last number to add
        .equ  TRITS, 9                  ; digits to print: enough for 5050 (at most 9841)

        .text
_start:
        MOV   A, 0                      ; A is the total
        MOV   B, 1                      ; B is the next number
.add:   ADD   A, B
        ADD   B, 1
        CMP   B, LAST
        JLE   .add                      ; repeat while B <= LAST

        ; Write the label.
        MOV   E, A                      ; keep the total: a system call destroys A
        MOV   A, WRITE
        MOV   B, SCREEN
        MOV   C, label
        MOV   D, label_end - label
        INT   33

        ; Turn the total into text, lowest trit first, filling the buffer from the back.
        MOV   A, E
        MOV   X, buffer + TRITS         ; X points just behind the last digit
        MOV   D, TRITS
.digit: SHR   C, A, 1                   ; C = A / 3, rounded to the nearest whole number
        SHL   B, C, 1                   ; B = C * 3
        SUB   A, B                      ; A = A - 3 * C: the lowest trit, -1, 0 or 1
        LDT   E, [A + digits + 1]       ; the character for it: T, 0 or 1
        STT   -[X], E                   ; store it in front of the digits written so far
        MOV   A, C                      ; go on with the rest
        DJNZ  D, .digit

        MOV   E, 10                     ; the newline goes into the spare tryte behind the digits
        STT   [buffer + TRITS], E
        MOV   A, WRITE
        MOV   B, SCREEN
        MOV   C, buffer
        MOV   D, TRITS + 1              ; the digits and the newline
        INT   33

        MOV   A, EXIT
        MOV   B, 0
        INT   33

        .data
label:  .tryte "1 + 2 + ... + 100 = "
label_end:
digits: .tryte "T01"                    ; the characters for -1, 0, +1

        .bss
buffer: .space TRITS
        .space 1
```

Things to see:

- `CMP B, LAST` sets the flags from `B - LAST`; `JLE` jumps when `S` is 0 or -1, that is while `B <= 100`.
- `SHR C, A, 1` is the three-operand form: `C = A >> 1`, and `A` is left alone. The same for `SHL B, C, 1`.
- `LDT E, [A + digits + 1]` loads one tryte (`LDT`) from the table at `A + 1` trytes after `digits`. `A` is -1, 0 or 1, so the offset is 0, 1 or 2: the characters `T`, `0`, `1`. The address is a register plus a label plus a constant, which is allowed because only one part is an address.
- `STT -[X], E` first subtracts 1 from `X` (the size of a tryte), then stores. The digits are produced lowest first, so the buffer is filled from the back.
- `DJNZ D, .digit` subtracts 1 from `D` and jumps back unless it is now zero, the loop of choice on this processor ([optimising-by-hand.md](optimising-by-hand.md)).
- The buffer is in `.bss`: it takes no space in the file. The one spare tryte after it receives the newline.

```text
$ tern asm sum.asm -o share/sum.exe
share/sum.exe: 124 trytes, text 64, data 23, bss 10
$ tern run --share share --type 'H:\SUM'
1 + 2 + ... + 100 = 1T10T1001
```

Check by hand: `1T10T1001` is 6561 - 2187 + 729 + 0 - 81 + 27 + 0 + 0 + 1 = 5050.

### 3. A function that C can call

The calling convention of Tern C is simple, so assembly functions and C functions mix freely ([../os/c-library.md](../os/c-library.md) has the details for library code):

- The caller pushes the arguments **last one first**, so the first argument is nearest to the top of the stack.
- The result is returned in `A`.
- `A`, `B`, `C`, `D` and `E` may be changed by the callee. `X`, `Y`, `FP` and `SP` must come back as they were.
- At the first instruction of the function, `[SP+0]` is the return address and `[SP+2]` the first argument, `[SP+4]` the second, and so on, two trytes each.

The function `int dot(int *a, int *b, int n)` computes the sum of `a[i] * b[i]`. It uses `X` and `Y` as pointers, so it has to save them:

```asm
; dot.asm - int dot(int *a, int *b, int n): the sum of a[i] * b[i]
;
; Tern C passes the arguments on the stack, the last one first, and takes the result from A. A to E may be
; changed; X, Y, FP and SP must come back as they were. After the two PUSH instructions the stack looks like this:
;
;     [SP+0]  saved Y       [SP+2]  saved X       [SP+4]  return address
;     [SP+6]  a             [SP+8]  b             [SP+10] n

        .text
        .global dot
dot:
        PUSH  X
        PUSH  Y
        LD    X, [SP+6]                 ; X walks through a
        LD    Y, [SP+8]                 ; Y walks through b
        LD    D, [SP+10]                ; D counts the rounds
        MOV   A, 0                      ; A collects the sum
        TST   D
        JLE   .done                     ; n <= 0: nothing to add
.loop:  LD    B, [X]+                   ; B = a[i], then X moves on by one word
        LD    C, [Y]+
        MUL   B, C
        ADD   A, B
        DJNZ  D, .loop
.done:  POP   Y
        POP   X
        RET
```

and the C program that calls it:

```c
#include <stdio.h>

int dot(int *a, int *b, int n);

int main(void)
{
    int a[4] = { 1, 2, 3, 4 };
    int b[4] = { 10, 20, 30, 40 };

    printf("dot = %d\n", dot(a, b, 4));
    printf("dot of nothing = %d\n", dot(a, b, 0));
    return 0;
}
```

Build both with `tern cc`, which compiles the C, assembles `dot.asm` with it, and adds the C library:

```text
$ tern cc main.c dot.asm -o share/dot.exe
share/dot.exe: 2400 trytes, text 2057, data 208, bss 88
$ tern run --share share --type 'H:\DOT'
dot = 300
dot of nothing = 0
```

1 · 10 + 2 · 20 + 3 · 30 + 4 · 40 = 300. The second call shows the guard: `TST D` sets the flags from `n`, and `JLE .done` skips the loop when it is 0 or negative, which leaves `A` = 0. Without the guard, `DJNZ` would count down from 0 through -1, -2, ... to the end of the number range.

Three details worth knowing:

- Writing `.global dot` is optional: the build was also run with the line removed and gave the same program.
- `PUSH X` is the same as `ST -[SP], X`; it subtracts 2 from `SP` first. That is why after two pushes the arguments are 4 trytes further away than at entry.
- `LD B, [X]+` does two things in one instruction: it loads the word at the address in `X` and then adds 2 to `X`.

## Where to go next

- [instruction-set.md](instruction-set.md): every instruction.
- [tern-c.md](tern-c.md): the C-like language and how it calls assembly.
- [optimising-by-hand.md](optimising-by-hand.md): what the loops above cost, and how to make them cheaper.
- [../os/writing-programs.md](../os/writing-programs.md): more about running and debugging programs under TernDOS.
