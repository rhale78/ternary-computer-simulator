# Programs for files and text (chapter 7)

**Level:** School. `TREE`, `MORE` and `FILES` can be used at Start level.
**You need:** [chapter 4](../04-the-prompt.md) and [chapter 5](../05-batch-and-redirection.md). The layout of each section is described in the [index](README.md).

The sessions on this page are transcripts from a freshly built system. In most of them a line was typed at the prompt and its output captured with `> file`. Where the output looks alone, that is why.

Two text files, `F.TXT` and `G.TXT`, are used again and again:

```
F.TXT:  banana  Apple  cherry  apple  10  9  100        (7 lines)
G.TXT:  banana  Apple  cherry                             (3 lines)
```

### TREE

**What it is for.** Draws the folders below a place, as a tree, so that you see how the disk is built.

**Syntax.** `TREE [path] [/F]`. `/F` also shows files.

**Example.**

```
C:\>TREE WORK
C:\WORK
└──2026
   └──JAN
2 folders
C:\>TREE C:\SAMPLES
C:\SAMPLES
0 folders
```

A folder with no folders below it prints `0 folders`. With `/F` the drive C looks like this at its start:

```
C:\>TREE C:\ /F
C:\
├──AUTOEXEC.BAT
├──COMMAND.EXE
├──README.TXT
├──BIN
│  ├──ASM.EXE
│  ├──AT.EXE
...
```

(shortened: the whole drive has about 460 files). The programs of `C:\SAMPLES` have a `.SYM` file beside them: the **names** of their functions and variables, which the debugger needs ([chapter 3](../03-run-step-stop.md)). The programs of `C:\BIN` came without one on the disk, to save room.

