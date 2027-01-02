# 11. The simulator: three engines

**Level:** Research.
**You need:** [Chapters 1 and 3](03-traps-and-system-calls.md), and [Assembly 4, the pipeline](../3-programming/asm-4-the-pipeline.md). Some knowledge of digital logic (gates, flip-flops, a clock) and of testing.

Everything in this book so far ran on a **simulator**: a program that pretends to be the TERN-1. This chapter is about that program, and about a question that has more depth than it first seems: **how do you know that a simulator is right?** The TERN-1 simulator has three ways of computing the same machine, and the way they are kept in agreement is the best answer this project has.

## 1. The simple story

You want to know what time a train arrives. You can look at the timetable (fast, and correct if the timetable is). You can ask the driver at every station (slower, and tells you more). Or you can watch every wheel turn (very slow, and tells you everything). If all three always give the same arrival time, you trust the timetable. If they ever differ, you have found a mistake in at least one, and **that is the most useful thing a test can do**.

| Engine | Computes | Speed here | What you use it for |
|---|---|---|---|
| **Fast** | one instruction at a time, with a model of how many cycles it takes | 143 million instructions per second | running the system, everyday use, tests of programs |
| **Gates** | every logic gate of the board, four phases per clock cycle | 71,000 cycles per second | watching signals, the pipeline, the caches |
| **Transistors** | every transistor, with levels from -2 to +2 | 46,000 cycles per second | seeing what a gate is made of |

(Speeds from `tern bench`, below. They depend on the computer, on the build and on what else is running.) Both circuit engines **leave out the chips that rest**: between two cycles most of the 27 chips see no change, and a chip is computed again only when one of its inputs has changed. That is why the transistors reach two thirds of the speed of the gates.

## 2. What they share

All three run **the same machine**: one `Computer` with the same memory, the same devices, the same registers. This is the most important design decision of the simulator, and it is stated in the first lines of `docs/simulator/engines.md`:

```mermaid
flowchart TD
    F[FastEngine] --> S["one Computer<br/>MemorySystem: RAM, ROM, VRAM<br/>Devices: timer, keyboard, disk, ...<br/>CpuState: registers, flags, PC"]
    G[GateEngine<br/>level = Gates] --> S
    T[GateEngine<br/>level = Transistors] --> S
```

- **Memory and devices.** The gate-level board does **not** keep its own RAM, ROM, video, disk, keyboard or sound chip. The behaviour of those chips reads and writes the objects of the shared `Computer`. A tryte written by a program running on the gates is therefore already visible to the fast engine.
- **The CPU state.** `CpuState` holds the nine registers, `PC`, the flags S, C, I and the mode M, the special registers, the 27 entries of the page guard and whose turn it is, the cycle count and the halted flag. **It is the only thing that has to cross over when the machine changes engine.**
- **The registers of the chips live in the circuit.** Every chip that answers to ports is a real circuit on the board: the interrupt controllers (U9, U24), the timer (U10), keyboard and mouse (U11), the disk controller (U12), the host bridge (U13), system and sound (U14), the serial chip (U15), the network controller (U16), the counters (U17), the pins (U18), the block mover (U19), the clock (U23) and the math chip (U25). When the gates take over, their state is *copied in* from the fast engine's device objects; when the fast engine takes back, it is copied *out*. A character half sent on the serial line survives the change. Only the big arrays (RAM, disk image, picture memory) stay in the shared `Computer`.
- **The switches** (`CFG`: PIPE 1, FWD 3, BP 9, ICACHE 27, DCACHE 81, all on = 121) and the wait states are read by all three. The processor has a sixth, GUARD (243), which the kernel turns on ([chapter 4](04-memory-and-protection.md)), and a seventh, MAP (729), for virtual memory; all three engines obey the modes and the page guard the same way.
- **The cycle counter.** All engines count the same cycles. The fast engine gets them from a **timing model**; the circuits count real clock cycles.

## 3. Engine one: fast

The fast engine decodes each instruction **once** into a record (handler, registers, length, immediate) and keeps it in a table indexed by address. A loop runs handlers until the next device event is due (a timer tick or the end of a disk transfer), then lets the devices catch up. It does not know about gates.

