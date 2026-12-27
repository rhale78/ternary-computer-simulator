# 6. EDIT: write text and programs

**Level:** Start for the first three sections, School for the rest.
**You need:** [chapter 1](01-start-the-machine.md) and the idea of a file ([chapter 4](04-the-prompt.md)).

`EDIT` is the notepad of TernDOS and the place where you write programs. It has menus, windows, colours and a button that translates and starts your program. Everything you write for [Part 3](../3-programming/README.md) goes through it, so spend a little time here.

## What it looks like

This is a real screen of the machine, made by `tern run` after typing `EDIT C:\SAMPLES\HELLO.C`:

```
  File   Edit   Search   View   Run   Options   Help
┌────────────────────────────────── HELLO.C ───────────────────────────────────┐
│/* HELLO.C - the first program.                                               ↑
│                                                                              █
│   Translate it with   CC HELLO.C   and start it with   HELLO                 ░
│   or press F5 in EDIT, which does both. */                                   ░
│                                                                              ░
│#include <stdio.h>                                                            ░
│                                                                              ░
│int main(void)                                                                ░
│{                                                                             ░
│    puts("Hello from a computer that counts in threes!");                     ░
│    printf("It writes 2026 as %t.\n", 2026);                                  ░
│    return 0;                                                                 ░
│}                                                                             ░
│                                                                              ░
│                                                                              ░
│                                                                              ░
│                                                                              ░
│                                                                              ░
│                                                                              ░
│                                                                              ░
│                                                                              ↓
└←█░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░→┘
 F1 Help  F2 Save  F5 Run  F6 Window  F10 Menu            INS  Ln 1 Col 1
```

(We typed the line, waited four seconds on the machine's clock, and printed the screen. The text in the window is the real file; the editor also draws it in colour, which a printed page cannot show.) From top to bottom: the **menu bar**, the **window** with the name of the file and a scroll bar on each side, and the **status line**. It tells the keys that matter now, and where the cursor is: `Ln 1 Col 1`. `INS` means that typing pushes the text on; the Ins key switches to overwriting, and the cursor becomes a block.

You can use the keyboard or the mouse. Click to place the cursor, drag to select, double-click for a word, wheel to scroll. Click a menu to open it.

## Your first program, again, with all the steps

1. At the prompt type `EDIT HELLO2.C`. The window is empty; its title is the name you gave.
2. Type:

```c
#include <stdio.h>

int main(void)
{
    puts("Hello, three-valued world!");
    return 0;
}
```

   While you type, EDIT **indents** the line after a `{` by itself and puts the `}` back in its place. It colours C: keywords, strings, comments.

3. Press **F5**. EDIT saves the file, calls the compiler (`CC`), and if that worked starts the program. Your program writes on its own screen; when it ends, any key brings you back to the editor. `F4` or `Alt+F5` shows that output screen again.
4. Leave with **Alt+X**. EDIT asks if there is something unsaved.
5. At the prompt type `HELLO2`. The program runs on its own: the translated file `HELLO2.EXE` is on the disk, next to your source.

F5 does something different for each kind of file, chosen by the ending of its name:

| Ending | F5 does |
|---|---|
| `.C` | `CC` makes the `.EXE`, then it starts |
| `.ASM` | `ASM` makes the `.EXE`, then it starts |
| `.BAS` | BASIC checks the text for mistakes, then BASIC runs it. No translation |
| `.BAT` | nothing to translate; runs it |
| anything else (`.TXT`) | nothing to run |

**F7** does only the first part: translate, no start. For BASIC it only checks. **Ctrl+F5** runs the program again without translating.

## When the compiler complains

If there is a mistake, a list of messages appears below the text. Choose one with the arrow keys and press Enter, and the cursor jumps to the line. **F4** goes to the next message and **Shift+F4** to the one before. Esc closes the list. Fix the first message first: the ones after it are often only a consequence of it.

A message reads like the one the compiler prints at the prompt. We typed a program with a missing semicolon and ran `CC` on it:

```
C:\>CC BAD.C
BAD.C(4): error: ';' expected after the statement, found 'return'
```

`BAD.C(4)` is the file and the line. After the message the compiler stops and EDIT puts the cursor on the line. (The compiler complained at line 4, the last line of the statement; the semicolon was missing at its end.) BASIC shows one mistake at a time.

## Keys you will use every day

Not all keys are here; **F1** opens the help of the editor, a small book with links (Tab goes to the next link, Enter opens it, Esc closes it). `Shift+F1` shows the keys.

| Keys | Action |
|---|---|
| Arrows, Home, End, PgUp, PgDn | move. `Ctrl+Left` and `Ctrl+Right` move a word |
| Ctrl+Home, Ctrl+End | start and end of the text |
| Ctrl+G | go to a line by its number |
| Ctrl+] | to the other bracket of a pair |
| Shift with any moving key | select |
| Ctrl+A | select everything |
| Ctrl+X, Ctrl+C, Ctrl+V | cut, copy, paste |
| Ctrl+Z, Ctrl+Shift+Z | take back, make again |
| Ctrl+Y | delete the whole line |
| Tab, Shift+Tab (with a selection) | indent or unindent the selected lines |
| F2, Ctrl+S | save. Shift+F2: save as |
| Ctrl+O | open another file |
| Ctrl+F, F3, Shift+F3 | find, find next, find before |
| F6 | next window |
| F10 or Alt | the menu bar. Alt+F opens the File menu, and so on |
| Alt+X | leave |

