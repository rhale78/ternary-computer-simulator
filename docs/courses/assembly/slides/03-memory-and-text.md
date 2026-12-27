# Week 3: Memory and text

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

Registers are few. A program of any use keeps its things in memory and fetches them as it needs them. Today: how an address is made, how to walk through a table, and how a letter is a number.

> **Notes.** Reading: [Assembly 2](../../../book/3-programming/asm-2-control-and-memory.md), sections 1 and 2. Lab: [Lab 3](../labs/03-memory-and-text.md).

## Try it first

In the web page, with **Your own, without TernDOS**, load `reverse.asm` and step until it ends. Open the **Memory** view at the address of `table`. Watch the numbers change place.

Which two words are swapped first?

> **Notes.** The first swap is 1 and 5 (the first and the last word). Let them find the memory view; the registers view alone hides the point of the lesson.

## A tryte, a word, an address

![Memory: two trytes with the values 317 and 1 form the word 20000, and the next word follows at address 1002](word.svg)

*Figure 1: A word of 18 trits fills two trytes, low tryte first.*

- **tryte**: 9 trits, -9,841 to 9,841; the smallest piece that has an address
- **word**: 2 trytes; the size of a register and of an address
- an address is a number: 1,594,323 trytes of RAM, from -797,161 to +797,161

```text
$ tern run --bare trytes.asm
The program has ended after 7 instructions and 44 cycles.

A            20,000  000 000 00+ 000 ++0 -+-  0010CT
B               317  000 000 000 000 ++0 -+-  0000CT
C            20,000  000 000 00+ 000 ++0 -+-  0010CT
D                 0  000 000 000 000 000 000  000000
```

`B` = 317, the low tryte; `C` = 20,000 again after putting the two trytes together.

> **Notes.** Binary processors have a "little endian" or "big endian" choice; this one is low-tryte-first, with no alignment rule: a word may start at any address.

## The forms of an address

| Written | Meaning |
|---|---|
| `[label]` | the word at a fixed place |
| `[X]` | the word whose address is in `X` |
| `[X+4]` | the word 4 trytes after the address in `X` |
| `[X]+` | use `X`, **then** add the size of the access |
| `-[X]` | subtract the size **first**, then use `X` |

`LD`/`ST` move words. `LDT`/`STT` move one tryte, for letters.

```asm
        MOV   X, table          ; X points at the first word
        MOV   B, 10             ; B counts how many are left
loop:   LD    C, [X]+           ; take a word and move on
        ADD   A, C
        DJNZ  B, loop
```

> **Compare with binary.** The `[X]+` form is what a binary programmer calls post-increment. Many binary processors have it; many modern ones do not, and do the two steps. Here it is one instruction because the loop of the whole machine was designed around it.

> **Notes.** Ask what `-[X]` is for: a stack that grows downward, and walking a table backward.

## Walking a table: reverse it

```asm
; reverse.asm - turn a table of five words round, in place, with two pointers
_start:
        MOV   X, table                  ; X at the first word
        MOV   Y, table_end - 2          ; Y at the last word
swap:
        CMP   X, Y
        JGE   done                      ; the pointers have met
        LD    A, [X]
        LD    B, [Y]
        ST    [X], B
        ST    [Y], A
        ADD   X, 2
        SUB   Y, 2
        JMP   swap
done:
        MOV   X, table                  ; look at the result: five loads, one for each of A to E
        LD    A, [X]
        LD    B, [X+2]
        LD    C, [X+4]
        LD    D, [X+6]
        LD    E, [X+8]
        HLT

table:  .word 1, 2, 3, 4, 5
table_end:
```

```text
$ tern run --bare reverse.asm
The program has ended after 29 instructions and 95 cycles.

A                 5  000 000 000 000 000 +--  000005
B                 4  000 000 000 000 000 0++  000004
C                 3  000 000 000 000 000 0+0  000003
D                 2  000 000 000 000 000 0+-  000002
E                 1  000 000 000 000 000 00+  000001
```

`A` to `E` hold 5, 4, 3, 2, 1: the table is turned round.

> **Notes.** Two pointers that meet. Ask what happens for a table with an even number of words (they pass each other; `JGE` stops). The last five lines were added to look at the result.

## A letter is a number

```asm
; upper.asm - turn a text into capital letters and put it on the screen (a bare program)
        .equ SCREEN, 1594323            ; upper left corner of the text screen
_start:
        MOV   X, text                   ; X walks over the text
        MOV   Y, SCREEN + 2 * (80 * 3 + 10)   ; line 3, column 10
.next:
        LDT   A, [X]+                   ; one character; X moves on by one tryte
        CMP   A, 0
        JEQ   .done                     ; a 0 ends the text
        CMP   A, 'a'
        JLT   .put
        CMP   A, 'z'
        JGT   .put
        SUB   A, 32                     ; 'a' is 97 and 'A' is 65
.put:
        STT   [Y], A
        ADD   Y, 2                      ; a place on the screen is two trytes
        JMP   .next
.done:
        HLT

text:   .asciz "balanced ternary needs no sign bit"
```

```text
$ tern run --bare upper.asm
Screen:
          BALANCED TERNARY NEEDS NO SIGN BIT
```

The screen of the machine is memory too: two trytes for each place, the letter and its colours. `STT [Y], A` writes only the letter.

> **Notes.** Show the characters 'a' = 97 and 'A' = 65 and that 32 is the gap. In balanced ternary the gap is not a single trit, which is why there is no cute "clear a bit" trick for capitals. Only say this if somebody asks about the binary trick.

## A table of names

```asm
; table.asm - look a value up in a table by its number: the day of the week has a name of three letters
; X points at the table, B is the index (0 to 6); each entry is 4 trytes: three letters and a 0
_start:
        MOV   B, 3                      ; day number 3
        MUL   B, 4                      ; 4 trytes in an entry
        MOV   X, days
        ADD   X, B                      ; X = days + 3 * 4
        LDT   A, [X]                    ; first letter
        LDT   C, [X+1]                  ; second letter
        LDT   D, [X+2]                  ; third letter
        HLT

days:   .asciz "Mon"
        .asciz "Tue"
        .asciz "Wed"
        .asciz "Thu"
        .asciz "Fri"
        .asciz "Sat"
        .asciz "Sun"
```

```text
$ tern run --bare table.asm
The program has ended after 8 instructions and 44 cycles.

A                84  000 000 000 000 0+0 0+0  000033
B                12  000 000 000 000 000 ++0  00000C
C               104  000 000 000 000 0++ 0--  00004W
D               117  000 000 000 000 0++ +00  000049
```

`A`, `C`, `D` hold 84, 104, 117: the letters T, h, u. The index times the size of an entry is the offset.

## What you can do now

- say where a word and a tryte are in memory
- walk through a table with `[X]+` and `DJNZ`
- read and write a letter, and use the screen as memory
- index a table with a multiplication

Next week: the stack. A piece of code that can be used from anywhere and comes back.