The part that is not obvious is the cycle count. A simple simulator says "one instruction, one cycle", which is wrong for a pipelined processor with caches and wait states. The fast engine has a `TimingModel` that follows **the same four stages** as the gate pipeline (Fetch, Decode, Execute, Memory), with the same hazard rules (a load followed by a use, a mispredicted branch, a cache miss), and keeps the pipeline's state exactly. Several shortcuts exist to make it fast, and each is only allowed if it provably gives the same answer as the full calculation. `TimingModel.AlwaysFully` is a switch that turns the shortcuts off, and a test runs both ways and compares.

(`tern bench` also has a mode "simple timing", one cycle per instruction; it exists only as a speed reference.)

## 4. Engines two and three: gates and transistors

`GateEngine` builds the board design once (`Board.Elaborate`), gives it to a circuit simulator, and clocks it. The design is made of standard **ternary gates**: STI, NTI, PTI (three ways of inverting), MIN, MAX, SUM, CONS, the three-way multiplexer MUX3, a few binary gates for the control wires, flip-flops, and tri-state bus drivers.

A clock cycle has **four phases**: the clock is at level `-`, `0`, `+`, `0`. `StepPhase()` moves one phase, `StepCycle()` four, `StepInstruction()` runs until one instruction retires, `Run(cycles)` a number of cycles. The simulator plans an evaluation order once, and then settles the wires each phase.

The Transistors engine is **the same class** with a different simulator underneath. For each kind of cell it solves the network of switches once for every combination of inputs: n- and p-type devices have threshold levels, a node can be at one of **five half-rail steps from -2 to +2**, and nodes that are joined share charge. A cell instance remembers only its state. The result is checked against the gate table of the same cell: *a cell whose transistor network does not reproduce its truth table fails the tests* (`CellCircuitTests.cs`). So the two circuit levels cannot drift apart. And everything the design contains can be watched: the registers read out of the flip-flops, the pipeline as a snapshot of what each stage holds, stalls, forwarding, predictions, and **any wire by its path name**.

## 5. Measured: the same program on all three

`tern run --bare` runs machine code without the operating system, on any of the three engines. The program is `code/FACT.ASM` ([source](code/FACT.ASM)): 7! with a function that calls itself.

```text
$ tern run --bare FACT.ASM --engine fast
The program has ended after 56 instructions and 288 cycles.

A             5,040  000 000 000 +-+ 0-+ -00  0007YR
B                 7  000 000 000 000 000 +-+  000007
$ tern run --bare FACT.ASM --engine gates
The program has ended after 56 instructions and 290 cycles.
$ tern run --bare FACT.ASM --engine transistors
The program has ended after 56 instructions and 290 cycles.
```

`A` = 5,040 = 7!, and `B` = 7, on all three. The line for `A` shows the number in six groups of three trits, `000 000 000 +-+ 0-+ -00`, and again in base 27, `0007YR`. Check it: a group of three trits is one base-27 digit, `+-+` is 9 - 3 + 1 = 7, `0-+` is -3 + 1 = -2 (`Y`), `-00` is -9 (`R`), so 7 × 729 - 2 × 27 - 9 = 5,040.

**Look at the cycles.** The engines agree on the instruction count (56) and **differ by 2 cycles**: 288 against 290 and 290. I ran five programs on the fast engine and on the gates and compared (`SIGNS`, `SLOW` and `TIMING` are in [3-programming/code/asm](../3-programming/code/asm/)):

| Program | Instructions | Fast cycles | Gates cycles | Difference |
|---|---|---|---|---|
| `MOV A, 1` and `HLT` | 2 | 8 | 10 | 2 |
| `FACT.ASM` | 56 | 288 | 290 | 2 |
| `SIGNS.ASM` | 63 | 156 | 158 | 2 |
| `SLOW.ASM` | 304 | 721 | 723 | 2 |
| `TIMING.ASM` | 309 | 737 | 739 | 2 |

The difference is **2 cycles in every case, whatever the length of the program**. A disagreement in the pipeline model would grow with the length: a wrong guess about a hazard would show once per loop round, and the programs of 300 instructions have dozens of them. A constant difference points to the **end of the run**: the fast engine stops when it executes `HLT`, and the gates stop when the `HLT` has passed through the rest of the pipeline. The shortest program shows it: `MOV A, 1` and `HLT` take 8 cycles on the fast engine and 10 on the gates, the same two cycles with nothing else in the way. What it shows is a useful thing to know about the claim "the engines count the same cycles": the lockstep tests that make that claim compare the engines **after every instruction while running**, and the end of a run is not that. (Two cycles at 5 MHz is 0.4 microseconds.)

