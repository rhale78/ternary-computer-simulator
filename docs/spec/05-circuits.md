# 05. Circuits: transistors, gates, datapath, pipeline, board

`src/TernarySim.Circuits` holds the description language (`ModuleBuilder`, `Sig`), the cell library (`Gates`, `Flops`), the expansion (`Design`) and the gate simulator (`CircuitSimulator`). `src/TernarySim.Hardware` holds the actual computer built with it. Everything in the CPU and its support chips is made of cells, and every cell has a transistor circuit. Only RAM, ROM and SRAM arrays, video, disk, keyboard, mouse, sound and the host bridge are macros, and the ends of the wires that leave the machine.

## 1. Electrical model

Three supply rails: +5 V, 0 V, -5 V. A trit is a voltage at one of the rails. One "unit" is 5 V.

Enhancement MOSFETs in two threshold classes:

| Device | Conducts when |
|---|---|
| N, low threshold | gate is more than 0.5 unit above the lower channel end |
| N, high threshold | gate is more than 1.5 units above the lower channel end |
| P, low threshold | gate is more than 0.5 unit below the higher channel end |
| P, high threshold | gate is more than 1.5 units below the higher channel end |

So an N device with its source at -5 V conducts for {0, +} (low) or only {+} (high), and a P device at +5 V conducts for {-, 0} (low) or only {-} (high). The two-transistor inverters follow directly:

- **NTI** (+ only for -): P high to +5 V, N low to -5 V.
- **PTI** (- only for +): P low to +5 V, N high to -5 V.

**Static three-rail logic.** Each gate has up to three networks between its output and the rails: to +5 V (P devices), to 0 V (N or P devices driven full swing, since both pass 0 V completely) and to -5 V (N devices). Exactly one network conducts for each input combination, so there is no steady current. Inputs are first decoded into full-swing signals by NTI, PTI and binary inverters:

| Condition on x | N device gate | P device gate |
|---|---|---|
| x = - | NTI(x) | not NTI(x) |
| x = - or 0 | PTI(x) | not PTI(x) |
| x = + | not PTI(x) | PTI(x) |
| x = 0 or + | not NTI(x) | NTI(x) |
| x = 0 | two in series | two in series |

Next to an outer rail the threshold classes already separate the levels, so there the input itself can drive the device: P high for x = -, P low for x = - or 0, N high for x = +, N low for x = 0 or +. In the 0 V network the choice between N and P does the job of an inverter. Synthesised cells therefore need only NTI and PTI as decoders.

**STI** uses 8 transistors: NTI, PTI, a P high and an N high to the outer rails, and two in series to 0 V.

Selectors (MUX3, MUX2, GATE0) and bus drivers (TBUF) use transmission gates (N and P in parallel), because one device alone cannot pass all three levels. Binary gates are ordinary CMOS between +5 V and -5 V.

**Flip-flop.** Two latches, each a transmission gate into a pair of STIs in a loop with a feedback transmission gate. The master opens while the clock is -, the slave while it is +, and at 0 both are closed. NTI and PTI of the clock produce the four control signals. Variants with an enable input drive Q through an output stage of their own (four more transistors), because their enable selector is wired to Q and would otherwise disturb the stored trit while EN switches.

**Electron flow.** Electrons move from the more negative node to the more positive one. A gate draws current only while its output moves: a rising output sends electrons from the output to the higher rail, a falling output takes them from the lower rail. The solver reports which transistors conduct, every node level, and for a change the path the charge takes.

## 2. Conventions for modules

