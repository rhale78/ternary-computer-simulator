# Project: measure it, explain it, improve it

**Kind:** Worksheet
**Level:** College.
**Time:** 12 to 20 hours over weeks 8 to 14, alone or in a pair
**You need:** everything from the labs: the .NET SDK, `tern`, and the course's code folder.
**You will have:** one question about the TERN-1 answered with measured numbers, a prediction that you made before measuring, and an honest report.

Name(s): ______

## The task

Choose **one** study from the list. For it: write down a **prediction** first, then measure, then explain the difference. Every number in the report comes from a run that someone else can repeat.

The grade is not for a big speed-up. A project that measures carefully, finds that nothing helps, and says why, can have full marks. A project that explains a number it did not measure cannot.

## Choose a study

| # | Study | You vary | You measure |
|---|---|---|---|
| 1 | **The cost of a trap.** Entry and exit of `INT n`, a divide-by-zero handler and a timer interrupt, with handlers of different length | handler length, RELOAD | cycles per event, the share of the time |
| 2 | **Conflicts in the cache.** Two and three arrays, different start addresses and sizes | addresses, array sizes, passes | cycles, a map of the places that conflict, a layout rule |
| 3 | **The predictor.** Jump patterns of your own: runs, alternating, two jumps 27 trytes apart (the same counter) | pattern, address | cycles with the predictor on and off |
| 4 | **Polling or interrupt.** The same job (wait for the block mover, or for the timer) done by polling and by an interrupt with `HLT` | how long the wait lasts | cycles of the program, share used for waiting |
| 5 | **Replacement in the page guard.** Change the kernel of `os/bare/PAGES.ASM` so that it throws out a different page (see the exercises at the end of "The sample PAGES.ASM" in the virtual memory page) | the rule | pages brought in, traps, cycles |
| 6 | **A program, tuned.** Take a loop of at least ten instructions (for example a sum of products of two arrays) and reduce the cycles step by step: reorder, unroll, change the layout | one change at a time | the cycles after each step, with the leave-one-out of the switches before and after |
| 7 | **Your own question.** Write it in two sentences and get it agreed by the teacher in week 9 | | |

> **Careful.** Do not claim a result for "ternary" in general. Say what you measured on this machine, with these settings (CFG, wait states, engine).

## What to hand in

1. **The prediction.** A page, written before the first run: what you expect, and why. Dated.
2. **The programs.** Your assembly or C files. Every program must run with `tern run --bare` (or say how).
3. **The data.** A table of every run: the file, the settings, the instructions, the cycles. Paste the lines that `tern` printed.
4. **The leave-one-out.** For at least one program of your study, the cycles with all switches on and with each of FWD, BP, ICACHE and DCACHE off (CONFIG 121, 118, 112, 94, 40).
5. **The report**, 2 to 4 pages. Sections:
   - **The question** and why it is interesting.
   - **The prediction** and what was right and wrong in it.
   - **The method.** What you varied, what you held still, how many runs.
   - **The numbers.** The table and a few sentences.
   - **The explanation.** Why the numbers are what they are, backed by a run, or "I do not know" with what you tried.
   - **What surprised me.** At least one point.
   - **What I would do next.**
6. **A demo** of five minutes in week 14: run your best program, change one thing, and show the number move.

## The rules

- **The same program, one change.** If two runs differ in two things, you cannot say which one mattered.
- **Say where a number comes from:** "measured by `tern run --bare file.asm`, fast engine" or "read in the book, page ...".
- **Do not invent.** Do not quote a figure for a real processor that you have not read in a manual; if you did, give the source.
- **Use one engine for a comparison.** The fast and the gate engines differ by 2 cycles at the end of every run.
- **"I could not explain it" is allowed.** It is better than a wrong explanation. Say what you tried.
- **Tests first** is welcome: a program with a known answer (a register value) that you check before you trust its cycles.

## Hints

- Start with the lab that is closest to your study; its program is your first measurement.
- `--trace` shows each instruction and what changed; use it on a tiny version of your program.
- `MFS CYC` times a part of a program; `counter-timer.asm` shows the counter chip.
- Keep a **log** of what went wrong. The "what surprised me" often comes from there.