### The speed

`tern bench` runs one loop on each engine:

```text
engine                               instructions/s         cycles/s  cycles/instr
fast, exact timing                      143,338,797      457,180,238          3.19
fast, simple timing                     464,604,235      464,604,235          1.00
gates, ripple-carry adder                    22,172           70,889          3.20
gates, carry-select adder                    25,399           81,145          3.19
gates, video and memory too                  20,172           64,493          3.20
transistors                                  14,332           45,843          3.20
transistors, video and memory too            12,533           40,110          3.20
```

(One of three runs with the release build, on a computer that was also busy with other work. The three differ by up to 10 %; [engines.md](../../simulator/engines.md) has the middle values. The debug build of the circuits is several times slower, so measure with the release build.)

Read the column `cycles/instr`. The fast engine, with **exact timing**, takes 3.19 cycles per instruction on this loop; the gates and the transistors 3.20. All engines count the same cycles; the last digit depends on how many rounds of the loop fit into the time. The fast engine with **simple timing**, one cycle per instruction, runs at 465 million instructions per second, and would claim a program takes about a third of its real time. This is why the model exists: a speed that is **wrong about the machine** is not a speed.

## 6. Handing over

The circuits cannot take over in the middle of an instruction, because the pipeline holds partial results. The hand-over goes through a **safe point**.

| Hand-over | When | What it does |
|---|---|---|
| **fast → circuits** `Load()` | a view wants to watch the circuits | powers the board on, loads the registers and flags into the CPU's flip-flops, refreshes the two caches from memory, copies the timer, interrupt, serial and network state into the chips, withdraws any disk or host interrupt that is pending on the board |
| **circuits → fast, running** `Store()` | the machine runs on | stops the CPU with STOP and clocks until the pipeline is empty (at most 2,000 cycles), reads the registers back, copies the device state back. The cycles spent draining **are counted** |
| **circuits → fast, standing still** `Rewind()` | the machine is paused in front of a user | goes back to just before the oldest unfinished instruction, forgets it and all younger ones, **runs no clock cycle**. Registers change in Writeback, but flags and special registers change at the end of Execute, so the engine notes the old values every time an instruction leaves Execute, and puts them back. An instruction that memory or a device has already noticed (a store, a `CALL`, an `IN` or `OUT`) counts as finished |

`Rewind()` is the interesting one. The user presses "pause" at an instant when the pipeline holds five instructions in various states. Showing the machine "as it is" would mean showing a state that no program can see. So the engine **undoes** the half-done work, down to the flags, and the screen shows the machine at the instruction that will run next. The exception is exactly the kind of thing that cannot be undone: a store that has reached memory. That is the line between "work in the pipeline" and "something the world has seen".

**Cache coherence** is the other trap. A disk transfer or a host-bridge request changes RAM behind the processor's back ([chapter 7](07-file-system.md#7-drive-h-and-the-host-bridge)). After a request to the host bridge both engines empty their caches, the circuit through the wire `CFLUSH`. The disk, the network and the block mover name the trytes that they write, and only those leave: in the fast engine through `CacheModel.Drop`, in the circuit through `CDROP` and the bus listener.

## 7. How the server chooses

The server ([chapter 12](12-server-and-web.md)) has one machine thread. It runs in **slices of 5 ms** and decides at the start of each slice which engine computes it. The user's choice is the **engine mode**:

| Mode | Behaviour |
|---|---|
| `fast` | always the fast engine, even if a view watches a circuit |
| `gates`, `transistors` | always that circuit, at whatever speed it manages; the clock setting is only a ceiling |
| `auto` | the fast engine, unless somebody is watching a circuit |

In `auto`, when a browser asks to watch wires, transistors, the pipeline or the caches: if the clock is low enough for the circuits to keep up (at most 60 % of the larger of the measured circuit speed and 1,000 Hz), the circuits compute everything. Otherwise the fast engine does the work, and at each frame the circuits compute a short **burst** (3 ms of real time) so that the watched wires show real values. The status then says `engineNow: "mixed"` and `circuitShare`, the fraction of cycles the circuits computed. **Nothing on screen is invented**: what you see is what a real cycle of the gates did. Stepping by line, into, over and out always uses the fast engine, because the circuits know nothing of source lines.

