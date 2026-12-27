# WIN: a graphical desktop

`WIN.EXE` puts windows, icons and menus on the screen of the TERN-1. It draws in fine graphics, 648 x 486 pixels, and is an ordinary program in `C:\BIN`, written in Tern C with one page of assembly for the innermost loops. Its source is in `os/bin/win/`. For windows made of text there is `DESK`, see [desk.md](desk.md).

The first part of this page says how to use it. The second part explains how a window system works, with this one as the example.

## Starting and leaving

```
WIN              opens with the program manager
WIN file         opens this file as well
WIN CHART A.CSV  starts this program, found as at the prompt, with its arguments
```

Closing the window "Programs" ends WIN. Before that it asks about every text and picture that is not saved, and about programs that still run in terminals. `HELP WIN` shows the keys.

## The programs

| Program | What it does |
|---|---|
| Programs | Icons in four groups: the desktop programs, programs with windows of their own, the tools of `C:\BIN`, the samples. "Run" starts any command |
| Files | Drives C and H, folders, copy, cut and paste of files, rename, delete after a question. A double click opens a file by its type. Large files and folders are copied, moved and deleted while the other windows go on; the last row shows how far it is, and Esc stops it |
| Notes | A text up to 100,000 characters: open, save, find, cut, copy, paste, undo of one step. Line ends of the kind `\r\n` stay as they are |
| Calculator | Eight decimal digits, computed exactly and not with reals. A quotient is kept as a fraction while eight digits are enough for both parts, so 1/3×3 is 1, and the same number in balanced ternary below. Input in either form |
| Paint | A picture of 432 x 288 pixels in 21 colours: brush, line, box, ellipse, fill, rubber, four sizes. The right button takes a colour from the picture. The menu Picture changes light, contrast, size and number of colours, filters, turns and cuts out; Undo takes back one step |
| Clock | A clock with hands |
| Terminal | The shell and every text program. A program that draws graphics gets the whole screen until it ends |
| System | Memory, version, all programs, and a button that ends one |
| Colours | Desktop, titles, pattern, bell. Kept in `C:\WIN.INI` |
| Diagnostics | Tests every part of the machine and counts passes and errors per test. "Quick tests only" leaves the long ones out, "Round after round" goes on until you stop it. Until a test has run, its line says what it does; then it shows the result, and the first error stays on show. A round with errors ends with the first of them in sight. A double click switches a test on or off. Two tests take the whole screen for a moment. The tests are those of [`DIAG`](diag.md); the two that ask a person are left out here |

These are parts of WIN. The group "Extras" has others, which are processes of their own. Each has a help page (`HELP CHART`, or F1 in its window), and each runs at the prompt as well, with windows made of characters.

| Program | What it does |
|---|---|
| `CALENDAR` | A month at a glance and a list of notes for each day. Kept in `C:\CALENDAR.TXT` |
| `CARDS` | A card file: records with fields that you name, search, sort. At most 600 cards. The file is a `.CSV`, so `SHEET` and other computers can read it |
| `CHARMAP` | All characters that can be drawn, with their numbers, to copy. In WIN fewer than at the prompt |
| `CHART` | Reads a table from a `.CSV` file and draws lines, bars or a pie. At most 243 rows |
| `LOGIC` | Three switches and four ternary gates to connect. The wires show +, 0 and -, a map shows a gate in all 27 cases |
| `MUSIC` | Three voices, written on a grid, played and kept as a text. At most eight pages of 32 steps |
| `TASKS` | A list with three states: to do, unsure, done. Kept in `C:\TASKS.TXT` |
| `VIEW` | Shows `.PNG`, `.GIF`, `.BMP` and `.PIC` pictures, also as a slide show, changes them (light, contrast, filters, turning, size, fewer colours; up to nine steps back) and saves them as `.BMP` or `.PIC`. No `.JPG` ([why](../FUTURE.md)) |
| `WEB` | Shows web pages: [`BROWSE`](shell.md) with a window. Headings are bold, links coloured; the address is written in the first row. Pictures come when you click on them or with Ctrl+P, not before: each one tells a server that you read the page |

A double click in Files opens `.PIC` with Paint, `.PNG`, `.GIF` and `.BMP` with `VIEW`, `.MUS` with `MUSIC`, `.LGC` with `LOGIC`, `.HTM` with `WEB`. For tables, start `CHART` or `CARDS`, because a `.CSV` may be meant for either.

