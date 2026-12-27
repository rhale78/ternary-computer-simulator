# DESK and FILES: windows and the file manager

`DESK.EXE` is the window manager of TernDOS. It puts up to nine programs on the screen at once, each in a window with a title and a border. `FILES.EXE` is the file manager: it shows a folder and copies, moves, renames, deletes and opens what is in it. FILES works on a whole screen and in a window of DESK. Both live in `C:\BIN`, and both are written in Tern C (`os/bin/desk/`, `os/bin/files/`).

This page says how to use them with the keyboard and the mouse, how the kernel makes windows possible, how to write a program that behaves in a window, and what the limits are. Output blocks were pasted from runs of `tern run` on a disk built with `tern build os`. The mouse cannot be driven by `tern run` (it types text and nothing else), so the mouse sections come from the source code and its tests, not from a run.

For windows with pixels, icons and menus there is `WIN`: [win.md](win.md).

## Starting

```
DESK              opens with one terminal window
DESK command      opens with this command in a window
FILES [folder]    shows the folder, or the current one
```

`DESK` with a command runs it through the shell (`COMMAND /C command`), so pipes, built-in commands and batch files work. The window is named after the command line.

```
tern run sys/disk.tfs --type "DESK" --seconds 12
```

```
  Programs   Window  │ 1 Terminal                                         04:43
                                        ·
  1 Terminal                                                     ↓  ↑  ×
 │C:\>                                                                  │
 │                                                                      │
 (shortened)
 └──────────────────────────────────────────────────────────────────────┘
                     · ·               · ·               · ·
                    · · ·             · · ·             · · ·
                   ·     ·           ·     ·           ·     ·
                  · ·   · ·         · ·   · ·         · ·   · ·
 F12 Menu   Alt with  F6 Next  F7 Move  F8 Size  F9 Hide  F10 Large  F12 Close
```

The first row is the bar: two menus, a button for each window (number and name), and the clock. The last row names the keys. The dotted pattern on the desktop is Pascal's triangle counted in balanced ternary; zeros stay dark (the About box says so). A window may cover the last row.

DESK refuses to start in three cases, and says why:

| Message | Cause |
|---|---|
| `DESK is running already. Press F12 for its menu.` | you started it from inside one of its own windows (console 3 or higher) |
| `DESK needs a screen of its own: not in the background, and only once.` | another window manager runs on this screen, or DESK was started in the background (error -5) |
| `All nine windows are in use by a desktop on another screen.` | error -12 |

Any other error prints `There is not enough memory for a desktop.` When DESK ends, the kernel closes all its windows, clears the screen and gives back its colours and cursor. `Alt+F1` to `Alt+F3` still switch between the three screens; a desktop belongs to one screen.

## Keys in DESK

The kernel hands DESK only the keys in the table. All other keys go to the program in the window on top.

| Key | What it does |
|---|---|
| F12 | open the Programs menu |
| Alt+F6, Alt+Tab | the window at the bottom comes to the top |
| Shift with these | the window on top goes to the bottom |
| Alt+1 to Alt+9 | the window with that number comes to the top, also when it is hidden |
| Alt+F7 | move the window with the arrow keys |
| Alt+F8 | change its size with the arrow keys |
| Alt+F9 | hide the window; its number in the bar brings it back |
| Alt+F10 | large (the whole screen below the bar) and back |
| Alt+Enter | the whole screen, with no bar and no border, and back |
| Alt+F12, Alt+F4 | close the window |

`Alt+F4` is not in `HELP DESK`; the code reserves it as a second close key, and the source comment says a browser may keep it for itself.

While a window is being moved or sized, the last row shows `Move:  Arrows move it, with Ctrl faster   Enter done   Esc back`. Arrow keys move one cell; with Ctrl or Shift a step is six columns, and three rows for up and down. Esc puts the window back where it was. Only a normal window (one with a border) can be moved or sized.

Alt+F6 skips hidden windows. When only one window or none is visible, it brings back the first hidden one it finds.

### Menus

