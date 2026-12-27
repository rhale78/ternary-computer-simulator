# Week 5: Arithmetic and what it costs

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

An instruction is not an instruction. One adds in one cycle, another needs twenty. Today you learn to ask the machine what it costs, and the tools that only a ternary machine has.

> **Notes.** Reading: [Assembly 3](../../../book/3-programming/asm-3-interrupts-and-big-numbers.md), sections 3 and 4, and [Assembly 4](../../../book/3-programming/asm-4-the-pipeline.md), sections 1 and 2. Lab: [Lab 5](../labs/05-arithmetic-and-its-cost.md).

## Try it first

Guess, before you run anything: how many cycles do `MUL A, B, 9` and `SHL A, B, 2` take? Both multiply by 9. Write your guess for each.

> **Notes.** Collect guesses on the board. People guess about 5 for both, or think MUL is slow. The numbers come two slides later.

## Instructions that work trit by trit

| Instruction | Does, for every trit |
|---|---|
| `AND` | the smaller of the two trits (minimum) |
| `OR` | the larger (maximum) |
| `XOR` | sum modulo 3, no carry |
| `NTI` | `+` where the trit was `-`, else `-` |
| `SHL n` / `SHR n` | move all trits n places: times or divide by 3ⁿ |

```asm
; tern3.asm - the instructions that only a ternary machine has: the trit by trit tools
_start:
        MOV   A, 0t1T01                 ; 27 - 9 + 1 = 19
        SHL   B, A, 2                   ; B = A * 9: two trits to the left
        SHR   C, A, 1                   ; C = A / 3, rounded to the nearest
        NTI   D, A                      ; every trit: + where it was -, else -
        MOV   E, 0t10T
        AND   E, A                      ; the smaller trit of each pair
        HLT
```

```text
$ tern run --bare tern3.asm
A                19  000 000 000 000 00+ -0+  00001S
B               171  000 000 000 000 +-0 +00  000069
C                 6  000 000 000 000 000 +-0  000006
D      -193,710,226  --- --- --- --- --- +--  MMMMM5
E               -10  000 000 000 000 000 -0-  00000Q
```

`B` = 19 × 9 = 171. `C` = 19 / 3 = 6.33 rounded to 6. `E` = the trit-wise minimum of 19 and 8 = -10.

> **Compare with binary.** The binary `AND` is a minimum on bits, too; the ternary one is the same idea on three levels, and the same laws hold (see the course on digital logic). What binary has and ternary has not: a cheap mask of single bits by `AND` with a power of two. In balanced ternary, `SHR` rounds to the nearest and does not cut off.

> **Notes.** The point of `SHR` rounding is in the book: Part 6, chapter 2. A shift of -1 or +1 trit changes the value by a factor 3, so there are no "arithmetic" versus "logical" shifts: balanced ternary needs only one.

## Measure with the cycle counter

`MFS A, CYC` reads the cycle counter. Read it before and after, subtract.

```asm
; mul.asm - what does one instruction cost? The cycle counter CYC is read before and after.
; C: reading the counter twice (the base line). D: MUL. E: SHL. Y: DIV. Take C away from the others.
_start:
        MOV   B, 63
        MFS   A, CYC
        MFS   C, CYC
        SUB   C, A                      ; the base line

        MFS   A, CYC
        MUL   X, B, 9                   ; multiply by 9
        MFS   D, CYC
        SUB   D, A

        MFS   A, CYC
        SHL   X, B, 2                   ; shift two trits left: times 9, too
        MFS   E, CYC
        SUB   E, A

        MFS   A, CYC
        DIV   X, B, 9                   ; divide by 9
        MFS   Y, CYC
        SUB   Y, A
        HLT
```

```text
$ tern run --bare mul.asm
C                 3  000 000 000 000 000 0+0  000003
D                23  000 000 000 000 00+ 0--  00001W
E                 6  000 000 000 000 000 +-0  000006
X                 7  000 000 000 000 000 +-+  000007
Y                23  000 000 000 000 00+ 0--  00001W
```

`C` is 3: just reading the counter twice. So `MUL` costs 23 - 3 = 20 cycles, `SHL` 6 - 3 = 3, `DIV` 20. The 3 of the shift is not its own price: this code runs once, the instruction cache does not hold it yet, and an `ADD` in the same place also gives 3. In a loop, where the code is in the cache, a shift takes 1 cycle and `MUL` 20.

