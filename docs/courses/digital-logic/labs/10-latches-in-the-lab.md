# Lab 10: a latch you build yourself

**Kind:** Worksheet
**Level:** College.
**Time:** 60 minutes
**You need:** the simulator running, and lesson 10.
**You will have:** an SR latch of two NOR2 gates that you have set, reset, and broken on purpose.

## Part A. The ready-made memory (10 minutes)

1. Open **Circuit**, **Open**, **A trit memory**. Set `WRITE` to `+` and `DATA` to `+`, then `WRITE` to `-`, then `DATA` to `-`. What does the lamp show? ______
2. Repeat with `DATA` = `0`. Does the memory hold `0` too? ______
3. `WRITE` is a two-way switch and has no middle. To try the middle, delete it, put a three-way switch in its place and wire it to the same pin of the selector. Store a `+`, then set the new switch to `0` and back to `-`. What does the lamp show now? ______ Why is `0` not allowed here? ______

## Part B. Build an SR latch (25 minutes)

4. Start a new circuit (**Circuit**, **New**). Place two **two-way switches** `S` and `R`, two **NOR2** gates, and two lamps `Q` and `NQ` (select a part and press F2 to name it). Wire as in figure 1 of the lesson: `Q = NOR(R, NQ)` and `NQ = NOR(S, Q)`. The wires go from the output of a gate to the input of the other: the Lab accepts loops of gates.
5. Set `S` and `R` both to `-`. What do the lamps show? ______ (Write what you see, even if it is `0`.)
6. Go through this list and write what the lamps show after each step:

| Step | S | R | Q | NQ |
|---|---|---|---|---|
| 1 | `+` | `-` | | |
| 2 | `-` | `-` | | |
| 3 | `-` | `+` | | |
| 4 | `-` | `-` | | |
| 5 | `+` | `+` | | |
| 6 | `-` | `-` | | |

From step 5 to step 6 you can click only one switch at a time, so one input is always released first.

7. Do steps 5 and 6 once releasing `S` first and once releasing `R` first. What does `Q` show each time? ______ and ______
8. Now release both at the same moment: in the tab **Truth table**, click the row where `S` and `R` are both `-`. What does `Q` show? ______ Why can a real circuit not promise this answer? ______
9. Which row is the forbidden row? ______ In which row does the latch remember? ______

## Part C. Look at it (10 minutes)

10. Select one NOR2 and open **Voltages over time**. It shows this one gate, not the loop. Let `A` go from `-` to `+` while `B` stays `-`. What delay is shown? ______ A signal goes round the loop through two gates: about how long does the latch need to settle? ______
11. Look at **Look inside** of one NOR2. Which transistors conduct for `A = -`, `B = -`? ______ and for `A = +`, `B = -`? ______

## Part D. Count and think (15 minutes)

12. How many transistors does your latch have? ______ (NOR2: 4.) How many does a DFF have? ______ How many times as many? ______
13. Why is the DFF so much larger, when it holds the same one trit? ______
14. A friend builds a latch in the C# circuit language with two NOR gates wired in a loop. The program refuses it. What do you tell your friend to use instead? ______

## Hand in

Parts A to D and the exported circuit of part B.
