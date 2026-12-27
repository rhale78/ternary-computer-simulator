# 10. WIN and DESK: windows

**Level:** Start for "Your first minutes", School for the rest.
**You need:** [chapter 1](01-start-the-machine.md). A mouse helps; every task has a keyboard way too.

TernDOS has two window systems. **WIN** draws pictures: windows, icons, menus and a mouse pointer, in fine graphics. **DESK** is made of text: the same idea with characters. Both let you run several programs at once, each in its own window. This chapter is a user manual, with tasks. How a window system works inside is in [Part 5](../5-inside/README.md).

This is the desktop, with the window Programs open on it:

![The desktop of WIN with a window of icons: files, notes, calculator, paint, clock and others.](../../pictures/desktop.png)

*Figure 1: WIN. The text screen of DESK is shown further below.*

## Your first minutes with WIN

Type:

```
C:\>WIN
```

The screen turns into a desktop with one window, **Programs**. It has icons in four groups: **Desktop** (the programs of WIN itself), **Extras** (a calendar, a card file, charts, music and more, each a program of its own), **Tools** (the programs of `C:\BIN`), **Samples** (the programs of `C:\SAMPLES`). Double-click an icon to open it, or move with the Tab key and press Enter.

| Do | What happens |
|---|---|
| double-click, or Enter | opens the program |
| drag a title bar | moves the window |
| drag an edge or corner | changes its size |
| the three buttons at the right of a title | make an icon, large, close |
| the box at the left of a title, or Alt+F5 | a menu of the window |
| F12 | the program manager (the window Programs) |
| Alt+F6, Alt+Tab | next window; with Shift the one before |
| Alt+F7, Alt+F8 | move, change size with the arrow keys |
| Alt+F9, Alt+F10 | make an icon, large and back |
| Alt+F12 | close; asks first when something is not saved |
| F10 | the menu bar of the window. `Alt+` a letter opens the menu or presses the button whose letter is underlined |
| Ctrl+C, Ctrl+X, Ctrl+V | copy, cut, paste. All windows share one clipboard (text) |

`WIN file` starts WIN with that file opened as well. **Closing the window Programs ends WIN.** Before it does, WIN asks about every text and picture that is not saved, and about programs that still run in a terminal. `HELP WIN` shows these keys.

## The programs of WIN

