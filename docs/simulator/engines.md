# The three engines

The TERN-1 can be computed in three ways. All three run the same machine: the same memory, the same devices, the same registers. They differ in how much of the real hardware they model, and that decides how fast they are.

| Engine | Unit of work | What is computed | Code |
|---|---|---|---|
| Fast | one instruction | what the instruction does, plus its exact cycle cost from a timing model | `src/TernarySim.Machine/Engine/` |
| Gates | one clock phase | every gate of the CPU and of the support chips | `src/TernarySim.Hardware/GateEngine.cs` with `src/TernarySim.Circuits/CircuitSimulator.cs` |
| Transistors | one clock phase | the conduction of every transistor, cell by cell | `src/TernarySim.Circuits/Transistors/` |

The gate and transistor engines are the same class, `GateEngine`, built with a different `CircuitLevel` (`Gates` or `Transistors`). Only the simulator underneath changes.

## What they share

```mermaid
flowchart LR
    subgraph Shared["Computer (src/TernarySim.Machine/Computer.cs)"]
        M[MemorySystem<br/>RAM, ROM, VRAM]
        D[Devices<br/>timer, keyboard, disk, ...]
        C[CpuState<br/>registers, flags, PC]
        C --- M
        C --- D
    end
    F[FastEngine] --> C
    G[GateEngine<br/>level = Gates] --> C
    T[GateEngine<br/>level = Transistors] --> C
```

- **Memory.** There is one `Computer` and one set of device objects. The gate-level board does not keep its own RAM, ROM, video memory, disk image, shared folder or list of typed keys: the parts of the board reach them in the objects of the `Computer`. A byte written by a program on the gates is therefore already visible to the fast engine.
- **The CPU state.** `CpuState` (`src/TernarySim.Core/Contracts.cs`) holds the nine registers, PC, the S, C and I flags and the mode M, the special registers (EPC, EFL, IVEC, CFG, CAUSE, scratch 0 and 1), the 27 entries of the page guard with their frames (81 in the large one, `GuardSets` says which), whose turn it is (`GuardNext`) and the frame for the next one (`Frame`), the cycle count and the halted flag. It is the only thing that has to cross over when the machine changes engine.
- **The registers of the chips.** All chips that answer to ports are real circuits, so on the gates their registers are flip-flops: the interrupt controllers U9 and U24, the timer U10, keyboard and mouse U11, the disk controller U12, the host bridge U13, system and sound U14, the serial chip U15, the network controller U16, the counters U17, the pins U18, the block mover U19, the clock U23 and the math chip U25. The fast engine keeps the same registers in device objects. When the gates take over, `BoardProbe.LoadDevices` and one transfer class for each chip (`src/TernarySim.Hardware/Board/*Transfer.cs`) copy the objects into the flip-flops; when the fast engine takes back, `Store` copies them out again. Even what is half done survives, for example a character on the serial line. Two things begin anew: the waves of the sound chip, whose phase is nowhere but in the chip, and the video chip, which is a circuit only with `--every-gate` and otherwise works on the device object directly.
- **The switches.** `Computer.Switches` (CFG) and `Computer.WaitStates` are read by all three. CFG is five trits on the board: PIPE (1), FWD (3), BP (9), ICACHE (27), DCACHE (81); `Computer.AllFeatures` is 121, all five on. The processor has a sixth, GUARD (`Computer.GuardSwitch`, 243), which is not a switch of the board: `CpuState.Cfg` keeps it, and the kernel turns it on. The seventh, MAP (`Computer.MapSwitch`, 729), turns on virtual addresses. All three engines obey the modes and the page guard in the same way.
- **The cycle counter.** All engines count the same cycles. The fast engine gets them from `TimingModel`; the circuits count real clock cycles. Only the last line of `tern run --bare` differs: with `--engine gates` or `transistors` it reads the counter when the final `HLT` has left Writeback, with the fast engine when `HLT` has left Execute, so the circuits print 2 cycles more for every program although the counters agree at every instruction before it.

## How the fast engine works, in one paragraph

