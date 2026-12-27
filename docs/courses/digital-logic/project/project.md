# Project: one circuit, in both worlds

**Kind:** Worksheet
**Level:** College.
**Time:** 12 to 20 hours over weeks 8 to 14, alone or in a pair
**You need:** everything from the labs: the Lab in the browser, the .NET SDK and the course's code folder.
**You will have:** a circuit built twice (ternary and binary), measured with the same tools, exported as Verilog, and a short honest report.

Name(s): ______

## The task

Choose **one** circuit from the list. Build it in the ternary way and in the binary way, **for the same job**. Count what it costs, time it, test it on every input you can, export it, and write what you found. Say where ternary lost.

The grade is not for a ternary win. A project in which ternary loses on every number and says so, with the reason, can have full marks. A project that claims a win without a fair comparison cannot.

## Choose a circuit

| # | Circuit | Same job, as a rule |
|---|---|---|
| 1 | A 4-trit counter with enable and reset against a binary counter with 6 bits | counts 81 against 64 values |
| 2 | A 2-digit comparator (less, equal, greater) of two numbers of two trits against two numbers of three bits | ranges 9 against 8 values |
| 3 | A median of three trits against a median of three 2-bit numbers | the middle value |
| 4 | A decimal digit display: from a number 0 to 9 to the lit segments of a 7-segment display, with don't-cares | 10 values |
| 5 | A vending machine: a state machine that takes coins of 1 and 2 units, gives an item at 3, and returns change | states and coins in both |
| 6 | A 4-trit adder with overflow flag against a 6-bit adder with overflow flag | ranges 81 against 64 values |
| 7 | Your own idea. Write it down and get it agreed by the teacher in week 9 | |

> **Careful.** "The same job" is the heart of the project. If the ranges differ, say so and compute per value held, per bit of information, or both. Never compare a total of two circuits that do different things.

## What to hand in

1. **The circuits.** Your C# files (the program must build and run with `dotnet run --project <your folder>`) and, if you used the Lab, the exported circuit files (**Circuit**, **Export as a file**).
2. **The tests.** A program or a table that tries every input (or, if there are too many, a stated sample), for both circuits. Say how many rows were tried and how many were wrong.
3. **The comparison table.** For both circuits: gates, flip-flops, depth, transistors and the minimum clock period from `TimingAnalysis`. Paste the output of your program.
4. **The Verilog.** The export of both circuits, or of the ternary one if the binary one cannot be exported by the tool. Say what you did and did not try to compile.
5. **The report**, 2 to 4 pages. It has these sections:
   - **What I built** and why this circuit.
   - **How I made it fair.** The same job, the same range, the same tests. What you gave to each side.
   - **The numbers.** The table and a few sentences.
   - **Where ternary lost.** At least two points, with numbers.
   - **Where ternary did not lose.** At least one point, with a number or a reason.
   - **What I would do next.** One paragraph.
6. **A demo** of five minutes in week 14: run the program, show one test failing on purpose and what it prints, and show the Lab circuit if you built one.

## The rules

- **Use the library's gates.** There is no binary flip-flop in the library. If your circuit has memory, say so in the report and say how your comparison deals with that (lesson 10, 12).
- **Say where a number comes from.** A number you measured is marked "measured by"; a number you read in the book is marked with the page.
- **Do not invent.** Do not quote a figure from a chip or a paper you have not read. If you did read it, give the source.
- **No outside code that you do not understand.** You may use the course's code folder; say which parts.
- **Tests first** is welcome: the test program that fails first and then passes counts in the grade of "the tests".

## Hints

- Start with the table and the routine of lesson 8: say it, table, formula, gates, test, count.
- `Logic.Synthesize` turns a truth table with don't-cares into gates. Lesson 5 and the program `synth` show how.
- Use `TransistorTotals.Under`, `Design.GateCount` and `Design.Depth` for the counts and `TimingAnalysis.Run` for the period; the program `timing` shows how to put registers around a circuit that has none.
- Keep a **log** of what went wrong. The report's "where ternary lost" often comes from there.

## Timetable

| Week | What is due |
|---|---|
| 8 | the circuit chosen (a sentence) |
| 9 | the teacher agrees on a choice of your own |
| 11 | the ternary circuit runs and is tested |
| 12 | the binary circuit runs and is tested |
| 13 | the comparison table and the timing |
| 14 | the report, the export and the demo |

The rubric is in [rubric.md](rubric.md).