- Boolean signals use - and + and are declared `binary: true`. Ternary signals use all three levels.
- Give every module a `Title`, a one-sentence `Summary` and a short `Doc` that teaches why it is built this way. Names on wires are words (`carry`, `target`), not abbreviations nobody could guess.
- Every pin of every chip and connector on the board, and of the large parts inside U1, has a text (`PortDef.Doc`): one or two short sentences that say what the pin carries, what `+`, `0` and `-` mean, who drives it and when it changes. All texts are in `src/TernarySim.Hardware/PinTexts.cs` and `PinTexts.Cpu.cs`. A signal that many chips share (`CLK`, `A`, `D`, `RW`, `READY` …) has one text in `Common`; a chip has an entry of its own only for what is different there. A module gets the texts with `PinDocs = PinTexts.Of("Name")`. `PinTextTests` fails for a pin without a text and for a text without its pin.
- Set `NetRole` on ports: Data, Address, Control, Clock, Flag, Power. The views use it to filter.
- Aim for modules with 3 to 40 parts (the clock buffers not counted), so a screen can show one whole. Prefer a deeper hierarchy to a flat sea of gates.
- Parts and registers get stable, readable names, because paths such as `core/execute/alu/adder/fa3` appear in the UI.

## 3. Datapath parts (`src/TernarySim.Hardware/Datapath`)

Each is a static factory returning a `ModuleDef`. Widths are 18 unless noted; (b) marks binary ports.

| Factory | Ports |
|---|---|
| `Logic.Synthesize(name, inputs, outputs, function)` | builds any truth table of up to 8 input trits as a shared network of MUX3 (a ternary decision diagram), with don't-cares |
| `Adders.Ripple(width)`, `Adders.Select(width)` | A, B, CIN(1) -> S, COUT(1). Same ports; Select computes blocks for carry -, 0 and + and picks one |
| `Words.Sign`, `Words.IsZero`, `Words.SumSign` | A -> S(1); A -> Z(b); A, B -> S(1), the sign of the exact sum without a carry |
| `Shifter.Barrel` | A, N(3), RIGHT(b), ROT(b) -> Y |
| `Alu.Build(options)` | OP(4), A, B, CIN(1) -> Y, S(1), C(1). OP is the op field of 01-isa.md for ops 5..22 and 28 |
| `MulDiv.Build` | START(b), OP(4), A, B -> Y, S(1), C(1), DONE(b), ZERODIV(b). START and OP stay until the cycle in which DONE is +; A and B are taken in the first cycle; results are valid with DONE (cycle 20, or cycle 2 with ZERODIV) and only in that cycle; if START is still + in the next one, a new operation begins |
| `RegisterFile.Build` | RA1(2), RA2(2) -> RD1, RD2; WE1(b), WA1(2), WD1; WE2(b), WA2(2), WD2. A read of a register written in the same cycle returns the new value; port 1 wins over port 2. Parts sp, fp, y, x, a, b, c, d, e each have an output Q |
| `Conditions.Build` | CC(2), S(1), C(1) -> YES(b) |

All are checked against `Semantics` and `T3`.

## 4. The T18 CPU (`src/TernarySim.Hardware/Cpu`)

Five stages: Fetch, Decode, Execute, Memory, Writeback. Every instruction passes each stage once; there is no microcode.

**Pins** of `T18.Build(options)`. (b) marks binary pins, which only use - and +.

| Pin | Trits | Direction | Meaning |
|---|---|---|---|
| CLK, RST (b) | 1, 1 | in | RST needs one rising clock while it is + |
| A | 18 | out | address |
| D | 27 | in and out | shared bus. The CPU drives it only while RW is - |
| RW | 1 | out | + read, 0 idle, - write |
| SIZE | 1 | out | - tryte, 0 word, + three trytes |
| SPACE (b) | 1 | out | + memory, - ports. Port transactions always have SIZE 0 |
| READY (b) | 1 | in | + in the cycle in which the transaction completes |
| IRQ (b), VEC | 1, 4 | in | interrupt request and its vector number |
| HOLD, HLDA (b) | 1, 1 | in, out | another chip asks for the bus and gets it, see below |
| STOP, STOPPED (b) | 1, 1 | in, out | hand-over, see below |
| LENT (b) | 1 | out | + while HLDA or STOPPED is + |
| CFLUSH (b) | 1 | in | + for one cycle empties both caches. It wins over a fill in the same cycle |
| CDROP (b) | 1 | in | + while another chip writes. The bus listener (`u1/listener`) takes A and SIZE, which are inputs then, apart into rows and tags, and at the clock edge every entry with such a tag leaves both caches. It reads a second copy of the tags (`tag_copy` in each bank), so the processor can use the cache in the same cycle |
| CFG | 5 | in | board switches, copied into the CFG register while RST is + |
| HALTED (b) | 1 | out | the CPU sleeps in HLT |
| RETIRE (b) | 1 | out | + in each cycle in which an instruction finishes Writeback |
| CODE (b) | 1 | out | + while an instruction is read (since 2026-12-31). A load that the data cache does not have reads three trytes as well, so SIZE does not tell |

