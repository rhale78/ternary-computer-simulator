# 1. Electricity and three levels

**Level:** School (12 to 17). The boxes marked *Exactly* are for College.
**You need:** Part 1, chapters 1 and 2 (what a trit is). Nothing about electricity.
**You will have:** a true picture of how a wire can say "minus", "nothing" or "plus", and how one tiny switch tells them apart.

## The simple story

A computer does not know numbers. It knows **wires**. A wire can be at different **voltages**, and a voltage is just "how hard the electricity is pushed". Think of water in a pipe: a high tank pushes hard, an empty tank does not push at all.

A binary computer uses two levels: low and high. The TERN-1 uses three:

| Trit | Voltage on the wire | Think of it as |
|---|---|---|
| −1 (`T`, `-`) | −5 V | pushed down |
| 0 | 0 V | not pushed |
| +1 (`1`, `+`) | +5 V | pushed up |

Three **supply lines** (called *rails*) carry these three voltages through the whole machine. A wire that carries a trit is joined to one of the rails for as long as it says that trit. There is a fourth thing on the board, a 5 MHz crystal, but it only keeps time (chapter 4).

> **Stop here if you like.** You now know the one big idea: *a trit is a voltage on a wire, one of three.* The rest of the chapter shows how the machine **reads** a wire and **changes** it.

## The switch that is controlled by a wire

All logic is built from one part, the **transistor**. For our purposes a transistor is a **switch with no hands**: a third wire, the **gate**, decides whether the switch is open or closed. No one moves it; the voltage on the gate does.

```
        gate wire (the "finger")
            |
   in ------[ switch ]------ out
```

There are two kinds, and you should remember them like left and right shoes:

| Kind | Name | Closes when the gate is |
|---|---|---|
| **N** | N-channel | **high** (up near the top of its range) |
| **P** | P-channel | **low** (down near the bottom of its range) |

A P transistor is drawn with a small circle on its gate, because it works "the other way round".

A binary chip needs one trick to decide what "high" means: one *threshold*. The TERN-1 needs two, because it must tell **three** things apart.

## Two thresholds

Think of a high jump with two bars. A low bar at 2.5 V and a high bar at 7.5 V. A transistor with the **low** threshold closes when its gate is 2.5 V or more away from its source, one with the **high** threshold only when the gate is 7.5 V away.

Here is the whole trick, with the source of an N transistor on −5 V:

| Gate at | How far above −5 V | Low-threshold N | High-threshold N |
|---|---|---|---|
| −5 V (trit −) | 0 V | open | open |
| 0 V (trit 0) | 5 V | **closed** | open |
| +5 V (trit +) | 10 V | **closed** | **closed** |

So a low-threshold N transistor answers the question "is the gate **not minus**?", and a high-threshold N transistor answers "is the gate **plus**?". The P transistors mirror this on the +5 V side: low-threshold P closes for "**not plus**", high-threshold P for "**minus**".

> **Exactly (College).** The rule in the simulator (`SwitchSolver.Conducting`, see [transistors.md](../../hardware/transistors.md)): an N device conducts when the gate is more than the threshold *above the lower end of its channel*; a P device when the gate is more than the threshold *below the higher end*. Thresholds are 2.5 V (low) and 7.5 V (high). The solver counts in half steps of 2.5 V, so the rails are −2, 0, +2 in its integers.

## The first circuit: reading one trit

Take one P and one N transistor. Put the P between the +5 V rail and the output Y, and the N between Y and the −5 V rail. Join both gates to the input A. That is an **inverter** shape, and with the right thresholds it is a **detector**.

**NTI** ("negative threshold inverter") uses a *high* P and a *low* N:

![NTI at transistor level](schematics/transistors/NTI.svg)

| A | P1 (high P to +5 V) | N1 (low N to −5 V) | Y |
|---|---|---|---|
| − | closed (gate 10 V below +5 V) | open | +5 V (+) |
| 0 | open (only 5 V below) | closed | −5 V (−) |
| + | open | closed | −5 V (−) |

