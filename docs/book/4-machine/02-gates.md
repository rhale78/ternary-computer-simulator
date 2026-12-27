# 2. Gates: the whole library

**Level:** School (12 to 17) for the first half, College for "How a gate is built".
**You need:** chapter 1 of this part (NTI, PTI, the two thresholds) and Part 1, chapter 4 (the tritwise operations).
**You will have:** a name, a table and a transistor count for every cell the board is made of.

## The simple story

A **gate** is a part with one or two (sometimes more) input wires and one output wire. Whatever you put in, the output follows a fixed **table**. Nothing else: no memory, no clock. If you change the input, the output changes a moment later.

The TERN-1 has about thirty kinds of gates. All of them are made of the two switches from chapter 1. You can learn them like multiplication tables, because most of them are things you already know:

| Gate | What it does, in words | A game to remember it |
|---|---|---|
| **STI** | turns a trit upside down: − becomes +, 0 stays 0, + becomes − | a mirror in the middle of the scale |
| **MIN** | the **lower** of two trits | the weaker link wins ("and") |
| **MAX** | the **higher** of two trits | the stronger wins ("or") |
| **SUM** | adds two trits and keeps only the trit that fits: 1 + 1 = 2, which is −1 | clock arithmetic with three hours |
| **CONS** | gives the common trit if both agree, else 0 | "do we agree? then say it; if not, say nothing" |
| **MUL** | multiplies two trits | (−1) × (−1) = +1 |
| **LEAD** | the first one, unless it is 0, then the second | "ask the boss; if the boss shrugs, ask the assistant" |

Look at SUM and CONS together. If you add two trits, SUM is the digit that stays and CONS is the **carry**, the part that did not fit. Two gates make a **half adder**, and the next chapter makes an adder of them.

> **Stop here** with a table of MIN and MAX on paper and you have the heart of ternary logic.

## All gates of the library

Counts of transistors were checked by running `tern export transistors` (`P / N / high` = P devices, N devices, devices with the high threshold). Tables for every input are in chapter 3, drawings in [schematics/transistors](schematics/transistors/).

### Ternary gates with one input

| Gate | Y for A = −, 0, + | What it is for | Transistors (P/N/high) |
|---|---|---|---|
| STI | +, 0, − | negation; inside every flip-flop | 8 (4/4/4) |
| NTI | +, −, − | "is the input minus?" | 2 (1/1/1) |
| PTI | +, +, − | "is the input *not* plus?" (− only for +) | 2 (1/1/1) |
| BUF | −, 0, + | repeats the input with fresh strength | 8 (4/4/2) |
| ISZ | −, +, − | "is the input zero?" | 6 (3/3/2) |
| ISP | −, −, + | "is the input plus?" | 4 (2/2/1) |

### Ternary gates with two inputs (A, B)

| Gate | Function | Transistors (P/N/high) |
|---|---|---|
| MIN | lower of A, B (ternary AND) | 16 (8/8/4) |
| MAX | higher of A, B (ternary OR) | 16 (8/8/4) |
| NMIN | not MIN (ternary NAND) | 18 (9/9/7) |
| NMAX | not MAX (ternary NOR) | 18 (9/9/7) |
| SUM | (A + B) modulo 3, as −1, 0, +1 | 36 (18/18/6) |
| CONS | A if A = B, else 0 | 16 (8/8/4) |
| ANY | sign of A + B | 24 (12/12/4) |
| MUL | A × B | 22 (11/11/7) |
| LEAD (HI, LO) | HI unless it is 0, then LO | 18 (9/9/4) |
| GATE0 (EN, A) | A if EN is +, else 0 | 5 (2/3/0) |
| SAME | + if A = B, else − | 28 (14/14/6) |

SUM is the most expensive of the two-input gates: 36 transistors. A signal to a flip-flop through SUM needs about 4 ns in the timing model against 1 ns for CONS. That is why designers of this machine try to use CONS, MIN, MAX and ANY where they can.

### Selectors

| Gate | Function | Transistors (P/N/high) |
|---|---|---|
| MUX3 (S, N, Z, P) | passes N, Z or P as S is −, 0 or + (a "three-way railway switch") | 16 (8/8/2) |
| MUX2 (S, A, B) | passes A when S is −, B when S is +; **S must never rest at 0** | 6 (3/3/0) |

MUX3 is the most used part of the board: more than a thousand of them select results, forward values and pick registers (counted in [gates.md](../../hardware/gates.md)).

### Binary gates and the bus driver

Not every wire carries trits. Flags and enables carry only "yes" (+) and "no" (−). For these the library has the usual binary gates, made like ordinary CMOS between −5 V and +5 V:

| Gate | Function | Transistors |
|---|---|---|
| INV | NOT | 2 |
| AND2, AND3 | + when all inputs are + | 6, 8 |
| OR2, OR3 | + when any input is + | 6, 8 |
| NAND2, NOR2 | inverted AND, OR | 4, 4 |
| XOR2, XNOR2 | differs, matches | 12, 12 |
| TBUF (EN, A) | passes A to the shared bus while EN is +, otherwise lets go of the wire ("tri-state") | 4 |

A binary gate never sees a 0. The design rules of the project check that two-level wires never rest at 0 (`StructureTests`), because a 0 would close both devices of an inverter at once.

