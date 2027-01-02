# Tercet: the language of the TERN-1

**A book within the book.** Tercet is the language made for this machine: it reads almost like English, its programs say *what shall happen when something changes*, and it has a truth with three values, a branch with three ways, numbers that are taken apart in trits, and money that adds without rounding. This folder teaches it from the first `say` to how the compiler works.

**Level:** Start (age 8 to 11) at the beginning, Research at the end. Each chapter names its own level at the top.
**You need:** [Part 2](../../2-using/README.md): that you can start the machine, type at the prompt and edit a file. For the last chapters, [Part 5, chapter 9](../../5-inside/09-compiler.md) (the compiler) helps.

The reference, to look things up in, is [the Tercet page of the toolchain](../../../toolchain/tercet.md); the contract, with the exact order in which reactions run, is [the specification, chapter 10](../../../spec/10-tercet.md). This book teaches; those pages define.

## The chapters

| # | Chapter | Level | What it teaches |
|---|---|---|---|
| 1 | [First steps](1-first-steps.md) | Start | `say`, `ask`, `if`, loops, `yes` `no` `maybe`, a guessing game |
| 2 | [Values, text and numbers](2-values-text-numbers.md) | School | types, trits, exact decimals, text, why `0.1 + 0.2` differs between languages |
| 3 | [Choices, loops and three-way answers](3-choices-and-loops.md) | School | Kleene's logic, `nothing`, `match`, `<=>`, patterns of trits |
| 4 | [Lists, maps, tuples and comprehensions](4-lists-maps-comprehensions.md) | School to College | data, tables, packed records |
| 5 | [Functions and errors](5-functions-and-errors.md) | School to College | defaults, closures, `try`, `defer`, `on error` |
| 6 | [Classes, roles and choices](6-classes-roles-choices.md) | College | objects, inheritance, roles, sum types, the collector |
| 7 | [Programs that watch](7-programs-that-watch.md) | College to Advanced | `live`, `on change`, `when`, `once`, `together`, `erase`, lifetime, `on data`, kinds of events (`read`, `write`, `erased`, `added` ...), `interruptible` |
| 8 | [The machine: time, files, keys, pins, network](8-the-machine.md) | College | events from outside the program |
| 9 | [Windows and graphics](9-windows-and-graphics.md) | School to College | controls that follow values, a canvas |
| 10 | [How it works inside](10-inside.md) | Advanced to Research | from Tercet to Tern C, the collector, the cost of watches, laws of three-valued logic, comparisons, open questions |
| 11 | [Cheat sheet: Tercet, Python, C#, BASIC](11-cheat-sheet.md) | all | one page to look things up in |

## Reading paths

| If you are | Read | Then |
|---|---|---|
| 8 to 11 years old | chapter 1, with a grown-up for the editor | the samples `GREET` and `HILO` ([tour](../samples.md)); chapter 2 sections 1 to 3 |
| 12 to 17 | chapters 1 to 5 | chapter 9; the samples `PLANETS`, `SHAPES`, `SUNSET` |
| You know Python | chapter 11 first, then 3, 5 and 7 | the "in Python" parts of every chapter say where each language is better |
| A student of programming languages | chapters 3, 6, 7 and 10 | the open questions of chapter 10 |
| A researcher | chapters 7 and 10 | the exercises of chapter 10 that are open questions |

## How the programs in this book were made

- Every Tercet program was translated and run **on the simulated TERN-1** with `TCT /R` (with `tern run`, the same code as the web page), and the text under it is what the machine printed. Programs that wait for a person were run with typed keys. Programs with windows were run on the text screen, and the window is copied from the screen.
- Every Python program was run with Python 3.12; the C# lines of the cheat sheet with the .NET SDK, and the BASIC lines on the TERN-1.
- Where a program needs something that one machine cannot give (a switch on a pin, a second computer on the network), the text says so and does not show output.
- The program sources of the book are checked in the repository by the test `TercetBookTests` for the examples of the reference page; the programs of this book were run by hand in the same way.
- A program may print **different** things on another day where it asks the clock; the text says where.
- Tercet is compared with Python in every chapter, because most readers know it. The comparison is meant to be fair: where Python is better, it says so.

## Not in this edition

Tercet has no threads (events instead) and no inline assembly. [Pointers](../../../toolchain/tercet.md#pointers) and [functions in C and assembly](../../../toolchain/tercet.md#functions-in-c-and-assembly) came after this book was written; the sample `RELAY` shows both. Classes can take types (`class Memory of T`, see the sample `GRAINS`), and whole numbers of any size are there (`big`), and so is the calendar (`use dates`). The lists of [the reference](../../../toolchain/tercet.md) and [the contract](../../../spec/10-tercet.md#limits-of-version-1) are complete.
