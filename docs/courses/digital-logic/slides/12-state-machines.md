# Lesson 12: state machines

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

A state machine is a register, some logic in front of it that computes the next state from the present state and the input, and some logic behind it that gives the outputs. Once you can draw the bubbles you can build any controller, including the one in the processor.

> **Notes.** Reading: [Part 4, chapter 6](../../../book/4-machine/06-the-t18-step-by-step.md) shows a bigger one (the T18's cycle). Lab: [Lab 12](../labs/12-traffic-light.md). Quiz 6 is next week, after lesson 13.

## Try it first

A traffic light has three lamps. It stays green until someone presses a button, then goes yellow, then red, then green again.

How many different states does it have? How many wires do you need to store the state in binary? In ternary?

> **Notes.** Three states: two bits (four values) or one trit (three values) — the ternary state fits exactly. This is the one place where ternary is a perfect fit and the slide must say that, and also what it costs.

## The picture

```mermaid
stateDiagram-v2
    [*] --> Red
    Red --> Green
    Green --> Green: button not pressed
    Green --> Yellow: button pressed
    Yellow --> Red
```

*Figure 1: The states of the traffic light. A state is a bubble, a transition is an arrow with the input that triggers it.*

Every state needs a transition for every possible input. Here: Red and Yellow ignore the button, and Green has two arrows.

> **Notes.** The first task for the students is to check that every state has an arrow for each input value. A missing arrow is the commonest design fault.

## Moore and Mealy

| | Moore | Mealy |
|---|---|---|
| Output depends on | the state only | the state and the input |
| The lamps | change when the clock does | may change when the input does |
| Glitches on the output | few | possible |

The traffic light is a Moore machine: the lamps depend on the state only.

The structure is always the same:

```mermaid
flowchart LR
    I[Input] --> N[Next-state logic]
    S[State register] --> N
    N --> S
    S --> O[Output logic]
```

*Figure 2: A state machine: the state register feeds back into the next-state logic.*

> **Notes.** The register in the loop is what makes it legal for the C# circuit language: no gate loop, the loop goes through a flip-flop.

## Encoding the state

Red, green, yellow in **one trit**: `-`, `0`, `+`. In **two bits**: `00`, `01`, `10` (one value unused).

| Present state | Button | Next state |
|---|---|---|
| red `-` | any | green `0` |
| green `0` | not pressed | green `0` |
| green `0` | pressed | yellow `+` |
| yellow `+` | any | red `-` |

The lamps: red = NTI(state), green = ISZ(state), yellow = ISP(state): three detectors, no other logic.

> **Notes.** With two bits the lamps are three AND gates. The program builds both and checks them against each other.

## The next-state logic, made by the tool

The program writes the table as a function and lets `Logic.Synthesize` turn it into gates (lesson 5's don't-care method: the unused code in the two-bit version is a don't-care). The result:

```text
one trit of state : gates 5, flip-flops 1, depth 2, transistors 87
two bits of state : gates 4, flip-flops 2, depth 2, transistors 132
```

The ternary machine is smaller in this model: **87 against 132 transistors**.

> **Careful.** The binary machine pays for **two ternary flip-flops** (48 each: no binary flip-flop in the library, lesson 10). With a 6-to-10-transistor-per-bit binary latch pair it would be far smaller. The result says that a ternary state of three values saves a flip-flop; it does not say ternary is smaller than binary here.

> **Notes.** Make the point on the board: 132 − 2 × 48 = 36 transistors of logic in binary (the flip-flops use 96), and 87 − 48 = 39 in ternary. The logic is about the same; the flip-flop count is what differs.

## Run it

The program drives both machines with a button script and prints their lamps:

```text
cycle  button  ternary  binary
   1   -        green    green     (was red / red)
   2   -        green    green     (was green / green)
   3   -        green    green     (was green / green)
   4   pressed  yellow   yellow    (was green / green)
   5   -        red      red       (was yellow / yellow)
   6   -        green    green     (was red / red)
   7   pressed  yellow   yellow    (was green / green)
   8   pressed  red      red       (was yellow / yellow)
   9   -        green    green     (was red / red)
  10   -        green    green     (was green / green)
  11   -        green    green     (was green / green)
  12   -        green    green     (was green / green)
Both lights agreed in every cycle: True
```

Cycle 8 shows the rule: yellow ignores the button.

The same machine, built in the Lab with MUX2, MUX3 and one flip-flop with reset, gave the same lamps for the same button script: green, green, green, yellow, red, green, yellow, red, green, green. (The Lab's flip-flop resets to 0, which is green, so it starts in green and the program starts in red; the first lamp is green in both.)

> **Notes.** The Lab version was built and checked in the Lab's simulator against the program for the ten steps of the script (button pressed at steps 4, 7 and 8). Students rebuild it in the lab.

## Testing a state machine

1. Test **every arrow**: each state with each input.
2. Test **the reset**: from any state the reset leads to the start state.
3. Test **unused codes**: what does the two-bit machine do when the state is `11`? It must not hang.

A machine that gets into an unused state and stays there is a bug that no table of the arrows will show.

> **Notes.** In the two-bit machine of the program the unused code is a don't-care, so the tool may send it anywhere. A careful design sends it to the start state; this costs gates. Ask the students which they prefer, and why.

## Summary

- A state machine is a state register, next-state logic and output logic.
- The loop goes through a flip-flop, never through bare gates.
- Moore outputs depend on the state, Mealy outputs also on the input.
- Three states fit one trit exactly. In the traffic light that saves a flip-flop.
- Test every arrow, the reset and the unused codes.

> **Notes.** Hand out Lab 12. Next week: timing. Then lesson 14.

## Exercises

1. Draw the bubbles of a turnstile: it is locked until a coin comes, then open until a push comes.
2. How many states, and how many bits or trits, has a machine that counts button presses up to 5?
3. In the traffic light, what does the machine do when the button is held down for ever?
4. Give a Mealy output for the traffic light: for example "a bell rings in the same cycle in which the button is pressed in green".
5. (Harder) Add a state "flashing yellow" that the machine enters from any state when `FAULT` is `+`. Which tables change?
6. (Harder) A machine with 9 states: how many bits and how many trits does the state need? What is the ratio?

## Answers

1. Two states: `Locked` and `Open`. Locked stays on no coin and goes to Open on coin. Open stays on no push and goes to Locked on push.
2. Six states (0 to 5). Three bits (8 values) or two trits (9 values).
3. Green goes to yellow, yellow to red, red to green and so on, a cycle of three. (It is green for one cycle, then it moves.)
4. `BELL = (state is green) AND (button pressed)`: a Mealy output, since it uses the input.
5. The next-state table gets an input and a new row for the new state; every state needs an arrow to the new one. Four states need two bits, no longer one trit (3 values).
6. 4 bits (16 values) or 2 trits (9 values). The ratio of the memory cells is 2 to 1. Per bit of information: 2 trits are 3.17 bits against 4 bits.
