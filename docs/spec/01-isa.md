# 01. The T18 instruction set

This is a contract. `src/TernarySim.Isa` is its executable form; if the two disagree, fix the disagreement, do not work around it.

## Numbers

- A **trit** is -1, 0 or +1. In text it is written `T`, `0`, `1`; in the UI `-`, `0`, `+`.
- A **tryte** is 9 trits: -9841 to +9841. It is the unit of memory.
- A **word** is 18 trits: -193,710,244 to +193,710,244. It is the register and address size. Each register is two trytes, the way a Z80 pairs 8-bit registers.
- Balanced ternary has no separate unsigned type. Widening a number means padding with zeros. Negating it means inverting every trit.
- Words are stored **low tryte first**, at any address. There is no alignment rule.
- Base-27 text (3 trits per digit) uses `M N P Q R S T U V W X Y Z` for -13 to -1, then `0` to `9`, then `A B C D` for 10 to 13.
- Literals: `42`, `-42`, `0t1T0` (or with signs as digits, `0t+-0`; only in a literal that starts with one, so that `0t1-1` is a subtraction), `0z01M`, `0x1F`.

## Registers

| Field value | -4 | -3 | -2 | -1 | 0 | 1 | 2 | 3 | 4 |
|---|---|---|---|---|---|---|---|---|---|
| Register | SP | FP | Y | X | A | B | C | D | E |

PC is separate. FLAGS holds four trits: trit 0 = S (sign), trit 1 = C (carry), trit 2 = I (interrupts enabled when +), trit 3 = M (mode: - kernel, 0 trusted program, + ordinary program; see "Modes and the page guard").

**S is the sign of the exact result**, before wrapping: S = C when C is not 0, otherwise the sign of the 18-trit result. A comparison is therefore always right, even when the subtraction overflows. Carry and overflow are the same event in balanced ternary, so there is no separate overflow flag.

## Instruction format

The first tryte holds everything except immediates:

| Trits | 8 | 7..4 | 3..2 | 1..0 |
|---|---|---|---|---|
| Field | form | op (-40..40) | rd | rs |

`tryte = form*6561 + op*81 + rd*9 + rs`

| form | Name | Length | Operands |
|---|---|---|---|
| - | R | 1 tryte | registers only |
| 0 | I | 2 trytes | imm9 = next tryte |
| + | L | 3 trytes | imm18 = next two trytes, low first |

Length = 2 + form, so the next instruction is at PC + 2 + form.

**ALU operands.** Form R: `rd = rd op rs`. Forms I and L: `rd = rs op imm` (three operands).

Unused fields must be encoded as 0 and are ignored by the hardware. An (op, form) pair not listed below is illegal and traps to vector -1. A tryte of 0 is op 0 form I, so running into cleared memory traps.

## Condition codes (cc, carried in the rs field)

| cc | -4 | -3 | -2 | -1 | 0 | 1 | 2 | 3 | 4 |
|---|---|---|---|---|---|---|---|---|---|
| Name | GE | NE | LE | CC | AL | CS | LT | EQ | GT |
| True when | S≠- | S≠0 | S≠+ | C=0 | always | C≠0 | S=- | S=0 | S=+ |

High trit + means "S equals the low trit"; high trit - means "S differs from the low trit"; high trit 0 covers always and carry.

## Operations

`a` and `src` are the ALU operands as defined above. "Flags" lists what is updated.

### System (op -4..4)
| op | Name | Forms | Action |
|---|---|---|---|
| 0 | ILL | any | trap -1 |
| 1 | NOP | R | nothing |
| 2 | HLT | R | wait for an enabled interrupt; it returns to the next instruction |
| 3 | INT | I | trap to vector imm9 (1..40; only the low 4 trits count) |
| 4 | RETI | R | PC = EPC, FLAGS = EFL |
| -1 | SEI | R | I = low trit of the rs field. `EI` is +1, `DI` is -1 |
| -2 | MFS | R | rd = special[rs] |
| -3 | MTS | R | special[rs] = rd |

### Arithmetic (5..13)
| op | Name | Forms | Action | Flags |
|---|---|---|---|---|
| 5 | MOV | R I L | rd = src | none |
| 6 | ADD | R I L | rd = a + src | S C |
| 7 | SUB | R I L | rd = a - src | S C |
| 8 | ADC | R I L | rd = a + src + C | S C |
| 9 | SBB | R I L | rd = a - src + C (the borrow is a negative carry) | S C |
| 10 | CMP | R I L | flags of a - src | S C |
| 11 | NEG | R | rd = -rs (every trit inverted) | S, C=0 |
| 12 | ABS | R | rd = abs(rs) | S, C=0 |
| 13 | SGN | R | rd = sign of rs as -1, 0, 1 | S, C=0 |