*Bus rules.* A transaction starts in the cycle in which RW leaves 0, or in the cycle after a READY if RW is not 0 then. A, RW, SIZE, SPACE and written data stay the same until READY, and a transaction is never abandoned. READY may depend on RW, A, SIZE and SPACE within the cycle: none of them depends on READY. The CPU takes read data, and memory takes written data, at the clock edge that ends the READY cycle. RW is 0 while LENT is + and no other chip drives it, and from the first clock edge of a reset, which is the one thing that can cut a transaction short.

**Parts.** `core/fetch`, `decode`, `execute`, `memory`, `writeback` are the stages, with the registers `core/fetchDecode`, `decodeExecute`, `executeMemory` and `memoryWriteback` between them. `core/registers`, `special`, `predictor`, `hazards` and `control` serve all of them. Beside the core sit `icache`, `dcache` and `bus`. The cache memories are the only macros; `T18.CreateMacro(node)` supplies their behaviour and returns null for other nodes.

**Fetch.** Reads 27 trits at PC. Next PC = PC + 2 + form, where form is trit 8 of the first tryte and goes in as the adder's carry. Redirects, highest priority first: RET from Memory, a taken jump or trap from Execute, a predicted jump from Decode. A bus read that is under way when the PC changes runs to its end and its result is dropped.

**Decode.** Control signals come from op and form through `Logic.Synthesize`; the table is the C# function `ControlTable.For(op, form)`. Read port 1 selects rd (ALU form R, DJNZ), rs (ALU forms I and L, loads, stores, ports) or SP (CALL, RET). Read port 2 selects rs (ALU form R, unary, MOV) or rd (stores, OUT, MTS, register jumps). Operand B is port 2, the immediate, or a small constant (±1, ±2) for auto-step, stack and DJNZ.

**Execute.** Forwarding selectors, ALU, MulDiv, condition check, branch target adder (next PC + immediate), flags, special registers, traps. A conditional CALL, RET or JMP whose condition fails becomes a no-op here. MulDiv holds Fetch, Decode and Execute until DONE.

**Memory.** Address = ALU result, or operand A for post-increment and RET. Loads, stores, ports. Waits for READY; everything behind it and Writeback wait too.

**Writeback.** Two write ports: the main result into rd, and the stepped address into the base register (auto-step, PUSH, POP, CALL, RET). If both name the same register the main result wins.

**Hazards**
- With forwarding: results go from the Memory and Writeback stages back to Execute. An instruction that uses the result of the load just before it waits one cycle.
- Without forwarding: an instruction waits in Decode until every register it reads has reached Writeback.
- Flags are written at the end of Execute, so a branch right after a compare needs no forwarding.

**Prediction** (CFG trit 2): in Decode, unconditional relative jumps and calls redirect at once. Conditional ones, including DJNZ, follow a history table of 27 one-trit counters indexed by the low 3 trits of PC: + or 0 with a backward target means taken; - means not taken; 0 with a forward target means not taken. Execute moves the counter one step toward the outcome and corrects mistakes. Register jumps, RET and BR3 are not predicted.

**Traps.** INT, illegal instructions and divide by zero act in Execute. An interrupt is accepted in Decode: when IRQ and I are + and Decode holds a valid instruction, that instruction is replaced by a trap whose return address is its own PC. Acceptance waits while SEI or MTS is in Execute, and while a port write is in Execute or Memory, so an instruction that masks or acknowledges an interrupt always takes effect first. While IRQ is + the instruction in Decode waits with it, so a pending interrupt is taken between EI and a DI right behind it.