It decodes each instruction once into a `Decoded` record (handler, registers, length, immediate) and stores it in a table indexed by address. A loop executes handlers until the next device event is due (a timer tick or the end of a disk transfer), then lets the devices catch up. Cycles come from `TimingModel`, which follows the pipeline state exactly. Details are in [fast-engine.md](fast-engine.md).

## How the gate and transistor engines work

`GateEngine` builds the board design once (`Board.Elaborate(CpuOptions)`), gives it to a simulator, and then clocks it.

- `CircuitSimulator` (`CircuitSimulator.cs`) evaluates every cell of the design. Cells are the standard ternary gates (`Gates.cs`: STI, NTI, PTI, MIN, MAX, SUM, CONS, MUX3 and the binary gates), flip-flops and tri-state bus drivers. The simulator plans an evaluation order once (`CircuitSimulator.Plan.cs`) and then settles the nets each phase.
- `TransistorSimulator` has the same interface (`ICircuitSimulator`). For each cell type it solves the switch network once for every input combination with `SwitchSolver`: n- and p-type devices have threshold levels, a node can be at one of five half-rail steps from -2 to +2, and nodes that are joined share charge. A cell instance only remembers its state. The result is checked against the gate table of the same cell, so the two simulators cannot drift apart: a cell whose transistor network does not reproduce its truth table fails the tests (`tests/TernarySim.Circuits.Tests/Transistors/CellCircuitTests.cs`).
- A clock cycle has four phases: clock level -, 0, +, 0. `StepPhase()` moves one phase, `StepCycle()` four, `StepInstruction()` runs until one instruction retires, `Run(cycles)` runs a number of cycles.

Everything the design contains can be watched: `GateEngine.Observe(CpuState)` reads the registers out of the flip-flops, `Pipeline` returns a `PipelineSnapshot` (what each stage holds, stalls, forwarding, predictions, cache and bus activity), and `Simulator` gives access to any net by path.

## Handing over

The circuits cannot take over in the middle of an instruction, because the pipeline holds partial results. The hand-over therefore goes through a safe point: either the pipeline finishes first, or what is in it is forgotten.

1. **Fast to circuits: `GateEngine.Load()`.** It powers the board on, loads the registers and flags from `CpuState` into the CPU's flip-flops (`T18.Load`), refreshes the two caches from memory (or clears them), copies the timer, interrupt, serial and network state into U10, U9, U15 and U16, and withdraws any disk or host-bridge interrupt line that is already pending on the board.
2. **Circuits to fast: `GateEngine.Store()`.** It stops the CPU with STOP and clocks until the pipeline is empty (STOPPED goes to +). A chip that has the bus finishes its burst first. It allows at most 2,000 cycles for this (`DrainLimit`). Then it reads the registers back into `CpuState` (`T18.Store`) and copies the device state back. The cycles spent draining are counted. This is for a machine that runs.
3. **Circuits to fast without running anything: `GateEngine.Rewind()`.** This is for a machine that stands still in front of a user. The state goes back to just before the oldest unfinished instruction, PC points to it, and it and all younger ones are forgotten. No clock cycle runs. Registers change in Writeback, but flags and special registers already change at the end of Execute, so the engine notes their old values each time an instruction leaves Execute, and puts them back (HLT, INT, RETI, EI, DI, MTS, faults and the entry of an interrupt are undone in this way). The exception is an instruction that memory or a device has already noticed: a store, CALL, IN or OUT in Writeback, or an IN in Memory whose device has answered. It counts as finished, together with all older ones, and its register values are taken from the pipeline registers. The full rule is in the comment at the top of `src/TernarySim.Hardware/GateEngine.Rewind.cs`. `ObserveOldest` shows the same state without leaving the circuits. `Progress` counts the instructions and interrupts before the one that is shown; `StepInstruction` runs until it changes, because a fault is counted when it traps, while an older instruction may still be on its way. If a watched access ends while `Store` or `Rewind` takes the state out, `StopOnLeaving` says `Watchpoint`, and a running server stops for it.
4. **When it is not needed.** `GateEngine.IsLive` goes false when the `Computer` changes under the engine (reset, snapshot restore): the `Computer.Epoch` counter was bumped. The next use then calls `Load()` again.
5. **Cache coherence.** A disk transfer or a host-bridge request changes RAM behind the CPU's back. The host bridge bumps `Computer.CacheFlushes`, and both engines empty their caches, the circuit through the CFLUSH wire. The disk, the network and the block mover name the trytes that they write: the fast engine drops them in `CacheModel.Drop`, the circuit finds them with its bus listener (CDROP).

