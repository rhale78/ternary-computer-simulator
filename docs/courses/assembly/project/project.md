# Project: a program that owns the machine

**Kind:** Worksheet
**Level:** College.
**Time:** 8 to 12 hours over two weeks
**You need:** weeks 1 to 8, and `counter.asm` as the model.
**You will have:** a program that starts on an empty machine, runs without any operating system, uses the timer, draws on the screen, and a short report.

Choose **one** of the three themes. Every project must

- run as a boot disk (`tern bootable prog.asm -o prog.tfs`, then `tern run prog.tfs --seconds 8`) and also bare (`tern run --bare prog.asm --seconds 1`)
- set up its own table of vectors, the timer and the interrupt enable
- clear the screen first, and write only inside the screen
- use `HLT` to sleep while it waits, not a busy loop
- have a handler that saves what it changes, clears its line and is short
- be written in assembly alone, with comments in plain English

## The themes

| Theme | What the screen shows | Extra |
|---|---|---|
| **A. Stopwatch** | `MM:SS.HH` (minutes, seconds, hundredths) that counts from 0 | stops at 59:59.99 and shows `FULL` |
| **B. Marquee** | a text of at least 30 characters that moves across line 12, one place to the right every 10 ticks, and comes back at the left | the text is in a table; a second line shows how many times it went round |
| **C. Traffic light** | three coloured places (red, yellow, green) as filled squares of colour on the screen; the light changes in the order of a real one, with times of 3, 1 and 3 seconds | a counter of the cycles; red and green must never show together |

Colours: the second tryte of a place is the colour attribute. `HELLO.ASM` uses `WHITE, 13 + 27 * -13`; the number `13` is the foreground and `-13` the background. Find other colours by a program that writes numbers from -13 to 13 and look at the screen.

## What you hand in

1. the program, `prog.asm`
2. a report of one to two pages with these parts: what it does; the memory map (from `tern dis`; see lab 8, question 10, for how to do that with a program that has `.org`); how the timer is set (period, line, vector, the address of the handler); one mistake that you made and how you found it with `--trace` or the web page; what would be different with a binary processor (one paragraph, honest about both sides)
3. the output of `tern run --bare prog.asm --seconds 1` and `tern run prog.tfs --seconds 8`, pasted

## Tests that the teacher runs

| Test | Pass |
|---|---|
| bare, 1 second | the screen shows the right thing; the program is still running |
| boot disk, 8 seconds | the same, a second later |
| `--trace`, with `--seconds 0.1` | the first instruction is `MOV` or `MTS`; further down, the handler is entered through the table |
| `HLT` in the main loop | present, the count of instructions in one second is below 20,000 |

> **For teachers.** The rubric is in [rubric.md](rubric.md). The tests are mechanical: run the four commands. A sample solution of each theme is not published; if you need one, ask for the teacher keys.
