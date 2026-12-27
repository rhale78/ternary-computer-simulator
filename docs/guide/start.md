# First steps

## Start the app

In the folder of TernarySim run `.\start.cmd` on Windows (or double-click it), or `./start.sh` on Linux and macOS (macOS was not tested). It needs the .NET SDK 11 and Node.js 24 (22.12 or newer works, too), and says so if one is missing or too old. It builds what is missing (the first start takes a while), starts the server and opens `http://localhost:5117`. The options are the same for both; this guide writes `.\start.cmd`. `.\start.cmd -Port 5200` uses another port, `-NoBrowser` does not open the browser, `-Rebuild` builds the web app again. Close the window or press Ctrl+C to stop the server.

### Watching from another computer

`.\start.cmd -Network` lets other computers, tablets and phones on the local network open the page at `http://<name of this computer>:5117`. They see everything live and choose their own views, and they can change nothing: no keys, no stepping, no clock, no files. The page says "Watching only" there. Control stays with the browser on this computer, at `http://localhost:5117`. There is no password, so everybody on the network can look. At most 100 can watch at a time. Never put a proxy or a tunnel in front of it: [SECURITY.md](../../SECURITY.md) says why. Windows may ask once whether TernarySim.Server may be reached; private networks are enough.

### Without the internet