> **Notes.** The base line trick matters: the instruction that reads the counter is also an instruction. A student who skips it measures wrong. These numbers are of this machine with all features on (`CFG` 121). The book's table of instructions ([Part 4, chapter 8](../../../book/4-machine/08-instructions-compute.md)) gives `MUL` as 20 cycles and a shift as 1: our 3 for the shift is the fetch of an instruction that runs for the first time. To show the 1, put ten shifts into a loop of 1,000 rounds and take away the cycles of the empty loop.

## What the processor's features are worth

The same loop of 100 rounds, with the switches of `CFG` turned on one by one:

| `CFG` | Switches on | Cycles for 100 rounds |
|---|---|---|
| 0 | none | 2,307 |
| 1 | pipelining | 1,500 |
| 13 | + forwarding and branch prediction | 1,503 |
| 40 | + instruction cache | 710 |
| 121 | all five | 710 |

You can check every number: `timing.asm` is in `code/`; change `CFG_VALUE` and run.

```text
$ tern run --bare timing.asm
E               710  000 000 000 00+ 00- +0-  0001Z8
```

> **Notes.** Do one in the room: `CFG_VALUE` 0, then 121. Say what they learn: the slowest part is not the loop but the fetch of the next instruction. The explanation is Assembly 4. `CFG` 1 and 13 cost almost the same here (1,500 and 1,503), so forwarding and the branch predictor are worth nothing for this loop.

## Numbers of more than one word

A word reaches 193,710,244. For bigger numbers, `ADD` for the low words and `ADC` ("add with the carry") for the next:

```asm
; wide.asm - add two numbers of two words (36 trits): ADD for the low words, ADC for the high ones
_start:
        LD    A, [a_low]
        LD    B, [a_high]
        LD    C, [b_low]
        LD    D, [b_high]
        ADD   A, C                      ; the carry goes into the flag C
        ADC   B, D                      ; the high words and the carry
        ST    [sum_low], A
        ST    [sum_high], B
        HLT

a_low:    .word 100000000
a_high:   .word 5
b_low:    .word 150000000
b_high:   .word 7
sum_low:  .word 0
sum_high: .word 0
```

```text
$ tern run --bare wide.asm
A      -137,420,489  -0- ++- ++- +00 --- +-+  QBB9M7
B                13  000 000 000 000 000 +++  00000D
C       150,000,000  +0+ ++0 +-+ -+0 +00 --0  AC7U9N
D                 7  000 000 000 000 000 +-+  000007
```

The low sum wrapped round (-137,420,489) and the carry of +1 went into the high word: 5 + 7 + 1 = 13. A low word may be negative: there is no "unsigned low word" in balanced ternary.

> **Notes.** The whole number is 13 × 387,420,489 - 137,420,489 = 4,899,045,868. Do it with the students; it is the reason a negative low word makes sense.

## Decimal digits

People count in tens. Three trits make a number from -13 to 13, so a decimal digit fits in three trits and **base 27** prints it as it is. `DAA` puts the digits right after an `ADD`.

```asm
; decimal.asm - decimal sums: each decimal digit takes three trits, so base 27 shows the digits
_start:
        LD    A, [price]                ; 1999
        ADD   A, 0z000501               ; plus 501, digit by digit
        DAA   A                         ; the digits are put right: 2500
        ST    [total], A
        HLT

price:  .tcd 1999
total:  .word 0
```

```text
$ tern run --bare decimal.asm
A            43,011  000 000 0+- +-- 000 000  002500
```

`002500` read as base-27 digits: 2500, the correct decimal sum of 1999 and 501.

> **Compare with binary.** Binary-coded decimal uses 4 bits for a digit: 10 of 16 patterns (62 %). Here three trits hold 10 of 27 (37 %). The ternary version wastes more room. It exists for the same reason: money must come out exactly in tens.

## What you can do now

- use the trit-wise instructions and the shifts
- measure the cycles of any instruction with `CYC`
- say what the switches of `CFG` change
- add numbers that do not fit into a word
- keep decimal digits in a ternary machine

Next week: the program stops being alone. It asks the operating system.
