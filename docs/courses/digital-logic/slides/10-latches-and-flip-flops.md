# Lesson 10: latches and flip-flops

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

Until now every output was a function of the inputs, now and only now. A circuit that remembers needs one new thing: a wire that goes back into the circuit. This lesson makes a latch from two gates, then a flip-flop from two latches, and asks why the clock of this machine has four phases.

> **Notes.** Reading: [Part 4, chapter 4, from "memory"](../../../book/4-machine/04-adders-memory-clock.md) and [transistors](../../../hardware/transistors.md) for the cell. Lab: [Lab 10](../labs/10-latches-in-the-lab.md). The Lab handles loops of gates; the C# circuit language (`Design.Elaborate`) refuses them, so the flip-flop is the memory element of the C# designs.

## Try it first

Open **Circuit**, **Open**, **A trit memory**. Set `WRITE` to `+`, move `DATA` to `-`, then set `WRITE` to `-` and move `DATA` to `+`.

What does the lamp show? Where is the trit stored?

> **Notes.** The lamp keeps the old value. The trit goes round a loop: the output of a selector is wired to its own input. Nothing else holds it.

## A loop that remembers

Take two NOR2 gates and wire the output of each into the input of the other.

![Two NOR2 gates in a loop](sr-latch.svg)

*Figure 1: `Q = NOR(R, NQ)` and `NQ = NOR(S, Q)`. The upper gate listens to R and to NQ, the lower one to S and to Q.*

| S | R | Q | NQ | |
|---|---|---|---|---|
| `+` | `-` | `+` | `-` | set |
| `-` | `+` | `-` | `+` | reset |
| `-` | `-` | unchanged | unchanged | **hold** |
| `+` | `+` | `-` | `-` | not allowed |

In the **hold** row the two gates keep each other in place. That is one bit of memory in four transistors per gate, 8 in all.

> **Notes.** Have the students trace the loop with a finger. NOR2 has 4 transistors, so 8 for the pair (lesson 6). Be exact: the table is for inputs of the binary kind (only `-` and `+`).

## What the Lab does

