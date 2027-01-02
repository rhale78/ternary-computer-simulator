# File formats

This page describes every file the toolchain writes or reads: the program (`.EXE`), its symbols (`.SYM`), the listing (`.LST`), the assembly text that the C compiler hands to the assembler, the ROM and the disk image that `tern build` makes, and how trytes are stored in a file on the host computer. The contract is `docs/spec/03-toolchain.md`; the code is in `src/TernarySim.Toolchain/Formats` and `src/TernarySim.Storage`.

Contents: [Trytes in a host file](#trytes-in-a-host-file) · [The .EXE file](#the-exe-file) · [A real .EXE, decoded by hand](#a-real-exe-decoded-by-hand) · [The .SYM file](#the-sym-file) · [The disassembly](#the-disassembly) · [The listing](#the-listing) · [Assembly text from the C compiler](#assembly-text-from-the-c-compiler) · [Files of the system build](#files-of-the-system-build)

## Trytes in a host file

A tryte is -9,841 to 9,841, which fits in a 16-bit signed number. A file of trytes on the host (a program, the ROM) stores **two bytes per tryte, low byte first, as a signed 16-bit number** (`TryteFile`). The tryte 405 is the bytes `95 01`; the tryte -1 is `ff ff`. A file therefore always has an even length.

A **word** (18 trits) is two trytes, **low tryte first**: `word = lo + 19683 · hi`, where `lo` and `hi` are both in -9,841 to 9,841 and `lo` is the low 9 trits. So 1 is the trytes `1, 0`; -1 is `-1, 0`; 6,561 is `6561, 0`; and the largest word, 193,710,244, is `9841, 9841`. In the dumps below, "word 45" means the two trytes `45, 0`.

Some files hold text (`.SYM`, `.LST`, assembly). They are UTF-8 with LF line ends. Files **inside** the TernDOS disk are stored by the disk's own format ([../os/file-system.md](../os/file-system.md)); `tern disk get` and `put` convert between the two: text files as UTF-8, `.EXE` as two bytes per tryte, and `.BIN`, `.DAT`, `.BMP`, `.PNG`, `.WAV`, `.ZIP`, `.GZ`, `.TAR`, `.JPG`, `.GIF`, `.PDF` (or `--binary`) as one byte per tryte.

## The .EXE file

An `.EXE` is a **27-tryte header**, then the **image**, then the **relocation table**:

| Trytes | Name | Meaning |
|---|---|---|
| 0 | magic | 84, the letter `T` |
| 1 | magic | 88, the letter `X` |
| 2-3 | version | a word, 1 |
| 4-5 | entry | a word: the offset in the image of the first instruction to run (`_start`) |
| 6-7 | image size | a word: trytes of text and data that follow the header |
| 8-9 | bss size | a word: trytes of zeroed memory the loader adds **after** the image; these are not in the file |
| 10-11 | stack size | a word, default 6,561 (3⁸) |
| 12-13 | relocation count | a word: how many words follow the image |
| 14-15 | text size | a word: the first `text size` trytes of the image are code, the rest is data (a debugger needs this) |
| 16-17 | trusted | a word: 1 for a trusted program, else 0 |
| 18-19 | windows | a word: 1 for a program with windows of its own, else 0 |
| 20-21 | checks | a word: 1 for a program built with `CC /B` or `tern cc -B`, else 0 ([tern-c.md](tern-c.md#index-checks)) |
| 22 | libraries | how many shared libraries the program uses, 0 to 9 |
| 23-24 | variables | a word: trytes of variables that these libraries need together |
| 25-26 | reserved | two zero trytes |
| 27 ... | image | text, then data |
| after the image | relocations | one **word** each: an offset in the image |
| after the relocations | libraries | a record for each shared library; most programs of your own have none. See [14-shared-libraries.md](../spec/14-shared-libraries.md#the-program), which also describes the `.LIB` file |

The file is `27 + image size + 2 · relocations` trytes long, without shared libraries. An `.EXE` read from a disk may be followed by padding up to a whole sector; anything after the relocation table is ignored. The reader checks the magic, the version, that no size is negative, that the file is as long as the header promises, that the text size is inside the image, that the entry point is inside the image, and that every relocation points inside it. Each failure is a message of its own, for example `Damaged program: the header promises N trytes but the file has M.` or `Not a program: the file does not start with the TX header.`

**Relocation.** The assembler does not know where TernDOS will load the program. Every word in the image that holds an **address** (the immediate of `MOV C, message`, a `.word label`) is written as an offset from the start of the image, and its position is listed in the relocation table. The loader copies the image to the load address and **adds the load address to each listed word**. Everything else (relative jumps, constants, distances between labels) is the same wherever the program stands. `.org` builds (ROM, boot sector, kernel) are absolute: they have no relocations and their symbol offsets are still counted from the first tryte of the image.

**Memory after loading:** the kernel allocates one block for the image, the bss, the stack and the arguments, in this order from the low end; the stack grows down towards the end of the bss, and the arguments sit at the top of the block ([../os/kernel.md](../os/kernel.md) describes the loader). The program starts at the entry offset with `A` = `argc` and `B` = `argv`.

**Trusted programs.** The word at offset 16 says whether the program may use the instructions and the memory that TernDOS keeps from ordinary programs (see [../os/writing-programs.md](../os/writing-programs.md), "Trusted programs"). A program asks for it with `.equ __trusted, 1`; in C, `asm(".equ __trusted, 1");` in `main`. The assembler accepts 0 and 1 (`__trusted takes 0 to 1, not 5.`) and writes the value into the header. Without the line the word is 0.

## A real .EXE, decoded by hand

The program is `hello.asm` from [assembler.md](assembler.md#1-hello), assembled with `tern asm hello.asm -o share/hello.exe`: 74 trytes, 148 bytes. This is the whole file, 16 bytes to a line:

```text
54 00 58 00 01 00 00 00 00 00 00 00 2d 00 00 00
00 00 00 00 a1 19 00 00 01 00 00 00 12 00 00 00
00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
00 00 00 00 00 00 95 01 0f 00 9e 01 01 00 48 1b
12 00 00 00 51 1b 1b 00 00 00 f3 00 21 00 95 01
01 00 9e 01 00 00 f3 00 21 00 48 00 65 00 6c 00
6c 00 6f 00 2c 00 20 00 74 00 68 00 72 00 65 00
65 00 2d 00 76 00 61 00 6c 00 75 00 65 00 64 00
20 00 77 00 6f 00 72 00 6c 00 64 00 21 00 0a 00
05 00 00 00
```

**Header** (bytes 0 to 53, 27 trytes of two bytes):

| Bytes | Tryte(s) | Value | Meaning |
|---|---|---|---|
| `54 00` `58 00` | 84, 88 | `T` `X` | magic |
| `01 00` `00 00` | 1, 0 | 1 | version 1 |
| `00 00` `00 00` | 0, 0 | 0 | entry: offset 0, the first instruction (`_start`) |
| `2d 00` `00 00` | 45, 0 | 45 | image size: 0x2d = 45 = text 18 + data 27 |
| `00 00` `00 00` | 0, 0 | 0 | bss: none |
| `a1 19` `00 00` | 6561, 0 | 6561 | stack: 0x19a1 = 6561 |
| `01 00` `00 00` | 1, 0 | 1 | one relocation |
| `12 00` `00 00` | 18, 0 | 18 | text size: 0x12 = 18 |
| `00 00` `00 00` | 0, 0 | 0 | trusted: no, an ordinary program (bytes 32 to 35) |
| `00 00` `00 00` | 0, 0 | 0 | no windows (bytes 36 to 39) |
| `00 00` `00 00` | 0, 0 | 0 | built without checks (bytes 40 to 43) |
| 10 bytes of `00` | | | no shared libraries, and two reserved trytes (bytes 44 to 53) |

**Image** (bytes 54 to 143, 45 trytes). The first instruction, `MOV A, 15`:

- `95 01` is the tryte 0x0195 = 405. In trits that is form I, op 5 (`MOV`), rd 0 (`A`), rs 0 ([instruction-set.md](instruction-set.md#instruction-formats) decodes this tryte digit by digit).
- `0f 00` is 15, the constant (`WRITE`, the system call number).
- `9e 01` is 0x019e = 414: `MOV B, ...` (rd 1 = `B`); `01 00` is 1.
- `48 1b` is 0x1b48 = 6984 = 1·6561 + 5·81 + 2·9 + 0: form L (+1), op 5 (`MOV`), rd 2 (`C`), rs 0, so `MOV C, ...` with a three-tryte instruction. The next two trytes are its 18-trit constant, low tryte first: `12 00` = 18 and `00 00` = 0. That word, 18, is the **offset of `message` in the image**. This is the word listed in the relocation table.
- `51 1b` is 6993, the same with rd 3 (`D`); `1b 00` `00 00` is the word 27, the length of the text, `end - message`, which is a plain number and needs no relocation.
- `f3 00` is 243 = `INT`, form I; `21 00` is 33, the vector.
- Then `95 01` `01 00` is `MOV A, 1`, `9e 01` `00 00` is `MOV B, 0`, and `f3 00` `21 00` is `INT 33` again. That is the end of the text: the first call takes 2 + 2 + 3 + 3 + 2 = 12 trytes, the second 2 + 2 + 2 = 6, 18 in all, as the header says.
- The remaining 27 trytes (bytes 90 to 143) are the data: `48 00` = 72 = `H`, `65 00` = 101 = `e`, `6c 00` = 108 = `l`, and so on to `21 00` = 33 = `!` and `0a 00` = 10 = the newline. One tryte per character.

**Relocation table** (bytes 144 to 147): `05 00` `00 00` is the word 5: **offset 5 of the image holds an address**. Offset 4 is the first tryte of `MOV C, message` (the 6984), so the constant starts at offset 5: the word at offsets 5 and 6, the value 18. If the loader puts the image at address 40,000, it changes that word to 40,018.

## The .SYM file

`tern asm` and `tern cc` write `NAME.sym` next to the program; `ASM.EXE` and `CC.EXE` write `NAME.SYM`. It is **text**, one record per line: four kinds that every program has, and six more that the C compilers add for [local variables](#records-for-variables). The offsets count from the first tryte of the image, also in absolute builds. This is the `.sym` of the same program:

```text
F 1 hello.asm
L 0 1 8
L 2 1 9
L 4 1 10
L 7 1 11
L 10 1 12
L 12 1 14
L 14 1 15
L 16 1 16
L 18 0 0
S 0 _start
S 18 message
S 45 end
T 18 1 char 27
```

| Record | Fields | Meaning |
|---|---|---|
| `F n path` | file number, path as given on the command line | A source file. Numbers start at 1 |
| `L offset n line` | image offset, file number, line | The code at this offset and up to the next `L` record comes from this line. File number 0 means **no source line**: here `L 18 0 0` says that from offset 18 on there is data, not code |
| `S offset name` | image offset, name | A symbol (global label); the last one, `end`, is at 45, one past the image |
| `T offset repeat kind count ...` | image offset, how often the pattern repeats, then pairs of a kind and a count | What stands in the data, for *By type* in the memory view. The rules are in [03-toolchain.md](../spec/03-toolchain.md#symbol-file-sym-beside-the-exe) |

The line record for `MOV C, message` is `L 4 1 10`: offset 4, file 1, line 10 of `hello.asm`. Records are written sorted by offset, in the order of the lines, then of the symbols, then of the types. The records for variables come last. A reader accepts blank lines and rejects anything else with `Damaged symbol file: line N is "..."`. A file without the newer records, from an older compiler, still loads; the debugger then shows no local variables. The debugger and `tern dis` use the file to show source lines and names. Several names at one offset are all kept; the first one counts for a lookup by offset.

### Records for variables

A local variable has no fixed address. At `-O0` it lies at a distance from the frame pointer; with the optimiser it moves between registers and the stack, or disappears. So the compiler writes down where each variable is, and from which instruction on. This is a program and what `tern cc` adds for it (the other records are left out):

```c
struct pair { int left; char right; };

int sum(int *v, int n) {
    int i;
    int total = 0;
    struct pair last;
    for (i = 0; i < n; i++) {
        total += v[i];
    }
    last.left = total;
    return last.left;
}

int main(void) {
    int v[3];
    v[0] = 1; v[1] = 2; v[2] = 4;
    return sum(v, 3);
}
```

```text
P 4                          the function at offset 4 (S 4 sum gives its name)
V 4 v *i p                   variable 0: v, pointer to int, a parameter
V 4 n i p                    variable 1: n, int, a parameter
V 4 i i l 4 12               variable 2: i, int, a local variable of lines 4 to 12
V 4 total i l 5 12           variable 3
V 4 last #1 l 6 12           variable 4: last, of type #1
W 4 4 -                      from offset 4 on, last is nowhere: the optimiser does without it
W 10 2 =0 3 A                from 10 on, i is known to be 0, and total is in A
W 12 2 -                     from 12 on nobody has i: the loop counts with other registers
W 14 3 -                     between load and sum the old total is gone
W 16 3 A
E 17                         the function ends
P 17
V 17 v [3]i l 15 18
W 21 0 -8                    the array lies 8 trytes below the return address
W 44 0 -                     its frame is given back
E 46
Y 46 #1 s 3 pair left 0 i right 2 c
```

(The text on the right is not in the file.)

| Record | Fields | Meaning |
|---|---|---|
| `P offset [name]` | | A function begins. The name is there only when it differs from the label |
| `V offset name type p` | | A parameter, in order. `-` for one without a name |
| `V offset name type l first last` | lines of its block | A local variable |
| `V offset name type s first last label` | lines, label | A `static` one: it stands at the label |
| `W offset n place [n place ...]` | number of the variable in its function, place | From this offset on the variable is there, until the next `W` for it |
| `E offset` | | The function ends |
| `Y offset #id s size name [member offset type ...]` | `u` instead of `s` for a union | A struct with its members. In a program of several C files the later ones have ids such as `#2.1` |
| `G offset type` | | The type of the global variable at this offset, where `T` cannot say it: structs, pointers, tables of tables |

| Place | The variable is |
|---|---|
| `A` ... `E`, `X`, `Y` | in this register |
| a number | in memory, so many trytes from the place where the return address of the function stands. Argument 0 is at 2, argument 1 at 4; local variables have negative numbers |
| `=5`, `&label+4` | nowhere, but the compiler knows its value: a number, or an address |
| `?` | without a value: nothing was assigned yet |
| `-` | not in memory or a register. The debugger says so and shows no number |

Before its first `W` a parameter is in its argument slot, and a local variable has no value.

Types are one word: `i` int, `c` char, `t` trit, `f` float, `v` void, `x` function, `*T` pointer to T, `[N]T` array, `#1` the struct with this id. An `enum` is an `int`.

What it costs, measured on 2026-12-25: the symbols on drive C grow from 1,046,678 to 1,537,515 characters. `CC.EXE` is 5 % larger; it takes 1.7 % longer for `FIND` and 4.8 % longer for `ASM`. Programs are not changed by a single tryte.

## The disassembly

`tern dis file.exe` prints the header and the instructions, with the lines and symbols from the `.sym` beside the program. It is also the nearest thing the host toolchain has to a listing:

```text
; hello.exe: entry 0, text 18, data 27, bss 0, stack 6561, relocations 1
_start:
; hello.asm:8
      0  1N0 01N      MOV A, 15
; hello.asm:9
      2  1N9 001      MOV B, 1
; hello.asm:10
      4  APR 01R 000  MOV C, message
; hello.asm:11
      7  AP0 010 000  MOV D, 27
; hello.asm:12
     10  090 016      INT 33
; hello.asm:14
     12  1N0 001      MOV A, 1
; hello.asm:15
     14  1N9 000      MOV B, 0
; hello.asm:16
     16  090 016      INT 33
```

Each instruction line has the offset in trytes, the trytes in base 27 (three trits per digit, `M` to `Z` for -13 to -1, `0` to `9`, `A` to `D`; see [instruction-set.md](instruction-set.md#numbers)) and the instruction. `APR` is 10·729 - 11·27 - 9 = 6,984, the tryte seen in the hex dump. The disassembler shows `MOV C, message` with the symbol where the constant is a relocated address, and `MOV D, 27` where it is not.

## The listing

`ASM.EXE` writes a listing with `-l name.lst`: UTF-8 text with the source file name, a blank line, then for each source line the address (six digits, decimal), up to four trytes in decimal, a `+` if there are more than four, and the line number and text. The trytes are read back from the finished program. The full example is in [assembler.md](assembler.md#listings). The host assembler has no listing.

## Assembly text from the C compiler

`tern cc -S` shows the text the compiler gives to the assembler. It uses these elements, all described in [assembler.md](assembler.md#directives):

```asm
        .func scale_sum                 ; start of a block the assembler may drop if unused
        .text
        .line 1 "ex1.c"                 ; the next instructions come from line 1 of ex1.c
scale_sum:
        LD    C, [SP+2]
        ...
.L1:                                    ; compiler labels are .L followed by a number
        ...
        .endfunc
```

At `-O0` it also writes comments that name the frame (`; v is at [FP+4]`) and quotes the C source line before each group of instructions. Global variables and string constants follow as `.data` and `.bss`; a global is a label with the name of the variable (which is how `asm("ST [answer], A")` reaches it). A header comment gives the source (`; compiled from ex1.c`).

## Files of the system build

`tern build [os folder] [-o folder]` (the default output folder is `artifacts/system`) writes four files and a folder from the `os` folder:

| File | Format |
|---|---|
| `rom.trytes` | The ROM image: raw trytes, two bytes each (10,780 trytes, 21,560 bytes in this build). It is an absolute build: `.org` is used and there are no relocations |
| `disk.tfs` | The system disk image, in TFS, the file system of TernDOS ([../os/file-system.md](../os/file-system.md)). `tern disk` lists and changes it |
| `rom.sym` | A `.SYM` file for the ROM (BIOS). Its first lines are `F 1 bios/bios.asm`, `L 0 1 41`, `L 9841 1 45` |
| `kernel.sym` | A `.SYM` file for the kernel, with many `F` records (`kernel/trap.asm`, `kernel/console.c`, ...) |
| `symbols/NAME-<hash>.sym` | A `.SYM` file for each program in `C:\BIN` and for COMMAND. The hash is the first 16 bytes of the SHA-256 of the program file, two bytes for each tryte, the low one first |

The two `.sym` files have the same record kinds as above; their offsets count from the first tryte of the ROM and of the kernel image.

## Where to go next

- [assembler.md](assembler.md): the program that writes these files.
- [instruction-set.md](instruction-set.md): how to read the instruction trytes.
- [../os/kernel.md](../os/kernel.md): how the loader uses the header.