Old hands can use the WordStar keys (`Ctrl+K` then `B`, `K`, `C`, `V`, `Y`, and `Ctrl+Q` then `S`, `D`, ...) where they do not collide with the keys above. `Alt+F1`, `Alt+F2` and `Alt+F3` are TernDOS's and switch screens: you can run a second EDIT on another screen.

## Find and change

`Ctrl+F` asks for a text; the word at the cursor is already filled in. Two check boxes: match upper and lower case, whole word only. When the end of the text is reached the search goes on from the start. In the **Search** menu, **Change** replaces; **Find and ask** stops at each place (`Y` changes it, `N` does not, `A` changes it and all the rest, Esc stops); **Change all** starts at the top and tells how many places it changed. One `Ctrl+Z` takes all of them back.

## Files and windows

* A name has up to 16 characters and no blanks. The ending tells the colours: `.C` and `.H` (C), `.ASM`, `.BAS`, `.BAT`, `.TXT`.
* **Open** (Ctrl+O) shows files on the left, folders and drives on the right. Type a pattern such as `*.C` to see only some files. `H:` is the shared folder of your real computer.
* `EDIT A.C A.H` shows two files; **Second file** in the View menu loads one more. **Split** shows one file twice, to look at one place while you change another.
* `EDIT HELLO.C +12` opens at line 12.
* Help on a word: put the cursor on a function name such as `printf` and press `Ctrl+F1`. EDIT looks it up in the C library sources in `C:\LIB`.
* **Safety.** The old file is replaced only when all of the new text is on the disk. When the disk is full the old file stays. EDIT asks before it throws changes away and before it writes into a write-protected file. A line may have up to 1,000 characters.

To work on files of your real computer, go to drive H first: `H:`, then `EDIT PROG.C`, then F5. The compiler writes the `.EXE` next to the source, on H.

## The editor in a window of DESK, and in WIN

`EDIT` is an ordinary text program. In `DESK` and in `WIN`'s Terminal it runs in a window like any other. In WIN there is also a separate, simpler editor with a mouse, called Notes, which cannot translate programs ([chapter 10](10-win.md)).

## Exercises

1. Open `C:\SAMPLES\HELLO.C`, change the greeting, and press F5. Then use `Save as` to keep your own copy under another name.
2. Create `ERR.C` with a mistake of your own choice (a missing bracket, an unknown name). Press F7. What do you see? Fix it with F4 and F7 again.
3. Open `C:\SAMPLES\TICTAC.C`, find `main`, count how many times the word `board` appears (use Find, then F3 repeatedly).
4. Open two files at once and copy a line from one into the other.
5. Write a three-line BAT file with EDIT and run it with F5.

## Answers

1. After F5 the compiler writes `HELLO.EXE` next to the source. To keep the original text, make a copy first: `COPY C:\SAMPLES\HELLO.C MYHELLO.C`, or use Save as.
2. A list of messages below the text with the file name and line, for example `ERR.C(3): error: 'y' is not declared`. F4 moves to the next line; after the fix F7 is silent and the list disappears.
3. The number depends on the version of the file. Use "Whole word only" to avoid counting `boards`.
4. Open the first with `EDIT A.C`, then use **View, Second file**. Select a line (Shift+Down), Ctrl+C, F6 to the other window, Ctrl+V.
5. For example `@ECHO OFF`, `ECHO one`, `ECHO two`; F5 runs it and prints two lines.