## 8. How they are kept equal

Four kinds of tests tie the engines together, from `docs/simulator/engines.md`. **This book did not run them**; the page quotes runs of 114 passed (`Machine`), 22 passed (`TimingTests`) and 29 passed (a subset of `Hardware`, taking 2 minutes 36 seconds), and those figures are the reference page's, not this book's.

| Test class | What it does |
|---|---|
| `LockstepTests` | runs the fast engine against `SpecMachine`, a **second implementation written from the spec only**, on random self-modifying programs. After every instruction the registers, flags and memory must be equal |
| `TimingTests` | measures cycles per loop round against the timing table of the spec, and checks that the shortcuts of `TimingModel` give the same cycles as the full calculation. `PipelineOracle` is a cycle-by-cycle model of the pipeline control rules, written independently |
| `BoardLockstepTests` | runs random programs, and programs that use devices and interrupts, on the gate board and on the fast engine together, for **every switch setting from 0 to 31 and wait states 0 to 8**. The engines take turns for random numbers of cycles with hand-overs between. After every instruction, registers, flags and **cycle counts** must be equal. Two **sabotage tests** flip one trit inside the gate registers and prove that the comparison notices |
| `BoardTimingTests` | the timing model must be exact against the gates for the usual switch settings (and all 32 in the long tests) |

Three ideas are worth taking from the list.

**A second implementation, written from the spec only.** `SpecMachine` exists so that the fast engine is not compared with itself. If the person who wrote the fast engine misread the spec, and wrote the test with the same misreading, the test would pass and be wrong. A second implementation by a different route disagrees, and the disagreement is a bug in one of them.

**Random programs, taking turns.** The board test hands the machine from engine to engine for random numbers of cycles. It tests the engines, and **also the hand-over**, which is where such systems usually break.

**The sabotage test.** A test that cannot fail proves nothing. The two sabotage tests flip a trit on purpose and check that the comparison **notices**. This is a test of the test.

The 2-cycle difference of section 5 does not contradict these: those tests compare the engines instruction by instruction *while running*; my run compares the final count of a program that ends in `HLT`. But it is a difference that I observed, and the reference page does not mention it.

## Exercises

1. Which engine would you use to find out why a program is slow, which to find out how a gate is built, and which to run the whole operating system for an hour? Why?
2. Why must the cycles spent draining the pipeline in `Store()` be counted?
3. In the table of section 5, the difference is 2 cycles for programs of 2 and of 309 instructions. What kind of error would give a difference that grows with the length?
4. The gates simulate four phases per cycle. At 11,498 cycles per second, how many phases per second is that, and how many seconds of machine time at 5 MHz can the gates compute in one real second?
5. What does the "sabotage test" prove, and what would it mean if it passed (that is, if the comparison did *not* notice the flipped trit)?

**Answers**

1. A slow program: the **fast** engine with exact timing, because it counts the same cycles and has the counters (cache misses, stalls) of the pipeline; or the circuits when you want to *see* the stalls. How a gate is built: the **transistors** engine, because it solves the switches. Running the OS for an hour: the **fast** engine; 387 million cycles per second against 11,500 is a ratio of about 34,000.
2. Because the machine has really spent them. If the cycle counter jumped back, a program that measures time with `CYC` ([chapter 5](05-threads-and-locks.md)) would see time that did not pass, and the lockstep comparison of cycle counts would break.
3. An error in the timing rules for a repeated event, for example a wrong cost for a mispredicted branch, or a cache miss that costs one cycle too many. It happens once per iteration, so a loop that runs 1,000 times is off by 1,000.
4. 11,498 × 4 = 45,992 phases per second. A real second of the gates computes 11,498 cycles, which is 11,498 / 5,000,000 = 0.0023 s, **about 2.3 ms of machine time**. One second of machine time takes about 435 real seconds.
5. It proves that the comparison **can** fail: it notices a single wrong trit in the registers. If it passed, the comparison would be blind, and every "agreement" the test reported would mean nothing.

Next: [12. The server and the web client](12-server-and-web.md).