### Logic (14..22, 28..31), tritwise
| op | Name | Forms | Action | Flags |
|---|---|---|---|---|
| 14 | AND | R I L | minimum | S, C=0 |
| 15 | OR | R I L | maximum | S, C=0 |
| 16 | XOR | R I L | sum modulo 3, no carry | S, C=0 |
| 17 | MSK | R I L | product. A mask trit of 1 keeps, 0 clears, -1 negates | S, C=0 |
| 18 | SHL | R I | shift left by n | S, C=0 |
| 19 | SHR | R I | shift right by n | S, C=0 |
| 20 | ROL | R I | rotate left by n | S, C=0 |
| 21 | NTI | R | + where rs is -, else - | S, C=0 |
| 22 | PTI | R | - where rs is +, else + | S, C=0 |
| 28 | CNS | R I L | consensus: the trit where both agree, else 0 | S, C=0 |
| 31 | DOT | R I L | sum of the 18 tritwise products, -18 to 18 | unchanged |
| 29 | DAA | R | decimal adjust after ADD or ADC of coded decimal numbers with the same sign | S, C |
| 30 | DAS | R | decimal adjust after their sum with different signs, or after SUB with the same sign | S, C |

**DOT (2026-12-31)** is a sum with weights of -1, 0 and +1: with 18 values in one word and 18 weights in the other, each value is added, left out or subtracted. Execute multiplies trit by trit, as for MSK, and a tree of adders in the Memory stage sums up. So DOT takes one cycle, the next instruction waits one more if it needs rd, and S and C, which are settled in Execute, stay as they are. Values of several trits are handled place by place: the sum over place p times 3^p. The sum of the trits of a word is DOT with 0t111111111111111111.

The shift count n is the low 3 trits of src (-13..13). A negative count shifts the other way. Shifting right drops low trits, which **rounds to nearest**.

**Decimal adjust (2026-12-25).** A coded decimal number (`09-packed-text.md`) has six digits of three trits, all with the sign of the number. ADD does not know that, so 7 + 5 leaves 12 in one place. DAA and DAS take rs as such a raw result and put the right number into rd. They **read the S flag** of the instruction before, which must be the exact sign of the raw sum or difference; so nothing that changes S may stand between. The rule, for the raw word times that sign, from the lowest digit up:

- DAA: a digit that is negative, or that is 10 or more together with the carry from below, becomes 10 less (modulo 27) and carries 1.
- DAS: a digit that is negative together with the borrow from below becomes 10 more and borrows 1.

The digits get the sign back. C is the seventh digit, with the sign; S is C, or the sign of the result when C is 0. `ADD, DAA, ADC, DAA` adds numbers of several words. A difference of several words is a sum with the nine's complement, `0z999999 - b`, and a carry of 1 to begin with, because the sign of the whole number is not known at the lowest word.

### Multiply, divide, set (23..27, 33, 35)
| op | Name | Forms | Action | Flags |
|---|---|---|---|---|
| 23 | MUL | R I L | low word of a × src | C = sign of the high word, S as defined |
| 24 | MULH | R I L | high word of a × src | S, C=0 |
| 25 | DIV | R I L | a / src, truncated toward zero | S, C=0 |
| 26 | MOD | R I L | remainder, sign of the dividend | S, C=0 |
| 27 | SET | R | rd = 1 if cc(rs) else 0 | none |
| 33 | MULW | R | rd = low word of rs × rd, rs = high word | S of the high word, C=0 |
| 35 | DIVM | R | rd = rs / rd, truncated toward zero; rs = the remainder, sign of the dividend | S of the remainder, C=0 |

DIV, MOD and DIVM by zero trap to vector -2; the registers are unchanged.

**Two results (2026-12-31).** The lowest two trits of 33 and 35 are those of MULH and MOD, so the multiplier takes the two for these without a gate more. MULW and DIVM do one calculation of 20 cycles and keep what MUL and MULH, or DIV and MOD, would have to work out twice. The dividend stands in rs and the divisor in rd, the other way round than for DIV: the second write port of the register file writes the register that operand A came from, as LDP does with its stepped address, and here that is rs. The result in rd takes the way of a loaded word, so the next instruction waits one cycle if it needs rd, but not if it needs rs. If rd and rs are the same register, the result for rd wins. S = 0 means for MULW that the product fits into one word, and for DIVM that nothing is left over.

### Control flow (-5..-9)
Relative targets are measured from the **next** instruction.