| Programs | | Window | |
|---|---|---|---|
| Terminal | a shell, 70 x 16 | Next | Alt+F6 |
| Editor | `EDIT`, in a large window | Move | Alt+F7 |
| Files | `FILES`, 76 x 19 | Size | Alt+F8 |
| Tools | list of `C:\BIN\*.EXE` | Hide | Alt+F9 |
| Samples | list of `C:\SAMPLES\*.EXE` | Large, and back | Alt+F10 |
| Run a command... | a box with a line to type | Whole screen, and back | Alt+Enter |
| About DESK | memory and process count | Close | Alt+F12 |
| Leave DESK | ends DESK | Arrange all | |

A letter that is marked in a menu (the underlined one) chooses that line. Lines that do not apply are dim: Move and Size need a normal window; the others in the Window menu need a window. The Tools and Samples lists hold up to 81 programs, sorted by name, without `DESK` itself. `EDIT`, `MAZE`, `SCALE` and `TICTAC` open in a large window (they draw a whole screen); everything else opens normal, 76 columns by 19 rows. A sample starts with its own folder as the current directory, because some of them look for files there.

Each new window is placed a little to the right of and below the one before, in steps that repeat every five windows (`set_up` in `window.c`). A window never gets more than 78 columns or 22 rows.

**Arrange all** puts the visible windows side by side with borders: 1 across for one window, 2 across for two to four, 3 across for five or more, as many rows as are needed.

**Run a command** asks for a line (50 cells wide, it scrolls) and starts it as DESK does with an argument. The old line comes back selected; typing replaces it.

**Leave DESK** asks first when a program other than an idle shell still runs: `A program is still running. It will be ended, and what it has not saved is lost.` with `Leave` and `Stay`.

### What a window shows

The title holds the number and the name the window was opened for. When a program other than `COMMAND` runs in a terminal, the title reads `Terminal: NAME`. At the end of the title are three buttons: hide, large, close.

A window whose program has ended keeps what it printed. Its lower border says `Ended. Enter closes.` (or `Ended with code n. Enter closes.` when the code is not 0 and the window is wide enough). Enter, Esc or Space closes it. There are two exceptions: a terminal closes at once when its shell ends, and so does any window whose page is blank (a program that draws its own screen leaves nothing behind). A run showing this:

```
tern run sys/disk.tfs --type "DESK VER" --seconds 15
```

```
  Programs   Window  │ 1 VER                                              04:43
                                        ·
  1 VER                                                                ↓  ↑  ×
 │TernDOS 1.0 on a TERN-1: T18 processor, 18-trit words, balanced ternary     │
 │                                                                            │
 (shortened)
 └─ Ended. Enter closes. ─────────────────────────────────────────────────────┘
```

Closing a window in which a program still runs asks `NAME is still running in window n. Closing ends it. What it has not saved is lost.` with `Close` and `Keep`. An idle shell closes without a question.

## Mouse in DESK

| Where | Action | Result |
|---|---|---|
| title of a normal window | pull | move it |
| title | double click | large |
| lower border or right border | pull | change the size |
| the arrows and the cross at the end of a title | click | hide, large (or back to normal), close |
| bar, a menu name | click | open the menu |
| bar, a window button | click | bring that window to the top; click the top window's button to hide it |
| bar, buttons at the right end | click | the same three buttons, for a large window |
| last row, a key such as `F7 Move` | click | the same as the key |
| text of the top window | any | goes to the program in it, in the coordinates of the window |
| any other window | click | brings it to the top; the click is not passed on |

A window may stick out of the screen, but at least part of its title stays visible. The least size is 16 columns by 3 rows. While a corner is pulled, the title shows `cols x rows`; the program is told the new size only when the button goes up. Two clicks count as a double click when they are less than 450 ms apart, on the same cell.

## FILES

FILES shows one folder. Folders come first, then files, each part sorted by name; a row `..` leads up unless the folder is a drive root. Columns are name, size in trytes and date and time of the last change; below 50 columns the time is left out. A path is at the top and the free space of the drive on the right.