### The flip-flops

A flip-flop is the only part that remembers. The family has eight members, all with the same two-latch structure (chapter 4): `DFF` (48 transistors), `DFFE` with enable (58), `DFFRN`/`DFFRZ`/`DFFRP` with reset to −, 0, + (53) and `DFFERN`/`DFFERZ`/`DFFERP` with both (63). The usual register trit is `DFFERZ`: it loads only when enabled and resets to 0.

## How a gate is built

Here is the secret. A gate with output Y has **three little networks**, joined at Y:

| Network | Connects Y to | When it is closed, Y is |
|---|---|---|
| pull-up | +5 V | + |
| middle | 0 V | 0 |
| pull-down | −5 V | − |

For every combination of inputs **exactly one** of the three networks is closed. Series transistors mean "and", parallel transistors mean "or". The program that designs the networks, `NetworkSynthesizer`, takes the table of any gate and finds the cheapest networks.

### The inverter STI

![STI at transistor level](schematics/transistors/STI.svg)

STI has eight transistors. Four of them (P1, N1, P2, N2) are an NTI and a PTI: they make the two "eyes" of A. P3 pulls Y to +5 V when A is −; N4 pulls it to −5 V when A is +. For the middle level, two devices stand in series between Y and 0 V: P4 (closed when NTI(A) is low, i.e. A is not −) and N3 (closed when PTI(A) is high, i.e. A is not +). Both closed means A = 0.

| A | Conducting devices | Y |
|---|---|---|
| − | P1, P2, P3 | +5 V |
| 0 | N1, P2, P4, N3 | 0 V |
| + | N1, N2, P4, N4 | −5 V |

(These are the sets the solver prints; chapter 3 repeats them for every gate.)

### MIN, step by step

MIN has 16 transistors: 8 make the eyes of A and B, 8 make the networks.

* Y is **+** when A is + **and** B is +: two P devices in **series** to +5 V.
* Y is **−** when A is − **or** B is −: two N devices in **parallel** to −5 V.
* Y is **0** in all the rest: "both at least 0" in series, "one at most 0" in parallel, to 0 V.

![MIN: which devices conduct for each input](schematics/transistors/MIN-states.svg)

> **Exactly (College).** Not every transistor may be switched by the raw input. A device switched directly by a ternary input has only 2.5 V to spare, so it is allowed only when it sits right next to a rail. Everywhere else a decoder (NTI or PTI) switches it with a full swing. This rule is the reason SUM got 4 more transistors and became twice as fast (`timing.md`, "High thresholds in series": 7.56 ns before, 4.09 ns now).

## Cost, honestly

| What | Binary CMOS | TERN-1 |
|---|---|---|
| inverter | 2 transistors | 8 (STI) |
| AND / OR | 6 | 16 (MIN, MAX) |
| XOR-like sum | 12 | 36 (SUM) |

Per gate a trit costs three to four times what a bit costs. A trit carries 1.58 bits, so the price per bit of information is still higher. The balance is not simple; Part 6, chapter 1 explains why the "radix economy" argument is only a first guess.

## Exercises

1. Fill in the table of MIN and MAX for all nine pairs from memory, then check with chapter 3.
2. Which two gates make a half adder? What does each output mean for 1 + 1?
3. SAME gives + when A = B. Show how SAME, NTI and MIN could be combined to test if three trits are all equal. (Draw gates; no transistors.)
4. MUX2 has a binary select. What goes wrong if S is 0? (Hint: look at MUX2 in chapter 3 and count the closed devices.)
5. (College) How many series and how many parallel transistors does the pull-down network of MIN have? Use the table in "MIN, step by step".
6. (College) A full adder uses two SUM, two CONS and one ANY (next chapter). Add up its transistors from the tables above. An 18-trit ripple adder has 18 of them: how many transistors is that?

## Answers

1. MIN rows (A, B → Y): (−,−) −; (−,0) −; (−,+) −; (0,−) −; (0,0) 0; (0,+) 0; (+,−) −; (+,0) 0; (+,+) +. MAX is the mirror: (−,−) −; (−,0) 0; (−,+) +; (0,−) 0; (0,0) 0; (0,+) +; (+,−) +; (+,0) +; (+,+) +.
2. SUM and CONS. For 1 + 1: SUM gives −1 (the digit that fits, 2 − 3), CONS gives +1 (the carry). Check: 3 × 1 + (−1) = 2.
3. SAME(A, B) and SAME(B, C) give two binary-valued trits (+ or −); a MIN of them is + only when both are +. So `MIN(SAME(A,B), SAME(B,C))`.
4. With S = 0 both the P and the N device of the internal inverter conduct, so a steady current flows between +5 V and −5 V; the library table does not define the output either. The rule: S never rests at 0 (the tests check it).
5. The pull-down network of MIN is two N devices in parallel (N7 for A is −, N8 for B is −): no series device, two parallel devices.
6. 2 × 36 + 2 × 16 + 24 = 128 transistors per full adder, and 18 × 128 = 2,304 for the ripple adder. Both numbers are in the table of [datapath.md](../../hardware/datapath.md) (rows FullAdder 128 and Ripple(18) 2,304).