| Program | For | Section |
|---|---|---|
| Files | folders and files | below |
| Notes | texts | below |
| Calculator | decimal and balanced ternary arithmetic | below |
| Paint | drawing | below |
| Clock | an analogue clock | below |
| Terminal | the shell and every text program | below |
| System | memory, programs, version | below |
| Colours | looks of the desktop | below |
| Diagnostics | tests of the whole machine | [Diagnostics](#diagnostics) |

### Files: copy a text from drive C to drive H

1. Open **Files**. It shows drive C. Choose a folder with a double click; the path is at the top.
2. Click `README.TXT` in `C:\`. In the **Edit** menu choose **Copy the file** (Ctrl+C).
3. Switch to drive H (the shared folder of your real computer): use the drive control of the window, or open a **Second window** from the **View** menu and show H there.
4. In the window of H, choose **Paste it here** (Ctrl+V). If a file of that name is there, WIN asks: **Replace**, **New name**, **Cancel**. A new drive H already has a small `README.TXT` of its own, so the first time it does ask: choose **New name** and type `COPY.TXT`.
5. Check on your real computer: `COPY.TXT` is now in `data/share`.

Other things Files can do (File menu): **Open** (Enter): a program starts, a text opens in Notes, a picture in Paint; anything else says *This is not a program, not a text and not a picture, so WIN cannot show it.* **Rename** (F2), **Delete** (Del; asks first, with **Delete** and **Keep**), **New folder** (F7), **Read again** (F5), **Second window**. A folder cannot be pasted into itself.

### Notes: write and save a text

1. Open **Notes**. Type a few lines.
2. **File, Save** (Ctrl+S). The first time, a box asks for the file: choose a folder and type a name, for example `LETTER.TXT`.
3. Make a change, then **File, Close**. Notes asks **Save**, **Don't save** or **Cancel**.
4. **Search, Find** (Ctrl+F) finds text. If it is not there: *This text is not here.*

Notes takes up to 100,000 characters (a bigger file is refused with that message). Undo takes back one step (Ctrl+Z). A file with the line ends `\r\n` keeps them. **Not there:** printing, text in different fonts or colours.

**A file is never lost.** WIN writes a new file under another name first and gives it the old name when it is complete. If the disk is full, the old file stays, a message says why, and the text is still in the window.

### Calculator: the same sum in two ways

1. Open **Calculator**. It shows eight digits. Two choices at the top: **Decimal** (the default) and **Ternary**.
2. Press `1`, `÷`, `3`, `×`, `3`, `=`. The answer is `1`, not `0.9999999`. The calculator keeps a quotient as a *fraction* as long as eight digits are enough for both parts, so 1/3 × 3 is exactly 1.
3. Choose **Ternary** and press `1`, `T`, `0`. (The key `T` is the digit minus one; `+/-` changes the sign.) That is 9 - 3 = 6. The calculator shows a number in both forms; check that the other one says 6.
4. The edit menu has **Copy** and **Paste**: you can copy a result into Notes.

Buttons: `C` clears, `Back` removes the last digit, `+/-` changes the sign, `.` is the point (decimal only: in Ternary it is grey, like the digits 2 to 9), `=` calculates. Enter means `=`. Input can be in either form; the same number is shown in the other form below.

### Paint

1. Open **Paint**. The picture is 432 × 288 pixels in 21 colours.
2. The **Tools** menu has Brush (`B`), Line (`L`), Box, Filled box, Ellipse (`E`), Filled ellipse (`I`), Fill (`F`), Rubber (`R`); the same menu has the sizes 1, 3, 5, 9 pixels (keys `1`, `3`, `5`, `9`).
3. Click a colour in the palette. Draw with the left button. **The right button takes a colour from the picture.**
4. **Edit, Undo** (Ctrl+Z) takes back one step. **Clear the picture** empties it.
5. **File, Save** writes a `.PIC` file: six trytes `P I C 1 width height`, then the rows (3 pixels per tryte). A picture of Paint is 41,478 trytes.
6. The menu **Picture** works on what you see: lighter or darker, more or less contrast, a new size, fewer colours, blur, sharpen, edges, turn and mirror, and cutting out a part. **Undo** takes back one step.

Paint has 21 colours, and a photograph has thousands. So Paint is not the best place to change a photograph: let `VIEW` or `IMAGE` do the changes first, while all the colours are still there, and open the result in Paint ([chapter 9e](programs/win-extras.md#view) and [IMAGE](programs/win-extras.md#image)). A double click on a `.PNG`, `.GIF` or `.BMP` in Files opens `VIEW`; a `.PIC` opens Paint.

Fill does not work on a shape that is too fine to be filled at once; it says so, and you fill again where something is left.

### Clock, Terminal, System, Colours

* **Clock:** a clock with hands.
* **Terminal:** the shell in a window, as at the prompt. Every text program runs in it (`EDIT`, `CC`, `DIR` ...). A program that draws graphics gets the whole screen until it ends; then WIN paints everything again. You can open several terminals.
* **System:** a list of programs with state, pid, screen and size, memory, version, and a button **End program** (asks: **End it** or **Keep it**). Programs ended this way get no chance to save.
* **Colours:** a dialog with three lists, **Desktop**, **Titles** and **Pattern** (Plain, Dots, Threads, Carpet, Bricks, Waves) and the check box **Sound with warnings**. OK saves it in `C:\WIN.INI`. A changed colour of the desktop takes no repainting at all: WIN changes six entries of the palette.

`C:\WIN.INI` is a short text: a `REM` line, then `DESKTOP=`, `TITLE=`, `PATTERN=` and `BELL=` with a number each. A number that does not exist counts as 0.

## DESK: windows made of text

`DESK` looks like WIN made of letters. This is the real screen after typing `DESK`:

```
  Programs   Window  │ 1 Terminal                                         20:10
                                        ·
  1 Terminal                                                     ↓  ↑  ×
 │C:\>                                                                  │
 │                                                                      │
 │                                                                      │
 ...
 └──────────────────────────────────────────────────────────────────────┘
                     · ·               · ·               · ·
                    · · ·             · · ·             · · ·
                   ·     ·           ·     ·           ·     ·
                  · ·   · ·         · ·   · ·         · ·   · ·
 F12 Menu   Alt with  F6 Next  F7 Move  F8 Size  F9 Hide  F10 Large  F12 Close
```

(The middle rows, all empty, are left out. The dotted background is the desktop pattern; the clock at the top right is the time of day.) Each window runs a program of its own, usually the shell. **F12** opens a menu: a terminal, the editor, files, tools, samples, any command. The window keys are the same as in WIN, plus **Alt+1** to **Alt+9** for the window with that number even when it is hidden, and **Alt+Enter** for the whole screen. `DESK command` opens with that command in a window. "Leave DESK" is in the menu. Alt+F1 to Alt+F3 still switch between the three screens.

Both window systems run on the same kernel feature, **consoles**: each window is a console that does not know it is in a window. [Part 5](../5-inside/README.md) shows how.

## Diagnostics

This is the window version of `DIAG`: every test of the machine on a line, with the number of passes and errors. **Quick tests only** leaves the long ones out, **Round after round** goes on until you stop it. Before a test has run, its line says what the test does; afterwards it shows the result, and the first error stays on show. A double click switches a test on or off. Two tests take the whole screen for a moment: they draw pictures. The tests are those of `DIAG` ([chapter 8](programs/system-tools.md#diag)).

## Exercises

1. In Paint, draw a house with a box and a line, fill the wall, save it as `HOUSE.PIC` on drive H, and open it again from Files.
2. In the Calculator in ternary mode, type `1`, `T`, `1`. Work out by hand which number that is, then check it against the display.
3. Start `WIN`, open two Terminals, start `LIFE` in one and `PS` in the other. What does the second show?
4. Change the desktop to a pattern you like. Which file keeps your choice? Look at it with `TYPE C:\WIN.INI` after leaving WIN.
5. Open Notes, type a line, and close with Alt+F12. What does WIN ask you?

## Answers

1. The picture is saved as 41,478 trytes. On drive H a `.PIC` takes two bytes per tryte.
2. `1T1` is 9 - 3 + 1 = 7.
3. A program that draws graphics, such as `LIFE`, gets the whole screen until it ends; then WIN paints everything again. Start `PS` in the second terminal before you start `LIFE`, or look at the list in **System** afterwards: it shows `LIFE` and the shells of the terminals.
4. `C:\WIN.INI`, with lines such as `DESKTOP=3` (the numbers are the indexes of your choices).
5. *Save*, *Don't save* or *Cancel* (the same three buttons as when closing the file).
