# 10. The assembler and the file formats

**Level:** Advanced.
**You need:** [Assembly 1 and 2](../3-programming/asm-1-first-instructions.md), [chapter 4](04-memory-and-protection.md#4-the-loader) (the loader), [chapter 9](09-compiler.md) (where assembly text comes from).

The compiler writes assembly text. The assembler turns that text into **trytes** and a **file** that the loader of the kernel can read. This chapter follows the smallest useful program, `HI.ASM`, through the assembler, then reads the file it makes **byte by byte**, and then reads the second file that the assembler writes, the symbol file. Everything on the page is the real output of `tern asm` and `tern dis` on this tree.

## 1. The simple story

A parcel is packed in a box, and the box has a label with the contents: what is inside, how big, and which parts must be fixed once you know the address of the house. The **assembler** packs the box. The label is the **header** of the `.EXE` file. The part that says "fix this when you know the address" is the **relocation table**. The **loader** in the kernel opens the box at the house and does the fixing.

## 2. The program

`os/samples/HI.ASM` (copy: [code/HI.ASM](code/HI.ASM)):

```asm
        .equ  EXIT, 1
        .equ  WRITE, 15
        .equ  SCREEN, 1                 ; handle 1 is where a program writes its results

        .text
_start:
        MOV   A, WRITE                  ; write(SCREEN, text, length)
        MOV   B, SCREEN
        MOV   C, text
        MOV   D, end - text             ; the assembler works out the length
        INT   33

        MOV   A, EXIT                   ; exit(0)
        MOV   B, 0
        INT   33

        .data
text:   .tryte "Hello from assembly!\n"
end:
```

It calls system call 15 (`write`) with the handle 1 (the screen), the address of the text and its length, then system call 1 (`exit`) with the code 0. It is exactly what `dos_write` does, with the library cut away ([chapter 3](03-traps-and-system-calls.md#4-a-system-call-step-by-step)).

```text
$ tern asm HI.ASM
HI.exe: 68 trytes, text 18, data 21, bss 0
```

## 3. What the assembler does

The assembler (`src/TernarySim.Toolchain/Asm`) works in phases:

| Phase | What it does |
|---|---|
| Lexer | cuts a line into names, numbers, text and marks. It creates no objects for ordinary code |
| Parser | reads lines into items (instructions, data, labels) and expressions in postfix order. Expands macros and includes. After 20 errors it stops |
| Reachability | **drops `.func` blocks that nothing refers to**. This is how a program carries only the library functions it calls ([chapter 9](09-compiler.md#9-from-source-to-program)) |
| Layout | gives every item an offset. Starts with the shortest form of every jump and **relaxes**: if a target is too far for the short form, the jump is made longer, which moves everything after it, so the pass repeats until nothing changes. A jump never shrinks again, so the process ends |
| Evaluator | works out every expression, with the final offsets |
| Emitter | writes the trytes, builds the relocation list and the symbol data |

**Relaxation** is the interesting part. A tryte can hold an instruction with a short constant (`MOV A, 5` is two trytes: the instruction and the constant). A longer constant needs three (`MOV A, 100000`). The assembler cannot know which form a jump needs until it knows how far the target is, and how far the target is depends on the size of the jumps in between. It starts optimistic (every jump short), measures, makes the ones that do not fit long, measures again. Because a jump only ever grows, the number of changes is bounded and the loop ends. It is the same idea as the iterative solution of any system where each answer depends on the others.

The instruction forms are **R** (one tryte: two registers), **I** (two trytes: a register and a constant of one tryte), **L** (three trytes: a register and a constant of a word). The assembler chooses the form from the operands, and you can force one with a suffix: `JMP.I` or `JMP.L`. The kernel's vector table does that: every slot is `JMP.L trap_entry` ([chapter 3](03-traps-and-system-calls.md#2-the-door-81-slots)), so that every slot is exactly three trytes, whatever the distance.

The disassembly `tern dis HI.exe` shows the three forms in this one program:

```text
; HI.exe: entry 0, text 18, data 21, bss 0, stack 6561, relocations 1
_start:
      0  1N0 01N      MOV A, 15
      2  1N9 001      MOV B, 1
      4  APR 01R 000  MOV C, text
      7  AP0 01U 000  MOV D, 21
     10  090 016      INT 33
     12  1N0 001      MOV A, 1
     14  1N9 000      MOV B, 0
     16  090 016      INT 33
```

Column one is the offset in the image. Column two is the trytes in **base 27**: three trits to a digit, with the digits `M N P Q R S T U V W X Y Z` for -13 to -1, `0` to `9`, and `A B C D` for 10 to 13. A tryte of nine trits is three base-27 digits. Look at the offsets: `MOV A, 15` takes two trytes (offsets 0 and 1), and `MOV C, text` takes three (4, 5, 6), because the constant is an address, a whole word. Note too that the assembler worked out `end - text` and the disassembler shows it as 21.

## 4. The .EXE file, byte by byte

An `.EXE` is a **27-tryte header**, then the **image**, then the **relocation table**. A tryte in a host file is a signed 16-bit number, **low byte first** (a tryte goes from -9,841 to 9,841, which fits). Here is the whole of `HI.exe`, 136 bytes, as `od -An -tx1` prints it:

```text
 54 00 58 00 01 00 00 00 00 00 00 00 27 00 00 00
 00 00 00 00 a1 19 00 00 01 00 00 00 12 00 00 00
 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
 00 00 00 00 00 00 95 01 0f 00 9e 01 01 00 48 1b
 12 00 00 00 51 1b 15 00 00 00 f3 00 21 00 95 01
 01 00 9e 01 00 00 f3 00 21 00 48 00 65 00 6c 00
 6c 00 6f 00 20 00 66 00 72 00 6f 00 6d 00 20 00
 61 00 73 00 73 00 65 00 6d 00 62 00 6c 00 79 00
 21 00 0a 00 05 00 00 00
```

**The header** (the first 54 bytes: 27 trytes of 2 bytes):

| Bytes | Tryte(s) | Value | Meaning |
|---|---|---|---|
| `54 00` `58 00` | 84, 88 | `T` `X` | the magic |
| `01 00` `00 00` | 1, 0 | 1 | version (a word: low tryte, high tryte) |
| `00 00` `00 00` | 0, 0 | 0 | entry: offset 0 in the image, `_start` |
| `27 00` `00 00` | 39, 0 | 39 | image size: 0x27 = 39 = text 18 + data 21 |
| `00 00` `00 00` | 0, 0 | 0 | bss: none (the loader adds this memory, it is not in the file) |
| `a1 19` `00 00` | 6561, 0 | 6561 | stack: 0x19a1 = 6561, the default |
| `01 00` `00 00` | 1, 0 | 1 | one relocation |
| `12 00` `00 00` | 18, 0 | 18 | text size: the first 18 trytes of the image are code, the rest is data |
| `00 00` `00 00` | 0, 0 | 0 | trusted: no, an ordinary program |
| 18 bytes of `00` | | | the nine reserved trytes |

**The image** (bytes 54 to 131, 39 trytes). The first instruction, `MOV A, 15`:

- `95 01` is the tryte 0x0195 = 405: form I, op 5 (`MOV`), register `A`. Every `MOV A, constant` of two trytes starts with 405. `0f 00` is the constant, 15.
- `9e 01` is 414: `MOV B, ...`, and `01 00` is 1.
- `48 1b` is 0x1b48 = 6984: form L, `MOV C, ...`, three trytes. Its constant is the word `12 00 00 00` = **18**, the offset of `text` in the image. This is the word that has to be fixed when the address is known.
- `51 1b` is 6993, the same with `D`, and `15 00 00 00` = **21**, the length of the text. This is a plain number, and needs no fixing.
- `f3 00` is 243 = `INT`; `21 00` is 33, the vector.
- The remaining 21 trytes are the data: `48 00` = 72 = `H`, `65 00` = `e`, and so on to `21 00` = `!` and `0a 00` = 10, the newline. **One tryte per character.**

**The relocation table** (the last 4 bytes): `05 00 00 00` is the word 5. **The word at offset 5 of the image holds an address.** Offset 4 is `48 1b`, the first tryte of `MOV C, text`; its constant begins at offset 5. If the loader puts the image at address 40,000, it adds 40,000 to that word, and it becomes 40,018. Nothing else in the file changes, because every other number in the image is a constant or a distance.

The file is `27 + image size + 2 × relocations` = 27 + 39 + 2 = 68 trytes, 136 bytes. `tern asm` printed `68 trytes`. The arithmetic agrees.

This is the whole **format**. A loader has little to do: check the magic, read the image, add the base to the listed words, set the stack. The one in `os/kernel/exec.c` does that and also checks every size ([chapter 4](04-memory-and-protection.md#4-the-loader)).

## 5. The symbol file

`tern asm` and `tern cc` also write `NAME.sym` next to the program (`ASM.EXE` and `CC.EXE` inside TernDOS write `NAME.SYM`). It is **text**, one record per line. The `HI.sym` of this build:

```text
F 1 artifacts/p5/HI.ASM
L 0 1 14
L 2 1 15
L 4 1 16
L 7 1 17
L 10 1 18
L 12 1 20
L 14 1 21
L 16 1 22
L 18 0 0
S 0 _start
S 18 text
S 39 end
T 18 1 char 21
```

| Record | Fields | Meaning |
|---|---|---|
| `F n path` | file number, path as given on the command line | a source file |
| `L offset n line` | image offset, file number, line | the code at this offset, up to the next `L`, comes from this line. File 0 means no source line: `L 18 0 0` says that from 18 on there is data |
| `S offset name` | image offset, name | a symbol; the last one, `end`, is at 39, one past the image |
| `T offset repeat kind count` | image offset, how often the pattern repeats, a kind and a count | what stands in the data, for the memory view: 21 characters at offset 18 |

The record `L 4 1 16` says "offset 4 comes from line 16 of file 1", and line 16 of the copy is `MOV C, text`. The disassembly above has the same information: the line `; artifacts/p5/HI.ASM:16` is printed from this table. The **debugger** of the web page and the **error message** `OUTSIDE was stopped: memory that is not its own at offset 198` ([chapter 3](03-traps-and-system-calls.md#5-faults-when-the-visitor-misbehaves)) use it too. The kernel prints an offset; you look it up in the `.SYM` of the program and find the source line. The C compilers add six more kinds of record, for local variables, from the `.note` lines of [chapter 9](09-compiler.md#where-is-each-variable) (the doc: [file-formats.md](../../toolchain/file-formats.md#records-for-variables)). A file without them still loads, and the debugger then shows no local variables.

## 6. Other files

| File | What it is |
|---|---|
| `rom.trytes` | the ROM image, two bytes a tryte (24,732 bytes, 12,366 trytes in this build); `tern build` makes it |
| `disk.tfs` | the disk image: sector after sector, a tryte as two bytes ([chapter 7](07-file-system.md)) |
| `kernel.sym` | the symbols of the kernel, for the debugger |
| `*.LST` | a listing, made by `ASM.EXE` with `-l`: address, up to four trytes, and the source line |

`tern disk get` and `put` convert between the host and the disk: text files as UTF-8, `.EXE` as two bytes per tryte, and `.BIN`, `.DAT`, `.BMP`, `.PNG`, `.WAV`, `.ZIP`, `.GZ`, `.TAR`, `.JPG`, `.GIF`, `.PDF` (or `--binary`) as **one byte per tryte**. This is the reason that a `.EXE` on drive H is twice as big on the host as the program it holds ([chapter 7](07-file-system.md#7-drive-h-and-the-host-bridge)).

## Exercises

1. A program has two address constants in its image (`MOV C, a` and `MOV D, b`). How many words does the relocation table have, and how many bytes does that make?
2. The header of an `.EXE` says image 3,153 and 82 relocations. How many trytes is the file, and how many bytes?
3. `HI.exe` is loaded at address 700,000. What is the value of the word at image offset 5 after the loader has finished?
4. Why is the stack size in the header, and not decided by the kernel alone?
5. An error says `at offset 230`. How do you find the line of source?

**Answers**

1. Two words (one per address), 4 trytes, 8 bytes. (A relocation is a word, two trytes; a tryte in a host file is two bytes.)
2. 27 + 3,153 + 2 × 82 = 3,344 trytes, 6,688 bytes. (The same sizes as `HELLO.EXE` in chapter 4.)
3. 700,018. The word is 18 in the file (the offset of `text`), and the loader adds the base.
4. Because only the program knows how deep its calls go. The assembler writes the program's request (`.equ __stack`, default 6,561), and the loader allocates exactly that much; the kernel's check ([chapter 3](03-traps-and-system-calls.md)) then uses it.
5. Open the `.SYM` file next to the `.EXE`. Find the `L` record with the greatest offset not above 230; its file number and line give the source line. (`tern dis` does the same for you and prints the lines.)

Next: [11. The simulator: three engines](11-the-simulator.md).