**HLT** passes through the pipeline like any instruction. In Execute it empties Fetch and Decode and sets the ASLEEP flip-flop, which stops fetching. PC then already points to the next instruction. An enabled interrupt enters through the empty Decode stage with PC as its return address and clears ASLEEP. An interrupt never replaces HLT itself: one that is already pending wakes it at once, so EI followed by HLT cannot lose a wake-up.

**Writing CFG** also empties Fetch and Decode, so the instructions behind it are fetched again under the new settings and, if trit 8 was +, from memory. This is the documented way to run code that was just written: store it, then write CFG with trit 8 at +.

**Mapped programs** (CFG trit 6 at +, mode not -; see "Virtual memory" in 01-isa.md). Fetch begins only when the four other stages are empty, as with PIPE off. Then:

| What | Cycles |
|---|---|
| Fetch | 1 to look up the frame, then the read as usual (1 from the cache, 1 + W from memory) |
| Fetch of an instruction that reaches over the end of a page | the same twice. The second page is only looked up when the first tryte says that the instruction is that long |
| Load, store, SWP in Memory | 1 to look up the frame, then as usual |
| A word in two pages | 2 to look up both frames, then two accesses of one tryte. SWP reads two and writes two |
| Refused | the trap is taken in the cycle of the look-up |

STOP and interrupts do not come between the steps of one fetch. A loan can: the look-up needs no bus, and the read after it waits. A fetch that is refused goes before an interrupt that waits, because no instruction reaches Decode. The cycles of a look-up count as waiting for instructions or data, those of a refused fetch as a trap.

**Caches** (CFG trits 3 and 4). One for instructions, one for data. Each has three banks like main memory, with one data tryte and one tag tryte per entry (8 address trits plus valid). There are two sizes, chosen when the circuit is built; programs cannot tell them apart except by the time they take.

| | small (`CpuOptions.LargeCache` false) | large (the default) |
|---|---|---|
| Entries per bank, trytes per cache | 243, 729 | 729, 2,187 |
| Bank, entry, tag | trit 0, trits 5..1, trits 13..6 | trit 0, trits 6..1, trits 14..7 |
| Serves | trits 17..14 = 0 | trits 17..15 = 0 and trit 14 not - |
| Upper RAM | goes past the cache | is kept |
| Goes past it although memory is there or next to it | 2,391,482 to 2,391,484, whose next row lies in the upper RAM | 7,174,451 to 7,174,453, whose next row lies behind the upper RAM |

With both sizes all trytes needed must hit. A miss runs one bus transaction for three trytes and fills them. Writes go through to memory and update entries that hit, even while the data cache is switched off; a write that memory ignores (ROM, unmapped) changes no entry either. Ports are never cached. A reset empties both caches. The arrays are SRAM macros; tag compare and control are gates.

**Timing**

| Event | Cost |
|---|---|
| Bus transaction | 1 + W cycles; Memory goes before Fetch |
| Cache hit | 1 cycle |
| Taken jump found in Execute | 2 empty slots |
| Correctly predicted taken jump | 1 empty slot |
| RET | 3 empty slots |
| Load followed by its use | 1 empty slot with forwarding |
| Multiply, divide | 20 cycles in Execute; divide by zero traps after 2 |
| PIPE off | Fetch starts only when the pipeline is empty |

**Hand-over.** With STOP at +, Fetch stops; when the pipeline is empty and no other chip has the bus, STOPPED goes to + and stays there. In that state the architectural registers can be read or replaced through a map from names to register paths (`T18.Registers`), so the fast engine and the gates can take turns. `T18.Store(simulator, cpuPath, state)` and `T18.Load(simulator, cpuPath, state)` do it for a whole `CpuState`, including HALTED. After a `Load` following any change of memory, hold CFLUSH at + for one cycle before releasing STOP.

