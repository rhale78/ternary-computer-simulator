# Lesson 8: review, and a way to design

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes (the midterm exam follows or is held in the next session)

Seven lessons are behind you. This lesson ties them together with one routine that works for a decoder and for the project alike: specification, table, formula, gates, test. Then it says what the midterm looks like.

> **Notes.** Use the first half for the routine and two worked examples, the second half for questions from the students. The midterm covers lessons 1 to 7 and is in [exams/midterm.md](../exams/midterm.md). Lab 8 is the practice for it.

## The map so far

| Lesson | What you can do now |
|---|---|
| 1 | say what a level is, what a noise margin is, count the transistors of NTI, PTI, STI and INV |
| 2 | write numbers in binary and balanced ternary, negate them, compare their sizes |
| 3 | prove a law of Boolean algebra by a table, build any function from NAND |
| 4 | use STI, MIN, MAX, and say which laws still hold; know why NTI and PTI matter |
| 5 | simplify with a Karnaugh map, use don't-cares, split by MUX3 |
| 6 | say which transistors conduct in NAND2 and MIN; read the cost of a gate |
| 7 | build decoder, selector, comparator and half adder in both worlds |

> **Notes.** Ask each student to name the one slide they would explain to a friend. It shows what has stuck.

## The routine

```mermaid
flowchart LR
    S[Say what it must do] --> T[Write the table]
    T --> F[Find a formula]
    F --> G[Choose the gates]
    G --> L[Build it in the Lab]
    L --> C{All rows right?}
    C -- no --> F
    C -- yes --> N[Count gates, transistors, depth]
```

*Figure 1: The design routine of the course. The test at the end is every row of the table.*

1. **Say it** in one sentence with the inputs and their ranges.
2. **Table**: every row (2ⁿ or 3ⁿ). If it is too long, split the problem.
3. **Formula**: by hand, by map, or by the tool.
4. **Gates**: from the library; watch the cost.
5. **Test**: all rows. A lamp for each output and a table you filled in.
6. **Count**: gates, transistors and depth.

> **Notes.** The same routine is the backbone of the project (see [project/project.md](../project/project.md)). Insist that the counting is part of the job, not an extra.

## Worked example: is a two-trit number zero?

**Say it.** `A1 A0` are two trits. `ZERO` is `+` when both are `0`, and `-` otherwise.

**Table.** 9 rows; only `0 0` gives `+`.

**Formula.** `ZERO = MIN(ISZ(A1), ISZ(A0))`.

**Cost.** 2 × ISZ (6) + MIN (16) = **28 transistors**, depth 2.

**Binary, two bits:** `ZERO = NOR2(A1, A0)`: **4 transistors**, depth 1.

> **Notes.** A student will notice that the binary zero test is 7 times smaller. Good. That is the honest result: a single-gate test of "all digits are zero" costs more in ternary because a trit has an extra value to test. In a wider word the zero test is a tree of such gates in both worlds.

## Worked example: is it negative?

**Say it.** `A1 A0` are two trits (a number from −4 to 4). `SIGN` is the sign: `-`, `0`, `+`.

**Formula.** The sign of a balanced ternary number is its top non-zero trit: `SIGN = LEAD(A1, A0)`.

**Cost.** One LEAD: **18 transistors**, depth 1.

**Binary, two bits (two's complement):** the sign is the top bit `A1`: **no gate at all**. (But it has only two answers: it cannot tell zero from positive.)

> **Notes.** Be fair: in binary "is it zero" is a separate test, and "is it negative" is free. In ternary one gate gives all three answers: negative, zero, positive. That is where the 18 transistors go. Lesson 9 uses the same gate in the comparator.

## A fault hunt

A circuit does not do what the table says. How do you find the wrong wire?

1. Find the **first row** that is wrong.
2. Follow the wires **backwards** from the output of that row: which gate does not give what the table of the gate says?
3. Compare the wires of that gate with the table of the **design**, not with your memory.

The Lab's exercise **Find the fault** has a full adder with one wrong wire. The check tells you the first row that fails. Use it.

> **Notes.** Do the exercise on the projector. Do not click at random: say the row, say the expected output, follow the wires. Good habits earn marks in the midterm and save hours in the project.

## The midterm

- 90 minutes (or 60 minutes plus a short oral), closed book, a table of gates handed out.
- 50 points. The questions are like the exercises of lessons 1 to 7, and the labs.
- You may use a calculator. You may not use the machine.
- The last question is a written comparison: **where is ternary worse, where is it better, with numbers from the course**. Name at least two points each way.

> **Notes.** A copy of the table of gates is in [the gate library](../../../hardware/gates.md). Give them the page; they need not memorise transistor counts. Do not give the exam questions away in the review; the list above is the contract.

## Common mistakes

- Reading `-` as zero in a ternary table: it is **minus**, the middle is `0`.
- Using a binary gate on a wire that can be `0`.
- Believing that De Morgan or the complement law transfer unchanged.
- Counting the transistors of one gate and forgetting the decoders.
- Comparing circuits that do not do the same job.

> **Notes.** Put the second and third on the board at the start of the exam too.

## Summary

- One routine: say it, table, formula, gates, test, count.
- Zero detection and sign detection show where ternary pays and where it gains.
- Debug from the first wrong row, backwards.
- The midterm covers lessons 1 to 7 and ends with a comparison written by you.

> **Notes.** Hand out Lab 8.

## Exercises

1. Design a circuit `FOUR` that is `+` when a binary two-bit number is 3 (`11`) and `-` otherwise. How many transistors?
2. In ternary: `HASPLUS` is `+` when at least one of two trits is `+`, and `-` otherwise. Which gates build it? And which build "at least one is `-`" with the same kind of answer?
3. Design `OVER`: `+` when a two-trit number is greater than 0, and `-` otherwise. (Hint: a trit has three signs. Use the sign gate and a detector.)
4. How many rows has the table of a four-trit function? How many functions of two trits to one trit are there?
5. (Harder) The zero test for two trits uses 28 transistors. For four trits it needs two such pairs and a gate to join them. Find the total.
6. (Harder) A sixteen-bit zero test in binary uses NORs and ANDs. Count roughly how many gates it takes, and say if the ternary one is a tree, too.

## Answers

1. `FOUR = AND2(A1, A0)` with two-way inputs: 6 transistors.
2. `HASPLUS = ISP(MAX(A, B))`. MAX gives `+` exactly when at least one input is `+`, but it can also give `0` or `-`; ISP turns that into a clean `+` or `-` (4 more transistors). "At least one is `-`" is `NTI(MIN(A, B))`: the lower of the two is `-` exactly when one of them is.
3. `OVER = ISP(LEAD(A1, A0))`: the sign is `+` exactly if the number is positive. Cost: 18 + 4 = 22 transistors.
4. 3⁴ = 81 rows. 3⁹ = 19,683 functions.
5. Four trits: two ZERO circuits (2 × 28 = 56) and a MIN to join them (16): 72 transistors.
6. 16 bits: 8 NOR2 (4 transistors each), then 4 AND2, 2 AND2, 1 AND2: 15 gates and about 8 × 4 + 7 × 6 = 74 transistors. The ternary one is a tree, too: ISZ for each trit, then MIN gates. Both have depth log n.
