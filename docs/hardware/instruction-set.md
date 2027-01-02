# The T18 instruction set

Reference for every instruction of the T18 processor. The contract is `docs/spec/01-isa.md`; its executable form is `src/TernarySim.Isa` (`InstructionSet.All`, `Instruction`, `Semantics`, `Disassembler`). The tables below were produced by a throwaway program that lists `InstructionSet.All` and assembles one example per instruction with the real assembler (`src/TernarySim.Toolchain`), then decodes the result with `Instruction.Decode`. The numbers in the "Encoding" and "Base 27" columns are what the assembler emitted. The cycle figures were measured on the gate-level board (`GateEngine`, the whole TERN-1 with all five CFG switches on) and are explained at the end of the page.

## Registers

The register field holds a balanced value from −4 to +4. There are nine registers of 18 trits.

| Field | −4 | −3 | −2 | −1 | 0 | 1 | 2 | 3 | 4 |
|---|---|---|---|---|---|---|---|---|---|
| Register | SP | FP | Y | X | A | B | C | D | E |

The program counter PC is separate. FLAGS has four trits: trit 0 is S (sign), trit 1 is C (carry), trit 2 is I (interrupts enabled when +), trit 3 is M (the mode: − kernel, 0 trusted program, + ordinary program). **S is the sign of the exact result**, before wrapping: S equals C when C is not 0, otherwise the sign of the 18-trit result. A comparison is therefore right even when the subtraction does not fit in a word (the circuit that does this is the `LEAD(COUT, result sign)` gate in `datapath.md`). Carry and overflow are one event in balanced ternary, so there is no overflow flag.

## Encoding

An instruction is one, two or three trytes. The first tryte holds everything except constants:

| Trits | 8 | 7 to 4 | 3 to 2 | 1 to 0 |
|---|---|---|---|---|
| Field | form | op (−40..40) | rd (−4..4) | rs (−4..4) |

`tryte = form × 6561 + op × 81 + rd × 9 + rs`

| Form | Written | Length | Constant |
|---|---|---|---|
| − | R | 1 tryte | none: registers only |
| 0 | I | 2 trytes | imm9 = the next tryte |
| + | L | 3 trytes | imm18 = the next two trytes, low tryte first |

The length is 2 + form (R is form −1), so the next instruction is at PC + 2 + form. Unused fields must be 0 and are ignored. An (op, form) pair that is not in the tables is illegal and traps to vector −1. A tryte of 0 is op 0, form I, so running into cleared memory traps.

Three worked decodings, each from a line of the tables:

| Instruction | Trytes | Decoding |
|---|---|---|
| `ADD A, B, 42` | `487 42` | 487 = 0 × 6561 + 6 × 81 + 0 × 9 + 1: form I, op ADD, rd = A (0), rs = B (1); imm9 = 42 |
| `SUB A, B` | `-5993` | −5993 = −1 × 6561 + 7 × 81 + 0 × 9 + 1: form R, op SUB, rd = A, rs = B |
| `MOV A, 100000` | `6966 1585 5` | 6966 = 1 × 6561 + 5 × 81: form L, op MOV, rd = A, rs = 0; imm18 = 5 × 19683 + 1585 = 100,000 |

**ALU operands.** Form R: `rd = rd op rs`. Forms I and L: `rd = rs op imm` (three operands). In the tables `a` is the first ALU operand (rd in form R, rs in forms I and L) and `src` the second (rs in form R, the constant otherwise). Relative jump targets are counted from the **next** instruction.

## Condition codes

Conditions travel in the rs field of JMP, CALL, RET and SET. The code has two trits: the low trit says which sign trit (−, 0, +) to compare S with, the high trit says whether the answer is "equal" (+), "different" (−) or one of the carry cases (0). `datapath.md` shows the circuit.

| cc | −4 | −3 | −2 | −1 | 0 | 1 | 2 | 3 | 4 |
|---|---|---|---|---|---|---|---|---|---|
| Name | GE | NE | LE | CC | AL | CS | LT | EQ | GT |
| True when | S ≠ − | S ≠ 0 | S ≠ + | C = 0 | always | C ≠ 0 | S = − | S = 0 | S = + |