```
tern run sys/disk.tfs --type "DESK FILES C:\SAMPLES" --seconds 15
```

```
  Programs   Window  │ 1 FILES                                            04:43
                                        ·
  1 FILES C:\SAMPLES                                                   ↓  ↑  ×
 │ C:\SAMPLES                                          12,510,369 trytes free │
 │ Name                     Size   Changed                                    │
 │ ..                         up                                              │
 │ ADDER.C                 2,093   2026-12-24  01:40                          │
 (shortened)
 │ F2 Name F3 View F4 Edit F5 Copy F6 Move F7 New F8 Delete F9 Drive Esc End  │
 └────────────────────────────────────────────────────────────────────────────┘
```

### Keys in FILES

| Key | What it does |
|---|---|
| Up, Down, PgUp, PgDn, Home, End | move the bar |
| a letter or digit | the next name that begins with it |
| Enter | open: a folder is entered, `.EXE` and `.BAT` run, a text opens in `EDIT`, anything else gets a message |
| Backspace | one folder up; the bar stands on the folder you came from |
| F1 | a list of keys |
| F2 | give a new name |
| F3 | view a text |
| F4 | edit with `EDIT` |
| F5 | copy, also whole folders |
| F6 | move |
| F7 | new folder |
| F8, Del | delete; a folder goes with everything in it |
| F9 | switch between drive C and drive H |
| Ctrl+R | read the folder again |
| Esc | end |

The row of keys at the bottom shrinks when the window is narrow: below 74 columns it shows `F1 Keys  Enter Open  Esc End`, below 32 `F1 Keys Esc End`. FILES follows the size of its window while it is being changed.

A name is a file or folder of at most 16 characters (the size of the `name` field in `files.h`). A text is any file whose first 243 trytes hold no control character except line feed, carriage return and tab.

Nothing is replaced or deleted without a question:

| Action | Question |
|---|---|
| copy or move onto a name that exists | `Replace` or `Keep`. The old file keeps its name until the new one is complete and takes its place in one step. So it is still there when the disk is full, when the source cannot be read or is in use, and after a power cut. A folder does not replace a file |
| delete | `Delete` or `Keep`; for a folder with contents: `Delete the folder NAME and everything in it?` |
| copy a folder into itself | refused: `A folder cannot go into itself.` |
| copy a file onto itself | refused: `That is the same file. Give it another name.` |
| a name with a folder part for rename or new folder | error `E_INVALID` |

A copy of a file reads and writes in pieces of 7,290 trytes (ten sectors). When a copy fails half way, nothing of it stays. A file that is replaced keeps its old content until the copy is complete, on both drives.

### Viewing a text (F3)

The viewer reads the file into memory, up to 200,000 trytes, and shows it without changing it. A tab is shown as spaces to the next multiple of 8; other control characters show as a dot. The top row names the file and, when the screen is wider than 60 columns, `lines a-b of n`.

| Key | What it does |
|---|---|
| Up, Down, Enter | one line |
| PgUp, PgDn, Space | one page less one line |
| Home, End | top, bottom |
| Left, Right | move sideways by 8 columns, for long lines |
| F3, Esc | back |

### Mouse in FILES

A click chooses a row, a double click opens it (two clicks within 450 ms on the same cell), the wheel scrolls three rows, and a click on a key name in the last row (`F5 Copy`) does what the key does.

### Opening programs

On a whole screen, FILES closes its screen, runs the program and waits for it; after a program that is not `EDIT` it asks for a key (`Press a key to go back to FILES.`) so that you can read what it printed. In a window of DESK, FILES opens a new window of its own with `winopen`, starts the program there, and goes on at once. DESK finds the new window and takes it over (it is called "adopting" in `window_adopt`). A text opens in a window of 80 x 24 (large) and a program in a window of 76 x 19. A batch file runs through the shell. After a program, FILES reads the folder again, in case the program changed something.

## How windows work in the kernel