All windows share one clipboard, which holds text.

Not there: printing, drawing with the keyboard, text in pictures, moving files with the mouse.

## The modules

Each file does one thing and may be read alone. `win.h` lists what they know about each other.

| File | Job |
|---|---|
| `art/*.txt`, `art/icons.mjs` | Letters, icons and pointers as drawings made of characters. `node os/bin/win/art/make.mjs` turns them into `art.asm` |
| `loops.asm` | Copies rows of masks and colours, six pixels in one instruction |
| `screen.c` | Drawing inside one part of the screen, the mouse pointer, the colours |
| `event.c` | Waiting for keys, mouse, time and news from the terminals |
| `window.c` | The pile of windows, their frames, what must be painted, moving and sizing |
| `control.c` | Buttons, check boxes, choices, lists, fields, scroll bars |
| `menu.c`, `dialog.c`, `choose.c`, `clip.c` | Menus, questions, the box for choosing a file, the clipboard |
| `desktop.c` | What is behind the windows |
| `main.c` | Start and end, and which window gets an event |
| `jobs.c` | Copying, moving and deleting in a second thread |
| `manager.c`, `files.c`, `work.c`, `notes.c`, `calc.c`, `paint.c`, `clock.c`, `terminal.c`, `system.c`, `settings.c`, `diag.c` | The programs. `diag.c` starts `DIAG.EXE /T n` for one test after the other in a console without a window and reads the result from its page, so a test that crashes is counted as an error and WIN goes on |
| `guest.c`, `canvas.c` | Windows for programs that are not part of WIN, and the pictures in them |