## Operations

Columns: **Op** is the operation number (the op field), **Forms** the legal forms, **Flags** what is updated, **Execute cycles** the number of cycles the instruction spends in the Execute stage; the extra costs of jumps, loads and traps are in the last section.

### System

| Op | Name | Forms | Operation | Flags | Execute cycles | Example | Encoding (trytes, decimal) | Base 27 |
|---|---|---|---|---|---|---|---|---|
| 0 | ILL | none | Trap to vector −1. Every (op, form) pair that is not listed is also illegal, and so is a cleared tryte (0 is op 0, form I). | none | trap | `.tryte 0` | 0 | 000 |
| 1 | NOP | R | Nothing. | none | 1 | `NOP` | -6480 | R30 |
| 2 | HLT | R | Sleep until an enabled interrupt arrives, then go on with the next instruction. Ordinary programs: trap −3. | none | leaves (see below) | `HLT` | -6399 | R60 |
| 3 | INT | I | Trap to vector imm9 (1 to 40; only the low 4 trits count). EPC is the next instruction. | I off | trap | `INT 5` | 243 5 | 090 005 |
| 4 | RETI | R | PC = EPC, FLAGS = EFL (the mode too). Ordinary programs: trap −3. | all four restored | leaves | `RETI` | -6237 | RC0 |
| -1 | SEI | R | I = the low trit of the rs field: `EI` is +1, `DI` is −1. Ordinary programs: trap −3. | I | 1 | `EI` | -6641 | RX1 |
| -2 | MFS | R | rd = special register [rs]. | none | 1 | `MFS A, CYC` | -6724 | RUZ |
| -3 | MTS | R | special register [rs] = rd. Writing CFG with trit 8 = + empties both caches. Writing CAUSE enters a page in the page guard. Ordinary programs: trap −3. | FLAGS if written | leaves for CFG, else 1 | `MTS SCR0, A` | -6807 | RRX |

### Arithmetic

| Op | Name | Forms | Operation | Flags | Execute cycles | Example | Encoding (trytes, decimal) | Base 27 |
|---|---|---|---|---|---|---|---|---|
| 5 | MOV | RIL | rd = src (a register or a constant). | none | 1 | `MOV A, 42` | 405 42 | 1N0 02N |
| 6 | ADD | RIL | rd = a + src. | S C | 1 | `ADD A, B, 42` | 487 42 | 1R1 02N |
| 7 | SUB | RIL | rd = a − src (src inverted trit by trit). | S C | 1 | `SUB A, B` | -5993 | SU1 |
| 8 | ADC | RIL | rd = a + src + C. | S C | 1 | `ADC A, B` | -5912 | SX1 |
| 9 | SBB | RIL | rd = a − src + C (a borrow is a carry of −1). | S C | 1 | `SBB A, B` | -5831 | S01 |
| 10 | CMP | RIL | Flags of a − src; rd is not written. | S C | 1 | `CMP A, 42` | 810 42 | 130 02N |
| 11 | NEG | R | rd = −rs (every trit inverted). | S, C = 0 | 1 | `NEG A, B` | -5669 | S61 |
| 12 | ABS | R | rd = abs(rs). | S, C = 0 | 1 | `ABS A, B` | -5588 | S91 |
| 13 | SGN | R | rd = −1, 0 or +1: the sign of rs. | S, C = 0 | 1 | `SGN A, B` | -5507 | SC1 |

### Logic and shifts

