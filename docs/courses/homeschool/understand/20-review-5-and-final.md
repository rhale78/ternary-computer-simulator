# Unit 20: Final review, and the honest answer

**Level:** School (14 to 18).
**Time:** about 90 minutes: 30 for the review talk, 40 for the final test, 20 for the discussion.
**You need:** all worksheets, the finished project.
**You will have:** the end of the course: a test, a diploma, and a student who can answer "is ternary better?" with reasons.

```mermaid
flowchart LR
    A[Numbers and logic] --> E{Final review}
    B[Gates to processor] --> E
    C[Programs] --> E
    D[System] --> E
    E --> F[Is ternary better?]
```

*Figure 1: Everything in the course points at one question.*

## Talk (30 minutes)

Ask your student, one after the other, to explain in a minute, without notes:

| Topic | Ask |
|---|---|
| Numbers | Why has every number one writing in balanced ternary? |
| Logic | What does `maybe OR NOT maybe` give, and why does it matter? |
| Hardware | How does an adder add, and where does the time go? |
| Programs | What did `<=>` become in assembly? |
| System | Why can a counting program lose counts? |
| Protection | What does the guard check, and what not? |

## The test

[Final test](20-final-test.md): 40 points, 40 minutes. 32 or more: finished. 22 to 31: repeat two units, then tell the answers aloud. Fewer: go back to the first review test that went badly.

## The honest answer (20 minutes)

Do not tell your student the answer. Let them write, in five sentences, what they would say to a friend. Then compare with this table of what the course found.

| Question | What we found |
|---|---|
| Does ternary use fewer digits? | Yes: 13 against 20 for a million |
| Is it cheaper in hardware? | In a simple model by 2.5 per cent; in this design the parts are bigger (an inverter has 8 transistors against 2) |
| Is it more reliable? | The margin between levels is half as big: it is worse |
| Is arithmetic nicer? | Yes: symmetric range, one zero, rounding to nearest |
| Is a three-way decision cheaper? | Yes: one instruction, `BR3` or `SGN`; but it is a small part of most programs |
| Does it make a system or a pipeline better? | No: they work the same in any base |
| Are there real ternary computers? | Few. The Setun (Moscow, 1958) is the best known: about 50 were built |
| So, is ternary better? | Not proven. It is *different*, and a good way to understand what in a computer depends on the base and what does not |

The last row is not a result of the course; it is a judgement. If your student has another, with reasons, that is a good result.

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| A student who answers "yes" | The first unit sounds good | Ask for the cost of the parts and the noise margin |
| A student who answers "no" for the wrong reason | "Nobody uses it" | Ask for a number |

## How to see that it was understood

A student who can say what would change the answer: a cheaper three-level switch, a task made of three-way decisions.

**Next:** [the diploma](diploma.md), and the book, [Part 6: the deep end](../../../book/6-deep/README.md).
