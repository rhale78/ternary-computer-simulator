# Describing circuits in C#

Every circuit in the TERN-1 is written in C# with the classes of `src/TernarySim.Circuits`. This page explains the vocabulary, builds a counter step by step, runs it at gate level and at transistor level, and shows how the simulators schedule their work. The counter program on this page was compiled and run; its output is pasted unchanged.

## The vocabulary

| Word | Class | Meaning |
|---|---|---|
| Cell | `CellDef` | Anything that can be placed: a gate, a flip-flop, a module, a macro, a passive part. Has a name and ports. |
| Gate | `GateDef` | A combinational cell with a truth table (`Gates.Sum`, `Gates.Mux3`, and so on; `gates.md`). |
| Flip-flop | `FlopDef` | One stored trit (`Flops.Get(hasEnable, resetTo)`). |
| Module | `ModuleDef` | A named collection of instances and nets, built with `ModuleBuilder`. Modules contain cells, including other modules. |
| Vector cell | `VectorCells.Get(cell, width, shared)` | `width` copies of a cell side by side, such as `MUX3x18_S` (18 three-way selectors with one shared select). |
| Macro | `MacroDef` | A part simulated by code instead of gates: memory arrays, ROM, video, disk, the shared folder behind the host bridge, cache SRAM. Its behaviour is a class that implements `IMacroBehavior`. |
| Passive | `PassiveDef` | Resistor, capacitor, crystal, LED, switch. Drawn and explained, not simulated. |
| Constant | `ConstDef` | A fixed trit string (`b.Const(value, width)`). Its nets are tied to the rails. |
| Port | `PortDef` | A pin of a cell: name, direction (In, Out, InOut), width in trits, role, flag `Binary`, and `Doc`, the text that explains the pin. |
| Net | `NetDef` | A wire inside a module: name, width, role, `Binary`. |
| Signal | `Sig` | A handle to a slice of nets while a module is being built. `sig[3]` is one trit, `sig[2..5]` a range, `Sig.Concat(a, b)` joins (first argument = lowest trits), `Sig.Repeat(s, n)` repeats. |
| Design | `Design` | A module **elaborated**: flattened into gates, flip-flops, drivers and macros joined by numbered nets. |
| Path | `InstanceNode.Path` | The slash-separated name of an instance, such as `u1/core/execute/alu/adder/fa3`. |

### Net roles and binary signals

Every port and net has a **role**, used by the views to colour, show and hide wires (`NetRole`):

| Role | Use |
|---|---|
| Data | values being computed |
| Address | memory and port addresses |
| Control | enables, selects, resets |
| Clock | the clock |
| Flag | one-trit status results (carry, zero, sign) |
| Power | supply |

A signal is **binary** when it only ever carries − and + (`binary: true`). Binary signals feed binary gates (`INV`, `AND2`, ...) and the selects of `MUX2`, `GATE0` and `TBUF`. A binary gate is plain CMOS (`transistors.md`): with the middle level on its input both devices conduct. The test `StructureTests.TwoLevelSignals_NeverRestAtZero` drives the ALU, multiplier, register file, shifter and condition logic with random values and fails if any binary port ever shows 0.

### Rules for modules (`docs/spec/05-circuits.md`, section 2)

- Give every module a `Title`, a one-sentence `Summary` and a short `Doc` that says why the module is built this way. `StructureTests.EveryModule_FitsOnOneScreen_AndHasATextOfTwoToSixSentences` checks that the Doc has 2 to 6 sentences and that a module has at most 40 instances.
- Name wires with words (`carry`, `target`), not abbreviations. Paths appear in the user interface.
- A wire keeps its role from one module to the next (`StructureTests.WiresKeepTheirRole_FromOneModuleToTheNext`); a binary port must be fed by a binary net. The one exception is the adder's `COUT`, which is a digit inside the adder and a flag where it leaves the ALU.
- Prefer a deeper hierarchy to a flat sea of gates.

## Building a module: the counter

The goal: a 4-trit counter with an enable input, built from half adders. A half adder adds two trits: `SUM` gives the result trit and `CONS` the carry (`gates.md`). Adding the constant +1 to the counter means a chain: the lowest trit adds +1, its carry goes to the next trit, and so on.