| Op | Name | Forms | Operation | Flags | Execute cycles | Example | Encoding (trytes, decimal) | Base 27 |
|---|---|---|---|---|---|---|---|---|
| 14 | AND | RIL | rd = tritwise minimum of a and src. | S, C = 0 | 1 | `AND A, B` | -5426 | TN1 |
| 15 | OR | RIL | rd = tritwise maximum of a and src. | S, C = 0 | 1 | `OR A, B` | -5345 | TR1 |
| 16 | XOR | RIL | rd = tritwise sum of a and src modulo 3, no carry. | S, C = 0 | 1 | `XOR A, B` | -5264 | TU1 |
| 17 | MSK | RIL | rd = tritwise product of a and src: a mask trit keeps (+1), clears (0) or negates (−1). | S, C = 0 | 1 | `MSK A, B` | -5183 | TX1 |
| 28 | CNS | RIL | rd = tritwise consensus of a and src: the trit where both agree, else 0. | S, C = 0 | 1 | `CNS A, B` | -4292 | U31 |
| 31 | DOT | RIL | rd = sum of the 18 tritwise products of a and src, −18 to 18. The next instruction waits one cycle if it needs rd. | none | 1 | `DOT A, B` | -4049 | UC1 |
| 29 | DAA | R | rd = rs with its six decimal digits put right after an addition. Reads S, the sign of the raw sum. | S, C = seventh digit | 1 | `DAA A, B` | -4211 | U61 |
| 30 | DAS | R | The same after a subtraction, or after adding numbers with different signs. | S, C = seventh digit | 1 | `DAS A, B` | -4130 | U91 |
| 18 | SHL | RI | rd = a shifted left by n = the low 3 trits of src (−13..13). A negative count shifts the other way. | S, C = 0 | 1 | `SHL A, B, 3` | 1459 3 | 201 003 |
| 19 | SHR | RI | rd = a shifted right by n; the dropped trits round to nearest. | S, C = 0 | 1 | `SHR A, B, 3` | 1540 3 | 231 003 |
| 20 | ROL | RI | rd = a rotated left by n. | S, C = 0 | 1 | `ROL A, B, 3` | 1621 3 | 261 003 |
| 21 | NTI | R | rd = NTI of every trit of rs (+ where the trit is −, else −). | S, C = 0 | 1 | `NTI A, B` | -4859 | T91 |
| 22 | PTI | R | rd = PTI of every trit of rs (− where the trit is +, else +). | S, C = 0 | 1 | `PTI A, B` | -4778 | TC1 |

### Multiply, divide, set

| Op | Name | Forms | Operation | Flags | Execute cycles | Example | Encoding (trytes, decimal) | Base 27 |
|---|---|---|---|---|---|---|---|---|
| 23 | MUL | RIL | rd = low word of a × src. | S; C = sign of the high word | 20 | `MUL A, B` | -4697 | UN1 |
| 24 | MULH | RIL | rd = high word of a × src. | S, C = 0 | 20 | `MULH A, B` | -4616 | UR1 |
| 25 | DIV | RIL | rd = a / src, truncated toward zero. Division by zero traps to vector −2 and leaves rd unchanged. | S, C = 0 | 20 (by zero: 2, then trap) | `DIV A, B` | -4535 | UU1 |
| 26 | MOD | RIL | rd = remainder of a / src, with the sign of the dividend. By zero: as DIV. | S, C = 0 | 20 (by zero: 2, then trap) | `MOD A, B` | -4454 | UX1 |
| 27 | SET | R | rd = 1 if the condition in rs holds, else 0. | none | 1 | `SETLT A` | -4372 | U02 |
| 33 | MULW | R | rd = low word of rs × rd, rs = high word. One calculation, two results. | S of the high word, C = 0 | 20 | `MULW B, A` | -3879 | VR9 |
| 35 | DIVM | R | rd = rs / rd, truncated toward zero; rs = remainder, with the sign of the dividend. By zero: as DIV. The next instruction waits one cycle more if it needs rd. | S of the remainder, C = 0 | 20 (by zero: 2, then trap) | `DIVM B, A` | -3717 | VX9 |

### Control flow

| Op | Name | Forms | Operation | Flags | Execute cycles | Example | Encoding (trytes, decimal) | Base 27 |
|---|---|---|---|---|---|---|---|---|
| -5 | JMP | RIL | If cc(rs): PC = register rd (form R) or next + imm (forms I, L). `JMP` without a condition is cc = AL. | none | 1; taken: see below | `JLT there` | -403 1 | ZC2 001 |
| -6 | CALL | RIL | If cc(rs): push the next PC (on the stack at SP), then jump as JMP. A call not taken does not touch the stack. | none | 1; taken: see below | `CALL there` | -486 1 | Z90 001 |
| -7 | RET | R | If cc(rs): pop PC from the stack. | none | 1; taken: 3 empty slots | `RETEQ` | -7125 | Q63 |
| -8 | BR3 | L | Three-way branch on S: S = − goes to next + the first imm tryte, S = + to next + the second, S = 0 falls through. Always form L. | none | 1; taken: 2 empty slots | `BR3 there, there2` | 5913 1 2 | 830 001 002 |
| -9 | DJNZ | IL | rd = rd − 1; if rd ≠ 0 jump to next + imm. Flags unchanged. | none | 1; taken: see below | `DJNZ C, there` | -711 1 | Z1R 001 |

