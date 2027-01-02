# The T18 instruction set, for programmers

This page describes the T18 processor as an assembly programmer sees it: the numbers, the registers, the flags, the addressing forms, every instruction, the way an instruction is encoded, and traps. The contract behind it is `docs/spec/01-isa.md`; the circuits that carry it out are in [../hardware/instruction-set.md](../hardware/instruction-set.md) and [../hardware/processor.md](../hardware/processor.md). To write programs, read this page together with [assembler.md](assembler.md).

Contents: [Numbers](#numbers) · [Registers and flags](#registers-and-flags) · [Memory and addressing](#memory-and-addressing) · [Instruction formats](#instruction-formats) · [Condition codes](#condition-codes) · [All instructions](#all-instructions) · [Assembler names that are not instructions](#assembler-names-that-are-not-instructions) · [Special registers](#special-registers) · [Modes and the page guard](#modes-and-the-page-guard) · [Traps and interrupts](#traps-and-interrupts)

Every table of instructions on this page was generated from `InstructionSet.All` (the instruction table of `src/TernarySim.Isa/InstructionSet.cs`) by a throwaway program. Every example result was produced by assembling the example with the real assembler and running it on the real machine model with all processor features off (`CFG` 0), so the values do not depend on timing.

## Numbers

| Unit | Size | Range | Notes |
|---|---|---|---|
| trit | one digit: -1, 0 or +1 | | Written `T`, `0`, `1` in text. `+` and `-` are also accepted as digits in constants |
| tryte | 9 trits | -9,841 .. 9,841 | The unit of memory. 19,683 different values |
| word | 18 trits = 2 trytes | -193,710,244 .. 193,710,244 | The size of a register and of an address. 387,420,489 values |

- There is no unsigned type. A number carries its sign in its own trits, so there is exactly as much room below zero as above it, and negating a number means inverting every trit.
- A word in memory is stored **low tryte first**, at any address. There is no alignment rule. The word 193,710,244 is the two trytes 9841, 9841; the word 1 is the two trytes 1, 0; the word -1 is -1, 0.
- A word that goes past the range wraps around zero: 193,710,244 + 1 is -193,710,244 (the example for `ADD` below).
- Operations that look at "the low trits of a number" (`MSK`, `SHL`, `SHR`, `ROL`, `LDT`) work on the digits directly, not on a binary encoding.

Ways to write a number in assembly (the C compiler accepts the same ones):

| Notation | Meaning | Example | Value |
|---|---|---|---|
| decimal | an ordinary number, `-` allowed | `42`, `-42` | 42, -42 |
| `0t` ternary | digits `T 0 1` (or `- 0 +`), highest trit first | `0t1T0` | 9 - 3 + 0 = 6 |
| `0z` base 27 | three trits per digit; digits `M N P Q R S T U V W X Y Z` for -13 to -1, `0` to `9`, `A B C D` for 10 to 13 | `0z01M` | 0·729 + 1·27 - 13 = 14 |
| `0x` hexadecimal | for people who think in binary | `0x1F` | 31 |
| character | one character between single quotes; the value is its Unicode code point | `'A'` | 65 |

There is no octal notation. A number that is too large for a word is an error (`5000000000 does not fit in a word; the largest number is 193710244.`).

## Registers and flags

The T18 has nine registers of 18 trits. Four of them have a conventional job; the hardware treats all nine alike except for what the instructions below say.

| Register | Field value | Use |
|---|---|---|
| `A` | 0 | Accumulator. A function returns its result in `A`; a system call number goes in `A` |
| `B`, `C`, `D`, `E` | 1, 2, 3, 4 | General purpose. System call arguments go in `B` to `E` |
| `X`, `Y` | -1, -2 | General purpose, used as pointers by convention. A C function must give them back unchanged |
| `FP` | -3 | Frame pointer. A C function must give it back unchanged |
| `SP` | -4 | Stack pointer. The stack grows towards lower addresses; `PUSH` subtracts 2 before it stores |

The field value is the number the instruction carries in its register fields (see [Instruction formats](#instruction-formats)). The assembler writes names, not numbers, and accepts upper and lower case (`a`, `fp`, `SP`).

`PC` is not one of the nine; only jumps, calls, returns and traps change it. At reset, `PC` is -1,594,323 (the middle of the ROM), all registers are 0 and `FLAGS` is 0 with `I` and `M` at -1.

`FLAGS` holds four trits:

| Trit | Name | Meaning |
|---|---|---|
| 0 | `S` | The sign of the result: -1, 0 or +1 |
| 1 | `C` | Carry: -1, 0 or +1. Non-zero means the exact result did not fit in 18 trits |
| 2 | `I` | Interrupts are enabled when +1. A trap sets it to -1 |
| 3 | `M` | The mode: -1 kernel, 0 trusted program, +1 ordinary program. A trap sets it to -1 |

**`S` is the sign of the exact result**, before the result wraps: `S` is `C` when `C` is not 0, otherwise the sign of the 18-trit result. A comparison is therefore always right, even if the subtraction inside it overflows. Because carry and overflow are the same event in balanced ternary, there is no separate overflow flag. In the examples below, `carry=+` means `C` is +1.

Only some instructions change flags; the column `Flags` in [All instructions](#all-instructions) says which. Logic instructions set `S` from the result and clear `C`. Moves, loads, stores and jumps leave the flags alone.

**The mode `M`** decides which instructions a program may use and which memory it may touch (see [Modes and the page guard](#modes-and-the-page-guard)). A program that is started from reset runs in mode -1 and may do everything. Under TernDOS an ordinary program runs in mode +1 and a trusted program in mode 0, so an example on this page that uses `HLT`, `RETI`, `EI`, `DI`, `MTS`, `IN` or `OUT` works from reset or in a trusted program, but not in an ordinary one.

## Memory and addressing

An address is a word. The address space has four regions (`docs/spec/02-machine.md`):

| Region | Centre | Range | Size |
|---|---|---|---|
| RAM | 0 | -797,161 .. +797,161 | 1,594,323 trytes |
| ROM | -1,594,323 | centre ± 9,841 | 19,683 trytes |
| Video memory | +1,594,323 | centre ± 88,573 | 177,147 trytes |
| Upper RAM | +4,782,969 | 2,391,485 .. 7,174,453 | 4,782,969 trytes |

Reads from unmapped addresses return 0; writes to unmapped addresses and to the ROM are ignored. By convention negative RAM belongs to the kernel and positive RAM to programs. The small caches do not keep the upper RAM, so with them every access there takes a bus transaction. The loader never hands out address 0, so a null pointer stays invalid.

The addressing forms of the memory instructions (`LD`, `ST`, `LDT`, `STT`, and `IN`, `OUT` for ports):

| Written | Meaning | Instruction chosen |
|---|---|---|
| `[X]` | the address in register `X` | `LD` form R |
| `[X+4]`, `[FP-6]` | register plus a constant (form I: -9,841 .. 9,841; form L: any word) | `LD` form I or L |
| `[label]`, `[1000]` | an absolute address | `LDA`, `STA`, `LDTA`, `STTA` (form L only) |
| `[X]+` | use the address in `X`, then add the size of the access (2 for a word, 1 for a tryte) to `X` | `LDP`, `STP`, `LDTP`, `STTP` |
| `-[X]` | subtract the size from `X` first, then use the new address | `LDM`, `STM`, `LDTM`, `STTM` |
| `PUSH A`, `POP A` | `ST -[SP], A` and `LD A, [SP]+` | `STM`, `LDP` with `SP` |

The assembler picks the shortest instruction that fits from the operands you write (`LD`, `ST`, `LDT`, `STT`); the table of instructions below lists the other names (`LDA`, `LDP`, …) for completeness, and you rarely need to write them. The last two rows are the hardware's stack and walking-pointer forms: one instruction does the memory access and the pointer update.

Jumps, calls and `DJNZ` use **relative** targets: the constant in the instruction is added to the address of the **next** instruction. `JMP [B]` jumps to the address in a register.

## Instruction formats

An instruction is 1, 2 or 3 trytes long. The first tryte always has the same layout, 9 trits from the highest down:

| Trit | 8 | 7 6 5 4 | 3 2 | 1 0 |
|---|---|---|---|---|
| Field | form | op | rd | rs |
| Width | 1 trit | 4 trits | 2 trits | 2 trits |

As a number, the first tryte is `form·6561 + op·81 + rd·9 + rs`, where each field is a signed (balanced) value. `rd` and `rs` are register field values from the table above, or, for jumps, a condition code (see below). The form says how long the instruction is and where its constant comes from:

| Form | Trit 8 | Length | Constant |
|---|---|---|---|
| R (register) | -1 | 1 tryte | none; both operands are registers |
| I (immediate) | 0 | 2 trytes | the second tryte, `imm9`: -9,841 .. 9,841 |
| L (long) | +1 | 3 trytes | the second and third trytes, `imm18`, low tryte first |

So the length is `2 + form`. The arithmetic and logic instructions mean `rd = rd op rs` in form R, and `rd = rs op imm` in forms I and L: three operands, so `ADD A, B, 5` means `A = B + 5`, and the two-operand `ADD A, 5` is written for `A = A + 5`. `CMP` puts its left side in `rs` in forms I and L. Pairs of (op, form) that are not in the table of instructions are illegal and trap (see [Traps and interrupts](#traps-and-interrupts)). A tryte of 0 is op 0 in form I, which is `ILL`, so running into zeroed memory traps at once.

Examples, produced with a throwaway program that assembles each line and prints the trits of its first tryte (`T` is the trit -1):

| Instruction | First tryte | Trits (form, op, rd, rs) | Fields | Constant tryte(s) |
|---|---|---|---|---|
| `MOV A, 15` | 405 | `0` `01TT` `00` `00` | form I, op 5 (`MOV`), rd 0 (`A`), rs 0 | 15 = `000001TT0` |
| `MOV B, 1` | 414 | `0` `01TT` `01` `00` | form I, op 5, rd 1 (`B`) | 1 |
| `MOV C, 18` | 423 | `0` `01TT` `1T` `00` | form I, op 5, rd 2 (`C`) | 18 = `000001T00` |
| `INT 33` | 243 | `0` `0010` `00` `00` | form I, op 3 (`INT`) | 33 |
| `ADD A, B` | -6074 | `T` `01T0` `00` `01` | form R, op 6 (`ADD`), rd 0, rs 1 (`B`) | none |
| `LD A, [SP+2]` | -1138 | `0` `T111` `00` `TT` | form I, op -14 (`LD`), rd 0, rs -4 (`SP`) | 2 |

Decoding `405` by hand: the tryte is 0·6561 + 5·81 + 0·9 + 0 = 405, so the form is I, the op is 5 (`MOV`), and both register fields are 0 (`A`). The first row of the instruction table says `MOV` is op 5, so the instruction is `MOV A, <imm9>`. The second tryte, 15, is the number to move.

## Condition codes

A jump, call, return or `SET` carries a condition in the `rs` field (for `JMP`, `CALL` and `RET` the condition is `rs`; the target register of the register form is `rd`). The condition looks only at `S` and `C`:

| Suffix | Field value | Holds when |
|---|---|---|
| `GE` | -4 | `S` is 0 or +1 |
| `NE` | -3 | `S` is not 0 |
| `LE` | -2 | `S` is 0 or -1 |
| `CC` | -1 | `C` is 0 (no carry) |
| `AL` | 0 | always |
| `CS` | 1 | `C` is not 0 |
| `LT` | 2 | `S` is -1 |
| `EQ` | 3 | `S` is 0 |
| `GT` | 4 | `S` is +1 |

The assembler adds the suffix to the name: `JLT`, `CALLEQ`, `RETLE`, `SETGT`. A plain `JMP`, `CALL` or `RET` is the `AL` form. After `CMP A, B` the flags describe `A - B`, so `JLT` jumps when `A < B`.

## All instructions

The instruction table has **55 entries** (`InstructionSet.All`), including `ILL`. By group: system 8, arithmetic 9, logic 9, multiply, divide, set and consensus 6, control flow 5, memory 16, ports 2. The number in the first column is the `op` field (the four trits 7..4 of the first tryte). `Forms` lists the forms the instruction exists in with their lengths in trytes; the assembler chooses among them from the operands. In the effect column, `a` is the left operand and `src` the second operand (a register or a constant). `S C` in the last column means the instruction sets both; `none` means it leaves the flags alone.

Two things need care. `SHL`, `SHR` and `ROL` look only at the **low three trits of the count**, so a count of 17 is understood as -10 (the assembler warns: `SHL only looks at the low three trits of the count, so 20 means -7.`). And shifts are by trits: `SHL A, 2` multiplies by 3² = 9; `SHR` divides by 3ⁿ and **rounds to the nearest whole number**, not towards minus infinity (100 shifted right by 2 gives 11, -100 gives -11, since 100 / 9 is 11.1).


| Op | Name | Forms (length in trytes) | Written as | Effect | Flags |
|---:|---|---|---|---|---|
| 0 | ILL | none (always illegal) | `ILL` | Traps to vector -1. Every (op, form) pair that is not in this table does the same, so a tryte of 0 (op 0, form I) traps | none |
| 1 | NOP | R 1 | `NOP` | Does nothing for one instruction | none |
| 2 | HLT | R 1 | `HLT` | Stops fetching until an enabled interrupt arrives; the interrupt returns to the next instruction. Ordinary programs: trap -3 | none |
| 3 | INT | I 2 | `INT 33` | Traps to vector `imm9`, which must be 1 to 40. EPC is the address of the next instruction | none |
| 4 | RETI | R 1 | `RETI` | `PC = EPC`, `FLAGS = EFL`, so the mode too. Ordinary programs: trap -3 | all four, from EFL |
| -1 | SEI | R 1 | `EI`, `DI` | Sets the interrupt flag I to the low trit of the rs field (`EI` is +1, `DI` is -1). Ordinary programs: trap -3 | I |
| -2 | MFS | R 1 | `MFS A, EPC` | `rd = special[rs]` | none |
| -3 | MTS | R 1 | `MTS IVEC, A` | `special[rs] = rd`. Ordinary programs: trap -3 | none for most (FLAGS: all) |
| 5 | MOV | R 1 I 2 L 3 | `MOV A, B`<br>`MOV A, 5` | `rd = src` | none |
| 6 | ADD | R 1 I 2 L 3 | `ADD A, B`<br>`ADD A, 5`<br>`ADD A, B, 5` | `rd = a + src` | S C |
| 7 | SUB | R 1 I 2 L 3 | `SUB A, B`<br>`SUB A, 5`<br>`SUB A, B, 5` | `rd = a - src` | S C |
| 8 | ADC | R 1 I 2 L 3 | `ADC A, B`<br>`ADC A, 5`<br>`ADC A, B, 5` | `rd = a + src + C` | S C |
| 9 | SBB | R 1 I 2 L 3 | `SBB A, B`<br>`SBB A, 5`<br>`SBB A, B, 5` | `rd = a - src + C`; a borrow is a carry of -1 | S C |
| 10 | CMP | R 1 I 2 L 3 | `CMP A, B`<br>`CMP A, 5` | Sets the flags of `a - src`, changes no register | S C |
| 11 | NEG | R 1 | `NEG A`<br>`NEG A, B` | `rd = -rs` (every trit inverted) | S, C=0 |
| 12 | ABS | R 1 | `ABS A`<br>`ABS A, B` | `rd = abs(rs)` | S, C=0 |
| 13 | SGN | R 1 | `SGN A`<br>`SGN A, B` | `rd = -1, 0 or 1` by the sign of rs | S, C=0 |
| 14 | AND | R 1 I 2 L 3 | `AND A, B`<br>`AND A, 5`<br>`AND A, B, 5` | Tritwise minimum | S, C=0 |
| 15 | OR | R 1 I 2 L 3 | `OR A, B`<br>`OR A, 5`<br>`OR A, B, 5` | Tritwise maximum | S, C=0 |
| 16 | XOR | R 1 I 2 L 3 | `XOR A, B`<br>`XOR A, 5`<br>`XOR A, B, 5` | Tritwise sum modulo 3, no carry | S, C=0 |
| 17 | MSK | R 1 I 2 L 3 | `MSK A, B`<br>`MSK A, 5`<br>`MSK A, B, 5` | Tritwise product: a mask trit 1 keeps, 0 clears, -1 negates | S, C=0 |
| 18 | SHL | R 1 I 2 | `SHL A, B`<br>`SHL A, 2`<br>`SHL A, B, 2` | Shift left by n trits (multiply by 3^n); n is the low 3 trits of src, a negative n shifts right | S, C=0 |
| 19 | SHR | R 1 I 2 | `SHR A, B`<br>`SHR A, 2`<br>`SHR A, B, 2` | Shift right by n trits, dropping low trits, which rounds to nearest | S, C=0 |
| 20 | ROL | R 1 I 2 | `ROL A, B`<br>`ROL A, 2`<br>`ROL A, B, 2` | Rotate left by n trits within the 18 | S, C=0 |
| 21 | NTI | R 1 | `NTI A`<br>`NTI A, B` | `+` where rs is `-`, else `-`, in all 18 trits | S, C=0 |
| 22 | PTI | R 1 | `PTI A`<br>`PTI A, B` | `-` where rs is `+`, else `+`, in all 18 trits | S, C=0 |
| 23 | MUL | R 1 I 2 L 3 | `MUL A, B`<br>`MUL A, 5`<br>`MUL A, B, 5` | Low word of `a * src` | S as defined; C = sign of the high word |
| 24 | MULH | R 1 I 2 L 3 | `MULH A, B`<br>`MULH A, 5`<br>`MULH A, B, 5` | High word of `a * src` | S, C=0 |
| 25 | DIV | R 1 I 2 L 3 | `DIV A, B`<br>`DIV A, 5`<br>`DIV A, B, 5` | `a / src`, truncated toward zero. Division by zero traps to vector -2 and leaves rd unchanged | S, C=0 |
| 26 | MOD | R 1 I 2 L 3 | `MOD A, B`<br>`MOD A, 5`<br>`MOD A, B, 5` | Remainder, with the sign of the dividend. Division by zero traps to vector -2 | S, C=0 |
| 27 | SET | R 1 | `SETLT A` and one per condition | `rd = 1` if the condition holds on the current flags, else 0 | none |
| 28 | CNS | R 1 I 2 L 3 | `CNS A, B`<br>`CNS A, 5`<br>`CNS A, B, 5` | Tritwise consensus: the trit where both agree, else 0 | S, C=0 |
| 31 | DOT | R 1 I 2 L 3 | `DOT A, B`<br>`DOT A, 5`<br>`DOT A, B, 5` | Sum of the 18 tritwise products, -18 to 18: a sum with weights of -1, 0 and +1 | none |
| 33 | MULW | R 1 | `MULW A, B` | `rd * rs`, both words: the low one goes to rd, the high one to rs | S of the high word, C=0 |
| 35 | DIVM | R 1 | `DIVM A, B` | `rs / rd`: the quotient goes to rd, the remainder to rs. Division by zero traps to vector -2 | S of the remainder, C=0 |
| -5 | JMP | R 1 I 2 L 3 | `JMP label`<br>`JMP [B]` | If cc holds: `PC = register rd` (form R) or `next + imm` | none |
| -6 | CALL | R 1 I 2 L 3 | `CALL label`<br>`CALL [B]` | If cc holds: pushes the next PC, then jumps like JMP | none |
| -7 | RET | R 1 | `RET` | If cc holds: pops PC | none |
| -8 | BR3 | L 3 | `BR3 less, greater` | S is -: `next + first imm tryte`; S is +: `next + second imm tryte`; S is 0: falls through | none |
| -9 | DJNZ | I 2 L 3 | `DJNZ B, label` | `rd = rd - 1`; if rd is not 0, jumps to `next + imm` | none |
| -14 | LD | R 1 I 2 L 3 | `LD A, [X]`<br>`LD A, [X+4]`<br>`LD A, [label]`<br>`LD A, [X]+`<br>`LD A, -[X]` | `rd = word at [rs + imm]` | none |
| -15 | ST | R 1 I 2 L 3 | `ST [X], A`<br>`ST [X+4], A`<br>`ST [label], A`<br>`ST [X]+, A`<br>`ST -[X], A` | `word at [rs + imm] = rd` | none |
| -16 | LDT | R 1 I 2 L 3 | `LDT A, [X]`<br>`LDT A, [X+4]`<br>`LDT A, [label]`<br>`LDT A, [X]+`<br>`LDT A, -[X]` | `rd = tryte at [rs + imm]`, upper trits 0 | none |
| -17 | STT | R 1 I 2 L 3 | `STT [X], A`<br>`STT [X+4], A`<br>`STT [label], A`<br>`STT [X]+, A`<br>`STT -[X], A` | `tryte at [rs + imm] = low tryte of rd` | none |
| -18 | LDA | L 3 | `LDA A, [label]` | `rd = word at [imm18]`; written `LD A, [label]` | none |
| -19 | STA | L 3 | `STA [label], A` | `word at [imm18] = rd`; written `ST [label], A` | none |
| -20 | LDTA | L 3 | `LDTA A, [label]` | `rd = tryte at [imm18]`; written `LDT A, [label]` | none |
| -21 | STTA | L 3 | `STTA [label], A` | `tryte at [imm18] = rd`; written `STT [label], A` | none |
| -22 | SWP | R 1 I 2 L 3 | `SWP A, [X]`<br>`SWP A, [X+4]` | `rd` and the `word at [rs + imm]` change places, in one step | none |
| -23 | LDP | R 1 | `LDP A, [X]` | `rd = word at [rs]; rs += 2`; `POP rd` is `LDP rd, [SP]` | none |
| -24 | STP | R 1 | `STP [X], A` | `word at [rs] = rd; rs += 2` | none |
| -25 | LDM | R 1 | `LDM A, [X]` | `rs -= 2; rd = word at [rs]` | none |
| -26 | STM | R 1 | `STM [X], A` | `rs -= 2; word at [rs] = rd`; `PUSH rd` is `STM [SP], rd` | none |
| -27 | LDTP | R 1 | `LDTP A, [X]` | Tryte form of LDP, step 1 | none |
| -28 | STTP | R 1 | `STTP [X], A` | Tryte form of STP, step 1 | none |
| -29 | LDTM | R 1 | `LDTM A, [X]` | Tryte form of LDM, step 1 | none |
| -30 | STTM | R 1 | `STTM [X], A` | Tryte form of STM, step 1 | none |
| -32 | IN | R 1 I 2 | `IN A, 27`<br>`IN A, [B]` | `rd = port[rs]` or `port[imm9]` | none |
| -33 | OUT | R 1 I 2 | `OUT 99, A`<br>`OUT [B], A` | `port[rs] = rd` or `port[imm9] = rd` | none |


### Examples with results

Each row is a short program, assembled and run from reset. The result column lists the registers and flags the example is about. `ROL A, -1` rotates right by one trit: the lowest trit of `0t1T` (the number 2, trits `1T`) moves to the top.

| Name | Example | Result |
|---|---|---|
| SEI | `EI` | I=+ |
| SEI | `DI` | I=- |
| MFS | `MOV A, 5; MTS SCR0, A; MFS B, SCR0` | B=5 |
| MTS | `MOV A, 5; MTS SCR0, A; MFS B, SCR0` | B=5 |
| MOV | `MOV A, 42; MOV B, A` | A=42, B=42 |
| MOV | `MOV X, 100000` | X=100000 |
| ADD | `MOV A, 5; MOV B, 7; ADD A, B` | A=12, S=+, carry=0 |
| ADD | `MOV B, 100; ADD A, B, 23` | A=123, S=+, carry=0 |
| ADD | `MOV A, 193710244; ADD A, 1` | A=-193710244, S=+, carry=+ |
| SUB | `MOV A, 5; SUB A, 7` | A=-2, S=-, carry=0 |
| ADC | `MOV A, 193710244; ADD A, 1; MOV B, 10; ADC B, 3` | B=14, carry=0 |
| SBB | `MOV A, -193710244; SUB A, 1; MOV B, 10; SBB B, 3` | B=6, carry=0 |
| CMP | `MOV A, 3; CMP A, 5` | A=3, S=-, carry=0 |
| NEG | `MOV B, 5; NEG A, B` | A=-5, B=5, S=- |
| ABS | `MOV A, -7; ABS A` | A=7, S=+ |
| SGN | `MOV A, -7; SGN B, A` | B=-1, S=- |
| AND | `MOV A, 0t11T; AND A, 0t1T1` | A=5 (0t1TT) |
| OR | `MOV A, 0t11T; OR A, 0t1T1` | A=13 (0t111) |
| XOR | `MOV A, 0t11T; XOR A, 0t1T1` | A=-9 (0tT00) |
| MSK | `MOV A, 0t111; MSK A, 0t1T0` | A=6 (0t1T0) |
| SHL | `MOV A, 5; SHL A, 2` | A=45 |
| SHL | `MOV A, 5; MOV B, 2; SHL A, B` | A=45 |
| SHR | `MOV A, 100; SHR A, 2` | A=11 |
| SHR | `MOV A, -100; SHR A, 2` | A=-11 |
| ROL | `MOV A, 0t1T; ROL A, -1` | A=-129140162 (0tT00000000000000001) |
| NTI | `MOV A, 0t1T0; NTI A` | A=-193710238 (0tTTTTTTTTTTTTTTTT1T) |
| PTI | `MOV A, 0t1T0; PTI A` | A=193710226 (0t111111111111111T11) |
| MUL | `MOV A, 1000; MUL A, 3000` | A=3000000, S=+, carry=0 |
| MUL | `MOV A, 100000; MUL A, 100000` | A=-72932714, S=+, carry=+ |
| MULH | `MOV A, 100000; MULH A, 100000` | A=26 |
| DIV | `MOV A, -7; DIV A, 2` | A=-3 |
| MOD | `MOV A, -7; MOD A, 2` | A=-1 |
| SET | `MOV A, 3; CMP A, 5; SETLT B; SETGT C` | B=1, C=0 |
| CNS | `MOV A, 0t11T; CNS A, 0t1T1` | A=9 (0t100) |
| DOT | `MOV A, 0t11T; DOT A, 0t1T1` | A=-1 (1 - 1 - 1) |
| MULW | `MOV A, 100000; MOV B, 100000; MULW A, B` | A=-72932714, B=26 |
| DIVM | `MOV A, 10; MOV B, 1234; DIVM A, B` | A=123, B=4 |
| JMP | `MOV A, 1; JMP skip; MOV A, 2; skip: NOP` | A=1 |
| CALL | `CALL f; JMP done; f: MOV A, 7; RET; done: NOP` | A=7, SP=60000 |
| RET | `CALL f; JMP done; f: MOV A, 7; RET; done: NOP` | A=7 |
| BR3 | `MOV A, 3; CMP A, 5; BR3 less, more; MOV B, 0; JMP end; less: MOV B, -1; JMP end; more: MOV B, 1; end: NOP` | B=-1 |
| DJNZ | `MOV A, 0; MOV B, 5; again: ADD A, 2; DJNZ B, again` | A=10, B=0 |
| LD | `MOV X, 3000; MOV A, 123456; ST [X+4], A; LD B, [X+4]` | B=123456, [3004]=123456 |
| ST | `MOV X, 3000; MOV A, 123456; ST [X+4], A` | [3004]=123456 |
| LDT | `MOV X, 3000; MOV A, 123456; ST [X], A; LDT B, [X]` | B=5358 |
| STT | `MOV X, 3000; MOV A, 123456; STT [X], A` | tryte[3000]=5358 |
| LDA | `MOV A, 55; ST [4000], A; LD B, [4000]` | B=55, [4000]=55 |
| STA | `MOV A, 55; ST [4000], A` | [4000]=55 |
| LDTA | `MOV A, 66; STT [4000], A; LDT B, [4000]` | B=66, tryte[4000]=66 |
| STTA | `MOV A, 66; STT [4000], A` | tryte[4000]=66 |
| SWP | `MOV X, 3000; MOV A, 9; ST [X], A; MOV B, 5; SWP B, [X]` | B=9, [3000]=5 |
| LDP | `MOV X, 3000; MOV A, 9; ST [X], A; LD B, [X]+` | B=9, X=3002 |
| STP | `MOV X, 3000; MOV A, 9; ST [X]+, A` | X=3002, [3000]=9 |
| LDM | `MOV X, 3000; MOV A, 9; ST [X], A; ADD X, 2; LD B, -[X]` | B=9, X=3000 |
| STM | `MOV X, 3002; MOV A, 9; ST -[X], A` | X=3000, [3000]=9 |
| STM | `MOV A, 9; PUSH A` | SP=59998, [59998]=9 |
| LDTP | `MOV X, 3000; MOV A, 9; STT [X], A; LDT B, [X]+` | B=9, X=3001 |
| STTP | `MOV X, 3000; MOV A, 9; STT [X]+, A` | X=3001, tryte[3000]=9 |
| LDTM | `MOV X, 3000; MOV A, 9; STT [X], A; ADD X, 1; LDT B, -[X]` | B=9, X=3000 |
| STTM | `MOV X, 3001; MOV A, 9; STT -[X], A` | X=3000, tryte[3000]=9 |
| IN | `IN A, 103` | A=5000 |
| OUT | `MOV A, 1234; OUT 19, A; IN B, 19` | B=1234 |

Instructions that have no row above, because their effect is a change of control rather than a value, were checked with a separate program (shown at the end of this page):

| Instruction | Observed |
|---|---|
| `NOP` | Does nothing |
| `ILL`, and every unlisted (op, form) pair | Traps to vector -1; `EPC` is the address of the instruction itself (the test used `.tryte 0`) |
| `HLT` | The machine model stopped with the reason `Halted` |
| `INT 5` | Trapped to vector 5, whose slot is at `IVEC + 45`; `CAUSE` read back 5 and `EPC` was the instruction after `INT` |
| `DIV A, Y` with `Y` = 0 | Trapped to vector -2; `CAUSE` read -2, `EPC` was the `DIV` itself, `A` stayed 10 |
| `RETI` | Resumed at `EPC` (which the handler had moved forward by one tryte to skip the faulting instruction) |
| `MTS FLAGS, A` with `A` = 13 | `S` = +, `C` = +, `I` = + (13 is `0t111`, so `M` becomes 0) |

## Assembler names that are not instructions

The assembler accepts more names than the table has entries. They are the same instructions under a friendlier name, or one instruction per condition:

| Name | Stands for |
|---|---|
| `SETLT`, `SETEQ`, … (9) | `SET` with the condition in the `rs` field. `SETLT B` puts 1 into `B` if `S` is -1, else 0 |
| `JLT`, `JEQ`, `JGT`, `JGE`, `JNE`, `JLE`, `JCS`, `JCC`, `JAL` | `JMP` with a condition |
| `CALLLT`, … and `RETLT`, … | `CALL` and `RET` with a condition (`RETLE` returns only if `S` is 0 or -1) |
| `EI`, `DI` | `SEI` with `rs` +1 and -1 |
| `PUSH r`, `POP r` | `STM` and `LDP` with `SP` |
| `TST r` | `AND r, r`: sets `S` from `r` and changes nothing else |

When you write a name from another processor, the assembler says what to write instead. `INC` gives `Unknown instruction INC. Here it is ADD A, 1.`; `JZ` and `BEQ` give `JEQ`; `JNZ` and `BNE` give `JNE`; `JSR` gives `CALL`; `RTS` gives `RET`; `IRET` gives `RETI`; `HALT` gives `HLT`; `LDI` gives `MOV`; `STI` and `CLI` give `EI` and `DI`; `DB`, `DW` and `ORG` give `.tryte`, `.word` and `.org`.

## Special registers

`MFS rd, name` reads a special register and `MTS name, rs` writes one. They are not memory and have no addresses; the names stand for field values.

| Name | Field value | Meaning | Writable |
|---|---|---|---|
| `FLAGS` | 0 | `S`, `C`, `I`, `M` (trits 0, 1, 2, 3) | yes |
| `EPC` | 1 | Where `RETI` returns to | yes |
| `EFL` | 2 | The flags saved by the trap | yes |
| `IVEC` | 3 | Base of the vector table. The low 6 trits are forced to 0, so it is a multiple of 729 | yes |
| `CFG` | 4 | Processor features, see below | yes |
| `CYC` | -1 | Cycle counter | no |
| `CAUSE` | -2 | Read: the number of the last trap (trits 0 to 3) and the page of the last refused access (trits 6 to 17). Written: an entry for the page guard | yes, but the register itself does not change |
| `SCR0`, `SCR1` | -3, -4 | Two scratch registers for handlers | yes |

Run: `MOV A, 1000; MTS IVEC, A; MFS B, IVEC` reads back **729**. `MOV A, 121; MTS CFG, A; MFS D, CFG` reads back 121. A write to `CAUSE` does not change what a read gives; it enters a page in the page guard (see below). `CYC` can be read at any time; `os/samples/SPEED.C` uses it to measure the features.

`CFG` switches the features of the processor, one trit each. The first five change speed, never results:

| `CFG` trit | Value | Feature |
|---|---|---|
| 0 | 1 | `PIPE`: pipelining |
| 1 | 3 | `FWD`: forwarding |
| 2 | 9 | `BP`: branch prediction |
| 3 | 27 | `ICACHE`: instruction cache |
| 4 | 81 | `DCACHE`: data cache |
| 5 | 243 | `GUARD`: the page guard checks loads and stores of programs that are not in mode -1 |

All on is 1 + 3 + 9 + 27 + 81 = **121**, which is the default of the machine model. The board has switches for these five trits only; `GUARD` is 0 after a reset, and TernDOS turns it on when it starts. A +1 in trit 8 flushes both caches; that trit is not stored. [optimising-by-hand.md](optimising-by-hand.md) measures what each switch buys.

## Modes and the page guard

The mode `M` is the top trit of `FLAGS`.

| `M` | Name | Instructions | Memory, when `GUARD` is on |
|---|---|---|---|
| -1 | kernel | all | all |
| 0 | trusted program | all | through the page guard |
| +1 | ordinary program | not `HLT`, `RETI`, `EI`, `DI`, `MTS`, `IN`, `OUT`: these trap to vector -3 | through the page guard |

A page is 729 trytes. Page p is the addresses 729p - 364 to 729p + 364, so its number is trits 6 to 17 of the address. The page guard holds 27 entries, nine sets of three. The low 2 trits of the page number choose the set, and the page may stand in any of its three entries. An entry holds the page number and a right: +1 for read and write, 0 for read only. `MTS CAUSE, r` with `r` = 729 * page + right writes an entry; with a right of -1 it empties all entries. (The [large page guard](../hardware/processor.md#usual-and-large-page-guard) is an option with 81 entries: 27 sets, chosen by the low 3 trits.) The processor chooses which of the three entries of the set is written: the three take turns.

With `M` not -1 and `GUARD` on, every load and store looks at the three entries of the set. A word belongs to the page of its first tryte. Instruction fetches are not checked. If none of them holds the page, the access traps to vector -4. A store to a page that is read only traps to vector -5. A refused access reaches no cache and no bus, changes no register (also not the pointer of `PUSH`, `POP` or a postincrement), and takes one cycle in the Memory stage. `CAUSE` then holds the vector number and the page of the access.

TernDOS fills the entries when an access is refused; a program does not do that itself. [../hardware/processor.md](../hardware/processor.md) shows the circuit.

## Traps and interrupts

On a trap with vector `n`, the processor stores the return address in `EPC`, the flags in `EFL` and `n` in `CAUSE`, sets `I` and `M` to -1 and jumps to `IVEC + 9n`. Each vector slot is 9 trytes, enough for one long jump.

| Vector | Cause | `EPC` points to |
|---|---|---|
| -1 | illegal instruction | the instruction itself |
| -2 | division by zero (`DIV`, `MOD`) | the instruction itself |
| -3 | an instruction that an ordinary program may not use | the instruction itself |
| -4 | the page guard has no entry for the page | the load or store itself |
| -5 | a store to a page that is only for reading | the store itself |
| -10 - line | hardware interrupt on line 0 to 8 (timer, keyboard, disk, mouse, host bridge, serial port, network, two spare) | the next instruction to run |
| 1 to 40 | `INT n` | the instruction after `INT` |

An interrupt is taken between two instructions, when `I` is +1. `RETI` sets `PC` to `EPC` and `FLAGS` to `EFL`, so the mode of the program that was interrupted comes back. TernDOS uses `INT 33` for system calls ([../os/system-calls.md](../os/system-calls.md)).

The trap test. The handlers sit in vector slots placed with `.org`, which is allowed only in absolute builds (the test harness assembles at address 1000):

```asm
; vectors: slot n at IVEC + 9n.  IVEC = 2187
_start: MOV   A, 2187
        MTS   IVEC, A
        MFS   B, IVEC
        INT   5
        MFS   C, CAUSE
        MFS   X, EPC
        ADD   E, 1
        .tryte 0                ; an illegal instruction
        MOV   A, 10
        MOV   Y, 0
        DIV   A, Y              ; division by zero
        MFS   Y, CAUSE
        HLT
        .org  2187 - 18         ; vector -2 (divide by zero): skip the DIV
        MFS   D, EPC
        ADD   D, 1
        MTS   EPC, D
        MOV   E, 55
        RETI
        .org  2187 - 9          ; vector -1 (illegal): skip the instruction
        MFS   D, EPC
        ADD   D, 1
        MTS   EPC, D
        RETI
        .org  2187 + 45         ; vector 5 (INT 5)
        MOV   E, 99
        RETI
```

Result of the run:

```text
A=10  B=2187  C=5  D=1016  EPC=1016  CAUSE=-2  I=-  IVEC=2187
stop=Halted instructions=24 cycles=86 cpi=3.583
```

`B` is `IVEC`, `C` is `CAUSE` after `INT 5`, `A` is still 10 (the divide left its destination alone), `CAUSE` ends at -2, and `I` is -1 because the last trap handler's `RETI` restored the flags that were saved when the trap began.

## Where to go next

- [assembler.md](assembler.md): how to write these instructions in a program.
- [optimising-by-hand.md](optimising-by-hand.md): what each instruction costs.
- [file-formats.md](file-formats.md): how the instructions end up in an `.EXE`.
