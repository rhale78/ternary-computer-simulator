# Assembly 1: the first instructions

**Level:** School (age 14 and up) for sections 1 to 3; College for the rest.
**You need:** [BASIC 1](basic-1-first-steps.md) and the idea of a variable. Balanced ternary numbers ([Part 1](../README.md)) help, but each trit is explained when it first shows up.

**Assembly** is what the processor really runs, written with names instead of numbers. One line is one instruction. There are no loops and no `if`: you build them from jumps. That is slow to write, and it shows exactly what the machine does. Everything in this chapter was run with the real tools: `tern asm`, `tern run --bare` and the `ASM` program inside TernDOS.

## 1. The smallest program

```asm
; Adds two numbers
; Step through it and watch A. HLT with interrupts held off ends the program.
_start:
        LD   A, [first]
        LD   B, [second]
        ADD  A, B
        ST   [sum], A
        HLT

first:  .word 12
second: .word 30
sum:    .word 0
```

This is `os/bare/ADD.ASM`. Read it like a recipe:

| Line | Meaning |
|---|---|
| `_start:` | A **label**: a name for this place. The program begins here. |
| `LD A, [first]` | **Load**: put the number that is stored at `first` into register `A`. The brackets mean "what is at that address". |
| `ADD A, B` | `A = A + B`. |
| `ST [sum], A` | **Store**: put `A` into memory at `sum`. |
| `HLT` | Halt. Stop. |
| `.word 12` | Not an instruction. It reserves two trytes (one word) and puts 12 in them. |

A **register** is a box inside the processor itself. There are nine: `A B C D E X Y FP SP`. Memory holds millions of numbers but is slow to reach; registers are few and fast. The processor works almost only on registers, which is why a program first loads, then adds, then stores.

Run it without any operating system, and with `--trace`, which prints each instruction and what it changed:

```text
$ tern run --bare os/bare/ADD.ASM --trace
    1000  _start        LD A, [first]            A 0 to 12
    1003  _start+3      LD B, [second]           B 0 to 30
    1006  _start+6      ADD A, B                 A 12 to 42, S 0 to +
    1007  _start+7      ST [sum], A              [1015] = 42
    1010  _start+10     HLT
The program has ended after 5 instructions and 25 cycles.

A                42  000 000 000 000 0+- --0  00002N
B                30  000 000 000 000 00+ 0+0  000013
C                 0  000 000 000 000 000 000  000000
D                 0  000 000 000 000 000 000  000000
E                 0  000 000 000 000 000 000  000000
X                 0  000 000 000 000 000 000  000000
Y                 0  000 000 000 000 000 000  000000
FP                0  000 000 000 000 000 000  000000
SP            1,000  000 000 000 00+ +0+ 00+  0001A1
PC            1,011  000 000 000 00+ +0+ ++0  0001AC
S +  C 0
```

How to read the picture:

- The first column of the trace is the **address** in memory (the program was placed at 1000). The second is the label with an offset. The instructions are of different lengths: `LD A, [first]` takes 3 trytes (it carries an address), so the next one starts at 1003. `ADD A, B` takes only 1 tryte.
- `A 12 to 42, S 0 to +`: the add changed `A` and the **sign flag** `S` from 0 to `+`. `S` remembers the sign of the last result: this one is positive.
- In the table, every register is shown three ways: in decimal (`42`), as six groups of three trits (`000 000 000 000 0+- --0`: `+` is plus one, `-` is minus one, 18 trits in all), and as six digits of base 27 (`00002N`). The six trits at the right, `0 + - - - 0`, are worth 0 + 81 - 27 - 9 - 3 + 0 = 42. Exercise 2 asks you to do this yourself.
- The program ran **5 instructions in 25 cycles**. The clock of the machine runs at 5,000,000 cycles per second, so this takes 5 microseconds.
- `PC` is the **program counter**: the address of the next instruction. It is 1,011: just after the `HLT`. `SP` is the **stack pointer**; this program does not use the stack.

