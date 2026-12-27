# Tools

## Logic analyser

The **Logic analyser** shows chosen wires over some clock cycles of the running program, as waves. It computes the cycles on a **copy** of the machine, so looking changes nothing: no key, port, file or cycle count of the real machine is touched. The copy begins with the caches and branch history of the real one. A note under the picture says what was true for this capture, for example that the machine stood still and the picture shows what it will do next.

### Make a capture

| Control | Meaning |
|---|---|
| **Examples** | six ready-made sets of signals, see below |
| **Find a part** | search by name (`adder`, `u5`, `program counter`), then tick the wires to add. At most 32 signals |
| **Start when** | **right now**, **a signal changes**, **a signal gets a value**, **the program reaches** an address, **an interrupt is taken**, **a branch was guessed wrong**, **a cache misses** |
| **Length** | 27, 81, 243 or 729 cycles |
| **Before it** | 0, 9, 27 or 81 cycles before the event, if the event is far enough away |
| **Capture** | take a new picture of the running program |
| **Repeat** | a new picture about twice per second; cursor, markers and view keep their distance from the event |

If the event does not come within two seconds, the answer says what did not happen. The capture ends early when the program asks for a file or resets the machine. At an unlimited clock, waiting for an address slows the program as much as a breakpoint does.

You can also add a wire from the circuit explorer: select the wire and use the button in the inspector.

### Read the picture

Time runs left to right in cycles counted from the event. The four phases of the clock show when you zoom in. Instructions are marked where they leave the pipeline. Each signal is one row with its value at the cursor.

| Drawing | Meaning |
|---|---|
| one trit | three heights in the level colours |
| several trits | a band with the decimal value where it fits |
| dotted | floating |
| hatched | conflict |
| grey block | changes too close to tell apart |

| Key or action | Effect |
|---|---|
| wheel | zoom at the pointer |
| Shift and wheel, drag, or the scroll bar below the waves | move |
| click | set the cursor |
| Left, Right | cursor by one cycle; with Shift by one phase |
| Page Up, Page Down | by nine cycles |
| Home, End | first and last moment |
| + and - | zoom |
| 0 | show everything |
| A, B | set markers A and B at the cursor, then read the distance |

### The six examples

| Example | Look for |
|---|---|
| The ternary clock and a flip-flop | the clock goes `+ 0 - 0`; Q takes over D only where the clock rises to `+` |
| A word travels over the bus | the bus is free while RW is 0; the word on D counts only when READY goes to `+` |
| An addition runs through the carry chain | several carry lines in a row that are not 0 |
| Interrupt | IRQ goes to `+`, then TRAP, then the program counter jumps to the vector |
| Wrong guess at a branch | WRONG goes to `+`, the program counter jumps, and fetched instructions are thrown away |
| Cache miss | MISS goes to `+` and the pipeline waits; count the cycles until READY |

## Video signals

The view **Video signals** is an oscilloscope on the monitor cable. It shows RED, GREEN and BLUE as voltages and SYNC as a trit, and above them the strip of picture they draw.

| Control | Effect |
|---|---|
| **One line**, **Whole frame** | 31.8 microseconds, or 525 lines in 16.7 milliseconds. In the whole frame a click opens the line |
| **Line**, or a click into the small screen, or Up and Down | another line. Lines 486 to 524 are the pause at the end of the picture |
| **Follow the beam** | the line on show is the one the beam is on, while the machine stands or runs at 500 Hz or less |
| point, or Left and Right | time, dot, trits and volts at that place |

At 5 MHz the picture stands still, because the beam draws the same line again and again. Pause and step single clock cycles: the gold mark moves five or six dots per cycle in text. The lesson **From memory to the screen** goes the whole way.

## Circuit lab

The **Lab** section is a bench for your own circuits, with the same gates as the computer. It simulates in the browser. It saves circuits on the server, so they are there after a restart.

