# Lesson 13: timing, or how fast can the clock go

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

A circuit that is right on paper can still fail, because signals take time. This lesson shows what the clock period is made of, how to read the longest path, why one wire that feeds many gates can be the slowest thing on a board, and what the simulator does not tell you. Quiz 6 is this week.

> **Notes.** Reading: [Timing](../../../hardware/timing.md) (the delay model, the board's numbers) and [Part 4, chapter 4, the clock](../../../book/4-machine/04-adders-memory-clock.md). Lab: [Lab 13](../labs/13-critical-path.md). All numbers are from the machine's model, not a chip; the page says so itself.

## Try it first

Open the example **3-trit ripple adder** and set `A` = 13, `B` = 1. The display changes at once.

Is it really at once? What would you see on a real wire after a push of the switch, and for how long?

> **Notes.** The Lab settles a circuit in zero time. A real circuit does not, and the course's program measures how long, in the model of the machine.

## Between two flip-flops

Every path of a clocked circuit starts at a flip-flop output and ends at a flip-flop input.

```mermaid
flowchart LR
    A[Flip-flop A] -->|clock to Q| G[Gates]
    G -->|setup time| B[Flip-flop B]
```

*Figure 1: One path. Its length plus the setup time sets the shortest clock period.*

`period ≥ clock-to-Q + delays of the gates on the path + setup time (+ clock skew)`

Inverse: the highest clock rate. A path must be met for **every** pair of flip-flops. The longest one decides: the **critical path**.

> **Notes.** The registered 18-trit adder of lesson 9 is exactly this: a flip-flop at the front gives 2.53 ns clock-to-Q, the gates add 82.3 ns and the flip-flop behind needs its setup.

## Reading a critical path

The program of lesson 9 prints the path of the registered ripple adder (abbreviated):

```text
  rb/t0                    DFFRZ    CLK->Q  +2.531 = 2.531
  adder/fa0/half_sum       SUM      B->Y  +4.513 = 7.044
  adder/fa0/second_carry   CONS     B->Y  +0.845 = 7.889
  adder/fa0/carry          ANY      A->Y  +3.597 = 11.486
  adder/fa1/second_carry   CONS     A->Y  +0.798 = 12.284
  ... 30 more steps of the carry ...
  adder/fa16/second_carry  CONS     A->Y  +0.798 = 78.204
  adder/fa16/carry         ANY      A->Y  +3.597 = 81.801
  adder/fa17/sum           SUM      B->Y  +3.068 = 84.869
  ends at rs/t17.D; minimum period 88.80 ns, at most 11.3 MHz
```

Three things to read: a **single large step** (a load problem), a **long run of small steps** (a depth problem), and **the same cell repeated** (a ripple chain). This one is the third kind: CONS then ANY, again and again.

> **Notes.** The three-way table is in [timing.md](../../../hardware/timing.md). The path ends at `rs/t17.D`, the register behind the adder.

## The load is as important as the depth

One output that feeds many inputs must charge all of them. The program `fanout` has one flip-flop drive 256 `MIN` gates, directly or through a layer of buffers:

```text
gates  256  buffers   0  minimum period   87.90 ns  at most  11.4 MHz
gates  256  buffers   4  minimum period   29.14 ns  at most  34.3 MHz
gates  256  buffers  16  minimum period   17.00 ns  at most  58.8 MHz
gates  256  buffers  64  minimum period   28.37 ns  at most  35.2 MHz
```

Without buffers the flip-flop alone takes 83.6 ns. With 16 buffers of 16 gates each the period is 5 times shorter, though a cell was added to the path. With 64 buffers the flip-flop is the slow part again.

> **Notes.** There is an optimum near a fan-out of 16 on each level (16 × 16 = 256). The same recipe shortened the reset net of the board; see "Five rounds" in timing.md. Students try other numbers in lab 13.

## Setup, hold and skew

| Term | Meaning |
|---|---|
| **Setup time** | D must be steady this long **before** the clock edge |
| **Hold time** | D must stay steady this long **after** the edge |
| **Clock skew** | the clock reaches two flip-flops at different times |

Setup is a limit on how **slow** the logic may be: slow it down and the period grows. Hold is a limit on how **fast** it may be: if the logic is very fast and the clock reaches the next flip-flop late, the new value may overtake the old one.

You can fix a setup problem by slowing the clock. **You cannot fix a hold problem that way.** The four-phase clock helps: the gap of one sixth of a period (33 ns at 5 MHz) is about twice the clock skew of 16.2 ns.

> **Notes.** The gap and the skew are in [timing](../../../hardware/timing.md) and in [chapter 4](../../../book/4-machine/04-adders-memory-clock.md). The 16.2 ns is the spread over the whole clock tree; the longest path of the board loses only 0.7 ns to skew (timing.md). Do not mix the two.

## Binary and ternary

| | Binary | Ternary |
|---|---|---|
| Slowest gate of an adder stage | AND2/OR2 about 0.4 and 0.7 ns | CONS 0.8 ns and ANY 3.6 ns |
| 18 trits / 29 bits ripple | 37.1 ns | 88.8 ns |
| Gap in the clock | extra circuit or two wires | built in |
| Metastability | possible | possible (not modelled) |

In this model the ternary adder is about 2.4 times slower per stage and per word. The question to carry into the project is **which of the gates** makes it slow, and whether a ternary design can avoid it (carry-select does, at a price).

> **Notes.** The numbers are the ones of lesson 9. The "possible, not modelled" row is the honest one: see the next slide.

## What the model leaves out

- **Metastability.** A flip-flop that gets D at the wrong moment may sit between two values for a while. The simulator has no such state: a trit is always `-`, `0` or `+`. A ternary flip-flop has *two* in-between levels to get stuck at.
- Two inputs changing at nearly the same moment, saturation, leakage, differences between transistors (timing.md).
- The memory arrays: every one gets 5 ns, however large it is.

So: **a design that meets timing in the simulator is not shown to work on a chip.** It is a necessary check, not a proof.

> **Careful.** The last two sentences are the ones students must remember. A tool that says "meets timing" says it about its own model.

> **Notes.** "A ternary flip-flop has two in-between levels": this is a plain consequence of three levels with two thresholds, but the book does not quantify it. Do not give a number.

## Summary

- Period ≥ clock-to-Q + logic + setup (+ skew).
- The critical path is the longest between two flip-flops: read it step by step.
- A big fan-out can cost more than many gates in a row; buffers cut it.
- Setup is cured by a slower clock; hold is not.
- The model has no metastability and is not a chip.

> **Notes.** Hand out Lab 13. Quiz 6 follows. Next week the last lesson, the HDL and the review.

## Exercises

1. A path has clock-to-Q 2.5 ns, gates adding up to 40 ns, setup 2.5 ns. What is the period, and the highest clock rate?
2. Why is it not enough to make one gate faster?
3. In the fan-out table, why is the period with 4 buffers 29 ns and with 16 buffers 17 ns?
4. A path in a design has 5 gates of 1 ns, and the clock arrives 3 ns later at the next flip-flop. The hold time is 2 ns. Is there a problem?
5. (Harder) The ternary adder stage costs CONS + ANY = 4.4 ns, the binary one AND2 + OR2 = 1.1 ns. By how much would ANY have to speed up for the stages to be equal? Is that realistic?
6. (Harder) Name one way in which a real design could get a shorter period than the model says, and one way it could get a longer one.

## Answers

1. 2.5 + 40 + 2.5 = 45 ns, so 22.2 MHz.
2. Only gates on the **critical path** count. A gate on another path changes nothing until that path is the longest.
3. With 4 buffers each drives 64 gates, and a buffer is overloaded (+21.9 ns). With 16, each drives 16 gates and takes +5.9 ns, and the flip-flop drives 16 buffers (+6.8 ns).
4. The old value must stay at the second flip-flop until its (late) edge plus the hold time: 3 + 2 = 5 ns after the first edge. The new value arrives at clock-to-Q + 5 ns, so the margin is the clock-to-Q of the first flip-flop (for example 2.5 ns). There is no problem, but with a 6 ns skew there would be, and a slower clock would not help.
5. The equation: 0.8 + ANY = 1.1 means ANY = 0.3 ns. It is 3.6 ns, twelve times as much. Not realistic: ANY has 24 transistors and is slower by structure.
6. Shorter: better transistors, or a layout with shorter wires; the model uses round values. Longer: the model has no saturation, no leakage and no wire resistance that real chips have; so the real period may be longer.
