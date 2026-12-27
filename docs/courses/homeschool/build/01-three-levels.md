# Unit 1: Three levels on a wire

**Level:** School (11 to 14).
**Time:** about 50 minutes, then 20 minutes for the worksheet.
**You need:** a ruler, a pencil, and the Discover stage (or the first five chapters of [Part 1 of the book](../../../book/1-counting/README.md)). The page of the machine, for the lesson at the end.
**You will have:** a teenager who can say how a wire carries a trit, why three levels are harder to keep apart than two, and where the extra work goes.

![A wire with three marked levels, minus, zero and plus, at minus 5, 0 and plus 5 volts. Two thin lines mark the thresholds at minus 2.5 and plus 2.5 volts.](levels.svg)

*Figure 1: Three levels in a window of 10 volts. A reader decides by the threshold lines.*

## The aim

In a computer a number is a pattern of **voltages** on wires. This unit shows what a trit is as a voltage, and does the first honest comparison with binary: **three levels cost something**.

## What to say and do

1. Ask: "How does a wire say a number to the next part?" Let your teenager guess. The answer: by its **voltage**. A high voltage means one thing, a low one another.
2. A binary wire has two levels. Draw a ruler from −5 to +5 (volts). Mark the levels −5 and +5. The reader looks at the voltage and says "below 0: minus; above 0: plus". The line at 0 is the **threshold**.
3. A ternary wire has three levels in the same window: −5, 0, +5. Now two thresholds are needed, at −2.5 and +2.5. Draw them.
4. **Noise.** Real wires wobble: heat, neighbours, a tired power supply. Say: "Add a random push to every voltage." Ask: how big can the push be before the reader makes a mistake?
   - Binary: the signal at +5 is 5 volts from the threshold. A push of up to 5 volts is safe.
   - Ternary: the signal at 0 is 2.5 volts from either threshold. A push of 2.5 volts is the most that is safe.
5. Say it plainly: **the margin is half as big**. This is the first place where ternary is worse than binary. The book computes how much worse in [chapter 11 of Part 6](../../../book/6-deep/11-noise-margins.md); the number is only true for even levels in one window.
6. Do the lesson **Three voltages and a switch** in the page: section **Lessons**, track *First steps*. It is a nine-minute lesson with four steps ("A trit is a voltage", "Two kinds of transistor", "The inverter from inside" and "No current at rest").

> **For the curious.** Why would anyone choose three levels? Each wire carries more: a trit holds log₂3 ≈ 1.58 bits. A number with 1,000,000 values needs 20 binary wires or 13 ternary ones. But a ternary part is bigger (the machine of this course needs 8 transistors for the ternary inverter where a binary inverter needs 2). The unit on [numbers](../understand/01-why-three.md) in Stage 3 does the sums.

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| "Three levels are always better because more is more" | A natural thought | Ask: "Better at what? For the same noise, we keep fewer margins." Do the ruler again |
| Confusing a level with a number | A level is a voltage; a trit is what the reader decides | Say "the reader decides" often |
| Thinking that the machine really uses these voltages | It is a **simulation** | Say: "The simulator draws the levels, and some of its numbers are simplified." The lesson's last step says so |

## How to see that it was understood

Ask: "If noise gets worse, which machine breaks first, the binary one or the ternary one, and why?" The ternary one, because its margin is half.

**Next:** [worksheet 1](01-three-levels-worksheet.md), then [unit 2, gates](02-gates-on-paper.md).
