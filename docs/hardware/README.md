# TERN-1 hardware documentation

TernarySim simulates a complete balanced-ternary computer, the TERN-1, from single transistors up to the board. These pages describe the hardware at each level, using only what is in the source code and what runs. They are written for computer-science and electrical-engineering students (first year to PhD) and for developers who want to change the code.

## The levels

```mermaid
flowchart BT
    T["ternary.md<br/>trits, trytes, words"] --> X["transistors.md<br/>devices on a -5 / 0 / +5 V supply"]
    X --> G["gates.md<br/>cells and flip-flops"]
    G --> C["describing-circuits.md<br/>how a circuit is written and run"]
    C --> D["datapath.md<br/>adder, ALU, multiplier, register file"]
    D --> P["processor.md<br/>the T18: five stages"]
    I["instruction-set.md<br/>every instruction"] --> P
    P --> B["board.md<br/>chips U1 to U27, bus, ports"]
    G --> M["timing.md<br/>delays, critical path, clock rate"]
    P --> M
    B --> M
```

| Level | What lives there | Source |
|---|---|---|
| Numbers | trit −1/0/+1, tryte (9 trits), word (18 trits), base 27 | `src/TernarySim.Core` (`T3`) |
| Transistors | N and P devices with two thresholds, networks, the switch solver | `src/TernarySim.Circuits/Transistors` |
| Gates and flip-flops | about 30 cells (STI, MIN, SUM, MUX3 ...) and the flip-flop family | `src/TernarySim.Circuits` (`Gates`, `Flops`) |
| Circuit description | `ModuleBuilder`, `Design.Elaborate`, two simulators | `src/TernarySim.Circuits` |
| Datapath | adders, ALU, multiplier and divider, register file, shifter | `src/TernarySim.Hardware/Datapath` |
| Processor | the T18 pipeline, caches, bus unit | `src/TernarySim.Hardware/Cpu` |
| Instruction set | encoding and meaning of every instruction | `src/TernarySim.Isa`, `docs/spec/01-isa.md` |
| Board | U1 to U27, memory, devices, clock, reset | `src/TernarySim.Hardware/Board`, `docs/spec/02-machine.md` |
| Timing | delay model and static timing analysis | `src/TernarySim.Circuits/Transistors/TimingAnalysis.cs` |

The same circuit runs at two levels of detail: **gates** (every cell is a truth table, fast) and **transistors** (every cell is its network of devices, slow). The two give the same results on the same inputs; the tests hold them to it. A third, much faster path, `FastEngine`, runs programs without a circuit and counts cycles with a timing model of the pipeline; the gate-level board is its reference.

## The pages