While LENT is + the processor lets go of A, RW and SIZE; resistors pull them to 0. SPACE stays at +, which means memory. Three chips may ask for the bus, in a chain: the disk controller U12, the network controller U16 and the block mover U19. The processor's HOLD is + when one of them asks, and the part `bus` answers alone: the pipeline goes on until Fetch or Memory needs the bus. The flip-flop `open` in its part `lending` remembers that Memory has begun something and is not done, which keeps the two halves of SWP together. The engines sit at the debug connector J2 with STOP and STOPPED. They get their answer only when none of the chips has the bus: a burst that has begun runs to its end first (at most 541 cycles at eight wait states), and while STOP is +, no chip begins a new one. So a hand-over in the middle of a transfer finds the pipeline empty and no transaction under way, and the registers of the three go over like those of the other chips.

A debugger must not wait for that, because the instructions in the pipeline would run. `GateEngine.Rewind()` takes the state from before the oldest unfinished instruction out of the circuit in the middle of a cycle, without a clock edge. An instruction whose effect outside of the CPU has happened (a store, CALL, IN or OUT in Writeback, an IN in Memory that has its answer) counts as finished, and so do older ones.

**Watching.** `new PipelineView(simulator, cpuPath).Read()` returns a `PipelineSnapshot`: what each stage holds, stalls, forwarding, predictions, cache and bus activity. `PipelineCounters` adds snapshots up.

**Options** fixed when the circuit is built: `CpuOptions.FastAdder` picks `Adders.Select`, `CpuOptions.LargeCache` the size of the caches. `CpuOptions.EveryGate` builds the video controller and the memory chips of gates instead of macros. `CpuOptions.LargeGuard` gives the page guard 81 entries in memory cells (`GuardSram`). The four are independent, so there are sixteen boards and eight processors. Modules that differ get `Fast`, `Small`, `Guard`, `EveryGate` or several of them, in this order, behind their name (`T18FastSmall`, `TERN1Small`, `TERN1EveryGate`, `CacheBankSmall`). Until 2027-01-01 the small caches were the default, and the others had `Large` in their names. The fast engine must reckon with the same caches: `Computer.LargeCache` has to agree with the design, and `GateEngine.Load` refuses a computer where it does not.

## 5. The board (`src/TernarySim.Hardware/Board`)

Chips, all built from cells unless marked (m) for macro:

| Ref | Chip | Notes |
|---|---|---|
| U1 | T18 CPU | |
| U2 | clock, reset and port select | makes the ternary clock from the crystal X1, wakes the chip whose port is used, gives all chips with ports a copy of A0 and A1 as REG, joins the cache-flush lines |
| U3 | memory controller | bank addresses, lane rotation, region select, wait states, READY |
| U4..U6 | RAM banks (m) | 3^12 trytes each |
| U20..U22 | upper RAM banks (m) | 3^13 trytes each |
| U7 | ROM (m) | |
| U8 | video (m) with VRAM | |
| U9, U24 | interrupt controllers (ports 9 to 11 and 126 to 128) | the same cell twice. U24 stands behind U9, which passes on its IRQ and VEC when none of its own lines is active |
| U10 | timer | |
| U11 | keyboard and mouse port (interrupt lines 1 and 3) | queue with two pointers and a counter, place of the mouse, two counters that a read sets back. Macros: `keys`, the things on the desk, and the 243 cells of the queue |
| U12 | disk controller (interrupt line 2) | counting registers, checks, bus master with bursts of 27 moves. The disk with a buffer for one sector (`platter`) is a macro |
| U13 | host bridge (ports 63 and 64, interrupt line 4) | address register, detector for the word 1, flip-flop for the interrupt pulse. The folder behind it (m) carries out the request |
| U14 | sound and system port | three oscillators with an envelope each, noise, two mixers with an output wire each (LEFT, RIGHT), POST and power registers. Random numbers, clock setting and log (`outside`) are a macro |
| U15 | serial port (ports 86 to 94, interrupt line 5) | sender, receiver, queue of three trytes. Its socket J9 (m) is the only macro: there the wire leaves the simulation |
| U16 | network controller (ports 104 to 112, interrupt line 6) | sender, receiver, check, address filter, ring of three places. It copies frames over the bus like U12. Macros: its frame memory, and its socket J7 |
| U17 | counters (ports 116 to 121, interrupt line 7) | settings, edge finder, count and pulse for each of three counters; a ring through which each can count the ends of the one before |
| U18 | general-purpose pins (ports -4 to 3, interrupt line 8) | two banks of nine: latch, direction, two flip-flops for each input, changes. The header J10 beside it has the macro `bench`, the switches outside |
| U19 | block mover (ports -13 to -5, interrupt line 10 when asked for) | two address pointers, tryte and row counters, buffer of three trytes and its comparison with what comes in, bus request; drives A, RW and SIZE like U1, U12 and U16 |
| U23 | clock and calendar (ports 68 to 76, interrupt line 9) | divider by 5,000,000, seven counters with carries, table of month ends, leap years, alarm with one comparison. Its receiver (m) brings the time of the host |
| U25 | math chip (ports 144 to 148, interrupt line 11 when asked for) | registers A, B, RESULT; one adder, one shifter and a finder for the first trit, used by all orders; a sequencer of nine steps. Without POWER, from the switch SW4, it is an empty socket |
| U27 | binary coprocessor (ports 131 to 139) | registers A, B and UPPER with 32 bits, a ternary register for numbers on their way in and out; one binary adder whose carries are trits, one ternary adder; four steps of CRC-32 in a row; a sequencer of six phases |
| U26 | bus watcher (ports 149 to 156, interrupt line 12) | a listener on A, SIZE, RW, SPACE, READY, LENT, CODE, RETIRE and HALTED; three places with two sign finders each; the first hit; nine counters |
| | DIP switches, LEDs | CFG, wait states, power of U25 (SW4) |
| | filter parts | 100 nF at every chip, bulk electrolytics, bus pull-to-zero resistors, regulators |

