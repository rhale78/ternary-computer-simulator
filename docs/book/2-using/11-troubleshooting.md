# 11. When something goes wrong

**Level:** Start for the first table, School for the rest.
**You need:** [chapters 1 to 5](01-start-the-machine.md). This chapter is a map, to look things up in rather than to read through.

Things go wrong in four places: the **page** (the browser), the **simulator** behind it, **TernDOS**, and **your program**. Find the place first. It saves time, because each place has its own remedies.

## A tool for the first question: is the machine itself fine?

Type `DIAG /Q` at the prompt ([chapter 8](programs/system-tools.md#diag)). In a few seconds it tests the instructions, the memory, the picture, the disk and the other chips, and ends with a line like this:

```
33 tests, no errors, 1 left out
```

(`DIAG` without `/Q` runs all 40 tests, takes longer, and asks you to press some keys.)

If that line says *no errors*, the computer works and the trouble is in what you run. If a test fails, the line before it says which chip, and the exit code is 1.

## The page

| What you see | Why | What to do |
|---|---|---|
| the page does not open | the server is not running, or the address is wrong | start `start.cmd`; the address is `http://localhost:5117`. If another program already answers on that port, `start.cmd` says so and opens the page instead of starting a second server. `start.cmd -Port 5200` uses another port |
| all buttons grey, the honest line says the connection is lost | the page lost its server | start it again, reload the page |
| the screen says the computer is switched off | the power is off | click **Power**, or **Switch it on** |
| nothing happens when you type | the screen does not have the keys | click on the screen. If you pressed Ctrl+Alt, click again. Alt+1 to Alt+8 and F8 work only when the focus is *outside* the screen |
| the keys go to the machine when you want them in the page | the screen holds the keys | Ctrl+Alt gives them back |
| "Watching only" | you opened the page from another computer | control stays with the browser on the server's own computer |
| a circuit view stands still | only the fast engine runs | the view offers **Compute the circuits too**. Or choose **Automatic** in Hardware |
| the circuits are right, but TernDOS needs minutes to answer a key | the clock is at a few Hz | set the clock back to 5 MHz ([chapter 3](03-run-step-stop.md)) |
| no sound | browsers allow sound only after the first click on the page | click on the screen, then the sound button |
| Shift+F9 does nothing | there is no recording | the first Shift+F9 starts it |
| a saved moment took your files back | loading a moment also loads drive C | use **Back to where I was** |
| the page asks about privacy | first visit | **Accept** or **Reject**; both are fine, and the page works the same |

## TernDOS: messages and their reasons

These are the messages of the system, as it prints them (we ran each one):

| You type | The system says | Meaning |
|---|---|---|
| `DIRR` | `Bad command or file name: DIRR` and `Did you mean DIR? HELP lists the commands.` | there is no command or program of that name. The guess is the closest name |
| `C:\README.TXT` | `Bad command or file name: C:\README.TXT` and `HELP lists the commands.` | you typed the name of a *text*, not of a program. Use `TYPE C:\README.TXT` |
| `TYPE` | `TYPE needs the name of a file. Try HELP TYPE` | an argument is missing |
| `DEL NOPE.TXT` | `File not found: NOPE.TXT` | no such file in this folder |
| `CD NOWHERE` | `Directory not found: NOWHERE` | no such folder |
| `DEL /Z X` | `DEL does not know the switch /Z. Try HELP DEL` | a switch must exist |
| `HELP NOSUCH` | `There is no help for NOSUCH. HELP alone lists all commands` | |
| `H:` (no shared folder) | `Drive H: is not there. It is a shared folder, and this simulation was started without one` | the web page always has H; the command line has it with `--share` |
| `RD WORK` | `WORK is not empty. RD /S removes it with everything in it` | RD is careful |
| `A && B` | `&& is not known here, and one & means: in the background. Use two lines; IF NOT ERRORLEVEL 1 tests whether the first command worked` | no `&&` and no `\|\|` in TernDOS |
| `CALC 1 +` | `1 +` and a mark under the end: `something is missing at the end` | the sum is not finished |
| `CALC 1 / 0` | `division by zero` with a mark | |
| `CC BAD.C` | `BAD.C(4): error: ';' expected after the statement, found 'return'` | a mistake in your source; the number is the line |

### A program stops

When a program reaches for memory that is not its own, the page guard (a part of the processor) stops it, and the kernel says:

```
C:\>OUTSIDE
My own variable, at 630408: 42
And now one at 400000 ...
OUTSIDE was stopped: memory that is not its own at offset 198
C:\>ECHO %ERRORLEVEL%
-1
```

The offset is the place in the program where it happened, which the **Code** view can show (a program that came with TernDOS has its names already; for one you compiled yourself, the file `NAME.SYM` that `CC` wrote beside it gives the names). The exit code is -1; a program killed with `KILL` leaves another code. The rest of the system carries on. A program that stops with `forbidden instruction` uses an instruction reserved for trusted programs; see `CC` in [chapter 9](programs/languages-and-tools.md#cc).

If a program runs and runs: **Ctrl+C** stops it. A program in the background does not hear Ctrl+C: use `PS` to find its number, then `KILL number`. If nothing at all reacts, switch to another screen with Alt+F2, which has its own shell, and `KILL` from there.

### Memory and disk

| Symptom | Reason | Remedy |
|---|---|---|
| a program will not start, though `MEM` shows free memory | free memory is in pieces smaller than the program | look at `largest free block` in `MEM`; end a program with `KILL` |
| `The disk is full` | drive C or the budget for drive H is used up | `DIR` shows free space. Delete files; for H, 1 GB of programs' files until the server starts again |
| a file you deleted is needed | | `UNDELETE` at once ([chapter 7](programs/files-and-text.md#undelete)); it only works until the place is used again |
| `CHKDSK` reports a problem | an interrupted write | see [Part 5, the file system](../5-inside/README.md): files are written under another name first, so the old file is usually still there |
| files of drive C are gone after a **Restore** or a **Load** | those operations take drive C back in time | drives are not kept in two copies; **Back up** regularly |

## Your program

| Symptom | Likely cause |
|---|---|
| the compiler says `... is not declared` | a misspelled name, or an `#include` missing |
| the program prints nothing | output was not flushed. Add `fflush(stdout)` before a crash, or look at the output screen (F4 in EDIT) |
| numbers come out wrong after a big computation | a word has 18 trits: -193,710,244 to 193,710,244; one more wraps round ([CALC](programs/languages-and-tools.md#calc)) |
| the program stops at `OUTSIDE`-like messages | a pointer that points to nothing, or an array index beyond its end |
| BASIC: `Ctrl+C` stops the program | that is the way to stop it |

For a systematic search use the debugger ([chapter 3](03-run-step-stop.md)): set a breakpoint, step by line, and watch the variables. It is almost always quicker than staring at the text.

## When you want to start again

| Wish | Do |
|---|---|
| a clean machine, same disk | **Reset** (no files lost), or Power off and on |
| a clean disk | stop the server, delete the `data` folder of TernarySim, start again. Back up first if you want your files |
| the last good state | a **saved moment**, or a **Back up** of drive C |

## Exercises

1. Try three wrong commands of your own and read what TernDOS answers. Which of the three messages told you most?
2. Start `OUTSIDE`. Which number does the exit code have? Look up where the stop happened in the **Code** view: what is at offset 198?
3. Make the machine run very slowly (10 Hz) and type `DIR`. What do you see? Why does the problem go away at 5 MHz?
4. Delete a file with `DEL`, then undelete it. What happens if you write a big file in between?
5. Run `DIAG 0` (rounds until a key). When would you let it run for an hour?

## Answers

1. Messages that include the name that went wrong and a pointer to `HELP` (`Try HELP DEL`) are the most useful. Compare them with `CC`'s `file(line): error:` form.
2. The exit code is -1. In `DEBUG OUTSIDE`, `U BASE+198 5` shows `17340  7X0 9SV 01T   ST    [400000], A`: the instruction at offset 198 is the store of 13 to address 400000, the line `*pointer = 13`. The Code view shows the same with the language *Both*.
3. Each keystroke needs thousands of instructions (the keyboard interrupt, the shell, the redraw), and at 10 Hz one instruction takes a tenth of a second. The result is the same, only reached after minutes.
4. If new files take the freed sectors, `UNDELETE` lists the old one as `overwritten` and cannot bring it back.
5. When you suspect a rare fault, for example a flaky simulation of a chip, or after changing the processor in the hardware switches. A test that fails only sometimes shows up in the rounds.
