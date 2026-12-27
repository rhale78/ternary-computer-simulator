# The T18 processor

The T18 is the processor of the TERN-1 computer: a five-stage pipeline with nine 18-trit registers, forwarding, a branch predictor, two caches and one shared bus. It is chip U1 on the board (`u1`). This page describes what the circuit does and where to find each part. Instruction by instruction behaviour is in `instruction-set.md`; the parts below the stages (adder, ALU, multiplier, register file) are in `datapath.md`.

Every circuit path on this page is a real path in the elaborated design. Each was looked up with `Design.TryFind` before it was written here. Every count (gates, flip-flops, transistors) was printed by a throwaway program that walks the design; the program was run on the ripple-carry board `TERN1`. The web server starts with the carry-select board `TERN1Fast`; only the insides of its adders differ.

## Size

| Part | Path | Gates | Flip-flops | Transistors |
|---|---|---|---|---|
| T18 (whole chip) | `u1` | 4,868 | 1,506 | 155,809 |
| Core (five stages and their parts) | `u1/core` | 4,242 | 1,505 | 147,970 |
| Instruction cache | `u1/icache` | 236 | 0 (3 macros) | 3,482 |
| Data cache | `u1/dcache` | 279 | 0 (3 macros) | 3,697 |
| Bus unit | `u1/bus` | 108 | 1 | 636 |

The six macros of the chip are the six cache banks (`CacheBank`, three per cache). A macro is a memory the simulator runs as code instead of gates (see `describing-circuits.md`).

The table and the counts on this page were taken again on 2026-12-27; bus drivers (TBUF) count as gates, as in `board.md`. With carry-select adders the chip has 5,708 gates and 176,449 transistors. The numbers include the page guard and the buffers on the clock, reset, LOAD, select and address wires; `timing.md` tells that story.

## Registers and instruction formats

The programmer sees nine general registers of 18 trits (SP, FP, Y, X, A, B, C, D, E; register field −4 to +4), a program counter, four flag trits S, C, I and M (the mode), and nine special registers reached with MFS and MTS (`instruction-set.md` lists them with their encodings). The register file is `u1/core/registers` (447 gates, 162 flip-flops: nine registers of 18 trits); the special registers are `u1/core/special` (229 gates, 116 flip-flops), for example `u1/core/special/flags` (4 flip-flops) and `u1/core/special/epc` (18).

An instruction is 1, 2 or 3 trytes long: one first tryte with form, op, rd, rs, followed by 0, 1 or 2 trytes of constant. Fetch always reads three trytes (27 trits) at once, so the length is known only after the read: it follows from the top trit of the first tryte, length = 2 + form. That trit goes straight into the carry input of the PC adder, so computing PC + 2 + form costs no more than PC + 2.

## The five stages

```mermaid
flowchart LR
    F["Fetch<br/>u1/core/fetch"] -->|fetchDecode| D["Decode<br/>u1/core/decode"]
    D -->|decodeExecute| E["Execute<br/>u1/core/execute"]
    E -->|executeMemory| M["Memory<br/>u1/core/memory"]
    M -->|memoryWriteback| W["Writeback<br/>u1/core/writeback"]
    P["predictor"] -.guess.-> F
    E -.redirect.-> F
    M -.RET target.-> F
    W -.value.-> E
    M -.value.-> E
    H["hazards"] -.hold.-> D
```

| Stage | Path | What it does | Gates / flip-flops |
|---|---|---|---|
| Fetch | `u1/core/fetch` | Holds the PC (`pc`, three pieces: low/mid/high), reads 27 trits through the instruction cache, adds PC + 2 + form, chooses the next PC among five sources | 254 / 37 |
| Decode | `u1/core/decode` | Splits the first tryte into form, op, rd, rs; widens the constant; looks up the 27 control signals in `ControlTable`; reads two registers | 231 / 0 |
| Execute | `u1/core/execute` | Takes the newest operands (forwarding), runs ALU, multiplier or special-register read, settles jumps, writes flags and special registers, finds traps | 1,645 / 58 |
| Memory | `u1/core/memory` | Does the data-cache or bus access of a load, store or port instruction; RET reads its target here. The page guard (`u1/core/guard`) checks the address in this stage | 47 / 19 |
| Writeback | `u1/core/writeback` | Writes the result into the register file; a second write port writes a stepped address back to its base register | 19 / 0 |

