# Lesson 2: the instruction set

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

The instruction set is the contract between the programmer and the processor. This lesson reads the T18's: nine registers, three forms of instruction, 18 trits of data, and a flag that is a trit and not a bit. Then you decode an instruction by hand and check it with the machine's own tools. Quiz 1 is this week.

> **Notes.** Reading: [the instruction set page](../../../hardware/instruction-set.md) (the whole reference) and [the contract](../../../spec/01-isa.md). Lab: [Lab 2](../labs/02-encode-and-decode.md). Do not teach every instruction: teach how to find one in the table.

## Try it first

Assemble this file and print it again:

```text
tern asm docs/courses/computer-architecture/code/encode.asm -o encode.exe
tern dis encode.exe
```

Which instruction has one tryte, which two, which three? What decides it?

> **Notes.** The output is the next slide, without the lines that begin with `;` and name the source file and line, and without the label line `there:`. The warning "There is no label _start" is harmless: the program starts at its first instruction.

## The listing

```text
; encode.exe: entry 0, text 12, data 0, bss 0, stack 6561, relocations 0
      0  1R1 02N      ADD A, B, 42
      2  SU1          SUB A, B
      3  AN0 25S 005  MOV A, 100000
      6  YDQ 004      LD C, [X+4]
      8  ZC2 001      JLT there
     10  R30          NOP
     11  R60          HLT
```

The columns are the offset in trytes, the instruction as **base 27** (three trits to a letter, see below), and the assembler source. Seven instructions take 12 trytes.

An instruction is one, two or three trytes (a tryte is 9 trits). The **first tryte** holds everything except a constant.

> **Notes.** Base 27 is the book's short notation: one character per tryte-third. Part 1 and the instruction set page explain it. `R` and `S` and `A` are digits of base 27.

## The registers

| Field | −4 | −3 | −2 | −1 | 0 | 1 | 2 | 3 | 4 |
|---|---|---|---|---|---|---|---|---|---|
| Register | SP | FP | Y | X | A | B | C | D | E |

- Nine registers of 18 trits. The field is a balanced number from −4 to +4, **two trits** per register.
- The PC is separate. FLAGS has four trits: **S** (sign), **C** (carry), **I** (interrupts), **M** (mode).
- There is **no overflow flag**: in balanced ternary a carry out and an overflow are the same thing.
- **S is the sign of the exact result**, before wrapping. A comparison is therefore right even when the subtraction does not fit in a word.

Compare a binary machine: x86 has flags for sign, zero, carry and overflow and needs rules to say which to test for signed and unsigned numbers. Here one trit and one carry are enough for `<`, `=`, `>`.

> **Notes.** The registers have fixed names but are general: a program may use SP as an ordinary register, although the push and pop instructions assume it. The claim on the last line is from the instruction set page ("the circuit that does this is the LEAD gate").

## The first tryte

| Trits | 8 | 7 to 4 | 3 to 2 | 1 to 0 |
|---|---|---|---|---|
| Field | form | op (−40..40) | rd (−4..4) | rs (−4..4) |

`tryte = form × 6561 + op × 81 + rd × 9 + rs`

| Form | Written | Length | Constant |
|---|---|---|---|
| − | R | 1 tryte | none: registers only |
| 0 | I | 2 trytes | 9 trits, in the next tryte |
| + | L | 3 trytes | 18 trits, in the next two trytes |

The length is 2 + form, so the next instruction is at PC + 2 + form. The assembler picks the shortest form that fits: `ADD A, B, 42` is form I; `MOV A, 100000` needs form L.

> **Notes.** Decode `ADD A, B, 42` live: tryte 487 = 0 × 6561 + 6 × 81 + 0 × 9 + 1: form I, op ADD (6), rd = A (0), rs = B (1), imm9 = 42. The same example is in the instruction set page.

## Three operands from two fields

In form R the instruction is `rd = rd op rs`. In forms I and L it is `rd = rs op constant`. That gives the I and L forms **three-operand** instructions with only two register fields:

```text
ADD  A, B, 42        A = B + 42        (form I)
SUB  A, B            A = A - B         (form R)
```

| Group | Examples |
|---|---|
| Arithmetic | MOV, ADD, SUB, ADC, SBB, CMP, NEG, ABS, SGN |
| Logic | AND (tritwise minimum), OR (maximum), XOR (sum mod 3), MSK (product), CNS (consensus), DOT (sum of the products) |
| Shifts | SHL, SHR (rounds to the nearest), ROL |
| Multiply and divide | MUL, MULH, DIV, MOD: 20 cycles each |
| Control | JMP, CALL, RET, BR3, DJNZ |
| Memory | LD, ST, LDT, STT, SWP, and push/pop forms |
| System | HLT, INT, RETI, EI, DI, MFS, MTS, IN, OUT |

