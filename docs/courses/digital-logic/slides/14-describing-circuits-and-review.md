# Lesson 14: describing circuits, Verilog, and review

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

So far you drew circuits or filled in tables. A real design is written as text: a **hardware description**. This lesson shows how circuits are written in C# in this project, what comes out when you export them as Verilog (the language of real chips), and then looks back over the course before the final exam.

> **Notes.** Reading: [Describing circuits in C#](../../../hardware/describing-circuits.md) and [The processor as Verilog](../../../hardware/verilog.md). Lab: [Lab 14](../labs/14-from-c-sharp-to-verilog.md). **A name check:** the course's task list called this language "TernHDL". The repository has no component of that name. What the project has is the C# `ModuleBuilder` language below, and this lesson calls it what it is.

## Try it first

Run the program of the course:

```text
dotnet run --project docs/courses/digital-logic/code -- verilog
```

It prints the names of files it wrote and the top module. Open `FullAdder.v`. Can you read it without a lesson on Verilog?

> **Notes.** The output on the author's machine: `cells.v: 75 lines`, `FullAdder.v: 23 lines`, `Top module: FullAdder`. Most students can read the five instances at the bottom: they are the five gates of lesson 9.

## A circuit as text

The traffic light of lesson 12, written with `ModuleBuilder` (from `TrafficLab.cs`):

```csharp
ModuleBuilder b = new ModuleBuilder("Traffic3") { Title = "...", Summary = "...", Doc = "..." };
Sig button = b.Input("BTN", 1, NetRole.Control, true);
Sig state = b.Wire("state", 1);
ModuleInstance logic = b.Add(nextLogic, "next_state", ("STATE", state), ("BTN", button));
b.Drive(state, b.Reg("state_reg", logic["NEXT"], resetTo: -1));
b.Output("R", b.Gate(Gates.Nti, "lamp_red", state), NetRole.Control, true);
b.Output("G", b.Gate(Gates.IsZero, "lamp_green", state), NetRole.Control, true);
b.Output("Y", b.Gate(Gates.IsPlus, "lamp_yellow", state), NetRole.Control, true);
ModuleDef traffic = b.Build();
```

| Call | Meaning |
|---|---|
| `Input`, `Output` | the ports of the module |
| `Wire` and `Drive` | a net now, its driver later (needed for loops through a flip-flop) |
| `Gate(gate, name, inputs...)` | one cell of the library |
| `Reg(name, d, enable, resetTo)` | a row of flip-flops |
| `Add(module, name, (port, signal)...)` | a smaller module inside this one |
| `Build()` | checks the rules and returns the module |

> **Notes.** The comparison with a wiring diagram is intended: every line of the text is a part or a wire. The module `nextLogic` is made by `Logic.Synthesize` from a table (lessons 5 and 12). `CLK` and `RST` are added automatically.

## What the tools do with it

```mermaid
flowchart LR
    T[Module in C#] --> E[Elaborate]
    E --> S[Simulate: Set, Settle, Step]
    E --> A[Count: gates, depth, transistors]
    E --> M[Timing analysis]
    T --> V[Verilog export]
```

*Figure 1: One description, five uses. All of them were used in this course.*

| Step | Call | Used in |
|---|---|---|
| elaborate | `Design.Elaborate(module)` | every program |
| simulate | `CircuitSimulator` with `Set`, `Settle`, `Step`, `Get` | lessons 9, 11, 12 |
| count | `TransistorTotals.Under`, `design.GateCount`, `design.Depth` | lessons 7 to 12 |
| time | `TimingAnalysis.Run` | lesson 13 |
| export | `VerilogWriter.Write(module)` | this lesson |

`Design.Elaborate` refuses a loop of bare gates (lesson 10): loops go through flip-flops.

> **Notes.** The five uses are the point of a description: one source, many views. The Lab does gate loops itself.

## Verilog in ten minutes

Verilog describes a **module** with ports and inside it **instances** of other modules, wired by name. Our export is structural: it says which cell is connected to which wire. A trit is two bits of wire: `[1:0]`.

| Trit | Code |
|---|---|
| `-` | `10` |
| `0` | `00` |
| `+` | `01` |
| not a trit | `11` (never made; gates answer `xx`) |

Why this code: negation swaps the two bits; 0 is `00`, so a pull-down resistor makes a bus read 0; and the lower bit of the clock rises exactly once per cycle.

The full adder, as exported (the five instances):

```verilog
T3_SUM half_sum (.A(A), .B(B), .Y(half_sum_w));
T3_CONS half_carry (.A(A), .B(B), .Y(half_carry_w));
T3_SUM sum (.A(half_sum_w), .B(CIN), .Y(S));
T3_CONS second_carry (.A(CIN), .B(half_sum_w), .Y(second_carry_w));
T3_ANY carry (.A(second_carry_w), .B(half_carry_w), .Y(COUT));
```

> **Notes.** Compare line by line with the five gates of lesson 9. The cells themselves are truth tables in `cells.v`: for `T3_SUM` the first row is `4'b10_10: truth = 2'b01;`, that is − + − = +1 (that is, −2 wraps to +1).

## What the export means for a chip

An FPGA is binary, so every trit becomes two bits and every gate becomes a table (a lookup). The project exports its whole processor this way and says in `verilog.md` that an independent simulator (Icarus Verilog 11.0) ran programs on the exported processor, and that the results agreed with the project's own simulator down to the number of cycles, in 9 runs ("All the same.").

| What the export is | What it is not |
|---|---|
| structure: the same cells and wires | a layout for a chip |
| bits for trits | real three-level hardware |
| checked against the simulator | a test of the real voltages |

> **Careful.** The small files made for this lesson (`FullAdder.v`, `Traffic3.v`) were **not** compiled by the author of the course: Icarus Verilog is not installed on the machine used. The statement about the processor is the page's, not ours.

> **Notes.** An FPGA is "a chip full of small lookup tables and flip-flops" (verilog.md). If the lab has iverilog, the students may compile their files in lab 14 (optional).

## Looking back: the whole course in one table

| Weeks | Question | The answer in one line |
|---|---|---|
| 1 | What is a level? | −5 / 0 / +5 V; the margin is 2.5 V against 5 V in binary |
| 2 | Which numbers? | balanced ternary: negation by flipping, rounding by cutting |
| 3 to 4 | Which laws? | NAND is complete; STI, MIN, MAX alone are not; Kleene has no tautologies |
| 5 to 6 | How small? | the map, don't-cares; gates are transistor networks |
| 7 to 9 | Blocks and adders | full adder 128 against 42 transistors; ripple 88.8 against 37.1 ns |
| 10 to 11 | Memory | latches, flip-flops (48), registers, counters |
| 12 | State | three states fit one trit |
| 13 | Time | the critical path; load; skew; the model is not a chip |
| 14 | Text | one description, many views, exported as Verilog |

> **Notes.** Ask the students to find the row whose answer surprised them. The final exam is in [exams/final.md](../exams/final.md) and follows this table.

## Where ternary lost, and where it did not

| Lost (measured in this course) | Not lost |
|---|---|
| half the noise margin | no carry for negation or rounding |
| about 1.9 times the transistors per bit of information in an adder | one wire answers "less, equal, greater" |
| about 2.4 times the delay of a ripple adder | three states in one flip-flop |
| a zero test of two digits: 28 against 4 transistors | a free gap in the clock |
| a complete gate set is harder to find | the sign of a number is one gate (LEAD) |

An honest report of a design says both columns. The project asks for it.

> **Notes.** Do not let the students choose a side; the task is to say where, and by how much. The numbers are those measured in lessons 6 to 13.

## The project and the final

- **Project** ([project/project.md](../project/project.md)): design a circuit in C# in both worlds, count it, time it, export it, and write the comparison. Hand in by the end of week 14, the rubric is in the same folder.
- **Final** ([exams/final.md](../exams/final.md)): 120 minutes, all weeks, with extra weight on 7 to 14.

> **Notes.** Give the project's list of suggested circuits now if it is not yet out; see the project page.

## Summary

- A circuit can be a text: `ModuleBuilder` in C#. There is no separate "TernHDL".
- One description gives simulation, counts, timing and a Verilog export.
- A trit is two bits in the export: `10`, `00`, `01`.
- The export of the processor was checked against the simulator by an outside tool; the small files in this lesson were not compiled.
- A fair report says where ternary lost.

> **Notes.** Hand out Lab 14. The final exam is next.

## Exercises

1. Name two things a hardware description gives that a drawing does not.
2. What does the Verilog code `2'b10` mean for a trit?
3. Why must `Design.Elaborate` refuse a loop of bare gates, and how does a design keep its state?
4. Write the `ModuleBuilder` calls for a module with one input `A` that drives a `STI`, and an output `Y`. (Use the call names of the slide.)
5. (Harder) In `cells.v`, one row of `T3_SUM` reads `4'b01_01: truth = 2'b10;`. Which sum is that, in trits?
6. (Harder) Why is a passing Verilog test of the exported processor still no proof that a real ternary chip would work?

## Answers

1. It can be simulated, counted, timed and exported by tools; it can be put in version control and compared line by line; it can be generated by a loop.
2. The trit `-` (−1).
3. A loop of gates has no defined start and may oscillate or hold a value that nothing set. State is kept in flip-flops (`b.Reg`), which are updated on the clock.
4. `Sig a = b.Input("A", 1); b.Output("Y", b.Gate(Gates.Sti, "inv", a));` and then `b.Build()`.
5. B = `01` (`+`) and A = `01` (`+`), the result `10` (`-`): SUM(+, +) = −, since 1 + 1 = 2 = 3 − 1.
6. The export replaces every trit by two bits and every gate by a table: it tests the logic, not the voltages, the thresholds, the noise or the timing of real three-level hardware.