### Memory

| Op | Name | Forms | Operation | Flags | Execute cycles | Example | Encoding (trytes, decimal) | Base 27 |
|---|---|---|---|---|---|---|---|---|
| -14 | LD | RIL | rd = word at [rs + imm]. | none | 1 + load-use stall + cache miss | `LD A, [X+4]` | -1135 4 | YCZ 004 |
| -15 | ST | RIL | word at [rs + imm] = rd. | none | 1 | `ST [X+4], A` | -1216 4 | Y9Z 004 |
| -16 | LDT | RIL | rd = tryte at [rs + imm]; the upper 9 trits are 0. | none | 1 + load-use stall + cache miss | `LDT A, [X+4]` | -1297 4 | Y6Z 004 |
| -17 | STT | RIL | tryte at [rs + imm] = low tryte of rd. | none | 1 | `STT [X+4], A` | -1378 4 | Y3Z 004 |
| -18 | LDA | L | rd = word at [imm18]. Form L only. | none | as LD | `LD A, [1000]` | 5103 1000 0 | 700 1A1 000 |
| -19 | STA | L | word at [imm18] = rd. Form L only. | none | as ST | `ST [1000], A` | 5022 1000 0 | 7X0 1A1 000 |
| -20 | LDTA | L | rd = tryte at [imm18]. Form L only. | none | as LDT | `LDT A, [1000]` | 4941 1000 0 | 7U0 1A1 000 |
| -21 | STTA | L | tryte at [imm18] = rd. Form L only. | none | as STT | `STT [1000], A` | 4860 1000 0 | 7R0 1A1 000 |
| -22 | SWP | RIL | The word at [rs + imm] and rd change places, in one step that no interrupt and no other bus master can split. | none | 2 · (1 + W): two bus accesses with W wait states | `SWP A, [X+4]` | -1783 4 | YNZ 004 |
| -23 | LDP | R | rd = word at [rs]; then rs += 2. `POP rd` is `LDP rd, [SP]`. | none | as LD | `LD A, [X]+` | -8425 | NCZ |
| -24 | STP | R | word at [rs] = rd; then rs += 2. | none | 1 | `ST [X]+, A` | -8506 | N9Z |
| -25 | LDM | R | rs −= 2; then rd = word at [rs]. | none | as LD | `LD A, -[X]` | -8587 | N6Z |
| -26 | STM | R | rs −= 2; then word at [rs] = rd. `PUSH rd` is `STM [SP], rd`. | none | 1 | `ST -[X], A` | -8668 | N3Z |
| -27 | LDTP | R | Tryte form of LDP: step 1. | none | as LD | `LDT A, [X]+` | -8749 | N0Z |
| -28 | STTP | R | Tryte form of STP: step 1. | none | 1 | `STT [X]+, A` | -8830 | NXZ |
| -29 | LDTM | R | Tryte form of LDM: step 1. | none | as LD | `LDT A, -[X]` | -8911 | NUZ |
| -30 | STTM | R | Tryte form of STM: step 1. | none | 1 | `STT -[X], A` | -8992 | NRZ |

**What SWP is for.** A lock is a word that is 0 when the door is open. A load followed by a store cannot close it safely: the timer can strike in between, and then two threads have both seen the 0. `SWP A, [X]` with 1 in `A` closes the door and tells in the same step whether it was open. The sample `SPIN.C` shows the difference. In the circuit it costs little: the Memory stage has one more flip-flop, `half`, which says that the read is done, and 18 flip-flops for the word that was read. In the first half it behaves like a load, in the second like a store. All other stages wait, and the processor hands the bus to another master only when no instruction is under way, so nobody gets in between.