**What can go wrong.** A path that does not exist gives `Directory not found: C:\NOPE`. Drive H without a shared folder gives the message of the `H:` command ([chapter 4](../04-the-prompt.md#the-disk-and-the-folders)).

### FIND

**What it is for.** Prints the lines of a file that contain a text. It reads standard input when no file is named, so it works at the end of a pipe.

**Syntax.** `FIND "text" [name ...] [/I] [/N] [/C] [/V]`

| Option | Meaning |
|---|---|
| `/I` | ignore the difference between capitals and small letters |
| `/N` | write the line number in front of each line |
| `/C` | only count the lines |
| `/V` | the lines that do *not* contain the text |

**Example.**

```
C:\>FIND /I "APPLE" F.TXT
---------- F.TXT
Apple
apple
C:\>FIND /N /I "apple" F.TXT
---------- F.TXT
[2]Apple
[4]apple
C:\>FIND /C /V "a" F.TXT
---------- F.TXT: 5
C:\>FIND /N "main" C:\SAMPLES\HELLO.C
---------- C:\SAMPLES\HELLO.C
[8]int main(void)
```

`FIND /C /V "a"` counts the lines that have no small `a`: `Apple` (it has a capital A only), `cherry`, `10`, `9` and `100`. That is 5 of the 7 lines. Without `/I` the case matters.

**What can go wrong.**

| You see | Reason |
|---|---|
| `FIND needs a text to look for:  FIND "text" name    Try HELP FIND` | you typed `FIND` with nothing after it |
| only the `----------` line | nothing was found; the exit code is 1 |
| the text has a space and is not found | forgot the quotes: `FIND "two words" F.TXT` |

**Exit code.** 0 when something was found, 1 when not, 2 on an error. Batch files use this.

### SORT

**What it is for.** Writes its input sorted. Capital and small letters count as the same.

**Syntax.** `SORT [name] [/R] [/N] [/U] [/+column]`

| Option | Meaning |
|---|---|
| `/R` | reverse order |
| `/N` | by number: lines that do not start with a number count as 0 |
| `/U` | leave out lines that are equal to the one before |
| `/+n` | the sort starts at column n of every line |

**Example.** On `F.TXT` (`banana`, `Apple`, `cherry`, `apple`, `10`, `9`, `100`):

```
C:\>SORT F.TXT
10
100
9
apple
Apple
banana
cherry
C:\>SORT /N F.TXT
cherry
apple
banana
Apple
9
10
100
C:\>SORT /R /U F.TXT
cherry
banana
apple
9
100
10
C:\>SORT /+2 F.TXT
9
10
100
banana
cherry
Apple
apple
```

Read the first result carefully: as *text*, `10` comes before `9` (because `1` is before `9`), and `100` comes after `10`. As *numbers* (`/N`), 9 is before 10. The words count as 0 and come first. `/U` removed one of `apple` and `Apple`, because it ignores the case. `/+2` sorts by the letters from the second one on: `9` has nothing there, and comes first.

**Reading the keyboard.** `SORT` alone reads the keyboard until **Ctrl+Z** at the start of an empty line.


### FC

**What it is for.** Compares two files and shows the differences.

**Syntax.** `FC file file [/B] [/I]`. `/B` compares tryte by tryte (always the case for programs). `/I` ignores case.

**Example.**

```
C:\>FC F.TXT F.TXT
The files are the same
C:\>FC F.TXT G.TXT
***** F.TXT
    4: apple
    5: 10
    6: 9
    7: 100
***** G.TXT
*****

C:\>FC /B F.TXT G.TXT
F.TXT has 35 trytes, G.TXT has 20
```

A block starts with the name of the file, then its lines that differ, with their numbers. The block of `G.TXT` is empty: G has no more lines.

**Exit code.** 0 when the files are the same, 1 when they differ. `FC FILE` with one name says `FC needs two files. Try HELP FC`.

### DUMP

**What it is for.** Shows the trytes of a file as numbers. A tryte is the unit of memory (9 trits, from -9841 to 9841). Program files and pictures are not text, so this is how you read them.

**Syntax.** `DUMP name [start [count]] [/D] [/T] [/Z]`. Six trytes per row. `/D` decimal, `/T` as trits, `/Z` base 27. Without a switch all three. For files of bytes there are `/X` and views as numbers: see [the binary world](../../3-programming/binary.md).

**Example.**

```
C:\>DUMP C:\SAMPLES\HELLO.C 0 12
       0         47        42        32        72        69        76 /* HEL
          00001TT1T 00001TTT0 0000011TT 000010T00 000010TT0 000010T11
                02T       02N       015       03R       03N       03V
       6         76        79        46        67        32        45 LO.C -
          000010T11 0000100T1 00001TT01 00001T111 0000011TT 00001TT00
                03V       03Y       02S       02D       015       02R
C:\>DUMP C:\SAMPLES\HI.EXE 0 12 /D
       0         84        88         1         0         0         0 TX····
       6         39         0         0         0      6561         0 '·····
```

The first column is the number of the first tryte in the row; then the six trytes in three notations; at the right the same trytes as characters, with `·` for what is not printable. `47 42` are the characters `/*`. The second program starts with `TX`, the mark of a TernDOS program (`T` = 84, `X` = 88), then the format version (the word `1, 0`), the entry point, and the sizes. The whole layout is in [the file formats reference](../../../toolchain/file-formats.md#the-exe-file).

### MORE

**What it is for.** Shows a long text one screen at a time.

**Syntax.** `MORE name [name ...]`, or `command | MORE`.

| Key | Action |
|---|---|
| Space, PgDn | next screen |
| Enter, Down | one more line |
| Q, Esc | stop |

`MORE C:\HELP\EDIT.TXT` and `DIR C:\BIN | MORE` are good tries. `DIR /P` does the same for a listing.

### FILES

**What it is for.** A file manager on the text screen: one list, the keys of a function-key row, and a mouse that works. It also runs inside a window of `DESK` ([chapter 10](../10-win.md#desk-windows-made-of-text)).

**Syntax.** `FILES [folder]`. This is the real screen after `FILES C:\SAMPLES`:

```
 C:\SAMPLES                                               8,347,779 trytes free
 Name                     Size   Changed
 ..                         up
 ADDER.C                 2,093   2026-12-27  02:23
 ADDER.EXE               4,033   2026-12-27  02:25
 ADDER.SYM               9,915   2026-12-27  02:25
 BANK.TCT                1,142   2026-12-27  02:23
 BIRTHDAY.TCT            1,671   2026-12-27  02:23
 ...
 F2 Name F3 View F4 Edit F5 Copy F6 Move F7 New F8 Delete F9 Drive Esc End
```

| Key | Action |
|---|---|
| Enter | opens: a folder, a program (`.EXE`, `.BAT`), or a text in `EDIT` |
| Backspace | one folder up |
| a letter | the next name that starts with it |
| F2 | rename |
| F3, F4 | view a text, edit it |
| F5, F6 | copy, move (also whole folders) |
| F7 | new folder |
| F8, Del | delete |
| F9 | change between drive C and H |
| Ctrl+R | read the folder again |
| Esc | end |

Nothing is deleted or replaced without a question. A click chooses, a double click opens, the wheel scrolls; the keys in the last row are buttons.

### UNDELETE

**What it is for.** A deleted file is not wiped. Its sectors are only marked as free. As long as nothing else has used them, `UNDELETE` brings the file back, with everything in it.

**Syntax.** `UNDELETE [name ...] [/L] [/A]`. Without a name it asks for each deleted file of this folder. `/L` only lists. `/A` does not ask.

**Example.**

```
C:\>COPY n.txt m.txt
        1 file copied
C:\>DEL m.txt
C:\>UNDELETE /L
m.txt                   11  2026-12-25 20:00
C:\>UNDELETE m.txt
m.txt                   11  2026-12-25 20:00
1 file is back
C:\>TYPE m.txt
10
9
100
7
```

Drive C only. On H, the real computer's folder, deleting is final here.

**What can go wrong.**

| You see | Reason and remedy |
|---|---|
| `There is no deleted file` | nothing was deleted in this folder (or the entry is gone) |
| the list says `overwritten` | new files have used the place. Too late |
| a file of that name exists now | rename that one first |
| a deleted *folder* | does not come back, nor do the files in it |

Do it soon. Part 5 explains how the disk marks a deleted file, and why the file may or may not come back ([file system](../../5-inside/README.md)).

**Exit code.** 1 when nothing was found or a file could not come back.

## Exercises

1. Which `FIND` finds the lines of `C:\SAMPLES\HELLO.C` that start with `#`? (Quote the text.)
2. Sort the names of `C:\SAMPLES` backwards and count how many are `.EXE` files with one pipe line.
3. Make `A.TXT` with the lines `3`, `20`, `100` and sort it as text and as numbers.
4. Delete a file, undelete it, and compare it with its copy using `FC`. What does `FC` say?
5. With `DUMP`, look at the first six trytes of `C:\COMMAND.EXE` and of `C:\README.TXT`. What does the right-hand column say?

## Answers

1. `FIND "#" C:\SAMPLES\HELLO.C` finds every line with a `#`; there is one here, `#include <stdio.h>`.
2. `DIR C:\SAMPLES /B | FIND /I /C ".exe"` prints the count. For the backwards list, `DIR C:\SAMPLES /B | SORT /R`.
3. As text: `100`, `20`, `3`. As numbers: `3`, `20`, `100`.
4. `The files are the same`. A file that came back is whole, byte for byte, unless a part of it was overwritten.
5. `COMMAND.EXE` begins with `TX`, the mark of a program; `README.TXT` starts with the characters of its first line, `TernDO`.