```csharp
using TernarySim.Circuits;

namespace Examples;

public static class Counter
{
    /// <summary>A counter of four trits that counts up while EN is +.</summary>
    public static ModuleDef Build()
    {
        ModuleBuilder b = new ModuleBuilder("Counter4")
        {
            Title = "Up counter, 4 trits",
            Summary = "Counts up by one in every cycle in which EN is +, from -40 to 40, and then starts again at -40.",
            Doc = "Each trit is added to the carry of the trit below it by a half adder: SUM gives the new trit and CONS the carry. "
                + "The carry into the lowest trit is the constant +1, so the whole chain adds one. "
                + "Four trits hold 81 values, from -40 to 40, and the flip-flops wait for EN before they take the sum.",
        };
        Sig enable = b.Input("EN", 1, NetRole.Control, true);
        Sig count = b.Wire("count", 4);
        Sig carry = b.Const(1, 1);
        List<Sig> sums = new List<Sig>();
        for (int i = 0; i < 4; i++)
        {
            sums.Add(b.Gate(Gates.Sum, "sum" + i, count[i], carry));
            if (i < 3)
            {
                carry = b.Gate(Gates.Cons, "carry" + i, count[i], carry);
            }
        }
        b.Drive(count, b.Reg("value", Sig.Concat(sums), enable, resetTo: 0));
        b.Output("Q", count);
        return b.Build();
    }
}
```

The calls, one by one:

| Call | What it does |
|---|---|
| `new ModuleBuilder("Counter4") { Title, Summary, Doc }` | Starts a module. The three texts are shown in the views. `PinDocs` may give a text for each pin; the chips of the board take it from `PinTexts`. |
| `b.Input("EN", 1, NetRole.Control, true)` | An input port of 1 trit, role Control, binary. `b.Input(name, width, role, binary)`; there are also `b.InOut(...)` and `b.Output(name, sig, role, binary, triState)`. |
| `b.Wire("count", 4)` | A named 4-trit net with no driver yet. It exists so the flip-flop output can feed the adder before the flip-flop is placed. `b.Drive(wire, source)` connects the source to it later. |
| `b.Const(1, 1)` | One trit with the value +1, tied to the +5 V rail. |
| `b.Gate(Gates.Sum, "sum0", count[0], carry)` | Places a gate with the given inputs in port order and returns its output signal. `count[i]` is trit *i* of `count`. |
| `b.Reg("value", d, enable, resetTo: 0)` | Places a register as wide as `d` (here 4 flip-flops of type `DFFERZ`). It loads on the rising clock when `enable` is + and takes 0 while RST is +. |
| `b.Output("Q", count)` | Makes `count` a 4-trit output port. |
| `b.Build()` | Checks the module and returns the `ModuleDef`. |

Three conventions are at work:

- **CLK and RST are automatic.** `b.Clock` and `b.Reset` create the ports `CLK` and `RST` the first time they are used (`b.Reg` uses them), and every module that contains such a module passes them down. The example never mentions them. In the simulator they are inputs like any other.
- **Vector gates.** A gate whose inputs are wider than one trit is repeated, one copy per trit, and one-trit inputs are shared by every copy. `b.Reg` does the same: the register above is four flip-flops named `value/t0` to `value/t3`.
- **Names become paths.** Parts and registers keep the names you give them. In the counter, which is the top module, the paths are `sum2`, `carry1` and `value/t0` (the top module's own name is not part of a path). Inside the board the same parts are `u1/core/execute/alu/adder/fa3`.

### What the elaborated design contains

`Design.Elaborate(module)` flattens the module. The program prints the counts:

```
gates=7 flops=4 nets=17 depth=4
transistors=444
  DFFERZ: 4 x 63 = 252
  SUM: 4 x 36 = 144
  CONS: 3 x 16 = 48
```

Seven gates (4 SUM, 3 CONS), four flip-flops, 17 nets, depth 4 (the longest chain of gates between registers, which is the carry through `carry0`, `carry1`, `carry2` and `sum3`). `TransistorTotals.Under(design.Root)` adds the devices of every cell: 4 × 63 + 4 × 36 + 3 × 16 = 444, as the table of cells in `gates.md` predicts.

`TimingAnalysis.Run(design)` (`timing.md`) adds delays along the longest path:

```
timing: period 14.51 ns, ends at value/t3.D
  value/t0 DFFERZ CLK->Q +2.383 = 2.383
  carry0 CONS A->Y +1.328 = 3.710
  carry1 CONS B->Y +1.389 = 5.099
  carry2 CONS B->Y +1.074 = 6.173
  sum3 SUM B->Y +3.068 = 9.241
```

The slowest chain starts at the clock edge in trit 0 of the register and ends at the D input of trit 3.

### Running it

The driver sets RST to +, steps one cycle (reset loads 0 into all four flip-flops), releases RST to −, and counts. EN is held at − for cycles 5 and 6 to show the enable. The class `Counter` above needs only `TernarySim.Circuits`; the driver also needs the namespace `TernarySim.Circuits.Transistors`, where the transistor simulator, the count of transistors and the timing analysis live (the example was compiled and run again on 2026-12-27, with the output below).

```csharp
using Examples;
using TernarySim.Circuits;
using TernarySim.Circuits.Transistors;   // TransistorSimulator, TransistorTotals, TimingAnalysis

Design design = Design.Elaborate(Counter.Build());
foreach ((string label, ICircuitSimulator sim) in new (string, ICircuitSimulator)[]
    { ("gates", new CircuitSimulator(design)), ("transistors", new TransistorSimulator(design)) })
{
    sim.Set("RST", 1);
    sim.Set("EN", 1);
    sim.Step();
    sim.Set("RST", -1);
    // ... then sim.Set("EN", ...), sim.Step(), sim.Get("Q") in a loop
}
```

Real output (the gate-level simulator and the transistor-level simulator printed identical lines; the second block is shown only once):

```
after reset  Q=  0  0000
cycle 1 EN=+ Q=  1  0001  register value=1
cycle 2 EN=+ Q=  2  001T  register value=2
cycle 3 EN=+ Q=  3  0010  register value=3
cycle 4 EN=+ Q=  4  0011  register value=4
cycle 5 EN=- Q=  4  0011  register value=4
cycle 6 EN=- Q=  4  0011  register value=4
cycle 7 EN=+ Q=  5  01TT  register value=5
cycle 8 EN=+ Q=  6  01T0  register value=6
from 40, one more cycle: Q=-40 TTTT
```

Each line gives the cycle, the enable, the output as a number and in trits, and the register read by path (`ReadRegister("value")`). Cycles 5 and 6 hold the value because EN is −. The last line writes 40 into the register (`WriteRegister("value", 40)`, the trit string `1111`) and steps once: the counter wraps to −40 (`TTTT`), like a car's odometer.

Look at cycle 2: 1 + 1 = 2 is `1T` (3 − 1), so the trit 0 becomes `T` and a carry +1 goes to trit 1; the output reads `001T`.

### Exercises

1. Make the counter count down. Change which constant enters the chain and see which carry gate you need. (Hint: adding −1; CONS(−1, −1) = −1.)
2. Replace `Gates.Sum` and `Gates.Cons` with the module `Adders.FullAdder` and a second operand input, and make a 4-trit adder. Compare gates and depth with `Adders.Ripple(4)`.
3. Make `resetTo` +1 and predict the output after reset before running.

## How the gate simulator schedules

`CircuitSimulator` (`src/TernarySim.Circuits/CircuitSimulator.cs`) never simulates events. It does one ordered pass.

1. **Elaboration sorts the gates by depth.** `Design.Elaborate` gives every gate a level: 1 + the highest level among the gates that feed it (flip-flop outputs, constants and inputs count as level 0). It stores the gates in order of level, in runs of the same number of inputs, together with bus resolvers and macros. A group of gates that feed back into themselves without a register has no level; `Elaborate` then throws `InvalidOperationException` ("gates feed back into themselves without a register") and lists the paths. A port without a driver is also an error.
2. **`Settle()` is one pass over the runs.** For a gate with two inputs the code is `levels[out] = table[offset + levels[a] + 3 * levels[b]]`. Every net is a byte, a level code: Minus 0, Zero 1, Plus 2, Floating 3, Conflict 4. A table lookup is one memory read, and because gates are sorted by depth every input is final when it is read. A bus is a net with several tri-state drivers (`TBUF`). Its resolver looks at the drivers whose enable is +: none gives `Floating`, one gives its level, several that agree give that level, several that disagree give `Conflict` (`HasConflict` becomes true). Readers of the bus then see 0 for both `Floating` and `Conflict`, because the machine's buses are pulled to 0; `Levels(port)` still reports the true state.
3. **`ClockEdge()` models the clock rising.** It first reads the D input of every flip-flop (honouring its enable and reset), then calls `ClockEdge()` on every macro, and only then writes the new outputs of the flip-flops. This order matters: a flip-flop may be the input of another one, and both must see the old values.
4. **`Step()` is settle, edge, settle.** Inputs set with `Set` take effect in the first settle, the edge captures the registers, the second settle computes the combinational outputs for the new state. After `Step()` every output is ready to read.

Two more facts. `Write(nets, value)` and `WriteRegister(path, value)` overwrite nets that hold state or come from outside; call `Settle()` afterwards. `PowerOn()` puts every flip-flop at its reset value (0 when it has none).

### The transistor-level simulator

`TransistorSimulator` has the same interface (`ICircuitSimulator`) and is built on the same design, but the clock moves through four phases, `Low` (−), `Rising` (0), `High` (+) and `Falling` (0):

| Phase | What happens |
|---|---|
| Low | Logic has settled; the master latches follow D. |
| Rising | Clock at 0: both latches of every flip-flop are closed. |
| High | Clock at +: slave latches pass the trits on; the logic reacts. |
| Falling | Clock at 0 again; both latches closed. |

`Step()` runs all four phases and ends at `Low`. In place of table lookups each gate uses the solved state of its transistor network (the solver of `transistors.md` ran once per cell kind and input combination); the instance only remembers which state it is in, from which every transistor's conduction and every node's voltage can be read back. A cell whose binary pin sees 0 has no proper result; the simulator records it in `Faults` and uses the library table so both simulators stay in step. It also keeps the previous solved state of each gate so `ElectronFlow` can show which charge moved.

### What the board's engine does with it

`GateEngine` (`src/TernarySim.Hardware/GateEngine.cs`) wraps the elaborated board: it supplies the memory and devices of the machine as macros, steps the clock in quarter phases (`StepPhase`), cycles (`StepCycle`) or instructions (`StepInstruction`), and hands the processor state to and from the fast engine (`Load`, `Store`). It can run at gate or transistor level (`CircuitLevel.Gates`, `CircuitLevel.Transistors`). See `processor.md` and `board.md`.

## What the lab does with the same library

The lab view of the web application (`web/src/lab`) lets a student place gates, flip-flops, switches, lamps and wires. The cells it offers are the very ones in this page's library: the browser fetches them from the server (`GET /api/cells?names=...`, see `src/TernarySim.Server/Web/DesignApi.cs`), and each cell arrives with its ports, role flags, doc text, transistor totals and its truth table (`CellDto.table`). A TypeScript simulator (`web/src/lab/sim/simulator.ts`) looks outputs up in those tables and steps the clock through the same four levels (−, 0, +, 0), and `GET /api/cells/{name}/transistors` gives the transistor drawing of a cell. The lab and the board therefore share one set of cells and one set of tables.

## Looking at the design while it runs

| Question | How |
|---|---|
| What is at a path? | `design.TryFind("u1/core/execute/alu/adder/fa3")` returns the instance or null; `design.Find` throws. |
| What cell is it and where is it used? | `node.Cell.Name`, `node.Parent`, `node.Children`, `design.CountCells()`. |
| Which nets carry a port? | `node.PortNets("S")` gives global net numbers (low trit first). |
| What does a register hold? | `sim.ReadRegister("u1/core/registers/a")`. |
| Search by name in a running server | `GET /api/find?q=adder/fa3`, which returned (shortened) `u1/core/fetch/adder/fa3`, `u1/core/execute/alu/adder/fa3`, `u1/core/execute/muldiv/adder/fa3`. |

(The route `/api/design/module?path=...` that was suggested for checking paths does not exist in `src/TernarySim.Server`; `/api/find` and `/api/cells` are the routes that exist. Paths in this documentation were checked with `Design.TryFind`.)