### Ports

| Op | Name | Forms | Operation | Flags | Execute cycles | Example | Encoding (trytes, decimal) | Base 27 |
|---|---|---|---|---|---|---|---|---|
| -32 | IN | RI | rd = port[rs] (form R) or port[imm9] (form I). Ordinary programs: trap −3. | none | 1 + bus access | `IN A, 103` | -2592 103 | WC0 04V |
| -33 | OUT | RI | port[rs] or port[imm9] = rd. Ordinary programs: trap −3. | none | 1 + bus access | `OUT 99, A` | -2673 99 | W90 04R |

## Assembler aliases

These are not separate instructions. The assembler turns each into one of the instructions above (encodings from the same program run):

| Alias | Is | Encoding (trytes) |
|---|---|---|
| `EI`, `DI` | SEI with rs = +1 or −1 | `-6641` (EI), `-6643` (DI) |
| `PUSH A` | `STM [SP], A`: rs = SP | `-8671` |
| `POP A` | `LDP A, [SP]` | `-8428` |
| `TST A` | `AND A, A` | `-5427` |
| `JMP there` | JMP with cc = AL (0), form I | `-405 1` |
| `CALLNE there`, `JLT`, `JEQ`, `JGT`, `JGE`, `JNE`, `JLE`, `JCS`, `JCC` | CALL / JMP with the condition in rs. `CALLNE there` has rs = −3 | `-489 1` |
| `RET`, `RETEQ` | RET with cc = AL, or the condition | `-7128`, `-7125` |
| `SETLT`, `SETEQ`, ... | SET with the condition in rs | `-4372` (SETLT A) |

`CALL [B]` and `JMP [C]` (a register as the target) are form R; `JMP there` with a constant is form I or L (the assembler chooses the shortest form that reaches).

## Special registers (MFS and MTS)

| Index | Name | Access | Meaning | Example encoding |
|---|---|---|---|---|
| 0 | FLAGS | rw | S, C, I, M | |
| 1 | EPC | rw | return address of the last trap | `MFS B, EPC` = `-6713` |
| 2 | EFL | rw | FLAGS at the last trap | |
| 3 | IVEC | rw | trap vector base; its low 6 trits are forced to 0 | `MTS IVEC, B` = `-6792` |
| 4 | CFG | rw | trit 0 PIPE, 1 FWD, 2 BP, 3 ICACHE, 4 DCACHE, 5 GUARD, 6 MAP (+ is on); writing + to trit 8 empties both caches and is not stored | `MTS CFG, A` = `-6800` |
| −1 | CYC, FRAME | rw | read: the cycle counter, low word. Written: the frame that the next entry of the page guard takes ([virtual-memory.md](virtual-memory.md)) | `MFS A, CYC` = `-6724` |
| −2 | CAUSE | rw | read: trits 0 to 3 the vector number of the last trap, trits 6 to 17 the page of the last refused access. Written: an entry for the page guard (729 × page + right); the register itself stays as it is | |
| −3 | SCR0 | rw | scratch for the kernel | `MTS SCR0, A` = `-6807` |
| −4 | SCR1 | rw | scratch for the kernel | |

FLAGS and EFL have 4 trits and CFG has 7; the others read as 0 in their upper trits. The board has switches for the first five trits of CFG only; GUARD and MAP are 0 after a reset.

## Traps and interrupts

On a trap with vector n: EPC = return address, EFL = FLAGS, CAUSE = n, I = −, M = −, PC = IVEC + 9 × n. Each vector slot is 9 trytes, enough for a long jump.

| Vector | Cause | EPC points to |
|---|---|---|
| −1 | illegal instruction | the instruction itself |
| −2 | divide by zero | the instruction itself |
| −3 | an instruction that an ordinary program may not use | the instruction itself |
| −4 | the page guard has no entry for the page | the load or store itself |
| −5 | store to a page that is only for reading | the store itself |
| −6 | with MAP on: the program runs into a page that the guard does not know | the instruction itself |
| −10 − line | hardware interrupt, lines 0 to 17 | the next instruction to run |
| 1 to 40 | `INT n` | the instruction after INT |

