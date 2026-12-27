# Assembly 3: interrupts, big numbers and decimal sums

**Level:** College to Advanced.
**You need:** [Assembly 1 and 2](asm-2-control-and-memory.md). For sections 1 to 3 you also need ports ([Tern C 4](c-4-hardware.md)).

Three topics that every serious assembly programmer meets: what the processor does when something *interrupts* it, how to calculate with numbers larger than one word, and how to add decimal numbers on a machine that counts in threes.

All programs run on the **bare machine**, as kernel code: `tern run --bare`. In this mode a program may do anything, because nobody else is there. A TernDOS program that wants `MTS`, `EI` or `OUT` must be *trusted* ([Tern C 4](c-4-hardware.md)).

## 1. Traps

A **trap** is a forced jump to a handler. The processor jumps by itself when something is wrong (an illegal instruction, division by zero), when a program asks (`INT n`), or when a device needs attention (an interrupt, next section). The steps are always the same:

1. The address of the next instruction is saved in the special register `EPC`, and the flags in `EFL`.
2. `I` (interrupts enabled) and `M` (mode) are set to -1: kernel mode, no more interrupts.
3. The processor jumps to `IVEC + 9 * n`, where `n` is the **vector number** of the trap and `IVEC` is where the programmer put the table.
4. The handler runs. `RETI` copies `EPC` back into `PC` and `EFL` back into the flags, so the interrupted program goes on as if nothing had happened.

Each vector slot is 9 trytes: enough for one long `JMP` to the real handler. The vectors:

| Vector | Cause |
|---|---|
| -1 | illegal instruction |
| -2 | division by zero |
| -3 | an instruction that an ordinary program may not use |
| -4, -5 | page guard: access to a page that is not allowed; store to a read-only page |
| -10 - *line* | hardware interrupt on line 0 to 17 (lines 9 to 17 are on the second interrupt controller) |
| 1 to 40 | `INT n` |

The program below sets up its own table, makes a trap on purpose, and divides by zero:

```asm
; TRAPS.ASM - a program that sets up its own handlers for INT 5 and for a division by zero
        .equ VECTORS, 2187              ; a multiple of 729: the table of handlers

_start:
        MOV   A, VECTORS
        MTS   IVEC, A                   ; tell the processor where the table is
        MOV   C, 0
        INT   5                         ; a trap on purpose: the handler sets C to 99
        MOV   A, 10
        MOV   Y, 0
        DIV   A, Y                      ; division by zero: vector -2
        MOV   D, 1                      ; reached, because the handler skips the DIV
        HLT

        .org  VECTORS - 18              ; vector -2 is 2 slots below the table
div_zero:
        MFS   E, EPC                    ; EPC points at the DIV itself
        ADD   E, 1                      ; DIV A, Y is one tryte long: skip it
        MTS   EPC, E
        RETI

        .org  VECTORS + 45              ; vector 5 is 5 slots above the table, each slot 9 trytes
        MOV   C, 99
        RETI
```

The trace shows the jumps:

```text
$ tern run --bare TRAPS.ASM --trace
    1000  _start        MOV A, 2187              A 0 to 2187
    1002  _start+2      MTS IVEC, A
    1003  _start+3      MOV C, 0
    1005  _start+5      INT 5
    2232  div_zero+63   MOV C, 99                C 0 to 99
    2234  div_zero+65   RETI
    1007  _start+7      MOV A, 10                A 2187 to 10
    1009  _start+9      MOV Y, 0
    1011  _start+11     DIV A, Y
    2169  div_zero      MFS E, EPC               E 0 to 1011
    2170  div_zero+1    ADD E, 1                 E 1011 to 1012, S 0 to +
    2172  div_zero+3    MTS EPC, E
    2173  div_zero+4    RETI                     S + to 0
    1012  _start+12     MOV D, 1                 D 0 to 1
    1014  _start+14     HLT
The program has ended after 15 instructions and 55 cycles.
```

Look at the address column. After `INT 5` at 1005 the next line is 2232 (2187 + 45): the handler. `RETI` brings the program back to 1007, the instruction after the `INT`. After `DIV` at 1011 the trap jumps to 2169 (2187 - 18). The handler reads `EPC` (1011, the `DIV` itself, because division by zero points *at* the instruction), adds one to skip it, writes it back and returns to 1012. `RETI` also restores the flags (`S + to 0`: the `ADD` had set `S`, and the saved flags from before the trap come back). Registers at the end: `C` = 99, `D` = 1, `A` is still 10 because the divide left it alone.

This is precisely how an operating system works: a table of handlers, a way to return. `INT 33` in a TernDOS program is the same mechanism, with vector 33 leading into the kernel. See [the kernel chapter](../5-inside/README.md).

## 2. Interrupts from a device

A device interrupts by **raising a line**. The interrupt controller (ports 9 and 10 here) holds which lines are waiting (`PENDING`) and which are allowed (`ENABLE`). The processor takes an interrupt between two instructions, if the `I` flag is on (`EI` turns it on, `DI` off).