## 2. The registers and the flags

| Register | Normal use |
|---|---|
| `A` | The **accumulator**: where results come out. A function gives its answer in `A`; a system call number goes in `A` |
| `B`, `C`, `D`, `E` | General purpose. Arguments of a system call go in `B` to `E` |
| `X`, `Y` | General purpose; by habit they hold **addresses** (pointers) |
| `FP` | Frame pointer, used by compiled C functions |
| `SP` | Stack pointer. The stack grows towards lower addresses |

There are two flags that matter now: **S**, the sign of the exact result, and **C**, the carry. A *compare* instruction, `CMP A, B`, does `A - B` and keeps only the flags, so afterwards `S` says whether `A` was less (-), equal (0) or greater (+). That is the three-way answer again, as in Tern C's `<=>`.

A number is a **word**: 18 trits, from -193,710,244 to 193,710,244. Memory is made of **trytes**, 9 trits each, so a word takes two trytes. The reference is [the instruction set page](../../toolchain/instruction-set.md).

## 3. A program for TernDOS

Under TernDOS a program cannot write on the screen itself. It asks the system, with the instruction `INT 33`: the number of the service goes into `A`, the arguments into `B`, `C`, `D`, `E`.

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

That is `C:\SAMPLES\HI.ASM`. On the TernDOS prompt:

```text
H:\>ASM HI.ASM -l HI.LST
H:\>HI
Hello from assembly!
```

The `-l` asked for a **listing**: the program with the numbers the assembler made. This is the real one, with the comments cut off the right-hand side:

```text
000000   405    15                14          MOV   A, WRITE
000002   414     1                15          MOV   B, SCREEN
000004  6984    18     0          16          MOV   C, text
000007  6993    21     0          17          MOV   D, end - text
000010   243    33                18          INT   33

000012   405     1                20          MOV   A, EXIT
000014   414     0                21          MOV   B, 0
000016   243    33                22          INT   33

000018    72   101   108   108+   25  text:   .tryte "Hello from assembly!\n"
```

The left columns are **the program as the processor reads it**: the offset, then the trytes. `MOV A, WRITE` is two trytes, 405 and 15. `405` is the instruction and `15` is the number to move. `INT 33` is `243` and `33`. `MOV C, text` is three trytes (6984, 18, 0), because it carries an address, which needs a whole word: 18 is the place of the text inside the program, and the loader adds the real address when it starts the program.

To read `405`: an instruction's first tryte holds four fields: the form (how long the instruction is), the operation, and two register fields. 405 is `0·6561 + 5·81 + 0·9 + 0`: form 0 (two trytes), operation 5 (`MOV`), register 0 (`A`). The whole of this decoding is in [the instruction set page](../../toolchain/instruction-set.md#instruction-formats). Nobody does this by hand for long, but it is good to have done it once: the machine is no magic.

The finished program, `HI.EXE`, is 68 trytes: 18 of instructions, 21 of text, and the rest is the header of an `.EXE` file. A system call is the only way for an ordinary program to talk to the screen, the disk or the keyboard. The list is in [the system calls page](../../os/system-calls.md); later chapters use more of it.

## 4. Choosing among three: BR3

Most processors have jumps for "equal", "not equal", "less" and so on, and so does the T18: `JEQ`, `JNE`, `JLT`, `JGT`, `JLE`, `JGE`. After a `CMP` you pick one. The T18 also has an instruction that goes with the number system: **`BR3 less, greater`**. It looks at `S` and jumps to the first label if `S` is -, to the second if `S` is +, and **falls through** to the next instruction if `S` is 0. One instruction, three ways.

The next program counts how many numbers in a table are negative, zero or positive:

```asm
; SIGNS.ASM - count how many numbers in a table are negative, zero, positive
; A counts the negative, C the zero and D the positive ones. B counts the table down. X walks through it.
_start:
        MOV   X, table
        MOV   B, (table_end - table) / 2
        MOV   A, 0
        MOV   C, 0
        MOV   D, 0
next:
        LD    E, [X]+
        TST   E                         ; S becomes -1, 0 or +1
        BR3   negative, positive        ; one instruction, three ways: 0 falls through
        ADD   C, 1                      ; zero
        JMP   again
negative:
        ADD   A, 1
        JMP   again
positive:
        ADD   D, 1
again:
        DJNZ  B, next
        HLT

table:  .word 5, -3, 0, 12, -7, 0, 0, 9, -1, -20
table_end:
```

```text
$ tern run --bare SIGNS.ASM
The program has ended after 63 instructions and 156 cycles.

A                 4  000 000 000 000 000 0++  000004
B                 0  000 000 000 000 000 000  000000
C                 3  000 000 000 000 000 0+0  000003
D                 3  000 000 000 000 000 0+0  000003
E               -20  000 000 000 000 00- +-+  0000Z7
```

Four negative numbers (-3, -7, -1, -20) in `A`, three zeros in `C`, three positive ones (5, 12, 9) in `D`. Things to look at:

- `LD E, [X]+` loads from the address in `X`, **then** moves `X` on by one word. One instruction does what would need two elsewhere.
- `TST E` is a compare with zero that changes nothing else; it sets `S` from `E`.
- `DJNZ B, next`: "decrement and jump if not zero". `B` goes down by one, and if it is not yet 0 the program jumps back to `next`. This is the normal loop of the T18, and it leaves the flags alone, which is why `S` from `TST` survives to the `BR3`.
- `(table_end - table) / 2` is worked out by the assembler: the length of the table in trytes, divided by 2, is the number of words (10).

## 5. Where the program goes wrong

| What you see | What happened |
|---|---|
| a message with a line number and advice when you run `ASM` | the assembler stops at the first bad line and says how to fix it. It also suggests the T18 name for instructions of other processors: `INC` gets "Here it is ADD A, 1." |
| the program ends at once with no output | a missing `HLT` or `EXIT`: the processor runs on into whatever follows. A tryte of 0 is an *illegal instruction* and traps, so the processor does not slide silently through empty memory |
| `forbidden instruction` | an ordinary program used `HLT`, `IN`, `OUT`, `EI`, `DI`, `MTS` or `RETI` ([Tern C 4](c-4-hardware.md)) |

## Exercises

1. In the trace, why does the third instruction start at address 1006, not 1005?
2. `A` holds `0+- --0`. Work out the decimal number, starting from the right: the trits are worth 1, 3, 9, 27, 81, 243.
3. What would `SIGNS.ASM` count if the table were `.word 1, 2, 3`?
4. Write the instruction that makes `A` four times as large. (Hint: `SHL` shifts by trits.)
5. Why does `HI.ASM` need `.data`, but `ADD.ASM` does not?

**Answers**

1. The first two instructions are `LD A, [first]` and `LD B, [second]`; each takes 3 trytes (an opcode and a word for the address). 1000 + 3 + 3 = 1006.
2. The six right-hand trits are `0 + - - - 0`, from the left. Counting from the right: 0·1 + (-1)·3 + (-1)·9 + (-1)·27 + (+1)·81 + 0·243 = -3 - 9 - 27 + 81 = 42. ✓ (The 12 trits to the left are all 0.)
3. `A` = 0, `C` = 0, `D` = 3, since all are positive.
4. There is no shift by "one and a bit". `SHL A, 1` triples; `ADD A, A` doubles. For times 4: write `ADD A, A` twice, or `MUL A, 4`. (A shift by n trits multiplies by 3 to the n.)
5. `.data` is a section for initialised data, and the loader of TernDOS places it behind the code. `ADD.ASM` does not name a section: it runs on a bare machine, where the whole program is one block and its three words simply stand after the code. `HI.ASM` could also have put its text after the code; it uses `.data` to show the usual layout.

Next: [Assembly 2: control, memory and functions](asm-2-control-and-memory.md).
