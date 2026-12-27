# Unit 14: One instruction at a time

**Level:** School (11 to 14).
**Time:** about 60 minutes, then 20 minutes for the worksheet.
**You need:** units 9 and 13, the machine.
**You will have:** a teenager who has written a tiny program in **assembly**, the language closest to the machine, read the numbers it became, and watched the processor take it one instruction at a time.

```mermaid
flowchart LR
    A[HI.ASM: text you write] --> B[ASM: the assembler]
    B --> C[HI.EXE: a list of numbers]
    C --> D[The processor reads one number at a time]
    D --> E[Three places on the screen]
```

*Figure 1: From the words of a program to numbers in memory.*

## The aim

Every program, however fancy, becomes a list of **instructions**: small numbers in memory. The processor takes one after another. This unit shows that, with the smallest real program.

## What to say and do

**1.** Type the program. `EDIT HI.ASM`, and then:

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

Read it aloud once. `MOV A, WRITE` puts the number 15 into the register `A`. `INT 33` asks the system (TernDOS) to do what `A` says. Here that is writing text to the screen. The second part asks the system to stop.
**2.** Translate it, and ask for a **listing**, then run it. The listing shows the program as the processor reads it: the left columns are numbers. Type these three lines. The first translates and writes the listing into `HI.LST`, the second shows it, the third runs the program:

```text
ASM HI.ASM -l HI.LST
TYPE HI.LST
HI
```

What you then see:

```text

                                   1  ; HI.ASM - a program that says hello
                                   2          .equ  EXIT, 1
                                   3          .equ  WRITE, 15
                                   4          .equ  SCREEN, 1
                                   5
                                   6          .text
                                   7  _start:
000000   405    15                 8          MOV   A, WRITE
000002   414     1                 9          MOV   B, SCREEN
000004  6984    18     0          10          MOV   C, text
000007  6993    14     0          11          MOV   D, end - text
000010   243    33                12          INT   33
                                  13
000012   405     1                14          MOV   A, EXIT
000014   414     0                15          MOV   B, 0
000016   243    33                16          INT   33
                                  17
                                  18          .data
000018    84   104   114   101+   19  text:   .tryte "Three places!\n"
                                  20  end:

H:\>HI
Three places!
H:\>
```

3. Read the listing with your teenager.
   - `MOV A, WRITE` is two numbers, `405` and `15`. `405` says "move into A", `15` is the value.
   - `MOV C, text` is three numbers: it carries an address, so it needs a whole word.
   - `INT 33` is `243` and `33`.
   - The instructions are of different lengths. The first column is the address of each instruction, counted in trytes (a tryte is 9 trits): the first two instructions take two trytes, `MOV C, text` takes three.
   - **Everything is a number**: the program, and the text `Three places!`.
4. Watch the processor work. Do the lesson **One instruction at a time** (section Lessons, track *How the computer works*). It stops the machine, and you press **Step** (key F9) to go one instruction at a time and watch the registers change. Its steps are "Stop", "Three steps", "What an instruction is made of" and "Less, equal, greater". The chapter [Run, step, stop](../../../book/2-using/03-run-step-stop.md) lists all the controls.
5. Ask: "If you step through `HI`, in which instruction does the text appear on the screen?" In the `INT 33` of the first part.
6. The last step of that lesson is a *three-way* decision. On this machine a compare leaves one of three answers (less, equal, greater) in a flag, and one instruction, `BR3`, jumps three ways. [Stage 3](../understand/10-assembly-loops-and-memory.md) uses it.

> **Compare with binary.** A binary processor has the same plan: fetch an instruction, do it, go on. What differs is the size of the numbers it handles. A word here is 18 trits and holds 387,420,489 values; a binary word of 18 bits holds 262,144. A program on paper looks alike on both machines, and nobody can tell from its output which one ran it.

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| `Cannot open ...` | The file is on another drive | Check `DIR` and which drive you are on (`H:` or `C:`) |
| An error with a line number | A typing mistake in the assembly | The message says how to fix it; for a wrong instruction it suggests the right name |
| The program ends at once with no output | The `INT 33` for writing is missing | Compare with the listing |
| A teenager who thinks assembly is "hard" | It looks strange | It is small: five instructions are enough for this program |

## How to see that it was understood

Ask: "Which number in the listing means *stop*?" The second `INT 33` stops the program because `A` holds 1 (`EXIT`) when it runs. A good answer names the register and the number 1.

**Next:** [worksheet 14](14-one-instruction-at-a-time-worksheet.md), then [unit 15](15-files-and-batches.md).