The programs in this table are not processes. They are parts of WIN, each with a function that is called when something happens to its window. What runs in a terminal and the [guests](#guest-windows) are processes of their own.

## The path of a mouse click

You press the button of the mouse over "OK" in a window.

1. **The browser** calls `pressed` in `web/src/screen/ScreenView.tsx`. It works out the pixel of the machine under the mouse and sends place and buttons to the simulator.
2. **The mouse port.** The port holds only one state. When the button goes down and up faster than the machine looks, the simulator keeps the second change back until the first has been read, so that no click is lost. It puts them into the registers of the mouse: `PX`, `PY` and `BUTTONS` (ports 35, 34 and 38). The mouse chip pulls interrupt line 3.
3. **The processor** finishes its instruction, saves where it was and jumps to the handler of the kernel.
4. **The kernel**, `mouse_interrupt` in `os/kernel/kbd.c`, reads the ports. The screen belongs to a window manager, so the kernel notes the event for it. A change of a button is put into a short queue, so that a quick click is not lost while WIN is busy. Then it wakes WIN.
5. **WIN** was asleep in `dos_winwait()`. `next_event` in `event.c` asks for the mouse with `dos_mouse()`, compares it with the last state and finds: the left button is down and was not before. That is `E_DOWN`, or `E_DOUBLE` when the last press was less than 450 ms ago at the same place. The time is that of the press (`dos_mousetime()`), not the time at which WIN gets round to it.
6. **Which window?** `dispatch` in `main.c` calls `window_at(x, y)`, which goes through the pile from the top and takes the first frame around this point. `window_raise` brings it to the front. When a dialog is open and this is another window, the click ends here with a beep.
7. **Which part of it?** `part_at` tells title, menu bar, button of the title, edge or the area of the program. Here it is the area, so the place is counted from its corner from now on, and this window is remembered as `holder`: it gets every movement until the button is up, also outside of its frame.
8. **Which control?** `controls_mouse` in `control.c` looks through the buttons and lists of the window. It finds "OK", marks it as pressed and notes its rectangle as damaged. Nothing has been drawn yet.
9. **Painting.** No other event waits, so `next_event` calls `paint()`, and the button appears pressed in.
10. **The button goes up.** The same way again. The mouse is still over "OK", so the control calls `send(w, W_COMMAND, number, 0)`, which calls the function of the window. Only now something happens: the window does what "OK" means. If the mouse had been moved away before, nothing would.

## Only one thing at a time

The main loop is three lines: wait for an event, hand it to its window, again. No second event is looked at before the first is done, so no part of WIN ever finds another part half finished, and there are no locks.

The price: a window that computes for a second stops all others for that second. A real multitasking desktop gives each program a process and sends the events as messages. WIN does that for terminals, where the kernel does the work, and for guests.

Files can have work that takes much longer than a second. Since 2026-12-26 a **second thread** does it (`jobs.c`). Such work waits in a queue of at most nine. The thread draws nothing and touches no window. It only copies and deletes, counts what it has done, and says at the end "over". The main loop looks at these few numbers five times a second, writes them into the last row of Files, and reads the folders again when all is done. If a question is open just then, it waits, because the question may be about a file in the list. A file that is stopped half way is taken back, and a name that waits in the queue counts as used, so nothing is replaced without a question. What is left for the main loop is short: the longest is filling a large area in Paint, 600 ms.

**Keys are not lost** while a program is busy. The keyboard has the second highest interrupt line, right after the timer, so the kernel always gets a key. Then it has to wait somewhere: 270 events in WIN for each guest, 81 keys in the kernel, 243 in the keyboard. When one place is full, the one before it waits. WIN also takes no keys for a question that has just been answered, because they are meant for what comes after it. Only when a program takes nothing for five seconds and all is full, WIN gives up its keys, so that Alt+F4 gets through.

A dialog runs the same loop once more inside (`dialog_run`), until it has its answer. Clocks and terminals go on meanwhile.

## Nobody draws when he likes

A window never draws by itself. It says "this part of me is no longer right" with `window_part()`, and the rectangle goes into a list of at most 12 damaged places. Two rectangles become one when that costs few extra pixels.

When no event waits, `paint()` takes the list. For each rectangle it goes from the front window to the back. The first window that touches the rectangle paints the common part. What is left over is cut into up to four smaller rectangles, and these go to the next window, and at last to the desktop. This has three good effects:

- Each pixel is painted once, by the window it belongs to. A window in the back cannot spoil one in front.
- Ten changes between two pictures cost one painting.
- A window needs no copy of what it covers. When it goes away, its place is damaged, and those behind it paint themselves again. A copy of each window would take 105,000 trytes for a full screen.

The function of the window gets `W_PAINT` and draws everything as if it were alone. The functions of `screen.c` cut away what lies outside of the part. To save time a program asks `is_visible()` before it draws something large.

**No flicker.** If the paper were painted first and the letters after it, the eye would see an empty field for a moment. Therefore a small part is drawn in rows 684 to 758 of the video memory. They lie below the picture and are never shown. Then the finished part is copied. Parts larger than 45,000 pixels are painted directly, because the copy would take longer than it helps.

**Moving and scrolling** copy pixels that are already right. Only the strip that comes into view is painted. Frames begin at a multiple of 3, because one tryte holds three pixels: whole trytes can be copied without shifting trits.

**The pointer** is the last thing drawn. The pixels below it are kept and put back before anything there is painted.

## Six pixels in one instruction

A pixel has three trits: red, green and blue, each off, half or full. A tryte holds three pixels and a word holds six.

A letter is kept as a mask: a word with 1 in every trit where the letter has ink and 0 elsewhere. The instruction `MSK` multiplies trit by trit, so `mask * colour` is the ink of six pixels at once. The paper under the letter is taken away in the same way: `paper - mask * paper + mask * ink`.

27 colours are few. The palette helps: six numbers that text programs hardly use are mixed anew for faces of buttons, shadows, titles and the desktop. That is why changing the colour of the desktop takes no painting at all, and why Paint has 21 colours and not 27. When WIN ends or another screen is shown, the kernel puts the old palette back.

## Terminals

A terminal is a window of the kernel, exactly as in `DESK`: the program in it writes into a text page of 80 x 25 cells and notices nothing. The kernel tells WIN "there is output" at most every few hundredths of a second. WIN compares the page with what it has drawn and paints the cells that are different. Keys go the other way, through `dos_wintype()`.

There is only one picture memory. When a program in a terminal wants to show graphics, the kernel lets WIN finish the part it is painting and gives the memory to the program. When the program is done, WIN hears that its picture is spoiled and paints everything again.

| Call | What it is for |
|---|---|
| `dos_winmouse(window, info)` | gives the mouse to the program in a window, in its cells |
| `dos_picture()` | 1 while the picture memory belongs to us. Asked before each part is painted |
| `dos_wintype(window, key)` | a key for the program in a window; 0 when its queue is full |

The other calls are those of `DESK`: [desk.md](desk.md).

## Guest windows

`CHART` and the other programs of the group "Extras" are not parts of WIN. Each is a process with memory of its own, written with the library `<gui.h>`. WIN calls them guests.

**How they talk.** The program says "a button here, with this text" and WIN says "the button was clicked". Both write such records into a page of memory that belongs to neither alone: the page of a console that no window shows. There are two rings, one for each direction. The writer of a ring moves only its own index, so no lock is needed. The exact rules are in [spec 11](../spec/11-guest-windows.md).

**Who draws.** WIN alone. It keeps the buttons, the lists and a picture of each canvas, and paints them when they come into view. A guest that computes for a minute can still be moved, covered and uncovered.

**What a bad guest can do.** Little. WIN copies each record before it looks at it and checks every number. It never waits for a guest, spends at most 50 ms at a time on its requests, and ends one that sends nonsense or wants more than 200,000 trytes. When a guest crashes, its windows go away and the others stay. A program inside WIN that made the same mistake would take the whole desktop with it.

**How WIN knows them.** `gui_start` leaves a mark in the header of the `.EXE`. In Programs, in Files and with "Run", WIN reads the mark and opens no terminal. From the prompt of a terminal it works too: the program finds `GUI=WIN` in its environment and gets a window on the desktop, while its `printf` still goes to the terminal.

**A program of your own** appears in the group "Extras" as soon as its `.EXE` lies in `C:\BIN`. How to write one: [writing-programs.md](writing-programs.md#7-programs-with-windows).

Known limits: at most nine programs and terminals at a time, together; text only in the clipboard; the size of a window can only be changed when the program allows it.

## Files are never lost

- A file is written under another name first and takes the place of the old one when it is complete ([file-system.md](file-system.md)). On a full disk the old file stays, a message says why, and the text or picture is still in its window.
- A read-only file is not overwritten and not deleted.
- Closing a window or WIN asks when something is not saved. Esc always means "do nothing".
- Ended from another screen with `KILL`, WIN has no chance to ask: what was not saved is gone. The screen and all memory come back in any case, because the kernel cleans up and not WIN.

## Formats

`C:\WIN.INI` is a text: `DESKTOP=`, `TITLE=`, `PATTERN=` and `BELL=` with a number each. A number that does not exist counts as 0.

A picture `.PIC`: six trytes `P`, `I`, `C`, 1, width, height, and then the rows from top to bottom, three pixels in a tryte with the left pixel in the lowest trits. Each row begins with a new tryte. A picture of Paint has 41,478 trytes. On drive H a `.PIC` takes two bytes per tryte, like an `.EXE`.

## How fast

Measured at 5 MHz with the fast engine, from the event until WIN waits again:

| What | Time |
|---|---|
| Start, with loading from the disk | about 400 ms |
| Open Files | 190 ms |
| Open Notes | 260 ms |
| Open a terminal | 120 ms |
| A letter typed in Notes | 20 to 30 ms |
| A line further down in Notes | 35 ms |
| Moving a window, when the button goes up | 20 to 190 ms, depending on what comes into view |
| Fill an empty picture in Paint | 600 ms |
| Doing nothing | 3.5 % of the processor |

Pictures of 432 x 288 points, measured the same way (`IMAGE` at the prompt, `WEB`): reading a PNG 5.6 s for a drawing, 9 s for a soft photo, 15 s for noise; a GIF about 2.5 s, a BMP 5 s. On top of that: blur 1.5 s, sharpen or edges 3.6 s, 27 colours 3.6 s, a quarter turn 0.8 s, saving 1 s. `VIEW`, `WEB` and Paint use the same functions. Esc stops a picture that `WEB` or `BROWSE` is reading.

In Paint the filters work on what is there: the 21 colours of the picture, already mixed. Several changes one after the other add up in the pattern. For a photo, make them in `VIEW` or with `IMAGE` first, where all colours are still there, and open the result in Paint.

While a window is moved only its outline follows the mouse. Painting the whole window at every step would lag behind the hand at this clock.

## Writing another program for WIN

In most cases a guest is the better choice: a mistake in it cannot stop WIN, and it runs at the prompt as well. For a part of WIN itself, copy `clock.c`. A program needs a function for its events, a struct with its data, and an `open` function that calls `window_open()`. Add it to the table in `manager.c` and to `win.h`. Two rules: do not draw outside of `W_PAINT`, and give the memory back at `W_GONE`. `W_FOCUS` may come before `window_open()` has returned.

The tests in `tests/TernarySim.SystemImage.Tests/Win` start the whole system, move the mouse, press keys and read the words in the picture by comparing the pixels with the drawings of the letters.