So NTI gives `+` only when A is `−`. Exactly one transistor is closed in every row. That matters: **no row connects +5 V to −5 V**, so the circuit uses no current while it waits. It only uses current for the short time when its output changes.

The simulator can show this for you. The picture below is made from the real switch solver; the conducting devices are green and the wires are coloured by their level (blue for −, grey for 0, orange for +):

![NTI: which devices conduct for each input](schematics/transistors/NTI-states.svg)

**PTI** is the same with a *low* P and a *high* N, and gives `−` only when A is `+`:

![PTI: which devices conduct for each input](schematics/transistors/PTI-states.svg)

NTI and PTI are the **eyes** of the machine. Every bigger gate begins by making an NTI copy and a PTI copy of each input. Both copies only ever sit at −5 V or +5 V, so the next transistors can read them with no doubt. Chapter 2 shows how.

## Why this is hard, honestly

| Binary chip | TERN-1 |
|---|---|
| one threshold | two thresholds |
| two voltage levels, a gap of 10 V between them | three levels, a gap of 5 V between neighbours |
| inverter: 2 transistors | standard inverter (STI): **8** transistors |

The middle level is the problem. The gap between "0" and "+" is only 5 V, half as wide as the gap in a binary design with the same supply. That means **less room for noise**: a disturbance of 2.5 V can turn a 0 into a +. Part 6, chapter 11 works this out with numbers. The machine in this book is a **model**: it has no noise, no heat and no leaking current (`transistors.md` lists what it leaves out). It shows what each transistor does and proves that the gates compute their tables; it is not a prediction of silicon.

## Try it

1. Print the picture of NTI above and put a finger on each of the two transistors. Say for A = −, 0, + which finger is "closed".
2. Open the web client, view the circuit of a gate and step through the inputs (see Part 2).
3. Run `tern export transistors NTI -o somefolder`. The file `NTI.json` lists both devices with their threshold class and the conducting devices for each input.

## Exercises

1. A P transistor with the *low* threshold has its upper channel end on +5 V. For which trits on the gate does it conduct?
2. An N transistor with the *high* threshold has its lower channel end on −5 V. For which trits on the gate does it conduct?
3. In the NTI, why is there never a path from +5 V to −5 V? Say it with one row of the table.
4. (College) The thresholds are 2.5 V and 7.5 V and the rails are ±5 V. What gate voltage, measured from −5 V, separates "closed" from "open" for the low N transistor? For the high one?
5. (College) Why are NTI and PTI *full swing* (always exactly ±5 V) while the input A can be 0 V?

## Answers

1. A low P conducts when the gate is more than 2.5 V below its upper end (+5 V), so for gate voltages below +2.5 V: the trits `−` (−5 V) and `0` (0 V). Not for `+`.
2. A high N conducts when the gate is more than 7.5 V above −5 V, i.e. above +2.5 V: only for `+`.
3. Row A = `0`: P1 is open (the gate is 5 V below +5 V, which is less than the high threshold 7.5 V) and N1 is closed. One end is cut. In every row exactly one of the two devices is closed.
4. The low N closes once the gate is 2.5 V above −5 V, that is above −2.5 V. The high N closes once the gate is 7.5 V above −5 V, that is above +2.5 V. The trit 0 (0 V) lies above −2.5 V and below +2.5 V, so it closes only the low device. That is exactly how one device can tell 0 from + and another − from 0.
5. Each is a two-transistor circuit of which exactly one device is closed, and a closed device joins the output directly to a rail (+5 V or −5 V). The output therefore is a rail, whatever the input was.

## Where to go next

Chapter 2 builds every gate of the library from these two eyes. For the full device lists see [transistors.md](../../hardware/transistors.md) and [gates.md](../../hardware/gates.md).