The circuit was built in the Lab and the inputs were applied in this order (the Lab's simulator, tried before the course was written):

| Step | S | R | Q | NQ |
|---|---|---|---|---|
| start | `-` | `-` | `0` | `0` |
| set | `+` | `-` | `+` | `-` |
| hold | `-` | `-` | `+` | `-` |
| reset | `-` | `+` | `-` | `+` |
| hold | `-` | `-` | `-` | `+` |
| set again | `+` | `-` | `+` | `-` |
| hold | `-` | `-` | `+` | `-` |
| both | `+` | `+` | `-` | `-` |
| release both at once | `-` | `-` | `-` | `+` |

Two things to see. At the start both outputs show `0`: nothing has set the loop yet, and the Lab starts every gate output at `0`. A real circuit would be in one of the two states.

After "both", a click on a switch releases only **one** input. Release S first and the latch is reset (`Q = -`). Release R first and it is set (`Q = +`): the input that stays longer wins. To release both at once, click the row with both `-` in the tab **Truth table**. Then both gates turn to `+` together, then both to `-`, and so on, until the Lab lets them act one after the other. In our board it ended in `Q = -`, `NQ = +`.

> **Careful.** "Released together" is the dangerous case. In a real circuit the two inputs never change at exactly the same moment, and the result depends on which one is later. The simulator picks one and says nothing: it has no model of this.

> **Notes.** The Lab shows no warning in any of these steps. A circuit of this kind is the reason for the next two slides.

## The ternary memory

The example **A trit memory** uses a selector instead of NOR gates: `Q = WRITE ? DATA : Q`. A MUX2 passes `DATA` while `WRITE` is `+` and passes its own output while `WRITE` is `-`. A trit has three values, and the loop holds all three.

| | Binary latch | Ternary latch |
|---|---|---|
| Loop | two NOR2 or a MUX2 with feedback | the same, MUX2 with feedback |
| Values held | 2 | 3 |
| The control `WRITE` | a two-way signal | a two-way signal (must never be `0`) |

A selector control must never rest at `0` (lesson 7): `WRITE` is a binary wire.

> **Notes.** Show that nothing in the loop depends on the number of values: the MUX2 passes whatever level arrives. That is the surprise: memory comes cheaper than arithmetic, since a MUX2 is 6 transistors and not a ternary gate.

## Two latches make a flip-flop

A latch is open while its control is on: it follows its input. If the next latch listens to the output of this one and both are open at once, a signal races through. The cure is two latches that are **never open together**:

```mermaid
flowchart LR
    D[D] --> M[Master latch]
    M --> S[Slave latch]
    S --> Q[Q]
    C[Clock] -.-> M
    C -.-> S
```

*Figure 2: A flip-flop is a master and a slave. The clock opens one while it closes the other.*

The flip-flop **DFF** of the library has 48 transistors; with enable and reset to 0 (**DFFERZ**) it has 63.

> **Notes.** Compare: the SR pair above has 8 transistors and remembers one bit; a DFF has 48 and remembers a trit but is safe to put in a chain. The price is for the safety. The book's picture shows both latches ([chapter 4](../../../book/4-machine/04-adders-memory-clock.md)).

## The clock of the machine has four phases

A binary clock goes `0, 1, 0, 1`. The clock of this machine goes `-, 0, +, 0`.

| Phase | Master | Slave |
|---|---|---|
| `-` | open, follows D | closed |
| `0` | closed | closed |
| `+` | closed (holds D from before) | open, passes it to Q |
| `0` | closed | closed |

The flip-flop takes D at the rise to `+`. The two `0` phases are a **gap**: both latches closed, so nothing can run through two flip-flops at once. The gap is one sixth of a period at each side; the book gives it as 33 ns at 5 MHz.

> **Notes.** Binary designs get this from two non-overlapping clock wires or from careful gate design. The ternary clock gets it for free from its middle level: this is one of the places where ternary gains, and the course should say so. The cost: the clock wire has to be a ternary signal and the clock buffer has two thresholds (see [clock](../../../hardware/clock.md)).

## A binary flip-flop in the library?

There is none. All flip-flops of the library hold trits. To keep a bit, you use a trit flip-flop and never let it go to `0`. The numbers for binary designs in this course (the traffic light with two bits, lesson 12) are therefore made with ternary flip-flops. This favours binary in no way: the binary side is charged 48 transistors for a flip-flop that holds a bit.

> **Careful.** A real binary flip-flop has fewer transistors than 48. The comparison "bits against trits" for memory cells in this course is **not** a fair measure of what a binary chip would use. Say so in the project report.

> **Notes.** The library's table is in [gates](../../../hardware/gates.md). A student who knows a 6-transistor SRAM cell will say so; they are right, and a memory macro on the board is not made of DFFs.

## Summary

- A loop of gates remembers. Two NOR2 give an SR latch.
- The state S = R = `+` is not allowed, and releasing it is not decided.
- A flip-flop is two latches that are never open together: DFF 48, DFFERZ 63 transistors.
- The clock `-, 0, +, 0` has its gap built in; the flip-flop takes D at the rise to `+`.
- The library has no binary flip-flop, so binary memory is only approximated.

> **Notes.** Hand out Lab 10. Next week: registers, counters and shift registers, and quiz 5.

## Exercises

1. In the table of the SR latch: `S = +`, `R = -`, then both to `-`. What are Q and NQ?
2. How many transistors do two NOR2 gates have? And one DFF? How many times as many?
3. What does "both latches closed" in the `0` phases protect against?
4. A MUX2 with feedback is a latch. Which input must `WRITE` never have?
5. (Harder) Why can the C# circuit language not describe an SR latch, and how does it describe memory instead?
6. (Harder) A flip-flop takes D on the rise to `+`. D changes 1 ns before the rise, and the setup time is 2 ns. What might the flip-flop store?

## Answers

1. Q = `+`, NQ = `-`: the latch holds the last set.
2. 2 × 4 = 8 and 48: six times as many. The flip-flop has two latches and the gates to open and close them.
3. Against a race: a trit running from the first flip-flop through the second in one edge.
4. `0`. A selector must have a binary control.
5. It refuses loops of gates in `Design.Elaborate`. Memory is a flip-flop (`b.Reg`); the loop is inside the cell.
6. Possibly the old value, possibly the new one, or a wrong third level. D came too late: the setup time was not met. The simulator does not model this; the timing analysis reports it.
