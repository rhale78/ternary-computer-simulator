# Unit 9: Assembly 1: the first programs

**Level:** School (14 to 18).
**Time:** about 70 minutes, then 25 minutes for the worksheet.
**You need:** Stage 2 unit 14, the machine.
**You will have:** a student who has written, assembled and run a program in assembly, and has read what the assembler says when the program is wrong.

```mermaid
flowchart LR
    A[HI.ASM text] -->|ASM| B[HI.EXE]
    B -->|run| C[the system: INT 33]
    C --> D[Three places!]
```

*Figure 1: Assembler turns text into numbers; the program asks the system to write.*

## The aim

Assembly is the machine's own language, one line per instruction. The student writes one, and learns the three parts of a program: instructions, data, and calls to the system.

## What to say and do

**1.** Type this with `EDIT HI.ASM`:

```text
; HI.ASM - a program that says hello
        .equ  EXIT, 1
        .equ  WRITE, 15
        .equ  SCREEN, 1

        .text
_start:
        MOV   A, WRITE
        MOV   B, SCREEN
        MOV   C, text
        MOV   D, end - text
        INT   33

        MOV   A, EXIT
        MOV   B, 0
        INT   33

        .data
text:   .tryte "Three places!\n"
end:
```

- `.equ` gives a name to a number. `.text` is the place for instructions, `.data` for data.
- `_start:` is a **label**, a name for an address. The program starts there.
- `INT 33` calls the system. `A` says which service (`WRITE` is 15, `EXIT` is 1). For `WRITE`, `B` is the screen, `C` the address of the text, `D` its length.
- `end - text` is the length: the difference of two addresses.
**2.** Assemble and run it:

```text
H:\>ASM HI.ASM
HI.EXE: 32 trytes
H:\>HI
Three places!
```

The program takes 32 trytes in all.
**3.** **Break it on purpose.** Type these two lines with `EDIT BAD.ASM`. Both are wrong:

```text
        MOV   A
        BOGUS B
```

Then assemble it. The assembler's messages say what is wrong and what to write instead:

```text
H:\>ASM BAD.ASM
BAD.ASM(1): error: MOV: a comma was expected, but found the end of the line. Wri
te MOV A, B or MOV A, 5.
BAD.ASM(2): error: Unknown instruction BOGUS. If it is a label, put a colon afte
r it.
```

The first has a comma missing; the second is a name that is no instruction.
4. Change the text and the assembler changes the length by itself (`end - text`). That is why the program does not count characters. The instructions are described in [Assembly 1](../../../book/3-programming/asm-1-first-instructions.md).
5. Ask: "What is the difference between `MOV A, WRITE` and `MOV A, text`?" The first puts the number 15 in `A`; the second puts the **address** of the text.

> **Compare with binary.** The idea is the same in every assembly. Instruction names differ between processors (`MOV` on one, `LD` on another), and so do the numbers of the system calls. What is particular here is the word of 18 trits and the byte of 9 trits (a **tryte**), so addresses and counts are in trytes.

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| `Unknown instruction` | A typing mistake, or a label without a colon | The message says so |
| The program runs and shows nothing | `D` (length) is 0 or `B` is wrong | Print the registers by stepping |
| Nothing is found | The program is on `H:` and you are in `C:` | Type `H:` first |

## How to see that it was understood

Ask the student to change the program to write a different line, twice (two `WRITE` calls), and to say what has to change in the second call.

**Next:** [worksheet 9](09-assembly-first-programs-worksheet.md), then [unit 10](10-assembly-loops-and-memory.md).