The kernel has three screens (consoles 0 to 2) and nine more consoles for windows (3 to 11). A window console is like a screen console except that its text page, 80 x 25 cells, lies in ordinary memory instead of video memory. Only a part of it, 1 to 80 columns and 1 to 25 rows, is visible. The kernel code is `os/kernel/window.c`; the system calls (numbers 46 to 51 and `winwait`) are in [system-calls.md](system-calls.md), and `docs/spec/04-os.md` describes them.

| Call | What it does |
|---|---|
| `dos_winopen(cols, rows)` | makes a window and returns its number (3 to 11). The first program on a screen that calls it becomes the window manager of that screen |
| `dos_winclose(n)` | ends the programs in it and frees the page |
| `dos_winsize(n, cols, rows)` | changes the visible size; text moves up as far as needed to keep the cursor row |
| `dos_winfocus(n, col, row)` | says which window gets the keys and where its first cell is on the screen; 0 for none |
| `dos_winkeys(keys, count)` | up to 27 keys (`WIN_KEY(code, mods)`) that always go to the manager |
| `dos_wininfo(n, buf, patience)` | page address, size, cursor, which rows were printed since the last call, the pid and name of the front program, whether it waits for a key, whether it is full screen or draws graphics |
| `dos_winwait(ms)` | sleeps until there is news; returns flags |

The flags of `winwait` are sums: 1 a key or the mouse, 3 output in a window, 9 a window or program started or ended, 27 another program wrote to the manager's screen (`WIN_INPUT`, `WIN_OUTPUT`, `WIN_CHANGE`, `WIN_SPOILED` in `os/lib/sys.h`). A negative result means DESK is being ended; DESK then leaves.

The pieces fit like this:

1. DESK opens one window to become the manager and closes it again. It reserves its keys with `winkeys`: F12, Alt+Tab, Alt+F4, Alt+F6 to Alt+F10, Alt+F12, Alt+Enter, Alt+1 to Alt+9, and the Shift forms of Alt+Tab and Alt+F6. That is 21 of the 27 allowed.
2. To start a program in a window, DESK calls `spawn_with(path, argv, SPAWN_ON(n), NULL)`. The flag adds `3 * n` to the spawn mode. The program gets fresh handles for that console and runs in its foreground. It does not know it is in a window.
3. DESK sleeps in `winwait`. When there is news, it calls `wininfo` for each window and copies the rows that were printed to its own screen (`paint_text`). The kernel reports printed rows at most every 20 to 30 ms.
4. Keys and the mouse go straight to the program in the focus window, not through DESK. DESK sees only its reserved keys, and the mouse when it is outside the text of the window with the focus, or when no window has the focus. The mouse goes to the program in the coordinates of its window, and stays with that program while a button is held.
5. Ctrl+C and Alt+F1 to Alt+F3 work as always; Ctrl+C ends the program in the focus window, not DESK.
6. A program that does not read its 81 queued keys for half a second has newly typed keys dropped, so that the keys of the manager still arrive.

DESK paints only the cells that changed. It keeps a picture of the desktop (`scenery`) and a list of damaged rectangles; menus and boxes have a picture of their own on top. The inner loops are in `blit.asm`.

The kernel limits a screen to one window manager. A second `winopen` from another program gets -5 (`E_DENIED`), and so does one from a background program. A program in a window may open another window, for a program it is about to start (this is how FILES works); the window belongs to the manager, which learns of it through the `WIN_CHANGE` flag. Until a program was started there, the opener may close it again, and it closes itself when the opener ends.

When the manager ends, for any reason (killed, crashed, `Leave DESK`), all its windows are closed and the programs in them are ended.

The manager paints a window from its text page. So when the opener takes back a window that the manager still shows, the page is not freed at once: it stays until the manager has asked about the window (`dos_wininfo` or `dos_winclose`) and has heard `E_NOTFOUND`, or until the manager ends (`UNNOTICED` in `window.c`). Otherwise the manager would read memory that the page guard no longer lets it use.

## Writing a program that behaves in a window

A program that only prints text needs nothing. These rules matter for full-screen programs.