1. Pull a part from the palette on the left onto the board. The groups are **Inputs**, **Outputs**, **Inverters and detectors**, **Two inputs**, **Selectors**, **Memory**, **Bus** and **Binary gates**.
2. Pull from pin to pin for a wire. Pull on the free board to select several parts. The wheel zooms, the right button or the scroll bars move the board. [Moving over a drawing](watching.md#moving-over-a-drawing) has the rest.
3. Click a position on a three-way switch, or press Space on a selected switch, to set a trit.
4. If the circuit has a clock, use **Step** (a quarter of a cycle) or **Cycle** (four quarters), or let it run. **Start again** switches off and on.
5. Look at lamps, trit displays, number displays and probes, which draw what a wire did, one column per step.

| Key | Action |
|---|---|
| R, M | turn, mirror |
| Space | work the selected switch |
| F2 | rename |
| Del | delete |
| Ctrl+Z, Ctrl+Y | undo, redo |
| Ctrl+D | duplicate |
| W | draw a wire with the arrow keys |
| comma, period | previous and next part |
| F | show everything |

Notes on the board tell what is wrong, for example an open input or two outputs on one wire. A truth table of the circuit and a **Look inside** view with the transistors of a gate are in the side panel. **Open a circuit** lists your circuits and the examples (half adder, full adder, 3-trit ripple adder, selector from simple gates, consensus, a trit memory, a counter through -, 0, +).

The lab has seven exercises with automatic checks: add two trits, an inverter from detectors, SUM out of selectors, less equal greater, compare two numbers, a counter that steps backwards and find the fault. Some limit the parts you may use.

### Voltages over time

A level is not reached at once. Select a gate, on the lab board or in the Circuits view, and choose **Voltages over time**. The window shows what happens in one gate between two levels, in picoseconds.

1. Choose where the inputs start, which of them changes, and to which level.
2. Choose how fast it changes (0.05 to 4 ns) and how many gates the output leads to. 16 gates are 16 times the load, and the curve shows it.
3. **Play**, or move over the curves. The transistors below show the same moment: which channels are open, and each wire at the nearest level.

The input is gold, the output white, the wires inside are faint. Below stand the delay (half way in to half way out), the edge (10 to 90 percent) and the energy that the channels turn into heat.

This is a simplified model, and it is not what the machine runs on. The machine computes with levels. What is left out, and why its numbers differ from the table of delays, is in [timing.md](../hardware/timing.md#what-the-model-leaves-out). Flip-flops and bus drivers have no such window, because the model has no settled state to start from for a part with a memory or an output that lets go.

## Performance

The **Performance** view answers one question: where do the clock cycles go?

| Part | Content |
|---|---|
| **Where the cycles go** | cycles per instruction over the last two minutes as a stack of causes, and a table with cause, cycles, share, what the hardware did and what would help. Every cycle has exactly one cause. A click on a cause opens the lesson step or the view that explains it |
| **Guesses and caches** | branch and cache figures |
| **What the instructions are** | the instruction mix |
| **Who computes this** | which engine computed how much |
| **What do the features bring?** | the comparison, below |

The stack uses eight colours, none of them the red or blue of the trits. A cause keeps its colour everywhere: **Work**, waiting for instructions, waiting for data, waiting for a register, jumps and interrupts, multiply and divide, one at a time and asleep.

**The comparison** runs one program under several feature sets and draws the stacks one below the other. Choose a **Program** (CHKDSK, STALLS, TREE, ADDER, PIPES, LOCKS, or any command you type) and **What to compare**:

| Choice | Meaning |
|---|---|
| Add one feature after the other | from nothing on to everything on |
| Take one feature away | from everything on |
| Nothing, only measure it as my machine is set | one run |
| My own choice | a table of runs; each has its switches and its wait states (0, 1, 2, 4 or 8) |

Afterwards the view says which part changed most. **All counters as a table** gives cycles, instructions, cycles each, wrong guesses and fetches and loads from memory.

## Files

The **Files** section shows drive C and drive H side by side.

| Drive | What it is |
|---|---|
| C | the disk inside the machine. While the computer is on, it is read only here, because TernDOS writes to it. Commands on the TernDOS screen can still change it. While the computer is off, files can be changed |
| H | the folder `data/share` on your real computer. TernDOS sees it as `H:\`. This is the way for files in and out |

Choose a file to see what you can do: **Run** (shows the screen and types the command for you), **Open** (a text opens in an editor, Ctrl+S saves), **Copy to H** (from drive C; for a program it copies the `.SYM` file of names too, if there is one; the names of the programs that came with TernDOS are found without it), **Download**, **Download as** (text, bytes, or `.TRB`, which keeps every tryte of any file), **Delete** (it asks first). **New text file** and **New folder** are in the bar. Drop files on a list to upload them (4 MB at most per upload). A `.TRB` file is unpacked on its way to drive C; **Upload as** says what a file is when its name does not. What does not fit is refused with the reason, never cut. On the keyboard: arrows, Home and End choose, Enter opens, Backspace goes one folder up, Delete deletes.

**Back up** above drive C downloads the whole drive as one file (`drive-c-2026-12-24-2100.tfs`, 29 MB). **Restore** puts such a file in the place of drive C: it asks first, and then the computer starts again. The drive from before goes to `data/backups`, where the last three stay; to go back to one, restore it the same way. A backup of an older TernarySim gets the system files of the present one. TernDOS writes to its disk with a short delay, so wait five seconds after the last save before you back up. A saved moment holds drive C too, but it lives in the data folder; keep a backup somewhere else.

From the editor in TernDOS you can work on H too: type `H:`, then `EDIT PROG.C`, and F5.

A program with a mistake, or a program from somebody else, cannot use up your real computer. These limits are far above what normal work needs:

| What | Limit | What you see |
|---|---|---|
| All files that programs add to drive H | 1 GB until TernarySim starts again, and 512 MB of the real disk stay free | `The disk is full` |
| Text files that are open on drive H | 64 million characters together | the file cannot be opened or written |
| A file shown here | 4 MB | a message; **Download** works for every size |
| A source for the compiler | 1,000,000 characters and 30 seconds here; more limits are in [the compiler's list](../toolchain/tern-c.md#limits) | an error with the line |
| A source or `.SYM` file in the debugger | 1 MB | no names or lines for this program |

## Serial cable

The serial port of the machine can be connected to a second TernarySim on the same computer. In **Settings**, under **Serial cable**, choose what is in the socket:

| Choice | Meaning |
|---|---|
| **Nothing** | the line is open |
| **Loopback plug** | joins the outgoing wire to the incoming one |
| **Cable** | to another TernarySim on this computer |

For a cable, start the second one on another port (`.\start.cmd -Port 5200`, or `./start.sh -Port 5200`), then on one side enter the port of the other side. The address is always 127.0.0.1. The panel shows the state and how much was sent and received. If the other side goes away, the first one tries again within 5 seconds. A browser page cannot plug itself in: the cable is only accepted from another server process.

In TernDOS the program `LINK` uses the line:

| Command | Effect |
|---|---|
| `LINK` | shows the state of the line |
| `LINK TEST` | sends 729 trytes round and compares them. Needs the loopback plug, or `LINK ECHO` on the other side |
| `LINK TEST CHIP` | the same inside the chip, without the socket |
| `LINK ECHO` | sends back what arrives |
| `LINK CHAT` | your text above, the other side's text below |
| `LINK SEND A.TXT`, `LINK RECEIVE C:\T` | send and receive a file |

Esc or Ctrl+C ends each of them.

## Network

Up to thirteen copies of TernarySim on the same computer can form a network. In **Settings**, under **Network**:

1. On one page choose **Be the switch**. It says which port the others need.
2. On each of the others choose **Plug in**, enter that port and press **Plug in**.

Each machine gets a station number; the switch is station 1. In TernDOS:

| Command | Effect |
|---|---|
| `NET` | shows the state and who else is there |
| `NET NAME ANNA` | gives this computer a name |
| `PING 2` | asks station 2 for an answer |
| `NET SHARE C:\T` | lets the others read the files in `C:\T`; with `/W` they may also put files there. There is no password |
| `NET DIR ANNA:`, `NET COPY ANNA:A.TXT C:\T` | list and copy what is shared |
| `NET CHAT` | everybody who has typed it can talk |

This network ends at this computer. The only way out is the [internet gateway](internet.md), which is off until you switch it on. How it works, from the wire to the chat: [network.md](../hardware/network.md).

## Settings

The gear in the top bar opens **Settings**.

| Setting | Choices |
|---|---|
| **Notation** | decimal, trits or base 27, wherever a view has no choice of its own. A tooltip always shows all three |
| **Size of the picture** | **Automatic** (whole pixels when they fill the pane well), **Whole pixels** (sharpest), **Fill the pane** (largest, borders may be soft) |
| **Picture tube** | scan lines, glow and darker corners |
| **Sound** | **Play the three voices**, and **Volume** |
| **Serial cable**, **Network** | see above |
| **Internet gateway** | see [internet.md](internet.md) |
| **Privacy** | **Change the privacy choice** |

Settings, window layout, lesson progress, saved circuits and breakpoints stay on your computer because you asked for them. Only frame rate and error reports need your consent, and they go to your own server.

## Help and keys

F1 or the question mark opens **Help**, with the colour legend, the keys and the number forms. The keys of the whole app:

| Key | Action |
|---|---|
| F8 | run or pause |
| F9 | one step; Shift+F9 one instruction back |
| F10, F11, Shift+F11, Ctrl+F10 | step over, into, out, run to line (Code view) |
| Alt+1 to Alt+8 | go to level 1 to 8 |
| Ctrl+Alt | leave the TernDOS screen |
| Ctrl+Shift+C, Ctrl+Shift+V | copy the screen, type the clipboard |
| F1 | help |