With `CpuOptions.EveryGate` U4 to U8 and U20 to U22 are the modules `RamChip`, `RomChip`, `VideoChip` and `UpperRamChip`. Macros are then only the cell arrays (`RamArray`, `UpperRamArray`, `RomArray`, `VideoArray`), the character memory, the palette memory, the picture count (real time) and `MEMCELL`, one memory cell beside each RAM and video bank that has transistors and shows the lowest trit of the tryte addressed now. An array gets one-hot groups of wires from predecoders and no address. U8 has a pin SLOT (0 to 5), the dot within the clock cycle; on the board it is tied to 0 V. The behaviour of the pins that both builds have is the same, except for the delays of the picture in [02](02-machine.md). The board must keep a period below 200 ns in all designs.

Buses are shared wires with tri-state drivers. The instance names in the module `TERN1` are the references in lower case: `u1`..`u25`, `x1`, `sw1` (CFG), `sw2` (wait states), `sw3` (reset), `sw4` (math chip), `d1`..`d3` (power, disk, HLT), `rn1`..`rn6`, `vr1`, `vr2`, `j1`, `j2`, `j5`..`j9`. The two bypass capacitors of chip n are `cn1` (+5 V to 0) and `cn2` (0 to -5 V). With carry-select adders the module is called `TERN1Fast`.

Top-level inputs: CLK (the crystal's wave), RST (the button), STOP, CFG(5), WAITS(2) = wait states - 4, MATH (+ power for U25). Outputs: STOPPED, HALTED, RETIRE. A host request gives CFLUSH in the cycle whose clock edge changes RAM; U12, U16 and U19 give CDROP in all cycles of their writes.

## 6. Three ways to run

| Engine | What it computes | Speed measured (busy machine, one run each) |
|---|---|---|
| Fast | instructions | 127 to 145 million instructions per second, with exact timing |
| Gates | every gate of the CPU and support chips, every cycle | about 104,000 to 110,000 clock cycles per second |
| Transistors | the conduction of every transistor, every cycle | about 48,000 clock cycles per second |

All three share the same memory and devices and pass `CpuState` between them. When someone watches the circuit while the clock is faster than the gates can follow, the machine runs on the fast engine and switches to the gates for a burst of real cycles in every frame. Nothing on screen is ever made up.