The timer counts down from `RELOAD` and raises line 0 each time it reaches 0. A program that counts five ticks:

```asm
; TICKS.ASM - the timer interrupts five times; the handler counts, the main program waits.
        .equ PERIOD, 1000               ; clock cycles between two ticks
        .equ PENDING, 9                 ; interrupt controller
        .equ ENABLE, 10
        .equ RELOAD, 19                 ; timer
        .equ CONTROL, 20
        .equ VECTORS, 1458              ; a multiple of 729

_start:
        MOV   A, VECTORS
        MTS   IVEC, A                   ; where the processor looks for handlers
        MOV   A, 0
        ST    [ticks], A
        MOV   A, 1
        OUT   ENABLE, A                 ; line 0 (the timer) may interrupt
        MOV   B, PERIOD
        OUT   RELOAD, B
        OUT   CONTROL, A                ; the timer runs
        EI
wait:
        LD    C, [ticks]
        CMP   C, 5
        JLT   wait                      ; wait until five ticks have come
        DI
        HLT

tick:
        PUSH  A
        LD    A, [ticks]
        ADD   A, 1
        ST    [ticks], A
        MOV   A, 1
        OUT   PENDING, A                ; line 0 is dealt with
        POP   A
        RETI

ticks:  .word 0

        .org  VECTORS - 90              ; line 0 is vector -10, nine trytes each
        JMP   tick
```

```text
$ tern run --bare TICKS.ASM
The program has ended after 2,982 instructions and 5,076 cycles.

A                 1  000 000 000 000 000 00+  000001
B             1,000  000 000 000 00+ +0+ 00+  0001A1
C                 5  000 000 000 000 000 +--  000005
```

`C` is 5: the loop saw the count reach five. 5,076 cycles is about 5 periods of 1,000 plus the work. The program spent almost all of its 2,982 instructions in the three-instruction loop at `wait`. A better program would sleep with `HLT`, which stops the processor until the next interrupt, and use the time for other work: this is exactly the loop at the bottom of `os/bare/BLINK.ASM`, which changes the level of pin 0 every tenth of a second and sleeps in `HLT` between the ticks.

Three rules of an interrupt handler:

1. **Save what you change.** The interrupted program does not know a handler ran. The handler above pushes and pops `A`. (It also changes the flags; `RETI` restores them from `EFL`.)
2. **Tell the device you are done.** `OUT PENDING, A` clears the line. Without it the same interrupt arrives again as soon as `RETI` returns.
3. **Be short.** While the handler runs, no more interrupts arrive (`I` is -1).

TernDOS handles this for you: the timer tick that keeps your programs taking turns is exactly this loop, in the kernel. The explanation is in Part 5.

## 3. Numbers of more than one word

A word reaches only to 193,710,244. For a number of two words, the flag `C` (carry) carries the extra between them. `ADD` sets `C`, `ADC` adds the carry of the instruction before:

```asm
; WIDE1.ASM - adding two numbers of two words (36 trits) with ADD and ADC
; a = 100000000 + 5 * 3^18 ,  b = 150000000 + 7 * 3^18
_start:
        LD    A, [a_low]
        LD    B, [a_high]
        LD    C, [b_low]
        LD    D, [b_high]
        ADD   A, C                      ; the low words: the carry goes into C of the flags
        ADC   B, D                      ; the high words and the carry
        ST    [sum_low], A
        ST    [sum_high], B
        HLT

a_low:  .word 100000000
a_high: .word 5
b_low:  .word 150000000
b_high: .word 7
sum_low:  .word 0
sum_high: .word 0
```

```text
$ tern run --bare WIDE1.ASM
The program has ended after 9 instructions and 46 cycles.

A      -137,420,489  -0- ++- ++- +00 --- +-+  QBB9M7
B                13  000 000 000 000 000 +++  00000D
```

100,000,000 + 150,000,000 is 250,000,000, which is **too big** for a word. It wrapped around zero: 250,000,000 - 387,420,489 = -137,420,489, and the carry of +1 went into the high word: 5 + 7 + 1 = 13. The whole number is `13 × 387,420,489 - 137,420,489` = 4,899,045,868, which is 1,937,102,445 + 100,000,000 plus 2,711,943,423 + 150,000,000. (The word modulus is 3^18 = 387,420,489.)

Note how balanced ternary treats the low word: it is **signed**. There is no "unsigned low word" as in binary. The low word of a big positive number may be negative; that is fine, since the high word compensates. A small negative number is a wide number whose high words are 0, not -1.

`SUB` and `SBB` work the same way for subtraction (a borrow is a carry of -1). The multiplication of big numbers is repeated adds of shifted partial products; the library does it.

From C you do not write this. `wide.h` has numbers of 2 to 8 words:

```c
/* BIG.C - 2 to the power 100 and 30 factorial, with numbers of 4 words */
#include <stdio.h>
#include <wide.h>

#define WORDS 4

int main(void)
{
    int power[WORDS];
    int two[WORDS];
    int fact[WORDS];
    int k[WORDS];
    char text[40];
    int i;

    wide_set(power, 1, WORDS);
    wide_set(two, 2, WORDS);
    for (i = 0; i < 100; i++) {
        wide_mul(power, power, two, WORDS);
    }
    printf("2^100 = %s\n", wide_text(text, power, WORDS));

    wide_set(fact, 1, WORDS);
    for (i = 2; i <= 30; i++) {
        wide_set(k, i, WORDS);
        wide_mul(fact, fact, k, WORDS);
    }
    printf("30! = %s\n", wide_text(text, fact, WORDS));
    return 0;
}
```

```text
H:\>CC BIG.C
BIG.EXE: 3811 trytes
H:\>BIG
2^100 = 1267650600228229401496703205376
30! = 265252859812191058636308480000000
```

Both are correct (2^100 has 31 digits, 30! has 33). `wide_add` is in `os/lib/widesum.asm`: a loop of `LD`, `ADC`, `ST`, `DJNZ`, where nothing between the `ADC`s touches the carry, because loads, stores and `DJNZ` do not change flags.

## 4. Decimal sums

People think in tens. A binary computer keeps decimal prices in "binary coded decimal", four bits per digit. On a ternary machine, **three trits per digit** hold the digits 0 to 9 with room to spare (a digit of three trits runs from -13 to 13), and base 27 prints them. The assembler has `.tcd` for it. The trick: write the number `1999` as the base-27 number `0z001999`, whose six digits are the decimal digits. A word holds 6 decimal digits.

Adding two of them is an ordinary `ADD`, but the digits can go above 9 (7 + 5 = 12, a valid base-27 digit but not a decimal one). `DAA` ("decimal adjust after add") fixes the digits up:

```asm
; DECIMAL1.ASM - decimal sums: each decimal digit takes three trits, so base 27 shows the digits
_start:
        LD    A, [price]                ; 1999
        ADD   A, 0z000501               ; plus 501, digit by digit
        DAA   A                         ; the digits are put right: 2500
        ST    [total], A
        SUB   A, 0z000001
        DAS   A                         ; 2499
        ST    [less], A
        HLT

price:  .tcd 1999
total:  .word 0
less:   .word 0
```

```text
$ tern run --bare DECIMAL1.ASM
The program has ended after 8 instructions and 34 cycles.

A            42,534  000 000 0+- 0++ +00 +00  002499
```

The base-27 column of the register display, `002499`, is the decimal number 2499. The decimal column says 42,534: that is the same number read as an ordinary balanced ternary number (2·19,683 + 4·729 + 9·27 + 9). Both are right; the second is just not what a person wants to read. `DAA` after an add of two numbers with the same sign and `DAS` after a subtraction do the "carry" between decimal digits.

The library hides the signs: `tcd_add` in `tcd.h` looks at the signs and picks the right one.

```c
/* TCD1.C - decimal digits that can be read off in base 27 */
#include <stdio.h>
#include <tcd.h>

int main(void)
{
    int price = tcd(1999);
    int total = tcd_add(price, tcd(501));

    printf("tcd(1999) = %z in base 27\n", price);
    printf("1999 + 501 = %d, written %z in base 27\n", tcd_int(total), total);
    printf("1999 - 2500 = %d\n", tcd_int(tcd_add(price, -tcd(2500))));
    return 0;
}
```

```text
H:\>TCD1
tcd(1999) = 1999 in base 27
1999 + 501 = 2500, written 2500 in base 27
1999 - 2500 = -501
```

In a negative number *all* digits are negative, so negation is still "turn every trit around", and `<` and `>` compare as usual. That is the point of the format: it reads as decimal, and compares as a number.

## Exercises

1. In `TRAPS.ASM`, what would happen if the `div_zero` handler did not add 1 to `E`?
2. What does the timer in `TICKS.ASM` need to be told so that it ticks twice as fast?
3. Add `0z000100` (the number 100) to `.tcd 1999` by hand. Which digits become wrong, and what does `DAA` do about it?
4. A number of 3 words: how many trits is it? What is the largest number it can hold, roughly? (Use 3^54.)
5. Why must the handler in `TICKS.ASM` write to `PENDING`?

**Answers**

1. The handler would return to the `DIV` itself, which would divide by zero again, trap again, and so on. The program would never end.
2. A smaller `PERIOD` in `RELOAD`: 500 instead of 1,000 cycles.
3. 1999 + 100: the digit of hundreds is 9 + 1 = 10. That is a valid digit of three trits (10 fits in -13 to 13), but not a decimal digit. `DAA` takes the extra: the digit becomes 0 and it adds 1 to the digit of thousands, which becomes 2, giving 2099.
4. 54 trits. 3^54 is about 5.8 × 10^25; half of it, about 2.9 × 10^25, is the largest number (balanced ternary runs from minus to plus). The `wide.h` header says "about 2.9 * 10^25".
5. Without it the line stays pending, and as soon as `RETI` re-enables interrupts the same interrupt is taken again, so the main program would never get to run.

Next: [Assembly 4: the pipeline](asm-4-the-pipeline.md).
