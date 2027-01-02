# Extra lab: 81 pages in memory cells

**Kind:** Worksheet
**Level:** College.
**Time:** 75 minutes
**You need:** lesson 12 and lab 12, the .NET SDK. `tern` stands for `dotnet run --project src/TernarySim.Cli --`.
**You will have:** a table of traps with two page guards, the price of an entry in transistors, and a decision with numbers.

This lab belongs to no week. It fits well after week 12.

The page guard of the T18 knows 27 pages. The processor can also be built with a [large one](../../../hardware/processor.md#usual-and-large-page-guard) that knows 81: 27 sets of three, and the lowest **three** trits of the page number pick the set. It is switched off unless you ask for it: `--large-guard` at the command line, or **Large page guard** in the panel **Hardware** of the web page. Everything else in this course counts with the usual one.

## Part A. Guess, then count (25 minutes)

Use `code/guard-pages.asm` from lab 12. The four loads go to addresses 729 × page. Fill in your guess first.

| Pages | traps, 27 entries: guess / counted | traps, 81 entries: guess / counted |
|---|---|---|
| 41, 50, 59, 68 | | |
| 41, 68, 95, 122 | | |
| 41, 50, 59, 77 | | |
| 41, 42, 43, 44 | | |

1. By how much must two page numbers differ to be in the same set, with 27 entries and with 81? ______ ______
2. Which row gains nothing, although there is room for 81 pages? Why? ______
3. Pages 41, 50, 59 and 68 need five traps with the large guard, and not four. Two of the pages share a set. Follow NEXT, the trit that says into which group the next entry goes, for five entries: ______
4. Did the program have to be changed for the other guard? Did the handler? Which rule of the instruction `MTS CAUSE` makes that possible? ______

## Part B. What is an entry made of? (25 minutes)

Open `u1/core/guard` in the explorer. Switch **Large page guard** on, wait until the processor is built, and open it again. The numbers are in the [table of the processor chapter](../../../hardware/processor.md#usual-and-large-page-guard).

5. An entry has a right, a tag and a frame. How many trits are that with 27 entries, and how many with 81? ______ ______ Why is it one trit less? ______
6. Transistors for each entry, all parts of the guard counted: usual ______ large ______
7. A memory cell has 22 transistors. How many are the cells of one entry? ______ What are the others for? ______
8. In the usual guard all entries could be read at the same time. In the large one only one row of each group can. Why is that enough here? ______
9. Why would it *not* be enough for the nine registers? (How many registers does `ADD A, B, C` need in one cycle?) ______
10. CLEAR must empty all 81 entries in one cycle, and only one row can be written at a time. How is it done? ______

## Part C. What does it bring? (15 minutes)

Start TernDOS twice, with and without `--large-guard`, and type:

```text
COPY \SAMPLES\LIFE.C C:\LIFE.C
CC LIFE.C
PERF CC LIFE.C
```

11. Cycles: 27 entries ______ 81 entries ______ Saved: ______ %
12. Why is the first `CC` not measured? ______
13. `PACK` saves 11.8 % and `GREP` nothing. What does a program have to do with its memory to gain from the large guard? ______

## Part D. Decide (10 minutes)

14. The large guard has three times the entries, fewer transistors and the same clock period. Name two things that the counts leave out: ______
15. Would you make it the standard? One argument for, one against: ______

## Hand in

Parts A to D.