1. **Ask for the size and do not assume 80 x 25.** `dos_coninfo` returns the visible size, and `con_open()` in `conio.h` stores it in `con`. The size can change while the program runs. `dos_readkey(KEY_OR_MOUSE)` returns 0 when the mouse did something or the size changed; then call `dos_coninfo` again. FILES does exactly this (`size_changed` in `os/bin/files/main.c`).
2. **Rows of the page are 80 cells apart** whatever the visible width, when a program writes straight into its page. `conio.h` takes care of this.
3. **Use the keys that are not reserved.** The keys listed above never reach the program while DESK runs. Do not rely on F12, Alt+F6 to Alt+F10, Alt+Enter or Alt+1 to Alt+9.
4. **Read your keys.** A program that never reads loses typed keys after half a second.
5. **Mouse coordinates are those of the window.** `dos_mouse` gives column and row relative to the first cell of the window.
6. **Graphics take the whole screen.** A program that calls `dos_setmode(1)` in a window gets the whole screen, all keys and the mouse until it goes back to text or ends. DESK sleeps meanwhile. Use `setmode(0)` before exit.
7. **Do not start a desktop of your own.** Only one window manager per screen.
8. **Leave a result worth reading.** When your program ends with something on its page, DESK keeps the window with `Ended. Enter closes.`; with a blank page it closes at once.

A small program that reports what it sees:

```
#include <stdio.h>
#include <dos.h>

int main(void)
{
    struct coninfo here;
    dos_coninfo(&here);
    printf("console %d, %d columns, %d rows\n", here.console, here.cols, here.rows);
    return 0;
}
```

Compiled with `tern cc SIZE.C -o SIZE.EXE` (2,373 trytes) and run on the screen and in a DESK window:

```
console 0, 80 columns, 25 rows
```

```
console 3, 76 columns, 19 rows
```

The first is from a run at the prompt; the second from `DESK H:\SIZE`, the first window of DESK getting console 3.

## Limits

| What | Limit | Where |
|---|---|---|
| windows at once | 9 (consoles 3 to 11); the 10th gets a box `There are nine windows already. Close one of them first.` | `NWIN` in `os/kernel/kernel.h` |
| window managers per screen | 1 | `os/kernel/window.c` |
| size of a window | 1 to 80 columns, 1 to 25 rows; DESK allows 16 x 3 at the least | `mouse.c` |
| first size of a terminal | 70 x 16; other programs 76 x 19; at most 78 x 22 | `program.c`, `window.c` |
| reserved keys | 27 at most; DESK uses 21 | `dos_winkeys` |
| programs in the Tools and Samples lists | 81 each | `MOST_PROGRAMS` in `program.c` |
| a graphics program | whole screen; no windows meanwhile | kernel |
| queued keys per console | 81 | kernel |
| name in FILES | 16 characters | `files.h` |
| text in the viewer | 200,000 trytes | `LARGEST` in `view.c` |
| FILES stack | 19,683 trytes, because a folder is copied by a function that calls itself | `main.c` |
| drive H in FILES | only when `tern run` has `--share` | host bridge |
| memory | each window has a text page of 80 x 25 cells in ordinary memory; the page guard protects one program from another, but the manager may read the pages of its windows (see [kernel.md](kernel.md), "Memory protection") | kernel |

## Differences from the specification

| Place | The spec or the help says | The code does |
|---|---|---|
| `HELP DESK` | Alt+F12 closes | Alt+F4 closes too |
| `HELP FILES` | `A letter` goes to the next name | it also takes a digit or any printable character except space |
| `docs/spec/04-os.md` | a second window manager gets -5 | DESK turns -5 into its message about a screen of its own, and -12 into the nine-windows message |

## Where to read next

| You want to | Read |
|---|---|
| write a program | [writing-programs.md](writing-programs.md) |
| know what each `dos_` call is | [system-calls.md](system-calls.md) |
| change the kernel | [kernel.md](kernel.md) |
| know the shell | [shell.md](shell.md) |