Measured with a throwaway project (a program of arithmetic, loads, stores, a multiply and a call, with all features on and 2 wait states): 20 turns of "300 cycles on the fast engine, 150 cycles on the circuit, then `Store`", for both circuit levels.

```text
Gates: 20 turns, 2,845 instructions, 9,441 cycles (drain cycles 433), real 120 ms, registers and RAM equal to the pure fast run: True
  hand-over state:   PC=1013 S=-1 C=0 I=-1 R=[60000,0,0,1550,1694,1694,242,-7,0]
  pure fast state:   PC=1013 S=-1 C=0 I=-1 R=[60000,0,0,1550,1694,1694,242,-7,0]
Transistors: 20 turns, 2,845 instructions, 9,441 cycles (drain cycles 433), real 175 ms, registers and RAM equal to the pure fast run: True
```

The "pure fast run" is the same program run on the fast engine alone, stopped at the same instruction count. Registers and all of RAM were equal. The 433 drain cycles are the 20 `Store` calls, about 22 cycles each. A hand-over with an empty pipeline (nothing in flight) costs no machine cycles and, measured over 200 rounds of `Load` plus `Store`, 0.06 ms of real time on the gates and 0.12 ms on the transistors.

The probe project is not part of the repository. Its structure is described in [development.md](development.md#measuring-engines-from-a-throwaway-project).

## What a paused machine shows

A machine that stands still in front of a user must show one instruction, and must not have run any instruction that nobody asked for. Five instructions share the pipeline in full flight, and the one that the registers wait for is not the one in the ALU. So the server stops the CPU with STOP and keeps the circuits in a defined place (`GateEngine.Moment.cs`, `GateCircuit.cs`, `MachineHost.Run.cs`):

| What the user did | What the circuits show |
|---|---|
| Paused, or stopped at a breakpoint, with circuits on show | `SyncPausedCircuit` calls `Approach`. The next instruction alone is brought to **Execute**; nothing younger is fetched behind it (`IsSingle`). Nothing has taken effect, so `Rewind` can still take all of it back, even the time (`TakeBackTime`). |
| Instruction step | `StepAlone` runs exactly one instruction to its end (or enters one interrupt) with nothing else in the pipeline, and lets one instruction through at a time. Younger instructions that were already under way are forgotten first. |
| Clock step (cycle or phase) | The pipeline runs as in full flight, so the overlap of the stages is visible. |
| Step unit `fetch` | `Follow` marks the address of the present instruction and the machine goes back to before its fetch. Clock steps then show its whole way through the CPU. The `where` block reports its `stage` (fetch, decode, execute, memory, writeback) until it has left the pipeline. |
| Leaving the circuits (another engine, an edit, a switch, a snapshot, a new breakpoint) | `Rewind` takes back what has not happened yet. The machine is at the instruction that was shown. Only if that instruction has already written memory or used a port does the present line move on to the one after it. |

`ObserveExecute` and `ObserveMemory` give the state the instruction in Execute or Memory works with, so the registers shown are those of the instruction in the ALU. The capture of the logic analyser runs on a second board that `GateEngine.CopyFrom` fills with the state of the live one, so looking ahead does not move the machine.

## How the server picks an engine

The server (`src/TernarySim.Server/Machine/MachineHost.Run.cs`) has one machine thread. It owns the `Computer`, the `FastEngine` and the circuits, and runs in slices of 5 ms. At the start of each slice it decides which engine computes it.

The user's choice is the *engine mode*, set by the `engine` message: `auto`, `fast`, `gates` or `transistors`.

| Mode | Behaviour |
|---|---|
| `fast` | Always the fast engine. Circuits are not computed, even if a view watches them. |
| `gates`, `transistors` | Always that circuit, at whatever speed it manages. The clock setting (Hz) is a ceiling; the real rate is measured and shown in the status block. |
| `auto` | The fast engine, unless somebody is watching a circuit. |

In `auto`, circuits are wanted when a browser has asked to watch nets, transistors, the pipeline or the caches (`MachineHost.WishesChanged` sets `_watched`) and the fast engine is not recording for step-back. Then:

- if the clock is low enough for the circuits to keep up (clock at most 60 % of the larger of the measured circuit speed and 1,000 Hz), the circuits compute everything: this is the case where watching a signal is truthful at every cycle;
- otherwise the fast engine does the work, and at each frame the circuits compute a short **burst** (3 ms of real time) so that the watched nets show real values. The status block then reports `engineNow: "mixed"` and `circuitShare`, the fraction of cycles the circuits computed. Nothing on screen is invented: what you see is what a real cycle of the gates did.

Other rules in the same file:

- **Stepping by line, into, over and out** (`StepGoal`) always uses the fast engine. `RunGoal` calls `LeaveCircuit()` first. The same holds for stepping back and for changing registers or memory from the debugger (`ChangeState`).
- **Stepping by phase, cycle or `fetch`** needs the circuits. If the server has none (a start without a machine), it runs one instruction and says so (`fetch` only says so). Instruction steps use the circuits when they are on show and the fast engine is not recording for step-back.
- **Entering and leaving.** `EnterCircuit` calls `Load()`; `LeaveCircuit` calls `Store()` while the machine runs freely and adds the cycles of the drain to the cycle count. When the machine is paused or does counted steps it calls `Rewind()`, so an edit, a new breakpoint, a switch, a snapshot or another engine finds the machine at the instruction that is shown. A new breakpoint does so in a running machine too. Only if that instruction has already written memory or used a port does the present line move on, to the one after it.
- **Measured speed.** `MeasureCircuits` times each circuit once at install, then smooths the measured rate (`_gateHz`, `_transistorHz`) with a factor of 0.9 for the old value and 0.1 for the new one.
- **Features.** The `features` message switches PIPE, FWD, BP, ICACHE, DCACHE, wait states (clamped to 0..8), the carry-select adder and the page guard (`guard`; left out, it stays as it is). The first five only change `Computer.Switches`; `guard` is trit 5 of `CpuState.Cfg`; the adder needs a different circuit, so the server rebuilds the circuits asynchronously (`PrepareCircuits`) while the machine goes on with the fast engine.

## What each engine costs

Measured with `tern bench --seconds 3` (release build) on 2026-12-27, on the finished machine: the middle of three runs, on a computer that was about 40 % busy with other work. Each row runs one loop of the program on one engine.

| Engine | Clock cycles per second |
|---|---|
| Fast, exact timing | 457.2 million (about 143 million instructions per second) |
| Fast, simple timing (one cycle per instruction, only a speed reference) | 458.1 million |
| Gates, ripple-carry adder | 70,889 |
| Gates, carry-select adder | 79,702 |
| Gates, video and memory too | 64,493 |
| Transistors | 45,843 |
| Transistors, video and memory too | 38,377 |

Read the numbers as sizes, not as measurements to the last digit. They depend on the computer and on what else it is doing: the three runs differ by up to 10 %, and a run on a fully loaded computer the same night gave only 30,892 cycles per second for the gates and 21,192 for the transistors.

The fast engine is several thousand times faster than the circuits. `tern bench` (`src/TernarySim.Cli/BenchCommand.cs` and `CircuitBench.cs`) reports instructions and cycles per second for each engine. The loop takes 3.19 cycles per instruction on the fast engine with exact timing. "Simple timing" is `FastEngine.ExactTiming = false`.

**Chips that rest are left out.** Between two clock cycles most chips of the board see no change at all. Both circuit engines divide the board into areas, one for each chip and for the parts of the processor, and compute an area only when one of its inputs or flip-flops has changed. The gate engine has done this for some time; the transistor engine does it since 2026-12-26 (45 % faster in the same quiet moment: 27,730 to 39,990 cycles per second). `RestingChipsTests` compares every net with an engine that computes everything.

The carry-select adder is a different circuit (`CpuOptions.FastAdder`), and the one the server starts with: more gates, shorter paths (clock period 152.5<!--=fast.ns--> ns against 189.1<!--=board.ns--> ns, 6.56<!--=fast.mhz--> MHz against 5.29<!--=board.mhz--> MHz, measured on the elaborated design). It does not change the cycle count of the model, so it changes the speed of the circuits but not the cycles per instruction.

The small caches (`CpuOptions.LargeCache` false) are a different circuit too, and they do change the cycles. So the `Computer` has to know about them: `Computer.LargeCache` tells the fast engine which caches to count with, and `GateEngine.Load` and `Reset` throw an `InvalidOperationException` when it does not agree with the processor. The server changes it in the moment in which it takes the new circuit into use (`ReplaceCircuits`), because until then the old one may still take over the machine.

The **large page guard** (`CpuOptions.LargeGuard`, since 2027-01-02) is handled in the same way: `Computer.LargeGuard` has to agree with the processor, and the server changes both together. A snapshot says which guard its machine had. A machine with the other one drops the entries, and the kernel enters the pages again.

**Every gate** (`CpuOptions.EveryGate`) is another choice of circuit: U8 and the memory chips as gates, only the arrays as numbers ([video.md](../hardware/video.md)). It changes neither the cycles nor what programs see, so the `Computer` does not have to know about it. The transistor engine runs about 22 % slower with it; for the gate engine the loss was 18 % in one run and not visible in another. `GateEngine` then has a little more to do at a hand-over: `VideoTransfer` loads the registers of U8, the counters of the beam and the trytes that are already fetched from the `Computer`, worked out for the present cycle.

## How the engines are kept in agreement

Four kinds of tests tie the engines together.

| Test class | What it does | Project |
|---|---|---|
| `LockstepTests` | Runs the fast engine against `SpecMachine`, a second implementation written from the spec only, on random self-modifying programs. After every instruction the registers, flags and memory must be equal. Seeds 1 to 4, exact and watched modes. `TERNARY_FUZZ` multiplies the number of programs. | `tests/TernarySim.Machine.Tests` |
| `TimingTests` | Measures cycles per loop round against the timing table of the spec, and checks that the shortcuts in `TimingModel` give the same cycles as the full calculation. `PipelineOracle` is a cycle-by-cycle model of the pipeline control rules, written independently. | `tests/TernarySim.Machine.Tests` |
| `BoardLockstepTests` | Runs random programs and programs that use devices and interrupts on the gate board and on the fast engine together, for every switch setting from 0 to 31 and wait states 0 to 8. The engines take turns for random numbers of cycles with hand-overs between. After every instruction, registers, flags and cycle counts must be equal. Two sabotage tests flip one trit inside the gate registers and prove that the comparison notices. | `tests/TernarySim.Hardware.Tests` |
| `BoardTimingTests` | The timing model must be exact against the gates for the usual switch settings (and for all 32 settings in the long tests). | `tests/TernarySim.Hardware.Tests` |

In the last full run, on 2026-12-27, the `Machine` project had 555 tests and the `Hardware` project 492 (without those marked `Long`), and all of them passed. `LockstepTests` is in the first; the other three classes are in the second. (`tools/test.sh` takes a build tag, a test project name and an optional xunit filter; see [development.md](development.md#testing).)

The cycle-for-cycle agreement is possible because the fast engine's `TimingModel` does not approximate. It tracks the same four stages (Fetch, Decode, Execute, Memory) that the gate pipeline has, with the same hazard rules, and several shortcuts that are only allowed if they give exactly the same answer. `TimingModel.AlwaysFully` is a test hook that disables the shortcuts; `Shortcuts_GiveTheSameCyclesAsTheFullCalculation` runs both ways.