(Counts are from the elaborated design; stage flip-flops are in the four pipeline registers below, not in the stages.)

**Fetch.** Five places can set the PC (`FetchStage.cs`): the next sequential address, the predictor's guess from Decode, a jump settled in Execute, a RET target read in Memory, and a trap or interrupt vector. The oldest instruction wins, because it is the one furthest along. A bus read takes several cycles and cannot be called back, so while the PC moves on the old address is held on the bus (`held`) and the answer is discarded (`stale`). After reset the PC is −1,594,323, the centre of the ROM, which is −3¹³: one trit resets to − and all others to 0, which is why `pc` is drawn in three pieces.

**Decode.** The first tryte always has the same layout, so the register numbers go to the register file at once while the control table is still working out what they are for. The constant is widened with zeros (balanced numbers have no sign trit to copy). The control table (`ControlTable.cs`) turns (op, form) into a word of 27 signals; the table below lists them.

| Signals (width) | Meaning |
|---|---|
| ALU_OP (4), RESULT, SETS_FLAGS | which ALU operation; RESULT: − special register or condition, 0 ALU, + multiplier; whether S and C change |
| OPERAND_B, STEP (2) | operand B: − register, 0 immediate, + step constant (−2..2) |
| WRITES_RD, WRITES_BASE | the result goes to rd; the stepped address goes back to the base register |
| ACCESS, SIZE, MEMORY, ADDRESS_A | + read, 0 none, − write; − tryte, 0 word; + memory, − ports; address is operand A before the step |
| JUMP, VIA_REGISTER, CALL, RET, BR3, DJNZ | the control-flow kinds |
| SET, SEI, MTS, HALT, INT, ILLEGAL, RETI | the system kinds |

**Execute.** The operands arrive from Decode, but a newer value may still be in Memory or Writeback; one trit per operand says where the newest value is (0 pipeline register, + Memory stage, − Writeback stage), so the operand selector is a single three-way mux per trit. The ALU also computes the addresses of loads and stores. Flags are written at the end of this stage and read by jumps in this stage, so a jump right behind a compare always sees the right flags. Everything that can go wrong with an instruction goes wrong here: illegal codes, division by zero, instructions that an ordinary program may not use, and interrupts that took an instruction's place in Decode. Older instructions are further on and finish normally; younger ones are thrown away. That is what makes traps precise. Only the page guard speaks up later, from the Memory stage; see "Page guard and modes". Sub-parts: `operands`, `alu` (835 gates), `muldiv` (346 gates, 58 flip-flops), `condition`, `branch` (169 gates, own adder), `privilege`, `trap`, `effects`, `result`.

**Memory.** One trit, ACCESS, says read, nothing or write. The data cache or the bus answers with READY; until then everything behind this stage waits. A tryte load clears the upper nine trits. If the page guard refuses the access, there is no access at all: REQUEST, the output that goes on to the caches and the bus, stays 0. SWP stays here for two accesses, first a read and then a write to the same address: `half` says which of them it is, and `old` keeps the word that was read. The read of SWP always goes to memory and not to the data cache.

**Writeback.** The first port writes the main result to rd; the second writes a stepped address to its base register, so PUSH, POP, CALL and RET finish in one pass. RETIRE is + for one cycle whenever an instruction completes; counting it gives instructions per second.

## The pipeline registers

Between two stages sits a register that takes a finished piece of work at the clock edge and offers it for a whole cycle to the next stage. All four are built by `PipelineRegisters.cs` from enable flip-flops with a shared LOAD input; VALID resets to − and says whether the slot holds an instruction. A slot without an instruction is a **bubble**.

