# 2. The web page and its views

**Level:** Start for the first two sections, School for the rest.
**You need:** chapter 1 (the machine runs and you have typed a command).

The page is a workbench with one machine on it. You can look at the machine in fifteen ways, called **views**. Each way shows the same moment from another side. This chapter is a tour. [Chapter 3](03-run-step-stop.md) then shows how to make the machine run, stop and step.

## The four sections

At the top are four sections. Each remembers its own arrangement of views, so you can leave and come back.

| Section | What it is for |
|---|---|
| **Computer** | the machine: its screen, and whatever you want to look at beside it |
| **Lessons** | 30 short lessons with the machine on the right. A lesson can start a program and check that you did what it asks |
| **Lab** | a workshop where you build small circuits from gates and test them |
| **Files** | drive C and drive H side by side; copy, upload, download |

## Panes, and the address bar

A **pane** is a rectangle that shows one view. There are one, two or three panes. Every pane has a title with a menu: choose another view for it. The plus button on the last pane adds a pane; the cross closes one; you can drag the borders.

The address bar remembers your choice. `#computer/code,machine` means: section Computer, with the views Code and Registers and memory side by side. Send the address to a friend (on the same computer) and the page opens the same way.

For people who do not want to think about it, five ready-made arrangements are at the top (the word **layouts**):

| Layout | Panes | When |
|---|---|---|
| **Use** | Screen | you only want to use TernDOS, as large as possible |
| **Watch** | Screen, Circuits | you want to see the wires that make the picture |
| **Debug** | Code, Registers and memory, Screen | you are hunting a mistake in a program |
| **Processor** | Processor | you study the processor block by block |
| **Study** | Lesson, Circuits | you learn |

Under 900 pixels of width the panes stack under each other and the rail on the left becomes a strip.

## The fifteen views

| View | What you see | Chapter that uses it |
|---|---|---|
| **Screen** | the monitor: 80 by 25 letters, or graphics of 243 by 162 pixels | all of them |
| **Circuits** | one continuous drawing from the whole board down to single transistors | [Part 4](../README.md) of the book, the machine |
| **Processor** | the T18 drawn block by block, with its five stages and every value of this clock cycle | chapter 3 here, and Part 5 |
| **Code** | the program that runs, as C, as assembly, or both. The current instruction is gold | [Part 3](../3-programming/README.md) |
| **Registers and memory** | registers, memory as numbers, text or typed values; calls, watches, breakpoints | chapter 3 |
| **Pipeline** | the five stages and which instruction is in each; stalls and wrong guesses | [asm-4](../3-programming/asm-4-the-pipeline.md) |
| **Caches** | the 2,187 entries of each cache; hits and misses | Part 5 |
| **Operating system** | processes, locks, memory map, consoles, a log of events | [kernel chapters](../5-inside/README.md) |
| **Performance** | where the clock cycles go; compares feature sets | [asm-4](../3-programming/asm-4-the-pipeline.md) |
| **Logic analyser** | chosen wires as waves, over 27 to 729 clock cycles | Part 4, Part 5 |
| **Video signals** | the three colour wires and the sync wire, as an oscilloscope sees them | Part 4 |
| **Pins** | the connector of the board: lamps and switches on wires | [Tern C, ports](../3-programming/c-4-hardware.md) |
| **Lessons** | the text of the lesson | section Lessons |
| **Circuit lab** | build a circuit | section Lab |
| **Files** | the file lists | section Files |

## The Screen view

TernDOS appears in the Screen view. You must click it before it listens to your keys. While it has the keys, **everything** you type goes to the machine. **Ctrl+Alt** gives the keys back to the page, and the pane says so.

| Do | Effect |
|---|---|
| Ctrl+Alt | leave the screen; the page gets the keys again |
| Ctrl+Shift+C | copy all text of the screen |
| Shift and drag, or the button **Mark and copy** | copy a rectangle |
| Ctrl+Shift+V, or the paste button | the clipboard is typed into the machine, as if you typed it |
| sound button | the machine has three voices. Sound starts after the first click, because browsers ask for that |
| tube button | scan lines and glow, like an old monitor. Off by default |
| full-screen button | hold Esc to come back |

Text is 80 columns by 25 rows. Graphics is 243 by 162 pixels in the coarse mode. The mouse works in cells (text) or pixels (graphics). A program that draws with finer graphics, such as WIN, uses 648 by 486.

## The depth rail

At the left is a strip with eight bands, 1 to 8. It is a core sample through the computer, from glass to silicon:

| Band | You are looking at | What its live line says |
|---|---|---|
| 1 Screen | what the user sees | the program on the console |
| 2 C | a line of C | which one runs |
| 3 Assembly | one machine instruction | the instruction |
| 4 Machine | a register: its 18 trits as boxes | the number in it |
| 5 Board | chips and wires | what the processor does on the bus |
| 6 CPU | the unit that does the work of this instruction | what it does now |
| 7 Gates | one gate | its inputs and output |
| 8 Transistors | the transistors of that gate | which ones conduct |

Click a band, or press **Alt+1** to **Alt+8** while the focus is outside the TernDOS screen. The band whose view is open has a gold edge. The idea behind all of this: **one moment, eight depths**. When the processor adds two numbers, you can see it as `A = A + 1` in C, as `ADD A, 1` in assembly, as the register changing, as the adder circuit, as a gate, as three transistors that conduct.

## The honest line

At the bottom is one line of text that says what is really being computed. For example:

> TernDOS runs at 5.00 MHz on the fast engine; 12,400 cycles per second are computed gate by gate and shown here.

