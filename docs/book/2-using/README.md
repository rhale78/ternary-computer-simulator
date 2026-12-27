# Part 2. Using the computer

The user manual of the TERN-1 and its operating system TernDOS. You can start at chapter 1 with no knowledge at all; a child of nine can do it with a grown-up to start the program. Later chapters grow up with you.

**Level and what you need.** Every chapter begins with its level and what to know before. The levels of the book: *Start* (age 8 to 11), *School* (12 to 17), *College*, *Advanced*, *Research*. This part is Start and School.

## Chapters

| # | Chapter | Level | You will |
|---|---|---|---|
| 1 | [Start the machine](01-start-the-machine.md) | Start | start the simulator, type a first command, write a first program |
| 2 | [The web page and its views](02-the-web-page.md) | Start, School | find your way in the page and its fifteen views |
| 3 | [Run, step, stop](03-run-step-stop.md) | School | control the clock, step, set breakpoints, save a moment, load a program with no system |
| 4 | [The prompt](04-the-prompt.md) | Start, School | use the commands, folders, drives C and H, wildcards, variables |
| 5 | [Pipes, redirection, batch files](05-batch-and-redirection.md) | School | make the machine do many things with one line |
| 6 | [EDIT](06-edit.md) | Start, School | write, translate and repair programs |
| 7 | [Files and text programs](programs/files-and-text.md) | School | `TREE FIND SORT FC DUMP MORE FILES UNDELETE` |
| 8 | [System programs](programs/system-tools.md) | School | `PS KILL MEM MUTEX CHKDSK DIAG NET PING LINK` |
| 9 | [Number and language programs](programs/languages-and-tools.md) | Start, School | `CALC CC ASM DEBUG BASIC` |
| 9b | [More programs for files and text](programs/text-tools.md) | Start, School | `HEAD TAIL WC GREP TEE WHICH CAL ATTRIB TOUCH XCOPY MOVE DU PACK` |
| 9c | [Programs with a screen of their own](programs/screens-and-puzzles.md) | Start, School | `TOP TERNARY SHEET WEAVE DRIFT BENCH` |
| 9d | [TB, BASIC with windows](programs/tb.md) | Start, School | edit, run and debug a BASIC program |
| 9d2 | [TIDE, the editor for Tercet](programs/tide.md) | Start, School | write, run and debug a Tercet program, with help at every word |
| 9e | [The programs of the group Extras](programs/win-extras.md) | Start, School | `CALENDAR CARDS CHARMAP CHART LOGIC MUSIC TASKS VIEW`, and `IMAGE` for pictures at the prompt |
| 9f | [BROWSE, pages of the web](programs/browse.md) | Start to School | read web pages, follow links, send forms |
| 10 | [WIN and DESK](10-win.md) | Start, School | work with windows and the mouse |
| 11 | [When something goes wrong](11-troubleshooting.md) | all | look up a message and a remedy |
| 12 | [Quick reference card](12-quick-reference.md) | all | find a key or a switch fast |

The [program pages index](programs/README.md) lists every program of `C:\BIN` and shows the layout to follow when a new program is added to the system.

## How this part was made

* Output on these pages is output of the machine. Most of it was made with `tern run disk.tfs --type "line"`, which starts the machine, types the line at the prompt and prints the screen. Where we captured the output of a command with `> file`, the page says so or it is obvious from the form of the transcript. Where something could not be run (the web page needs a browser; WIN draws graphics) the page says that it was checked against the source and the reference instead.
* Anything about dates, free space or process numbers will differ when you run it. The date of the system is the date of the real computer.
* This part describes the system as it is in the repository today. Programs and tools that other people are adding now will get their sections later, in the same layout.

## Where to go next

* Write programs: [Part 3](../3-programming/README.md).
* Learn how the machine counts: [Part 1](../README.md).
* Look inside: [Part 5](../5-inside/README.md).
* The reference pages of the system: [../../os/shell.md](../../os/shell.md), [../../guide/README.md](../../guide/README.md).