> **Careful.** `AND` with 0 does **not** clear a register: the minimum of −1 and 0 is −1. To clear trits use `MSK` (the product) with 0. We found this out the hard way while writing lesson 7: `AND B, A, 0` gave −1 for A = 2.

> **Notes.** Show that the logic instructions are the **tritwise gates** of the logic course: AND is MIN of every trit, OR is MAX, XOR is SUM without a carry. The instruction set has no NOT: NEG flips trits arithmetically, NTI and PTI are the two detectors.

## What a balanced instruction set gives and costs

| Gives | Costs |
|---|---|
| NEG is "flip every trit": no add-one step | a field of two trits holds 9 values: 9 registers, not 8 or 16 |
| SGN, ABS and the three-way compare are one instruction | four trits give 81 operation numbers, −40 to 40; number 0 is kept for the illegal instruction |
| SHR rounds to the nearest by cutting trits | the constant of form I has 9 trits: 19,683 values |
| `BR3` branches three ways on S in one instruction | the encoding is not a power of two: addresses and sizes are multiples of 3 |

Sixteen general registers or an operation field of 6 bits are what real designers choose in binary. Nine registers and 81 operations are what two trits and four trits give here. **The shape of the number system shapes the format.**

> **Notes.** Do not argue that nine is better than eight or sixteen. It is different. Ask the students what they would give up to have 27 registers: the field would need 3 trits and the first tryte would lose one trit of its operation field.

## Special registers and modes

| Index | Name | What |
|---|---|---|
| 0 | FLAGS | S, C, I, M |
| 1, 2 | EPC, EFL | return address and flags of the last trap |
| 3 | IVEC | the base of the vector table |
| 4 | CFG | the switches: PIPE, FWD, BP, ICACHE, DCACHE, GUARD, MAP |
| −1 | CYC | read: the cycle counter. Written: the frame for the page guard |
| −2 | CAUSE | the cause of the last trap; written: an entry for the page guard |

`MFS` reads one, `MTS` writes one. The mode M is − (kernel), 0 (trusted) or + (ordinary): in mode + `MTS`, `IN`, `OUT`, `HLT`, `EI`, `DI` and `RETI` trap. Lessons 11 and 12 use them.

> **Notes.** The CFG value is the sum of the switch values: 1, 3, 9, 27, 81, 243, 729. Lesson 1 listed the first five.

## Summary

- Three forms of instruction: R (1 tryte), I (2), L (3). The first tryte: form, op, rd, rs.
- Nine registers, two trits each. FLAGS has S, C, I and M.
- S is the sign of the exact result; there is no overflow flag.
- The logic instructions work trit by trit with MIN, MAX, SUM and the product.
- The format follows from the number system: nine registers, 81 operations, 9-trit constants.

> **Notes.** Hand out Lab 2. Quiz 1 follows.

## Exercises

1. Decode the first tryte 487: form, op, rd and rs.
2. How many trytes do the instructions `ADD A, B`, `ADD A, B, 100` and `ADD A, B, 100000` take?
3. What is the largest constant that fits in form I? In form L?
4. Which instruction is `AND` of two registers in terms of the gates of the logic course?
5. (Harder) A designer wants 27 registers. How many trits does the register field need, and what must give?
6. (Harder) In binary an `ADD` sets a carry flag and an overflow flag. Why does the T18 need only the carry?

## Answers

1. 487 = 0 × 6561 + 6 × 81 + 0 × 9 + 1: form I (0), op 6 = ADD, rd = 0 = A, rs = 1 = B.
2. 1 tryte (form R), 2 trytes (form I: 100 fits in 9 trits), 3 trytes (form L).
3. A tryte of 9 trits holds −9,841 to 9,841; an 18-trit constant holds −193,710,244 to 193,710,244.
4. The tritwise MIN.
5. Three trits (27 values). The first tryte has only 9 trits: form (1), op (4), rd (2), rs (2); a third trit for both registers would take 2 trits from the op field or the form, or the instruction would have to grow.
6. In balanced ternary the range is symmetric, and a result that does not fit gives a carry of +1 or −1; that carry says both "carry" and "overflow", and its sign says which way.