| op | Name | Forms | Action |
|---|---|---|---|
| -5 | JMP | R I L | if cc(rs): PC = register rd (R) or next + imm (I, L) |
| -6 | CALL | R I L | if cc(rs): push next PC, then jump as JMP |
| -7 | RET | R | if cc(rs): pop PC |
| -8 | BR3 | L | S=-: next + first imm tryte. S=+: next + second imm tryte. S=0: fall through |
| -9 | DJNZ | I L | rd = rd - 1; if rd ≠ 0 jump to next + imm. Flags unchanged |

A conditional CALL or RET that is not taken does not touch the stack. `CALL SP` jumps to the value SP had before the push.

### Memory (-14..-30). None of these change flags
| op | Name | Forms | Action |
|---|---|---|---|
| -14 | LD | R I L | rd = word at [rs + imm] |
| -15 | ST | R I L | word at [rs + imm] = rd |
| -16 | LDT | R I L | rd = tryte at [rs + imm] (upper trits 0) |
| -17 | STT | R I L | tryte at [rs + imm] = low tryte of rd |
| -18 | LDA | L | rd = word at [imm18] |
| -19 | STA | L | word at [imm18] = rd |
| -20 | LDTA | L | rd = tryte at [imm18] |
| -21 | STTA | L | tryte at [imm18] = rd |
| -22 | SWP | R I L | the word at [rs + imm] and rd change places, in one step |
| -23 | LDP | R | rd = word at [rs]; rs += 2. `POP rd` is LDP rd,[SP] |
| -24 | STP | R | word at [rs] = rd; rs += 2 |
| -25 | LDM | R | rs -= 2; rd = word at [rs] |
| -26 | STM | R | rs -= 2; word at [rs] = rd. `PUSH rd` is STM [SP],rd |
| -27 | LDTP | R | tryte form of LDP, step 1 |
| -28 | STTP | R | tryte form of STP, step 1 |
| -29 | LDTM | R | tryte form of LDM, step 1 |
| -30 | STTM | R | tryte form of STM, step 1 |

If rd and rs are the same register: loads keep the loaded value; stores write the value from before the step.

**SWP is one step.** It reads the word and writes the old rd to the same place, and nothing comes in between: an interrupt is taken before or after it, and no other bus master gets the bus between the read and the write. The read always goes to memory, also when the data cache is on and holds the word; the write updates the cache as every store does. So SWP takes two bus accesses. The page guard asks for the right to write. A refused SWP has read nothing and changed nothing.

### Ports (-32, -33)
| op | Name | Forms | Action |
|---|---|---|---|
| -32 | IN | R I | rd = port[rs] or port[imm9] |
| -33 | OUT | R I | port[rs] or port[imm9] = rd |

## Special registers (MFS / MTS)

| Index | Name | Access | Meaning |
|---|---|---|---|
| 0 | FLAGS | rw | S, C, I, M |
| 1 | EPC | rw | return address of the last trap |
| 2 | EFL | rw | FLAGS at the last trap |
| 3 | IVEC | rw | vector base; its low 6 trits are forced to 0 |
| 4 | CFG | rw | trit 0 PIPE, 1 FWD, 2 BP, 3 ICACHE, 4 DCACHE, 5 GUARD, 6 MAP: + is on. Writing + to trit 8 empties both caches and is not stored |
| -1 | CYC, FRAME | rw | read: the cycle counter, low word. Written: FRAME, the frame number (low 12 trits) that every entry written into the page guard afterwards takes. It cannot be read back; a reset sets it to 0 |
| -2 | CAUSE | rw | read: trits 0..3 the vector number of the last trap, trits 6..17 the page of the last refused access. Written: an entry for the page guard; the register itself stays as it is |
| -3 | SCR0 | rw | scratch for the kernel |
| -4 | SCR1 | rw | scratch for the kernel |

FLAGS and EFL have 4 trits and CFG has 7; the others read as 0. Until 2026-12-26 writes to CYC were ignored. The board has switches for the first five trits of CFG only; GUARD and MAP are 0 after a reset.

## Modes and the page guard

M decides what a program may do. Every trap sets it to -; RETI and `MTS FLAGS` restore or set it.

| M | Instructions | Memory, when GUARD is on |
|---|---|---|
| - kernel | all | all |
| 0 trusted | all | through the page guard |
| + ordinary | not HLT, RETI, EI, DI, MTS, IN, OUT: these trap to vector -3 | through the page guard |

A page is 729 trytes; page p is the addresses 729p - 364 .. 729p + 364, so its number is trits 6..17 of the address. The page guard holds 27 entries, nine sets of three. The low 2 trits of the page number choose the set, and the page may stand in any of its three entries. An entry holds the page number and a right: + read and write, 0 read only. `MTS CAUSE, r` with r = 729 * page + right writes an entry; with right = - it empties all 27. One trit for the whole guard, NEXT, says which of the three it is. Every entry written moves it on, from - to 0 to + to -; a reset sets it to -, and emptying leaves it as it is. (Until 2026-12-26 the low 3 trits chose one entry.) A processor can be built with the large guard (since 2027-01-02): 81 entries, 27 sets of three, chosen by the low 3 trits. Everything else is the same, so a program must not count on the number of sets.