`.\start.cmd -NoInternet` locks the gateway off until TernarySim ends, so that nobody can switch it on in the page. That is meant for schools; [internet.md](internet.md#lock-it-off-for-a-school) says what it does not do.

If TernarySim already answers on the port, the script says so and opens the page instead of starting a second server. With `-NoInternet` it stops instead, because the running one may have been started without the lock. If another program has the port, it says that and names the option for another one.

## The page

```
+-----------------------------------------------------------------------------+
| TERN-1  Computer Lessons Lab Files  layouts  Run Step Reset Power  clock ...|
+-----------+-----------------------------------------------------------------+
| depth rail| one, two or three panes                                         |
| 1 .. 8    |                                                                 |
+-----------+-----------------------------------------------------------------+
| the honest line: what was really computed             Privacy choices  Help |
+-----------------------------------------------------------------------------+
```

| Part | What it does |
|---|---|
| **Computer, Lessons, Lab, Files** | four sections, each remembers its own layout |
| **Layout** | **Use** (screen only), **Watch** (screen and circuits), **Debug** (code, registers and screen), **Processor** (processor view only), **Study** (lesson and circuits) |
| **Run**, **Step**, reset, power | control the machine, see [running.md](running.md) |
| clock slider | speed of the machine, from 1 Hz up to 100 MHz, and **As fast as possible** at the end |
| **Hardware** | which engine computes, and the switches of the processor |
| gear, question mark | **Settings** and **Help** (F1) |
| depth rail | eight bands, one per level, see [watching.md](watching.md) |
| honest line | says what is computed right now, in words |

A pane has a title with a menu: choose another view for it. The plus button on the last pane adds a pane (three at most). The cross closes one. Borders between panes can be dragged. The address bar holds the place, for example `#computer/code,machine`, so a link brings someone to the same layout. Under 900 px width the rail becomes a strip and the panes stack.

If the power button is highlighted, or the screen says the computer is switched off, the computer is off. Click the power button or **Switch it on** once. The BIOS then loads TernDOS from drive C.

## Privacy question

On the first visit the page asks whether it may report its frame rate and errors to the server on your own computer. **Accept** and **Reject** weigh the same, and nothing else counts as an answer. The app works the same either way. If your browser sends the Global Privacy Control signal, the answer is already Reject. You can change it later with **Privacy choices** at the bottom or in the settings. See [../COMPLIANCE.md](../COMPLIANCE.md).

## Three things to try

A card at the top offers three buttons, once. **Help** has a button that shows it again.

| Card | What the button does |
|---|---|
| Use it | types `DIR` for you |
| Look inside | opens the circuits at the whole board |
| Slow it down | sets the clock to 10 Hz. Now the circuits are easy to follow, but TernDOS needs minutes for one key press. The same button puts the old speed back |

## The TernDOS screen

TernDOS appears in the **Screen** pane. Click it and type. While it has focus it gets every key. **Ctrl+Alt** gives the keys back to the page, and the pane says so.

| Key or action | Effect |
|---|---|
| Ctrl+Alt | leave the screen |
| Ctrl+Shift+C | copy the text of the whole screen |
| Shift and drag, or the **Mark and copy** button | copy a rectangle |
| Ctrl+Shift+V, or the paste button | type the clipboard into TernDOS |
| sound button | the three voices play after the first click |
| tube button | scan lines, glow and dark corners; off by default |
| full screen button | hold Esc to come back |

Text is 80 by 25 cells, graphics 243 by 162 pixels. The mouse works in cells and pixels.

## First minutes in TernDOS

TernDOS looks like an old DOS. Commands are not case sensitive. Tab completes names. Up and Down bring back earlier lines.

| Type | What happens |
|---|---|
| `HELP` | lists the commands; `HELP COPY` explains one |
| `DIR` | lists drive C. Drive C is the system disk; `H:` is a folder of the real computer, see [tools.md](tools.md) |
| `CALC 100 / 7` | calculates; the answer comes in decimal, trits and base 27 |
| `TYPE C:\README.TXT` | shows a text, here a first look at the system |
| `C:\SAMPLES\HELLO` | runs a sample program. The sources are next to it |
| `EDIT HELLO.C` | opens the full-screen editor |
| `CC HELLO.C`, then `HELLO` | compiles and runs, as F5 does inside the editor |
| `DUMP HELLO.EXE 0 54` | shows the program as numbers |
| `DEBUG HELLO` | a small monitor; type `U` for the machine instructions |
| `PS` | lists the running programs |
| `C:\SAMPLES\LIGHTS`, `C:\SAMPLES\PULSE` | a running light on the pins of the board, and pulses made by a counter; open the view **Pins** beside the screen |
| `BASIC C:\SAMPLES\PRIMES.BAS` | runs a BASIC program |
| `WIN` | a graphical desktop with programs of its own: files, notes, a calculator, paint; `HELP WIN` lists its keys |
| `DESK` | the window manager made of text; F12 opens its menu |
| `FILES` | a file manager on the TernDOS screen |

Alt+F1, Alt+F2 and Alt+F3 switch between three screens, each with its own shell. A command that ends with `&` runs in the background.

### The editor

`EDIT name` opens the editor. It has menus (F10 or Alt), windows, undo, find and replace, and colours for C, assembly and batch files.

| Key | Action |
|---|---|
| F2 | save |
| F5 | compile and run |
| F7 | compile only |
| F4 | next error after a build, or the output screen of the program |
| F6 | next window |
| Ctrl+Z | undo |
| Alt+X | leave |

When the compiler finds a mistake, the editor takes you to the line. More in [../os/shell.md](../os/shell.md) and [../os/writing-programs.md](../os/writing-programs.md).

### Programs to start with

| Program | Shows |
|---|---|
| `HELLO` | the smallest C program, and `%t`, which prints a number in trits |
| `TRITS` | numbers in balanced ternary; counts from -13 to 13 |
| `ADDER` (`ADDER 25 38`) | adds two numbers one trit at a time, with gates, as the processor does |
| `LIFE`, `MANDEL`, `MAZE`, `PAINT`, `TICTAC` | programs that use the whole screen, graphics or the mouse |
| `SPEED` | what the processor features bring, see [teaching.md](teaching.md) |
| `STALLS` | short assembly loops that make the pipeline wait |
| `LOCKS` | two processes that add to one counter, and why they need a lock |
| `RACE` | two threads of one program that lose additions, and the mutex that helps |
| `SPIN` | the smallest lock, made of one instruction, and what waiting costs |
| `PHILO` | five philosophers who lock each other out; `PHILO SAFE` does not |
| `THREADS` | six threads that draw on one screen |
| `OUTSIDE` | a program that writes to memory that is not its own, and the page guard that stops it |
| `PIPES` | three processes that hand numbers to each other through pipes |

BASIC samples are `PRIMES.BAS`, `HANOI.BAS`, `GUESS.BAS` and others in `C:\SAMPLES`. Type `HELP BASIC` for the language.

## Next

[watching.md](watching.md) shows how to follow what you just did down to the transistors.