| Register | Path | Flip-flops | Fields (trits) |
|---|---|---|---|
| Fetch to Decode | `u1/core/fetchDecode` | 64 | VALID (1), PC (18), NEXT (18), INSTR (27) |
| Decode to Execute | `u1/core/decodeExecute` | 159 | VALID, PC, NEXT, INSTR (27), A (18), B (18), IMM (18), SOURCE1 (2), SOURCE2 (2), PREDICTED, COUNTER, IRQ, VECTOR (4), and the control signals Execute needs |
| Execute to Memory | `u1/core/executeMemory` | 110 | VALID, PC, INSTR (27), RESULT (18), ADDRESS (18), STORE (18), ACCESS, SWAP, SIZE, MEMORY, WRITES_RD, WRITES_BASE, BASE (2), RET |
| Memory to Writeback | `u1/core/memoryWriteback` | 87 | VALID, PC, INSTR (27), RESULT (18), LOADED (18), IS_LOAD, WRITES_RD, WRITES_BASE, BASE (2) |

Bubbles carry all effect signals switched off, so later stages never look at VALID. PC and INSTR travel along only to be shown (the web shell's pipeline view reads them).

## Hazards, forwarding and stalls

A register is written three stages after it is computed. In between, the register file still holds the old value. Two ways out (`u1/core/hazards`, 75 gates):

- **Waiting** (CFG FWD off): Decode holds the instruction until the older writer has reached Writeback. Always right, up to two cycles per dependency. The signal is BUSY.
- **Forwarding** (FWD on): Execute takes the value from the Memory or Writeback stage. Only a **load-use** case still costs a cycle: a load's value does not exist before Memory reads it. The signal is LOAD_USE. If both later stages write the register, Memory holds the newer value and is asked first. A writer in Writeback never counts as busy, because the register file passes a value through in the cycle it is written.

Measured: `MOV A,1000; MOV B,3; ADD A,B; LD C,[A]; ADD C,C; HLT` takes 9 cycles with one hazard stall: the `ADD C,C` waits one cycle for the load. With only PIPE on (CFG 1, no forwarding) the 14-cycle loop below needs 15 cycles and shows one hazard stall.

**Stalls spread backwards.** A stage hands its work on only if the stage after it has room. If Memory waits for the bus, everything behind it waits, and Writeback holds its value so that forwarding still finds it. If only the multiplier is busy, Memory and Writeback carry on and a bubble follows them. `u1/core/control` (54 gates) holds this logic: ISSUE lets an instruction go from Decode to Execute; with HOLD at + no new instruction is fetched, and when the last one has left, HLDA answers +.

## Branch prediction

A jump is settled in Execute, two stages after Fetch, so two instructions would be fetched for nothing each time a jump is taken. Guessing in Decode saves one of them. The predictor (`u1/core/predictor`, 184 gates, 27 flip-flops) is a table of 27 counters selected by the **low three trits of the jump's address**. A counter is one trit: − means not taken lately, + means taken, 0 means no idea. With no history the direction decides: backward jumps are loops and are guessed taken. Moving a counter one step toward the outcome is a single gate, the sign of (old + outcome). Execute compares the guess with the truth and corrects the PC. A wrong guess is never dangerous, only slow. `PREDICTED` and `COUNTER` travel in the Decode-to-Execute register so that Execute can check them.

Measured costs (gate-level board, 0 wait states, all switches on):

| Case | Empty Execute slots |
|---|---|
| relative jump guessed taken, taken | 1 |
| relative jump guessed wrong | 2 |
| `JMP [reg]` (target in a register), taken | 2 |
| BR3, taken | 2 |
| RET | 3 |

## Traps, interrupts and HLT

On a trap with vector n the circuit writes EPC (return address), EFL (flags), CAUSE (n), sets I and M to −, and loads PC = IVEC + 9n. The low six trits of IVEC are always 0 and 9n fits in trits 2 to 5, so nothing is added: the four trits of n are wired in between (the largest vector, 40, is the number with four + trits). The special registers all change at the end of Execute, in program order, so the next instruction sees the new values without forwarding. Vector numbers and what EPC points at are in `instruction-set.md`. Four vectors belong to the protection described below: −3 for an instruction that an ordinary program may not use, −4 for a page that the page guard does not know, −5 for a store to a page that is only for reading, and −6 for an instruction in an unknown page, which only a program with virtual addresses can meet.

An interrupt slips in between two instructions: the instruction in Decode has done nothing yet, so it is replaced and its address becomes the return address. Two kinds of older instruction must finish first: one that may change the I flag, and one that writes a port (the write may be the interrupt controller being told to be quiet). **HLT** puts the processor to sleep (`ASLEEP` in the special registers, cleared by the next trap). HLT itself is never replaced by the interrupt that wakes it, otherwise the handler would return to the HLT and sleep forever. `HALTED` is a board output.

A DIV or MOD by zero traps in the second Execute cycle (vector −2), and the circuit leaves the destination register unchanged. Measured: with zeroed memory at the vector the next fetch is an illegal instruction (vector −1) and the processor loops through vector −1 every 3 cycles.

## Page guard and modes

The fourth flag trit M is the **mode**: − is the kernel, 0 a trusted program, + an ordinary program. Every trap sets M to −. RETI and `MTS FLAGS` put the old mode back or set a new one, and an ordinary program can do neither. The `privilege` part of Execute (`u1/core/execute/privilege`) finds the instructions that belong to the kernel: HLT, RETI, EI, DI, MTS, IN and OUT. In mode + they trap to vector −3 instead of running. In the modes − and 0 they run.

The page guard (`u1/core/guard`, 570 gates, 634 flip-flops, 47,034 transistors, more than half of them for the frames of virtual memory) decides which memory a program may touch. Memory is cut into pages of 729 trytes, and the upper twelve trits of an address (trits 6 to 17) are the number of its page. The guard keeps 27 entries. An entry is 11 flip-flops, a right (trit 0) and a 10-trit tag, and it is built from the module `PageEntry`. The right is + for read and write, 0 for read only and − for an empty entry. Nine entries make a group (`group_minus`, `group_zero`, `group_plus`), and the entry of group g number n is `u1/core/guard/group_g/entryn`.

**Where a page may stand.** The 27 entries are nine sets of three. The lowest two trits of the page number pick the set, and that is one entry in each group. So three pages have room whose numbers agree in these two trits. The upper ten trits of the page number are compared with the tags of all three entries at once, in the three parts `check_minus`, `check_zero` and `check_plus` (module `PageCheck`: ten gates `Same`, one trit each). An entry allows the access if it is in use, the tag is equal, and the right is enough: a store needs +, a load needs 0 or +. One entry that allows it is enough. If a page stands there twice, the wider right counts. This happens while the data cache looks for the data, so an allowed access takes no extra cycle.

**Whose turn it is.** One flip-flop, `next`, says which group takes the next entry. It is one for the whole guard, not one for each set. Every entry written moves it on, from − to 0 to + and back to −: a `SUM` gate that adds 1 and drops the carry does it. A reset sets it to −; emptying the guard does not change it. Software cannot read it and does not need to know it. A binary machine would need two flip-flops and would have to leave out one of their four states.

**Why three ways.** Until 2026-12-26 the lowest three trits picked one entry, and two busy pages that agreed in them pushed each other out again and again. The new form needs 51 gates, 28 flip-flops and 2,574 transistors more and is 2.3 ns faster, because the selector over the three groups is gone: three comparators work side by side, and one AND gate joins their answers. [Part 6 of the book](../book/6-deep/09-memory-guard-security.md#how-many-ways-a-small-study) has the measurements that led to it.

**The guard looks at loads and stores.** It does so only when GUARD (CFG trit 5, value 243) is + and M is not −. Instruction fetches are not checked. A word belongs to the page of its first tryte. A port instruction has no page and is not checked.

**With MAP on it does more.** MAP is CFG trit 6 (value 729). Then the guard also says where each page lies in memory, for loads, stores and fetches, whatever GUARD is, and a program needs both pages of a word that reaches over the end of a page. That is virtual memory, and it has a page of its own: [virtual-memory.md](virtual-memory.md).

**Why software fills it.** The guard knows 27 pages and nothing about who owns them. When it has no entry for a page it refuses, and the kernel looks the page up in its own table. If the page is the program's, the kernel writes an entry with `MTS CAUSE, r` (r = 729 * page + right) and returns with RETI, and the instruction runs again. `MTS CAUSE` with a right of − empties all 27 entries. Reading CAUSE gives the vector number in trits 0 to 3 and the page of the last refused access in trits 6 to 17. A write to CAUSE does not change what a read gives.

**Precise traps.** A refused access is found in the Memory stage, one stage later than the other reasons for a trap. The instruction in Execute is younger, so the refusal (REFUSED) empties Execute and its trap goes first. The refused instruction changes no register, not even the pointer of a PUSH, POP or postincrement. EPC points to the load or store itself, so that RETI tries it again. A refused access costs one cycle in the Memory stage and never reaches a cache or the bus. A refused RET does not take its return address.

| Trap | Cause | The kernel does |
|---|---|---|
| −3 | an ordinary program used HLT, RETI, EI, DI, MTS, IN or OUT | does a harmless port access for it, else ends the program |
| −4 | the guard has no entry for the page | enters the page if the program may use it, else ends the program |
| −5 | a store to a page that is only for reading | ends the program |
| −6 | with MAP on: an instruction in a page without an entry | TernDOS never turns MAP on |

The tests are `GuardTests` (`TernarySim.Machine.Tests`, the rules in words), `PageFaultTests` (`TernarySim.Hardware.Tests`, a refusal must win over whatever is in Execute, in every setting of CFG and wait states), and the random and chaos tests below, which also produce modes, guard entries and the three new traps.

## CFG switches

The special register CFG (and the board's five-trit switch bank `sw1`, which covers the first five trits) turns features on and off at run time, so that you can see what each one buys. A write to CFG makes the instructions behind the writer leave the pipeline, so that what follows is fetched again under the new settings.

| Trit | Feature | Value in the all-on setting |
|---|---|---|
| 0 | PIPE: overlap the stages | 1 |
| 1 | FWD: forwarding | 3 |
| 2 | BP: branch prediction | 9 |
| 3 | ICACHE | 27 |
| 4 | DCACHE | 81 |
| 5 | GUARD: check loads and stores (not on the board) | 243 |
| 6 | MAP: programs use virtual addresses (not on the board) | 729 |

All on is 121 (`Computer.AllFeatures`); that is the five switches of the board. GUARD and MAP have no switch on the board: they are 0 after a reset. The kernel of TernDOS turns GUARD on when it starts and leaves MAP off. Writing + to trit 8 empties both caches and is not stored.

Measured on the `loop` program below (0 wait states):

| CFG | Cycles | CPI |
|---|---|---|
| 121 (all on) | 14 | 2.00 |
| 1 (PIPE only) | 15 | 2.14 |
| 0 (nothing) | 38 | 5.43 |

## Caches and bus unit

There is one bus and two stages want it. The **bus unit** (`u1/bus`, 108 gates) gives Memory priority because its instruction is older; a fetch that has already begun is finished (IN_FLIGHT remembers it, and address, direction and size stay the same until READY). RW is one trit for everything: + read, 0 nothing, − write. Only while writing do the 27 tristate drivers (`u1/bus/drivers`, `TBUFx27_EN`) put data on the bus; otherwise they let go, so memory can answer on the same 27 wires.

Each cache (`u1/icache`, `u1/dcache`) has three banks of 243 entries, so any three consecutive trytes can be read together, wherever they start: the lowest address trit says which bank holds the first one, the next five trits select the row, and the eight above are the tag. An entry is in use when the top tag trit is +. The three trytes at A, A+1, A+2 always lie in three banks; where the lowest trit wraps from + to −, the row number rises by one (one adder, one selector per bank). On a hit the answer is there in the same cycle. On a miss the bus fetches three trytes at once and all three are kept. The data cache must ignore stores to ROM and to addresses with no memory, exactly like main memory, or a later load would see a value that was never stored; the top trit of the tag names the region (0 RAM, + video memory, − ROM).

### Small and large caches

The processor can be built with **large caches** (`CpuOptions.LargeCache`; in the page **Hardware**, **Large caches**). Like the carry-select adder this is another circuit and not a bit of CFG, so programs cannot see it. Adder and caches are chosen separately, which gives four processors: `T18`, `T18Fast`, `T18Large`, `T18FastLarge`. The small caches are the default.

| | Small | Large |
|---|---|---|
| entries in a bank | 243 | 729 |
| trytes in a cache | 729 | 2,187 |
| row | trits 1 to 5 | trits 1 to 6 |
| tag | trits 6 to 13 | trits 7 to 14 |
| keeps | −2,391,484 to 2,391,481: RAM, video memory, ROM | −2,391,484 to 7,174,450: the upper RAM too |
| memory cells (trits) in both caches | 26,244 | 78,732 |
| gates / transistors of the board, without memory cells, ripple adder | 13,638 / 355,397 | 13,653 / 355,611 |
| the same with carry-select adder | 14,478 / 376,037 | 14,493 / 376,251 |
| shortest clock period, ripple / carry-select | 183.9 / 147.4 ns | 184.2 / 147.7 ns |

The tag stays eight trits long. The row takes one trit more from below, so the tag reaches one trit higher, and that is the trit that is + in the upper RAM. Trit 14 = − is no memory, and one gate more keeps those addresses out. The three trytes of a transaction must all lie in the range, and so must the row behind them.

Read the last line with care: `TimingAnalysis` gives every memory array the same 5 ns, whatever its size. A real array with three times as many rows has longer wires and would answer later. The large caches are not faster; this analysis cannot see what they cost in time.

What they bring, measured on whole programs with the fast engine, two wait states and everything switched on (`CacheMeasurements`, 2026-12-26). Hits are counted for the program and for the work of the kernel while it runs:

| Program | Where | Small caches: cycles | hits, instructions | hits, data | Large caches: cycles | hits, instructions | hits, data | Gain |
|---|---|---|---|---|---|---|---|---|
| start until the prompt | RAM | 8,316,806 | 99.2 % | 78.7 % | 8,261,659 | 99.4 % | 84.2 % | 1.01 |
| `CC LIFE.C` | RAM | 11,685,995 | 58.7 % | 75.9 % | 9,638,172 | 79.1 % | 80.9 % | 1.21 |
| `SORT`, 500 lines | RAM | 3,625,153 | 89.4 % | 86.4 % | 3,363,491 | 95.9 % | 89.3 % | 1.08 |
| a sieve for primes, 900 words | RAM | 1,983,198 | 99.2 % | 4.1 % | 1,865,795 | 99.7 % | 87.5 % | 1.06 |
| `CC LIFE.C` | upper RAM | 16,952,373 | 23.0 % | 15.8 % | 9,623,350 | 79.0 % | 80.9 % | 1.76 |
| `SORT`, 500 lines | upper RAM | 8,290,827 | 8.0 % | 6.5 % | 3,366,875 | 96.0 % | 89.5 % | 2.46 |
| a sieve for primes, 900 words | upper RAM | 5,010,246 | 3.8 % | 19.7 % | 1,865,598 | 99.7 % | 87.5 % | 2.69 |

Three things are worth a look. With the small caches a program in the upper RAM misses nearly always, and the hits that are left belong to the kernel, which lies in the RAM. With the large ones it makes no difference where a program lies. And the sieve in the RAM shows a table that is just too long: 1,800 trytes, walked from end to end, push each other out of 729 places before they are needed again, but fit into 2,187.

`GateEngine` works only with a `Computer` whose `LargeCache` agrees with its processor, and says so at once if not. The fast engine takes the size from the same property. Changing it empties both caches.

Measured effect of wait states W (extra bus cycles per access, board switch `sw2`) on the `hazard` program (5 instructions, one load):

| W | 0 | 1 | 2 | 3 | 4 |
|---|---|---|---|---|---|
| cycles | 9 | 16 | 23 | 30 | 37 |
| memory stall cycles | 0 | 1 | 3 | 5 | 7 |

## Hand-over to the fast engine

The simulator has two ways to run the same computer. `GateEngine` (`src/TernarySim.Hardware/GateEngine.cs`) runs the whole board gate by gate (or transistor by transistor with `CircuitLevel.Transistors`). `FastEngine` (`src/TernarySim.Machine/Engine`) runs the program as a plain interpreter and counts cycles with `TimingModel`, a model of this pipeline that "does not run a pipeline: for each finished instruction it works out in which cycle it left Fetch, Decode, Execute and Memory". While the gate engine runs, the processor state lives in the circuit; `Store` copies it back into `Computer.Cpu` so that the fast engine can continue, and the next gate-level step loads it again (`Store` empties the pipeline first). The timing model has two shortcuts that must give the same cycle as the full calculation, and a test holds them to it. The gate engine is the reference: the lock-step tests below compare the fast model and the circuit.

## A worked example, cycle by cycle

Program (assembled with the real assembler; 0 wait states, CFG 121, gate-level board):

```
_start:  MOV A, 3
loop:    NOP
         DJNZ A, loop
         HLT
```

The film below is the program's real output (`artifacts/hwdocs` throwaway program, mode `film loop 0 121 40`). Each row is the state after one clock edge; a dash is a bubble. The first cycle of the film is the first edge after reset, so `MOV A, 3` is in Fetch before cycle 1 and in Decode at cycle 1.

```
cyc | Fetch | Decode | Execute | Memory | Writeback | notes
  1 | NOP | MOV A, 3 | - | - | - | I$ Miss, bus Fetch
  2 | DJNZ A, -1594321 | NOP | MOV A, 3 | - | - | I$ Miss, bus Fetch
  3 | - | DJNZ A, -1594321 | NOP | MOV A, 3 | - | predict taken, I$ Miss, bus Fetch
  4 | NOP | - | DJNZ A, -1594321 | NOP | MOV A, 3 | fwdA=Writeback, I$ Hit, RETIRE
  5 | DJNZ A, -1594321 | NOP | - | DJNZ A, -1594321 | NOP | I$ Hit, RETIRE
  6 | - | DJNZ A, -1594321 | NOP | - | DJNZ A, -1594321 | predict taken, I$ Hit, RETIRE
  7 | NOP | - | DJNZ A, -1594321 | NOP | - | I$ Hit
  8 | DJNZ A, -1594321 | NOP | - | DJNZ A, -1594321 | NOP | I$ Hit, RETIRE
  9 | - | DJNZ A, -1594321 | NOP | - | DJNZ A, -1594321 | predict taken, I$ Hit, RETIRE
 10 | - | - | DJNZ A, -1594321 | NOP | - | wrong path, redirect->-1594318, I$ Hit
 11 | HLT | - | - | DJNZ A, -1594321 | NOP | I$ Hit, RETIRE
 12 | ILL | HLT | - | - | DJNZ A, -1594321 | I$ Miss, bus Fetch, RETIRE
 13 | - | ILL | HLT | - | - | redirect->-1594317, I$ Miss, bus Fetch
 14 | - | - | - | HLT | - | 
cycles=14 instructions=7 cpi=2.00 hazardStalls=0 muldivStalls=0 memStalls=0 redirects=2 I$ hit/miss=8/5 D$ hit/miss=0/0
```

How to read it:

1. **Cycles 1 to 3: filling.** `MOV A, 3`, `NOP` and `DJNZ` enter the pipeline one per cycle. All three fetches miss the instruction cache (`I$ Miss`) and read the bus; each miss brings three trytes into the cache (0 wait states: no extra cycle).
2. **Cycle 3: the guess.** `DJNZ A, loop` is in Decode and the predictor says "taken" (a backward jump). Fetch is redirected to the loop start, so the slot behind the DJNZ in Fetch is a bubble (`-` in Fetch, cycle 3). That is the one empty slot of a correctly predicted jump.
3. **Cycle 4: forwarding.** `fwdA=Writeback`: the `DJNZ` needs A, `MOV A, 3` is in Writeback, so Execute takes the value from there; no stall. The loop's code now hits the cache (`I$ Hit`).
4. **Cycles 4 to 9: two more passes.** Each pass is `NOP`, `DJNZ`, one bubble: 3 cycles for 2 instructions.
5. **Cycle 10: the wrong guess.** The third `DJNZ` reaches Execute with A = 0, so it does not jump. The predictor had said taken: `wrong path, redirect->-1594318` (the address of the HLT, −1,594,318). Two bubbles pass through Execute (cycles 11 and 12) while `HLT` is fetched.
6. **Cycle 12 to 14: running off the end.** Fetch has read past the `HLT` and meets `ILL` (all-zero memory is op 0, illegal). The ILL is thrown away because HLT leaves the pipeline (`redirect->-1594317` at cycle 13). `HLT` reaches Memory at cycle 14.

Totals: 14 cycles for 7 instructions that left the pipeline (`MOV`, three `NOP`, three `DJNZ`; the `HLT` is still in Memory at the end), CPI 2.00, 2 redirects, instruction cache 8 hits and 5 misses.

The other films that were measured:

| Program | What it shows | Result |
|---|---|---|
| `MOV A,1000; MOV B,3; ADD A,B; LD C,[A]; ADD C,C; HLT` | forwarding and load-use | 9 cycles, 1 hazard stall; Execute empty in cycle 6 |
| `MOV A,7; MOV B,6; MUL A,B; ADD A,1; HLT` | multiplier | MUL occupies Execute cycles 4 to 23 (20 cycles); 26 cycles in all, CPI 6.50 |
| `MOV SP,5000; CALL f; NOP; HLT; f: MOV A,1; RET` | CALL and RET | CALL predicted taken (1 empty slot); the stack store uses the bus in Memory, so Fetch waits one cycle; RET leaves 3 empty Execute slots |
| `DIV A, B` with B = 0 | divide trap | `muldiv busy` in Execute cycle 4, `trap -2, redirect->-18` in cycle 5; with zeroed memory at the vector: ILL traps, vector −1, repeating every 3 cycles |

## How the processor is tested

| Test | What it proves |
|---|---|
| `CpuRandomTests` | 64 random programs (with 20 kinds of "happenings": interrupts, traps including the three of the page guard, port writes...) run on circuit and on `ReferenceCpu`, an instruction-by-instruction interpreter written from `docs/spec/01-isa.md`; registers, flags and memory must agree |
| `CpuChaosTests` | 96 seeds × 5000 cycles, 36 named situations (jumps right behind compares, loads right behind stores, interrupts during MUL, page faults behind jumps and loads, ...). A long variant runs for `T18_FUZZ_SECONDS` (default 50) from seed `T18_FUZZ_SEED` (default 1000) |
| `BoardLockstepTests` (with `Board/Lockstep.cs`) | 600 programs, seeds 1000 to 1599: the whole board at gate level against the fast engine, step by step |
| `A_wrong_trit_in_the_circuit_is_noticed` | a **planted fault**: one trit of `u1/core/registers/c` or `u1/core/special/epc` is flipped in the circuit and the lock-step test must fail. It proves the lock-step test can see errors at all |
| `StructureTests` | design rules: at most 40 instances per module, 2 to 6 sentences of documentation per module, the role of every net kept, binary nets never 0 |
| `PipelineViewTests` | the pipeline view reads what the stages hold |
| `CellCircuitTests` | every library gate at transistor level gives its table level on every legal input, fully driven, without steady current (see `gates.md`) |

Some of them were run while this page was written:

| Run | Result |
|---|---|
| `StructureTests`, `PipelineViewTests` (filter) | 9 passed, 0 failed |
| `A_wrong_trit_in_the_circuit_is_noticed` (both cases) | passed |
| `CpuRandomTests.ManyRandomPrograms_AgreeWithTheReference` | passed (298 s) |

The other tests were not run. The film output above was produced by running the circuit.

**An error these tests did not find at first.** An outside review noticed that the gates missed an interrupt request whose only chance was between an `EI` and the `DI` right behind it: Decode asked the old I flag, one instruction too early. The reference takes such a request. Decode now waits while IRQ is + and an older instruction may still change I or write a port (`WAIT` in the interrupt gate). `CpuProgramTests.AWaitingInterrupt_FitsBetweenEiAndDi` checks it, the random tests now excuse only one ignored request behind `HLT` or `RETI`, and `CpuChaosTests` insists that a request also meets jumps that were guessed wrong.