Interrupts are taken between instructions when I = + and the interrupt controller asserts IRQ.

**Modes.** The mode M decides what a program may do. Every trap sets M to −, and RETI and `MTS FLAGS` restore or set it. In mode − (the kernel) every instruction is allowed and no page is checked. In mode 0 (a trusted program) every instruction is allowed, and with GUARD on each load and store is checked. In mode + (an ordinary program) HLT, RETI, EI, DI, MTS, IN and OUT trap to vector −3 and each load and store is checked. MFS is allowed in every mode. The page guard is described in `processor.md`, section "Page guard and modes". A refused load or store changes no register, and it costs one cycle in the Memory stage.

After a reset the mode is −, so a program that is started without an operating system can use every instruction. Under TernDOS an ordinary program cannot: an example in this page that uses IN, OUT, MTS, HLT or EI does not run in an ordinary program, only from reset or in a trusted program.

Reset: PC = −1,594,323 (the centre of the ROM, which is −3¹³), FLAGS = S 0, C 0, I −, M −, all registers 0, IVEC = 0, CFG from the board's switches.

## Cycles: what each instruction costs

The pipeline (`processor.md`) normally finishes one instruction per cycle, so "1" in the Execute column is the best case. The extra costs below were measured by running small programs on the gate-level board with the real assembler and printing a snapshot of the pipeline after every clock edge. **An empty slot** is a cycle in which the Execute stage holds a bubble because of the instruction named. `processor.md` shows complete films.

| Event | Measured cost | Program |
|---|---|---|
| A relative jump (JMP, Jcc, CALL, DJNZ) that the predictor guesses taken, and is taken | 1 empty slot | `loop`, `jmpi`, `call` |
| The same jump guessed taken but not taken (the last pass of a loop) | 2 empty slots | `loop` |
| JMP [reg] and CALL [reg] (target in a register), taken | 2 empty slots | `jmpr` |
| BR3, taken | 2 empty slots | `br3` |
| RET | 3 empty slots | `call` |
| Load-use: an instruction needs the register that the load in front of it is still reading (forwarding on) | 1 stall cycle (`HazardStall`) | `hazard`, `ldst` |
| MUL, MULH, DIV, MOD, MULW, DIVM | 20 cycles in Execute (19 cycles with `MulDivBusy`, then the cycle that delivers); everything behind waits | `mul` |
| DIV, MOD or DIVM by zero | the trap is entered in the second Execute cycle | `div0` |
| A store or a call that writes the stack uses the bus in its Memory stage; the next instruction fetch waits one cycle (`fetch waits`) | 1 empty slot behind the store, when the fetch needs the bus | `call`, `ldst` |
| Data-cache miss that goes to the bus: stall cycles of the Memory stage in total | W = 0: 0; W = 1: 1; W = 2: 3; W = 3: 5; W = 4: 7 | `hazard` with W wait states |
| Instruction-cache miss: the fetch reads from the bus | at W = 2 about 3 cycles per instruction until the loop is in the cache | `loop` with W = 2 |
| CFG with all switches off (no pipeline) | 5 cycles per instruction | `loop`, CFG 0 |

Instructions that **flush** the pipeline ("leaves" in the tables): after a wrong guess, a RET, a trap, RETI, HLT and a write to CFG, the instructions behind the leaving one were fetched for nothing and are thrown away, and fetching restarts under the new settings.

## How this page was checked

- The names, op numbers, forms and flag columns are read from `InstructionSet.All`, not typed in.
- Every example was assembled and decoded with `Instruction.Decode`; the decoded op and form matched the row each time (the program prints `MISMATCH` otherwise; it printed none).
- The semantics column follows `docs/spec/01-isa.md` and `Semantics.Alu` (`src/TernarySim.Isa/Semantics.cs`). Lock-step tests (`CpuRandomTests`, `CpuChaosTests`, `BoardLockstepTests`) run the gate-level processor against the reference interpreter `ReferenceCpu`, which was written from the spec; they are the evidence that circuit and spec agree.
- One difference between spec and code: the spec lists ILL under "Forms: any", while `InstructionSet` gives it no legal form at all (`Forms` is empty), which has the same effect: every ILL encoding is illegal.
