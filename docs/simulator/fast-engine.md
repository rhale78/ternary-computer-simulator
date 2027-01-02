# The fast engine

`FastEngine` (`src/TernarySim.Machine/Engine/`) executes T18 instructions directly and counts the exact number of clock cycles the real pipeline would need. It runs about 120 million instructions per second with exact timing (see the measurement in [engines.md](engines.md#what-each-engine-costs)). Four ideas make that possible: instructions are decoded once, the engine runs in a tight loop until the next device event, the inner loop is specialised for the situation it is in, and the timing model is reduced to a table lookup in the common case.

| File | Contents |
|---|---|
| `FastEngine.cs` | Public API, the outer loop `RunUntil`, interrupts, special instructions, access checks |
| `FastEngine.Loop.cs` | The inner loop `RunLoop<TMode>` and the loop modes |
| `FastEngine.Guard.cs` | Modes and the page guard: the table of rights, the forbidden instructions, `MTS CAUSE` |
| `Handler.cs` | The `Handler` enum (one value per kind of decoded instruction), `HandlerTable` (instruction to handler, traits per handler) |
| `DecodeTable.cs` | The table of decoded instructions, one entry per address |
| `TimingModel.cs`, `TimingModel.Table.cs` | Cycle accounting and the table of pipeline situations |
| `TimingModel.Causes.cs`, `CycleCause.cs` | What each cycle was spent on |
| `CacheModel.cs` | The two caches |
| `EngineStatistics.cs` | Counters |
| `BreakpointSet.cs`, `ConditionExpression.cs` | Breakpoints, watchpoints and conditions |
| `UndoLog.cs` | History for stepping back |
| `../Snapshot.cs` | Whole-machine snapshots |

## The public interface

| Member | Meaning |
|---|---|
| `Run(long maxCycles)` | Runs for about this many cycles. The last instruction may end a little later. Time also passes while the CPU waits in HLT, up to the next timer or disk event. Returns a `StopReason`. |
| `Step()` | `Run(1)`: one instruction, or the acceptance of one interrupt. |
| `StepBack()` | Takes back the last instruction or interrupt, and what it has added to `Statistics`. False when nothing is recorded. |
| `Recording` | Switch on to be able to step back. |
| `ExactTiming` | Default true. False counts one cycle per instruction. |
| `StopOnFault` | Stop with `StopReason.Trap` on an illegal instruction or a division by zero. |
| `CountAddresses`, `HottestAddresses(n)`, `ExecutionCount(a)` | How often each address ran (for the profile view). |
| `Statistics` | `EngineStatistics`. |
| `Breakpoints` | `BreakpointSet`. |
| `CyclesUntilNextEvent` | 0 when an interrupt is pending, else the cycles until the timer or disk event. |
| `CachedAddresses(bool data)`, `BranchCounters` | What the caches hold, the 27 predictor counters, for the views. |

`StopReason` values: `Budget` (the cycles were used up), `Breakpoint`, `Watchpoint`, `Halted` (the CPU sleeps and nothing scheduled can wake it within the budget), `PowerOff`, `Reset` (the program asked for it, the host calls `Computer.Reset`), `Trap`.

## Predecoding

An instruction is up to three trytes long and its fields have to be unpacked: form, operation, rd, rs, immediate. Doing that every time would dominate the run time. The engine therefore keeps a `DecodeTable` of `Decoded` records, one per address in the *tracked range* of memory (`MemorySystem.TrackedMin`, `MemorySystem.TrackedSize`: 52,032 × 64 = 3,330,048 addresses from -1,624,681 to 1,705,366). The range covers ROM, RAM and VRAM and the unmapped space between them, so code may run from any of the three regions.

```text
Decoded { Handler, Rd, Rs, Length, Value }
```

- `Handler` is an enum value that already combines operation and form (for example `AddReg`, `AddImm`, `MulReg`, `MulImm`). `Handler.Decode` means "not decoded yet": the table is filled lazily, when execution first reaches an address.
- `Value` is the immediate. For a relative jump the target is resolved at decode time, so the loop adds nothing.
- A jump to an address outside the tracked range ("far") lands on one extra entry, `Handler.Outside`, which behaves as an illegal instruction.
- `HandlerTable.TraitsOf` gives each handler a set of flags the timing model needs (reads or writes Rd, Rs or SP, late result, loads, stores, port access, word access, multiply or divide, conditional, control transfer, and so on).

### Self-modifying code

A program may overwrite its own code. The memory system marks every 64-address page that holds decoded code in `MemorySystem.CodePages` (`PageShift` 6). Any store into a marked page calls `CodeWritten`, and the engine runs `Forget(address)`, which clears the entries at that address and at the two before it (an instruction can start up to two trytes earlier and reach the written tryte). Larger changes use other hooks: `ForgetAll` after a ROM load or a snapshot restore, and `CodeReplaced` for block writes by devices (disk, host bridge), which go through `MemorySystem.WriteBlock`. The lockstep tests write random programs that modify themselves and compare against a second implementation (see [engines.md](engines.md#how-the-engines-are-kept-in-agreement)).

A caller that writes `Memory.Ram`, `Rom` or `Vram` directly, bypassing `WriteTryte`, must call `MemorySystem.ArraysChanged()`.

## Running in batches

`RunUntil(end)` is the outer loop. Each round it:

1. lets the devices catch up with the CPU's cycle counter (`PassTime`);
2. returns when the program asked for power off or reset, when a stop was requested by a breakpoint or watchpoint, or when the cycle budget is used up;
3. accepts an interrupt if I is + and one is pending (`AcceptInterrupt`), with exact timing in place of the right instruction, see [below](#an-interrupt-at-work);
4. if the CPU is halted: moves time to the next event, or returns `Halted` when there is none;
5. computes `limit = min(end, cycles + CyclesUntilNextEvent)` and runs the inner loop up to `limit`.

So devices are not polled per instruction. The timer and the disk report when their next event is due, and the inner loop runs without looking at any device until then. A device that is *read* (an `IN` instruction) goes through `ExecuteSpecial`, which first calls `PassTime`. In the pipeline a port is used in Memory, a few cycles after the fetch that `Cycles` counts. `TimingModel.LookAhead` works out that cycle, and the devices run ahead up to it, so a timer that `OUT` starts and a count that `IN` reads are the same as in the gates. `MFS` of `CYC` shows the cycle of its Execute stage in the same way. When a run ends while the devices are ahead, `Computer.Delay` makes them wait until `Cycles` has caught up.

Instructions that need more than the loop wants to handle go to `ExecuteSpecial` and are not counted by the loop: HLT, INT, RETI, SEI, MFS, MTS, IN, OUT, illegal instructions, instructions that an ordinary program may not use, loads and stores that the page guard refuses, and DIV or MOD by zero.

### Modes and the page guard

The circuit compares an address with three of 27 entries (of 81 in the large guard). The fast engine does not: it keeps one byte for every page of the address space (`_rightsOfPages` in `FastEngine.Guard.cs`; 0 no right, 1 read, 3 read and write as bit flags `MayRead` and `MayWrite`), and the inner loop looks up one byte for each load and store. `MTS CAUSE` writes an entry into `CpuState.Guard`, and `WriteGuard` (or `ReadGuard`, when somebody else has changed `CpuState`) updates the bytes. The guard is on (`IsGuarded`) when the mode is not - and the GUARD trit of CFG is +. The inner loop reads that once before it starts, because whatever changes it, an `MTS`, a trap or a `RETI`, ends the loop.

When a load or store is not allowed, the loop jumps to `Refused` and leaves, with nothing changed. `ExecuteSpecial` then raises the trap: vector -5 if the page has a right (so it is read only), else -4. It puts the page into CAUSE next to the vector number. A push, pop or postincrement does not move its pointer. A call whose return address may not be stored, or a RET whose address may not be read, is refused in the same way.

A program with virtual addresses (MAP) does not use the inner loop at all. `FastEngine.Mapped.cs` runs it one instruction at a time, as the circuit does, and asks `Map.TryFind` for every fetch and access. That is much slower to simulate than an ordinary program, and it leaves the ordinary path as it was.

`IsForbidden` is the check of the privilege: in mode + (ordinary program) HLT, RETI, SEI, MTS, IN and OUT are treated like an illegal instruction, but they trap to vector -3 and count as the instruction that they are. Every trap sets the mode to - (`EnterTrap`).

For the timing model a refused access is the handler `Refused`, used only there: the instruction ends in the Memory stage, does not touch the caches or the bus, and costs one cycle in that stage. `CycleLedger.TakeBack` corrects the causes of the cycles that the instruction in Execute, which the trap throws away, had cost.

## One loop, seven shapes

The inner loop `RunLoop<TMode>` is generic over a struct implementing `ILoopMode`. .NET compiles a separate copy for each struct type, and because the mode's properties are `static abstract` constants, the JIT removes every branch that tests them. The modes:

| Mode | When | What is switched on |
|---|---|---|
| `Quick` | `ExactTiming` false, nothing watched | fixed cycle costs |
| `QuickWatched` | `ExactTiming` false, breakpoints, recording or address counting active | the same plus per-instruction checks |
| `Exact` | exact timing, instruction cache cannot be used | full `TimingModel.Account` per instruction |
| `ExactBusBound` | exact timing and both caches off (`TimingModel.BusBound`) | the loop itself counts bus transactions |
| `ExactCached` | exact timing, instruction cache on (`TimingModel.Cached`) | counts through the table of pipeline situations |
| `ExactNear` | exact timing, an event is a few instructions away | full `TimingModel.Account`, and a look at the time before each instruction |
| `ExactWatched` | exact timing, something watched | the full model plus checks |

`watched` is true when any breakpoint exists, when recording is on, or when address counting is on. The mode is picked at the top of every `RunUntil` round, so toggling a breakpoint changes the mode on the next round at no extra cost to the code that runs without one.

Inside the loop the registers and PC live in local variables. S and C are not computed after every operation: `sign` and `carry` hold the exact, unwrapped result of the last flag-setting instruction, and the real flags are derived from them only by instructions that read them (conditional jumps, SET, ADC, SBB, MFS FLAGS). This follows the definition in the ISA spec, where S is the sign of the exact result before wrapping.

## Exact timing

The timing model gives each instruction the cycles the gate pipeline needs. It is exact, not an estimate: `BoardTimingTests` and `BoardLockstepTests` compare cycle counts with the gates (see [engines.md](engines.md#how-the-engines-are-kept-in-agreement)).

### The pipeline

Four stages matter: Fetch, Decode, Execute, Memory (then writeback, which costs no cycle of its own). For each instruction in flight the model keeps how many cycles are *left* in each stage, and a few shared facts: when the bus is free, when the data access of the older instruction ends, whether the older instruction waits for a load, and whether a control transfer redirects Fetch.

Costs from the spec (`docs/spec/05-circuits.md`), each confirmed by a measurement for this document. The measurement is a loop of 9 instructions run on the fast engine (all features, 2 wait states), cycles per round minus the 10 cycles of the same loop with nothing special:

| Event | Spec | Measured extra cycles per round |
|---|---|---|
| Plain instruction (ADD) | 1 cycle | 0 (8 ADD, DJNZ: 10 cycles; 16 ADD: 18) |
| Load, result not used at once | 1 cycle | 0 |
| Load followed by its use | 1 empty slot | 1 |
| Store | bus transaction, 2 cycles longer | 2 |
| MUL | 20 cycles in Execute | 19 more than an ADD |
| Predicted taken jump | 1 empty slot | 1 |
| CALL and RET together | a store, a predicted jump and a return (3 empty slots) | 6 |

With all five features off (PIPE, FWD, BP, ICACHE, DCACHE) the same loops cost 63 cycles for 8 ADD and a DJNZ, because every fetch is a bus transaction of 1 + W cycles and Fetch starts only when the pipeline is empty. The MUL loop costs 82 cycles then.

### Branch prediction

27 counters, indexed by the low three trits of the instruction address (offset by 13). Each counter holds -1, 0 or +1. A conditional jump is predicted taken when its counter is above 0 or, on a tie, when the jump goes backwards. After execution the counter moves one step towards the real outcome. Statistics count `ConditionalBranches`, `TakenBranches` and `Mispredicted`. The counters are visible as `FastEngine.BranchCounters` and the gate-level predictor (`src/TernarySim.Hardware/Cpu/Predictor.cs`) has 27 one-trit counters addressed the same way.

When a jump is taken or mispredicted, Fetch has already started reading the wrong path. `TimingModel.FollowWrongPath` models those fetches, because they fill the instruction cache and use the bus.

### The accounting functions

`TimingModel.Account` is the general calculation with several shortcuts that must give identical results to `AccountFully`: the *smooth* case (nothing in flight can stall), the *bus-bound* case (caches off), and the *cached hit* case `AccountHit` (instruction cache hits). `TimingModel.AlwaysFully` is a test hook that disables the shortcuts, and the test `Shortcuts_GiveTheSameCyclesAsTheFullCalculation` compares both. For the bus-bound loop the model can hand the whole state over to the inner loop (`TryHandOver`) and take it back (`TakeBack`).

### The table of pipeline states

For the common case, an instruction cache hit, the cycles of the next instruction depend only on how the older instructions lie in time relative to now. That is a small set of situations, so the engine numbers them and builds a table (`TimingModel.Table.cs`).

A `Situation` is twelve values, with times counted from the cycle in which instruction 1 (the one just ahead) left Fetch:

| Field | Meaning |
|---|---|
| `LeftExecute2` | when instruction 2 leaves Execute |
| `BusFree` | when the bus is free |
| `MemoryDone2` | when the data access of instruction 2 ends |
| `Extra1` | extra Execute cycles of instruction 1 (the multiply or divide cost, 19) |
| `Bus1`, `Bus2` | whether instruction 1 or 2 uses the bus |
| `WaitsForLoad1` | whether instruction 1 depends on a load of instruction 2 |
| `Redirect1` | what instruction 1 does to Fetch: `None`, `Decode`, `Execute` or `Memory` |
| `BusWait3`, `DataWait3`, `Extra2`, `Trap1` | why the older instructions waited. They do not change the number of cycles, only their causes |

The next instruction is described by an *event* of 5 bits: wait for load (1), uses the bus (2), multiply or divide (4), and the redirect kind shifted by 3. The table is indexed by `(situation << 5) + event` and each entry is one `ulong`:

```text
bits 63..32  how often the entry was used since the last reading of the statistics
bits 31..16  cycles for this step
bits 15..0   the number of the next situation
```

Entries start at 0 and are worked out the first time they are needed by `Extend`, which sets up the situation, runs `AccountHit`, and reads the answer back. The table holds at most 2,048 situations (`MaxSituations`); if it fills, it is cleared and starts again. It is also cleared whenever the wait-state setting changes, and it is only used up to 100 wait states (`MaxTableWaits`; the user interface allows at most 8).

How many situations occur in practice? Measured with a throwaway project that reads the model's private list by reflection:

```text
bench loop, all features, 2 wait states: 1,567,490 instructions, 5,000,002 cycles, 29 situations
bench loop, all features, 0 wait states: 1,719,949 instructions, 5,000,006 cycles, 18 situations
bench loop, all features, 8 wait states: 1,238,215 instructions, 5,000,014 cycles, 29 situations
TernDOS boot and DIR: 6,094,867 instructions, 10,315,393 cycles, 223 situations
```

The operating system uses 223 situations after booting and listing a directory; a small loop uses under 30. The 2,048 limit is far away.

## What the cycles were spent on

Every cycle has exactly one cause (`CycleCause`), so the causes always add up to `Cycles`. The question asked about each cycle is: **does Fetch hand an instruction to Decode at its end?** If it does, and the instruction is not dropped again, the cycle is `Work`. There is one such cycle per finished instruction. If it does not, something held it up:

| Cause | The cycle was lost because |
|---|---|
| `Instructions` | Fetch waits for memory: the instruction cache is off or missed |
| `Data` | the instruction in Memory waits for its own load, store or port access |
| `Bus` | Fetch and Memory want the only bus at the same time |
| `LoadUse` | with forwarding, an instruction needs what the load just before it is still fetching |
| `NoForwarding` | without forwarding, an instruction waits in Decode for its registers to be written |
| `MulDiv` | the multiplier or divider is at work |
| `Branch` | a jump, call or return made what was fetched behind it useless |
| `Flush` | `MTS CFG` emptied Fetch and Decode |
| `Trap` | an interrupt or trap was entered, or left with `RETI` |
| `OneAtATime` | the pipeline is off, and Fetch waits for the instruction before to leave the last stage |
| `Asleep` | `HLT` |
| `Lent` | the block mover U19 asks for the bus or has it, so Fetch may not begin anything |

**The rule for overlaps: the oldest waiting instruction decides**, because all others stand behind it. So the stages are asked from the back: Memory, then Execute, then Decode, then Fetch. A fetch that waits for memory during a multiplication costs nothing extra, and is not mentioned. What Fetch does behind a jump that has not been settled belongs to the jump, even if it waits for memory there. Consequently a cause says what could be saved *first*: with that cause gone, some of its cycles may turn up under another one that it had hidden.

**Fast engine.** Decoding which cycle belongs to whom for every instruction would be too slow. The inner loop only counts how often each entry of the table is used (and, with the instruction cache off, each kind of bus step). `TimingModel.Fold` multiplies these counts by the causes of the entry when somebody reads the statistics. `Explain` cuts the time between two instructions leaving Fetch into causes. With simple timing nothing is known about stalls: one cycle per instruction is work.

**Circuits.** `GateEngine.Causes` is a `CycleLedger`. It looks at the control wires at the end of every cycle and applies the same rule. When an instruction leaves Fetch, nobody knows yet whether a jump ahead will drop it, so its cycles stay provisional until it leaves Decode. A reading in between can therefore differ by the at most four instructions in flight, but the sum is always right. When the simulator takes the machine out of the circuit and forgets instructions that were on their way, their fetches become `OneAtATime`: they are fetched again and count as work then.

**They agree.** `tests/TernarySim.Hardware.Tests/Board/CycleCauseTests.cs` runs 608 random programs on both engines, with all 32 settings of the five switches and 0 to 5 wait states, and compares every cause. 192 of them empty the caches all the time. The programs also read the cycle counter, and their registers must be equal too. `WakeUpTests` lets the timer and the disk wake the processor from `HLT`: both engines enter the handler in the same clock cycle. The same class runs handlers full of `OUT`, `SEI` and `MTS` while their request still waits: the circuits then keep the next instruction in Decode until such an instruction can no longer change the request (`WAIT` in the interrupt gate), and `TimingModel.HoldNext` does the same. These cycles count as `Trap`. An interrupt that finds the processor at work replaces the same instruction on both engines, and the handler begins in the same cycle: `InterruptAtWorkTests` compares 1,664 random programs, with their causes. The next section says how. One difference remains. The fast engine has always finished an instruction when `Run` returns, so what comes from outside between two runs (a key, a character on the serial port) can only interrupt the one after it, and after a port access it reaches its device a few cycles later.

### An OUT that empties the caches

A write to the host bridge empties the caches. That happens in the last cycle of the `OUT` in Memory, when Fetch is already one or two instructions further. So the engine does not empty the instruction cache at once. `TimingModel.FlushAt` notes the cycle, and until the pipeline is past it, every instruction goes through the full calculation (`AccountFully`), which knows three cases:

| Fetch at that moment | What happens |
|---|---|
| has passed the instruction on to Decode | nothing, it stays |
| is reading it from memory | the transaction ends, and what it brings stays in the cache |
| has it, but Decode is still occupied | Fetch has no other place for it than the cache, so it is read once more (`IsLostInFetch`) |

The third case needs an instruction that waits long in Decode, as one does behind an `OUT` while an interrupt request is pending. A look ahead (`LeavesDecode`, `LookAhead`) that passes the moment puts the cache back afterwards.

A `CALL` that the page guard refuses is similar: Fetch has gone to its target before Memory notices, and what it read there is in the cache (`RefusedCall`).

### An interrupt at work

In the gates an interrupt takes the place of the instruction that is in Decode when the request comes. The inner loop of the fast engine finishes one instruction after the other, so it must know beforehand which one that will be. It gets there in three steps (`FastEngine.MeetRequest`), only while the I flag is + or an `OUT`, `SEI` or `MTS` is still at work:

1. Up to `TimingModel.Window` cycles before the next event, nothing can still be in Decode when it comes, and the loop runs as always.
2. From there on, the loop `ExactNear` asks before every instruction for `LatestDecode`, a cheap estimate that is never too early.
3. When the estimate reaches the event, `LeavesDecode` runs the instruction, and the fetches behind it, on a copy of the timing model and so finds its last cycle in Decode. If the event comes later, the instruction runs. If not, the devices go on to the event, and if that brings a request, the interrupt takes the instruction's place.

This costs about 2 microseconds of real time for each interrupt and nothing in between. Measured with the loop of `tern bench` and a timer that interrupts every 30,000 cycles, as TernDOS has it at 3 MHz, that is 2 to 3 percent; `tern bench` itself, which has no interrupts, is as fast as before. A program that is interrupted every 500 cycles runs at half the speed.

### Other chips take the bus

The block mover U19 ([block-mover.md](../hardware/block-mover.md)), the disk controller U12 and the network controller U16 ask for the bus with HOLD. They get it as soon as no transaction is under way, and the processor goes on until it needs the bus itself. So for the engine a **loan** is one more transaction on the bus, only a long one, and the only question is in which order the transactions come:

1. `Computer.CyclesUntilHold` gives the cycle of the request, `TimingModel.Hold`. Up to `TimingModel.Window` cycles before it, the inner loop runs as always. Near a loan every instruction goes through the full calculation (`NearLoan`).
2. Before each transaction of its own, the timing model looks whether it would begin at Hold or later. Then the chip goes first: `TakeLoan` asks the engine, and the engine lets the devices run on to the end of the loan (`Lend`, `LendDevices`). Two chips can come one after the other.
3. If nothing needs the bus, the loan lies behind the program sooner or later, and `SettleLoans` books it.

So the devices are ahead of the program during a loan, as they are for a port access. The memory they move is changed at the beginning of the loan already. A program could notice that only by looking at memory that is just being moved, and the specification says that what it sees there is not defined ([02-machine.md](../spec/02-machine.md#sharing-the-bus)).

A loan can end with an interrupt, and that one takes the place of the instruction that is in Decode at that moment. So before every instruction near a request `MeetRequest` looks ahead: if a loan begins before the instruction leaves Decode, the devices have their turn first, and the loan is kept in a list (`_planned`) until the timing model comes to it.

The cause `Lent` counts only cycles in which an instruction, a load or a store waited for the chip. `BlockMoverTests` and `VirtualMemoryBoardTests` compare memory, registers, cycles and causes with the gates over random programs. While no transfer runs, all this is a few comparisons per batch.

Three limits remain, and none of them changes what a program computes:

- **Stepping back.** A step ends with an instruction, not with a burst. With simple timing, going back can therefore end just behind a burst, up to 230 cycles from where the step forward began, or a sector of the disk when the processor sleeps.
- **Leaving the engine during a loan.** The devices may be a whole burst ahead of the program when a run ends, 217 cycles at two wait states, or up to the end of a sector (about 870 cycles) when the processor sleeps and the disk keeps the bus. A snapshot, or the gates when they take over at that moment, get the devices as they are: the burst is done, and the processor does not wait for it any more. So a transfer can end that much too early after a hand-over.
- **Awake for a moment.** An interrupt wakes the processor during a burst of the disk, and its handler lies in the cache and executes `HLT` again before the burst is over, without one access to the bus. On the gates the disk then finds a sleeping processor and stays. The fast engine has decided "awake" already, and makes the pause.

## Caches

`CacheModel` models the instruction cache and the data cache. Each holds 2,187 trytes in three banks of 729. Trit 0 of the address chooses the bank and trits 1 to 6 the entry within it. With `Computer.LargeCache` false it is 729 trytes, 243 in a bank, and trits 1 to 5 (`IsLarge`). A flag array answers "is it there?" in one lookup, and a fill stores three consecutive trytes per bus transaction. `Holds(address, length)` asks whether a range is present. Addresses whose trits 17 to 14 are not all zero are never cached, except the upper RAM (trit 14 = +), which only the small caches leave out; the model keeps this rule because the circuit does. A disk transfer or a host-bridge request changes RAM without the CPU knowing, so the devices bump `Computer.CacheFlushes`, and the timing model empties both caches the next time it sees the changed number, or in the right cycle when an `OUT` did it (see above). `FastEngine.CachedAddresses` lists what the caches hold at present, which is what the Caches view shows.

## Statistics

`EngineStatistics` counts, since the last `ClearStatistics()`:

| Counter | Meaning |
|---|---|
| `Instructions`, `Cycles` | totals; `CyclesPerInstruction` is derived |
| `CyclesFor(cause)`, `CyclesByCause()` | see above |
| `ConditionalBranches`, `TakenBranches`, `Mispredicted` | conditional jumps only. `Mispredicted` needs exact timing |
| `Jumps` | everything that left the straight line, conditional or not |
| `LoadUseStalls` | cycles lost behind a load, with forwarding |
| `InstructionCacheHits`, `InstructionCacheMisses`, `DataCacheHits`, `DataCacheMisses` | the caches |
| `MemoryReads`, `MemoryWrites` | data accesses |
| `Interrupts`, `Traps` | accepted interrupts and traps |
| `InstructionMix()` | executions per operation |

The server sends these in the `stats` block and turns the totals into rates for the Performance view.

## Breakpoints, watchpoints and conditions

`BreakpointSet` holds three kinds of rule.

| Kind | Added with | Stops |
|---|---|---|
| Code | `AddCode(address, condition?)` | **before** the instruction at that address runs |
| Data | `AddData(start, length, access, condition?)` with `DataAccess.Read`, `Write`, `Change` (a write that stores a different value) or `Any` | **after** the instruction that touched the range |
| Port | `AddPort(port, access, condition?)` | after an `IN` or `OUT` on that port |

Every rule has `Enabled`, `HitCount`, `SkipCount` (ignore this many hits first) and a `Condition`. The set also remembers where the machine last stopped (`StandsAtStop`, `NoteStop`) so that running on from a breakpoint does not stop again at the same place, even if the next run happens on another engine.

A **condition** is a text parsed by `ConditionExpression`, at most 1,000 characters and 50 levels deep. It may use the registers (`SP`, `FP`, `Y`, `X`, `A` to `E`), `PC`, `FLAGS`, `EPC`, `EFL`, `IVEC`, `CFG`, `CAUSE`, `CYC`, `SCR0`, `SCR1`, the flags `S`, `CARRY` and `I`, numbers in the literal forms of the assembler (`T3.TryParse`: `42`, `0t1T0`, `0z01M`, `0x1F`), character constants like `'x'`, symbols (through a callback the server supplies from the symbol files), `[address]` for a word, `tryte[address]` for a tryte, the C operators `|| && == != <= >= < > + - * / %`, and unary `-` and `!`. A condition that is not valid is refused when the rule is added: in the probe below, `"A >"` raised `The condition ends too early.`

Measured with a throwaway project on a small program (a loop of 500 rounds filling a table, so `C` counts down):

```text
fill at 1009, table at 1034
Breakpoint at PC 1009, C = 250, hit count 1, instructions 2754
running on from the stop: Breakpoint at PC 1009, C = 250, hit count 2
data rule: Watchpoint at PC 1014, word at table+20 = 3430, hit count 1
bad condition: The condition ends too early.
```

The code rule was `AddCode(fill, "C == 250")`; it stopped in the first pass of round 250 and, when told to run on, stopped again at the next time `C` was 250 (a later outer iteration). The data rule watched two trytes at `table + 20` for writes and stopped at PC 1014, the instruction after the store.

Rules put the engine into a watched mode (`QuickWatched` or `ExactWatched`), which costs speed. With no rules, recording off and no address counting, the loop pays nothing for the feature.

## Stepping back

With `Recording = true`, each executed instruction or accepted interrupt appends to an `UndoLog`: a ring of the last 131,072 steps (`UndoLog.Capacity`). Each entry keeps the nine registers, the 27 page guard entries and NEXT, PC, the flags (with the mode) and special registers, the statistics, the cycle and instruction counters, and the old values of up to two trytes the instruction stored. A block write by a device is logged too, up to 8 million trytes per block (`MaxBlockTrytes`). `StepBack()` restores the CPU registers and flags and the overwritten memory. `RecordedSteps` says how many steps can be undone. The ring is cleared when `Computer.Epoch` changes (reset, snapshot restore). The timer, the counters (U17), the pins (U18) and their lines at the interrupt controller go back, too, so that the same interrupts come again at the same instructions. What the outside world has a part in is *not* undone: the keyboard queue, the disk, the serial line and the network.

Measured:

```text
after 3 steps: PC 1018, instructions 3, recorded 3
after 2 step backs: PC 1015, instructions 1, recorded 1
```

The server turns recording on with the `record` message. While it is on and the machine runs, `auto` mode does not use the circuits (`MachineHost.CircuitsWanted`), because the gates cannot be stepped back.

The port SECRET (97) gives new words from the host at every read, so on its own it would break the rule that a step forward repeats what was stepped back over. `FastEngine.StepBack` therefore tells `SystemPort`, which keeps the words it gave out with the instruction count and PC of each read: the same instruction gets the same word again, any other way gets new ones. A copy made with `Snapshot.Copy`, as for the logic analyser, does not know them and reads words of its own.

## Snapshots

`Snapshot.Save(Computer)` returns a byte array; `Snapshot.Restore(Computer, bytes)` puts it back. Layout: a 32-byte header with the magic `TSNP`, the format version, the unpacked length, 4 spare bytes and the first 16 bytes of the SHA-256 of the data, followed by the data packed with Brotli (quality 3, window 22). The data holds the CPU state (with the 27 page guard entries and the trit NEXT, which says where the next one goes), wait states, switches, every device's state, then RAM, ROM and VRAM.

Not included: the **contents of the disk** (the snapshot belongs to the machine, the disk to the user), open files of the host bridge, the caches and the branch history (they start empty again). `Restore` throws `InvalidDataException` for a bad magic, a version that is newer than the program knows, a length above 16 MiB, or a checksum that does not match. After a restore it calls `Computer.StateReplaced()`, which bumps `Epoch`; every engine then rebuilds what it keeps (decode table, timing state, undo log, circuit state).

The server stores snapshots in the SQLite database and adds the screen text as a preview (see [storage.md](storage.md#the-sqlite-database) and [server.md](server.md)). A snapshot of the booted TernDOS system measured 834,539 bytes in the `size` field of the REST answer (it was 727,800 before the serial port was added; the measurement is from version 2. The `Version` of the format is now 6, and `Restore` reads 1 to 6: version 1 lacks the serial port, 1 and 2 lack the network controller, 1 to 3 lack the modes and the page guard, 1 to 4 the pins and counters, 1 to 5 the block mover; such a snapshot comes back in mode - with an empty guard).

`Snapshot.Copy(from, to)` puts one computer into the state of another without packing anything. It is as fast as copying the memory. The server uses it for the logic analyser, `POST /api/capture`, which computes cycles on a copy of the running machine ([server.md](server.md#logic-analyser-post-apicapture)). Like a snapshot it leaves out the disk, the shared folder and listeners; it does carry over the plug in the serial socket and the clock setting.