With M not - and GUARD +, every load and store looks at the three entries of the set. A word whose two trytes lie in two pages needs both: they are asked for in the order of the addresses, before anything is read or written, and CAUSE names the page that is missing or read only. Such a word goes past the data cache and has the bus for one cycle more. (Until 2026-12-31 only its first page was asked for.) Instruction fetches are not checked (with MAP on both is different, see below). If none of them holds the page, the access traps to vector -4. If one that holds it allows the access, it goes on, so when a page was entered twice the wider right counts. Otherwise it is a store to a page that is read only, and it traps to vector -5. A refused access reaches neither cache nor bus, changes no register (also not the pointer of a push, pop or postincrement), and takes one cycle in the Memory stage.

## Virtual memory

With MAP at + and M not -, the addresses of a program are **virtual**. The program is **mapped**. Each entry of the page guard has a frame number besides the page and the right, and the address in memory (the **physical** one) is 729 * frame + offset, with the offset -364 .. 364 from the lowest 6 trits of the virtual address. The kernel, the block mover and all other chips use physical addresses. With MAP not at + nothing changes; frame numbers are stored but nobody looks at them.

**MAP needs no GUARD.** The frames stand in the page guard, so with MAP at + the guard checks every fetch, load and store of a program, whatever the GUARD trit says. GUARD alone only checks. So there is no setting in which a program with MAP reaches an address that nobody translated: without a right entry there is a trap and no access. (Until the evening of 2026-12-26 this page asked for both trits.)

- **Entering a page.** `MTS CYC, r` puts the frame number into FRAME, then `MTS CAUSE, r` writes page, right and FRAME into the entry. When a page stands in the guard twice, the entry in group + gives the frame, then 0, then -; the wider right counts as always. Enter a page again only with the frame it has, or empty the guard first.
- **Fetching** is translated too. Any entry allows it; there is no right of its own for running code. An unknown page traps to vector -6: EPC is the instruction, CAUSE names the page that is missing. That can be the page behind the one of EPC, when an instruction reaches over the end of a page.
- **Loads and stores.** A word whose two trytes lie in two pages needs both of them. They are asked for in the order of the addresses, and before anything is read or written. CAUSE names the page that is missing or read only.
- **After a refusal** nothing has changed, and RETI runs the instruction again from the start. So the kernel can bring in a page that the program did not know was missing. One instruction needs up to four pages: two for itself, two for its data. The guard always has room for them, since two neighbouring pages never share a set, but the entry of one can drive out another, which is then missed once more.
- **Pages and page 0.** Virtual page numbers have 12 trits as well. Behind page 265,720 comes -265,720.
- **One instruction at a time.** A mapped program runs as if PIPE were off, whatever CFG says; kernel code keeps its pipeline. The frame for a fetch or an access takes one cycle to look up. Exact times are in 05-circuits.md.
- **Caches** hold physical addresses. Two pages may show the same frame; both see the same trytes at once, and changing the guard never needs a flush.
- With MAP at + `MTS FLAGS` empties Fetch and Decode as `MTS CFG` does, because the instructions behind it were fetched under the old rules.

## Traps and interrupts

On a trap with vector n: EPC = return address, EFL = FLAGS, CAUSE = n, I = -, M = -, PC = IVEC + 9n. Each vector slot is 9 trytes, enough for a long jump, like the Z80 restart slots.

| Vector | Cause | EPC points to |
|---|---|---|
| -1 | illegal instruction | the instruction itself |
| -2 | divide by zero | the instruction itself |
| -3 | an instruction that an ordinary program may not use | the instruction itself |
| -4 | the page guard has no entry for the page | the load or store itself |
| -5 | store to a page that is read only | the store itself |
| -6 | a mapped program runs into a page that the guard does not know | the instruction itself |
| -10 - line | hardware interrupt lines 0..17 | the next instruction to run |
| 1..40 | `INT n` | the instruction after INT |

Interrupts are taken between instructions when I = + and the interrupt controller asserts IRQ.

**Reset:** PC = -1,594,323 (centre of ROM), FLAGS = S 0, C 0, I -, M -, all registers 0, IVEC = 0, CFG from the board's switches.

## Assembler aliases

`EI`, `DI`, `PUSH r`, `POP r`, `TST r` (= AND r,r), `JLT JEQ JGT JGE JNE JLE JCS JCC` (JMP with cc), the same suffixes for `CALL` and `RET`, and `SETLT` and so on.
