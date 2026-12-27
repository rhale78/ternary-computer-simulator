# Project: add something to Mini

**Kind:** Worksheet
**Level:** College.
**Time:** about 12 hours, over weeks 7 to 10

You add one new thing to Mini, in a copy of `mini.c`, and show that it works. You hand in the changed `mini.c`, test programs with their expected output, and a short report.

## Choose one theme

| Theme | What you build |
|---|---|
| **A for loop** | `for (i = 0; i < 10; i = i + 1) { ... }`. Grammar, tree, check and code. The loop must give the same answers as the equivalent `while` |
| **Three-way** | A statement `branch (expr) { neg: ... zero: ... pos: ... }` that makes one compare and a `BR3`, as Tern C does. Measure it against the same decision with `if` |
| **All the mistakes** | The compiler goes on after a mistake of the check and reports every one it finds, with their lines, then stops without making code. Test with a program that has four mistakes |
| **Variables in registers** | For a `while` loop, keep up to two scalar variables in registers of your choice for the whole loop (load them before, store them after). Show the cycles of `bench.mini` before and after |

You may propose your own theme of the same size; ask first and write the agreement in the report.

## What to do

1. Copy `mini.c` and `rt.c`. Run the tests of week 10 (the programs of the course) on your copy **before** you change anything: they must all work.
2. Change one step at a time: the scanner and parser first, then the check, then the code.
3. For each step, keep a test program and the output it should give.
4. Run the old tests again at the end, with `-S`, `-R`, `-R -O`, and `-B` where it applies. The outputs must be the same as before.
5. Measure one thing: lines of code, cycles, or size.
6. Write the report.

## The report (two to four pages)

1. **What it does.** The grammar rule or the rule of the check, in the notation of week 3.
2. **The changes.** Which functions, with the lines that you added.
3. **The tests.** Each program, its expected output, its real output (pasted from the machine).
4. **What it costs.** One number you measured, with the method.
5. **What it does not do.** At least one limit or fault, honestly.
6. **Comparison with a binary machine.** What of your work is the same on a binary processor and what is particular to TERN-1? Say if the particular part helps or hurts.

## Rules

- Own work; you may talk about ideas. Name your sources.
- Nothing that needs the internet.
- Hand in the report, the changed files, and the test programs.

## Grading

See the [rubric](rubric.md).