This line exists because the machine can be simulated in three ways, at very different speeds (see [chapter 3](03-run-step-stop.md#engines)). It never claims more than is true. If a circuit view stands still because only the fast engine runs, it says so.

## Three small tours

### A tour of the Code view (School)

1. Choose the layout **Debug**.
2. In the Screen pane type `C:\SAMPLES\TRITS` and let it finish.
3. In the **Code** pane choose, under **Program**, the program you want to see. **Follow what runs** shows whatever is running.
4. Choose **Language: Both**. You see each line of C with its assembly beneath it.
5. Click in the margin beside a line to set a breakpoint (a red mark), or put the cursor on the line and press F9. Start the program again. It stops *before* that line.
6. Press F10 to run one line of C. Watch the **Variables** list: values that changed turn gold.

The listing paper shows **heat marks**: the lines that run most often are darker. Arrows show where jumps go.

### A tour of the Registers and memory view (School)

The registers are on top, one cell per trit, three heights for minus, zero and plus. Below are the tabs:

| Tab | Use |
|---|---|
| **Memory** | a grid of trytes. The buttons above it choose how it reads: **Decimal**, **Trits**, **Base 27**, **Text** (in one of several packings, [../../spec/09-packed-text.md](../../spec/09-packed-text.md)) or **By type** (the variables of the program with their declared types). Type an address or a name to go there. Click a number and type a new one: you have changed the memory of a running computer |
| **Strings** | looks through a program or all memory for what reads like text |
| **Map** | your own list of places, with names. It is saved |
| **Calls**, **Watches**, **Breakpoints** | the function calls on the stack; expressions whose value is shown after every stop; all breakpoints |

### A tour of the Operating system view

Start two programs in the background:

```
C:\>SORT < C:\README.TXT > R.TXT &
C:\>PS
```

and open the **Operating system** view. The **Processes** list shows the same as `PS`, with the share of time each one uses. A program that waits for a lock shows which lock, and a deadlock is named in words. The other tabs show locks, the memory map, the consoles, and a log of what happened.

## Files, the lab and the lessons

**Files** shows drive C (the disk inside the machine) and drive H (a folder of your real computer, `data/share`), side by side. With a file chosen you can **Run**, **Open**, **Copy to H**, **Download** or **Delete**. **Download as** and **Upload as** choose the form: text, bytes, or `.TRB`, which keeps every tryte ([binary data](../3-programming/binary.md)). Dragging files onto a list uploads them (4 MB at most each). **Back up** downloads the whole drive C as one file; **Restore** puts such a file back, after asking. Wait five seconds after the last save before a backup, because TernDOS writes to its disk with a short delay.

Drive C cannot be changed from this view while the machine is on (TernDOS owns it). Drive H always can. This is the way to move your own programs and texts in and out: put a `.C` file on H, and on the machine type `COPY H:HI.C C:\` or just `H:` and `EDIT HI.C`.

The **Lessons** are written for the machine and check by themselves whether you did a step ("the screen shows `Hello from a computer`"). Progress stays on your computer. Nothing you do in a lesson can break the machine; **Reset** starts again.

## Settings and privacy

The gear opens **Settings**: the notation of numbers (decimal, trits or base 27, wherever a view has none of its own), the size of the picture, the picture tube, sound, the serial cable and the network (see below), and a button to change your privacy choice.

On the first visit the page asks whether it may report its frame rate and errors to the server on your own computer. **Accept** and **Reject** weigh the same, and nothing else counts. The app works the same either way. The compliance notes are in [../../COMPLIANCE.md](../../COMPLIANCE.md).

## Watching from another computer

`.\start.cmd -Network` on Windows, `./start.sh -Network` on Linux, lets other computers on your network look at the page: `http://<name of this computer>:5117`. They see the machine live and choose their own views, but they cannot press a key or change anything. The page says **Watching only** there. There is no password, so everybody on the network can look. Use it in a classroom for a demonstration.

For a school there is a second switch: `-NoInternet` locks the internet gateway off for as long as TernarySim runs, so nobody can switch it on in the page ([how it works](../../guide/internet.md#lock-it-off-for-a-school)). Machines that are plugged together on the local network still reach each other.

## Exercises

1. Open the layout **Debug**, run `TRITS`, and find in the **Code** view the line of C that prints one row of the table. Set a breakpoint on it and count how many times it stops until you have seen the row for 0.
2. In **Settings** change the notation to **trits**, then to **base 27**. Point at a register. What does the tooltip show, and what does it show when you point at one trit cell?
3. Look at the **Operating system** view while `PS` shows three COMMAND programs. Why three? Which screen does each belong to?
4. Open `#computer/screen` in the address bar by hand. What do you get? What if you write `#computer/code,machine,screen`?
5. Start a second copy with `.\start.cmd -Port 5200` (Windows) or `./start.sh -Port 5200` (Linux) on the same computer. Is anything shared with the first page?

## Answers

1. Your line number depends on the version of `TRITS.C`; look for the call of `show` in `main`. The loop starts at -13, so 0 is the 14th stop.
2. The tooltip of a register always shows its value in all three notations, whatever you chose. The tooltip of a trit cell tells its place and its weight (a power of three).
3. The kernel starts one shell on each of the three screens (Alt+F1, F2, F3). The first one runs `AUTOEXEC.BAT`. The third one in the `PS` list on a fresh system shows `sleeping` because nobody typed anything there.
4. The first shows only the Screen. The second shows three panes: Code, Registers and memory, Screen (this is the layout Debug).
5. No. Each server holds one machine, with its own disk and `data` folder. The browser at port 5200 is another computer. They can be joined with a serial cable or the network, see Settings.