| Page | What it explains | Read it when |
|---|---|---|
| [ternary.md](ternary.md) | balanced ternary, trits, trytes, words, base 27, the `T3` operations, why shifting right rounds | you have never seen a negative digit |
| [transistors.md](transistors.md) | rails, thresholds, how N and P devices conduct, how a ternary inverter and cells are built, the switch solver, the electrons-flow view | you want to know how a trit is a voltage |
| [gates.md](gates.md) | every library cell with its function table, transistor count, drive and delay; the flip-flops | you need to know what a cell does or costs |
| [describing-circuits.md](describing-circuits.md) | writing a circuit with `ModuleBuilder`, elaboration, loops, buses, the two simulators, a complete counter example with real output | you want to build or change a circuit |
| [datapath.md](datapath.md) | adders (ripple and fast), ALU, flag logic, MulDiv with real traces, register file, measured sizes | you want to know how an instruction computes |
| [processor.md](processor.md) | the T18: registers, formats, five stages, pipeline registers, forwarding, stalls, prediction, traps, caches, bus unit, a cycle-by-cycle example, how it is tested | you want to know how a program runs |
| [virtual-memory.md](virtual-memory.md) | pages, frames, demand paging with the sample `PAGES.ASM`, the translation beside the page guard, what it costs, the comparison with x86 and RISC-V | you want to know how a program can have more memory than there is |
| [instruction-set.md](instruction-set.md) | every instruction: encoding, operation, flags, cost, one assembled example each | you write or read assembly |
| [board.md](board.md) | the chips U1 to U27, the bus and its timing, address map, ports, interrupt controller, timer, clock and reset | you want to know what is on the board |
| [video.md](video.md) | the video chip U8 and the memory chips as gates, the clock of the dots, one memory cell of 22 transistors, how well the video memory is packed | you want to know how a picture leaves the machine, or how a memory finds a tryte |
| [serial.md](serial.md) | the serial port chip U15: the three-level line code, registers, timing, errors, the cable between two copies of TernarySim, `LINK` | you want to send data to another machine |
| [network.md](network.md) | the network controller chip U16: frames, registers, the datagrams and streams of TernDOS, the network between copies of TernarySim, `NET` and `PING` | you want to join several machines, or to see how a network is built in layers |
| [pins-and-counters.md](pins-and-counters.md) | the pins U18 and the counters U17: registers, inputs that do not know the clock, pulses, the header J10 and its bench | you want to connect a lamp or a switch, or to measure time |
| [block-mover.md](block-mover.md) | the block mover U19 (DMA): how a second chip takes the bus over HOLD and HLDA, bursts and pauses, rows, searches, caches, what it costs and gives | you want memory copied or searched without the processor |
| [host-bridge.md](host-bridge.md) | the host bridge U13: one register, one detector, one pulse, and where the simulated machine ends | you want to see a whole chip in one drawing, or know how drive H works |
| [disk.md](disk.md) | the disk controller U12: checks, counters, nine bursts for a sector, what it costs to use the real wires | you want to know how a program gets from the disk into the memory |
| [keyboard-and-mouse.md](keyboard-and-mouse.md) | the chip U11: a queue with two pointers, counters that a read sets back | you want to know where a key waits until the program asks for it |
| [sound-and-system.md](sound-and-system.md) | the chip U14: a tone out of an adder, sound over one wire, the power switch | you want to know how numbers become a tone |
| [clock.md](clock.md) | the clock chip U23: a calendar in gates, leap years in ternary, an alarm, how it follows the real time | you want to know what time it is, or to wait for a time |
| [math-chip.md](math-chip.md) | the math chip U25: a sum, a product and a quotient with a point, one adder for all of them, when it is worth the way | you want to know what a coprocessor does, or why `FLOATS /T` is three times as fast |
| [binary-chip.md](binary-chip.md) | the binary coprocessor U27: 32 bits beside 18 trits, why a carry fits into one trit, numbers on their way from base 3 to base 2 and back, and when the way to a chip costs more than the work | you want to see binary and ternary next to each other |
| [watch-chip.md](watch-chip.md) | the bus watcher U26: counters, three watched places, why it hangs on the bus and not inside the processor | you want to know where the time of a program goes, or who has written there |
| [timing.md](timing.md) | the delay model, the longest path of the board and of the T18, how to find and shorten a path, exercises | you ask how fast the clock can run |
| [verilog.md](verilog.md) | the processor exported as Verilog, how two bits stand for a trit, the comparison with Icarus Verilog, the size on an FPGA | you want to build the machine, or use other tools on it |

## Suggested reading orders

**First-year student** (no electronics, little computer architecture): `ternary.md` first, then `gates.md` (skim the transistor columns), then `datapath.md` up to the ripple adder, then `instruction-set.md` (the tables, not the cycle costs), then the worked example in `processor.md`. Read the first page of `transistors.md` for the picture of three voltage levels. Try the counter in `describing-circuits.md`. Skip `timing.md` until a second pass.

**Graduate student** (knows CMOS and pipelines): `ternary.md` for notation, then `transistors.md` (two-threshold devices, the three-network synthesiser, `MUX2` with its steady current), `gates.md` (cost tables), `describing-circuits.md` (the semantics of settling and the bus resolver), `datapath.md` (the sign-of-exact-result flag, the `MulDiv` trace), `processor.md` (hazards, prediction, the lock-step and fuzz tests), `timing.md` (the Elmore-style model and the reset fan-out result), and `board.md`.

**A developer who wants to change the code**: `describing-circuits.md` first, then the page of the part you will change, then the test list at the end of `processor.md` and `board.md`. Run the pipeline view and the throwaway programs described in the pages before you edit.

## Where the numbers come from

Every count (gates, flip-flops, transistors, delays) and every trace in these pages was printed by throwaway console programs that call the real library: `Design.Elaborate`, `TransistorTotals`, `TimingAnalysis`, `GateEngine`, `Assembler`. Where a page quotes a test, the page says so if the test was not run for the page. Where code and `docs/spec` disagree, the page documents the code and says so; the differences found are listed at the end of `instruction-set.md` and `board.md`.

## Conventions

- A trit is written `T`, `0`, `1` in text (−1, 0, +1) and `-`, `0`, `+` in the UI. In these pages `−`, `0`, `+` mean the three levels.
- Words are 18 trits, trytes 9 trits; words are stored low tryte first.
- Circuit paths such as `u1/core/execute/alu/adder/fa0` name an instance in the elaborated board; the first part is the chip (`u1` is the T18).
- Clock: four levels per cycle, −, 0, +, 0. State changes on the way into +.
- A **bubble** is an empty pipeline slot; a **stall** is a cycle in which a stage waits.
