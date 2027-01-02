# Lesson 8: review, and a method for performance questions

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

Seven weeks gave you a vocabulary and a set of measurements. This week puts them together in one method, which is also the method of the midterm: take a program, ask what each part of the machine is worth, and **measure by leaving one thing out**. The midterm follows the lesson.

> **Notes.** Reading: nothing new. Go through the summaries of lessons 1 to 7. Lab: [Lab 8](../labs/08-performance-detective.md). The midterm is [exams/midterm.md](../exams/midterm.md); the answer key is only in the teacher folder.

## Try it first

Three programs, `mystery-a.asm`, `mystery-b.asm` and `mystery-c.asm` (code folder), all run with CONFIG 121 and the small caches (`--small-cache`; lesson 9 says why). Without running anything: which of the five switches do you think matters most for each? Write your guesses on paper, then see slide 4.

> **Notes.** A guess first is what makes the surprise teach. Collect the guesses by a show of hands.

## What we have measured

| Lesson | Result on the machine |
|---|---|
| 1 | `sum10`: 23 instructions, 46 cycles. time = instructions × CPI × cycle time |
| 2, 3 | three forms of instruction (1, 2, 3 trytes); `BR3` branches three ways; `-O0` runs 145 instructions, optimised 57 |
| 4 | one at a time 6.8 cycles per instruction, pipeline 4.3, all on 2.1 |
| 5 | the biggest steps: pipeline (−40 %) and instruction cache (−61 %) |
| 6 | forwarding makes ALU dependence free; load-use costs 1 per round (999 in 1,000) |
| 7 | predictor: loop jump 1 slot instead of 2; alternating jump gets nothing |

And one that surprised us: with the instruction cache off, the other switches mostly did not matter at all, because the bus was the slowest stage.

## The leave-one-out method

1. Run the program with all switches on. Cycles = T.
2. For each switch, turn **only that one** off and run. Cycles = T_i.
3. The worth of the switch is T_i − T. Rank them.
4. Look at the top of the list and ask **why** (hazard? jump? memory?).
5. Change the program, not the machine, and see whether the worth drops.

```text
CONFIG for "all on": 121
one off:  FWD 118,  BP 112,  ICACHE 94,  DCACHE 40
```

> **Careful.** The worths need not add up. In `config-loop` FWD (999) and BP (998) together cost 1,997, which happens to add; but with the instruction cache off the other switches were worth almost nothing (lesson 5). Test pairs when it matters.

> **Notes.** Switches PIPE (1) is left out of the method; without it the machine is a different design, not a missing optimisation.

## The mysteries, measured

Cycles with all on (121) and with one switch off:

| Program | 121 | no FWD | no BP | no ICACHE | no DCACHE |
|---|---|---|---|---|---|
| mystery A (load-use loop) | 6,032 | 7,031 | 7,030 | 15,026 | 8,030 |
| mystery B (toggling jump) | 8,533 | 14,527 | 9,531 | 24,020 | 8,533 |
| mystery C (two loads 729 apart) | 7,031 | 7,031 | 9,026 | 15,026 | 7,031 |

- The instruction cache is the top worth of all three, as in lesson 5.
- **Leaving it aside**, the order differs: A: DCACHE (+1,998), then FWD and BP (+999 each). B: **FWD** (+5,994), far ahead of BP (+998). C: **BP** (+1,995), while DCACHE and FWD give nothing.
- B has a branch in it. You might have guessed BP. The program's toggling code is a chain of dependent instructions, and the forwarding matters six times more.

> **Notes.** Reasons: A has a load per round (the data cache saves 2 per load); B has `MOV B, STEP / SUB B, D / MOV D, B / CMP D, 0` in a chain; C has loads 729 trytes apart that fight over the same cache places (lesson 9), so the data cache gives nothing, and the two jumps want the predictor.

## Questions to ask of any program

| Symptom | Ask |
|---|---|
| CPI far above 1 with everything on | which stalls? count: load-use, jumps, cache misses |
| a loop of N rounds costs more than N (b + 1) | something stalls per round: hazard, a multiply, a miss |
| a switch gives no gain | is something else the slowest stage? |
| two runs differ by a small constant | a start-up cost (empty caches, filling the pipeline) |

**Never explain a number you have not measured.** In this course, "because" belongs after a leave-one-out run.

> **Notes.** The fourth row: the gate engine adds 2 cycles to every run (46 against 48 for `sum10`). If a student finds this, it is the same effect.

## For the midterm

- Weeks 1 to 7. The questions are in the style of the quizzes: short, with numbers from tables like the ones in the lessons.
- You may bring the tables of lessons 1 to 7 and a calculator. No machine.
- Part of the paper is a design question: given measurements, which change gives the largest gain, and why.

> **Notes.** Adapt this to your own rules: the sheet allowed, the time, the use of a calculator.

## Summary

- The iron law ties the three factors; change one, say which.
- Switch worths come from leaving one out; they do not add.
- The instruction cache dominates on this board because the bus costs 3 cycles per fetch.
- After it, the order depends on the program: hazards, jumps or the data cache.
- Do not explain a number you have not measured.

> **Notes.** Hand out Lab 8 and revision questions (exercises below).

## Exercises

1. A program has T = 10,000 cycles with all on, and 13,000 without the data cache, 11,500 without forwarding, 10,300 without the predictor. Rank the switches and say which to improve first if you could improve one by 10 %.
2. A design change makes the instruction cache twice as large. For which of the three mysteries could it matter, and why not for the others?
3. A program runs in 8,000 cycles. 30 % of the time is memory wait; a faster memory halves it. Speed-up?
4. Why must you leave one out at a time and not turn them on one at a time?
5. (Harder) Mystery B: remove the dependence chain by using two registers for the toggle. What do you expect for no FWD?
6. (Harder) `BR3` was slower than two conditional jumps in our one test (lab 7). Under which conditions would you expect it to win?

## Answers

1. Worths: data cache 3,000, forwarding 1,500, predictor 300. The data cache is the largest, so improve it first; 10 % of 3,000 = 300 cycles.
2. For none of them: the loops are a few instructions long and fit in the 729 trytes of the cache already. A larger cache would matter for a program whose loop body is longer than 729 trytes.
3. Time left = 0.7 + 0.15 = 0.85, speed-up 1 / 0.85 = 1.18.
4. Turning on one at a time does not show interactions: with the pipeline on and the instruction cache off, forwarding showed no gain (lesson 5), but with the cache on it saved 999 cycles.
5. The cost without forwarding would drop: the dependent steps are fewer. We have not run this; do it in lab 8, part C.
6. The reason for the result: `BR3` is never guessed and loses 2 slots each time it jumps, while a jump that the predictor guesses right loses 1 (lesson 7, answer 6). Our test had long runs of one outcome, the best case for the predictor. `BR3` should win when the outcomes change in a way that one-trit counters cannot follow (a wrong guess costs 2 slots for each of the two jumps), when the equal case, which falls through for nothing, is the common one, or when code size matters. Measure it.
