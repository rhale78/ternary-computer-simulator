# Unit 7: The pipeline, and what speeds a processor up

**Level:** School (14 to 18); the model box is College.
**Time:** about 60 minutes, then 25 minutes for the worksheet.
**You need:** unit 6, `SPEED`.
**You will have:** a student who explains the five stages, forwarding, prediction and caches, and reads a table of measured cycles.

![Five instructions, each in a row, each starting one stage later than the one before. The stages are Fetch, Decode, Execute, Memory, Write back.](pipeline.svg)

*Figure 1: Without a pipeline an instruction takes five steps. With one, a new instruction starts every step, and at most five are in flight.*

## The aim

A processor is judged by how many instructions it finishes, not by how fast one runs. This unit explains the trick and measures it on the machine.

## What to say and do

1. Laundry: wash, dry, fold. One load at a time takes three hours for three loads; one machine for each step, started one after another, takes five. The T18 has five stages: Fetch, Decode, Execute, Memory, Write back.
2. **Ask:** "What can go wrong?" An instruction needs the answer of the one before it (a **hazard**). Two cures: wait, or **forward** the answer straight from one stage to the next. Another: after a branch, you do not know which instruction comes next: **predict**. A wrong guess costs the work done. Memory is slow: a **cache** keeps what was used last.
**3.** Run `SPEED`. The machine runs five small programs, six times, each time switching one more help on:

```text
C:\>SPEED
Clock cycles for one round. Each column switches one more feature on.

                      nothing  I-cache  D-cache pipeline  forward  predict
an empty loop            21.4     15.4     15.3      7.2      5.1      4.1
a chain of sums          49.5     35.4     35.4     17.2      9.1      8.1
adding up memory         37.5     27.5     25.4     11.2      8.2      7.2
an if, always true       42.5     30.4     30.4     10.2      8.1      7.1
an if, by chance         40.5     29.6     27.5     10.8      9.7      8.8

Look at Performance in the web page to see where the cycles go.
C:\>
```

The row *by chance* uses random numbers, so its figures change a little from run to run.

Read it:
- *an empty loop* takes 21.4 cycles with nothing, and 4.1 with everything: five times faster.
- *a chain of sums* (each uses the one before) gains most from **forwarding**: 17.2 → 9.1.
- *an if, always true* gains from **prediction**; *an if, by chance* gains less, because a guess is right only half the time (9.7 → 8.8).
4. Open **Performance** in the page (the table says so) and look at where the cycles go.
5. Ask: "Which help is worth the most?" It depends on the program, which is the answer a computer architect gives too.

> **For the curious (College).** [A performance model of the pipeline](../../../book/6-deep/07-pipeline-performance-model.md) writes this as a formula: cycles = instructions × (1 + stalls per instruction). The table above is such a model measured.

> **Compare with binary.** Pipelines, forwarding, prediction and caches work the same in a binary processor. Nothing here is ternary. That is the point: most of what makes a computer fast does not depend on the number system.

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| "A pipeline makes one instruction faster" | It makes many finish sooner | Time three loads of laundry |
| Cycle counts with decimals | They are averages over a round | Say "about" |
| Reading the table by column | The rows are programs | Compare along a row |

## How to see that it was understood

Ask: "Why does the *chain of sums* gain more from forwarding than the *empty loop*?" Every sum needs the one before it.

**Next:** [worksheet 7](07-the-pipeline-worksheet.md), then [unit 8, review](08-review-2.md).
