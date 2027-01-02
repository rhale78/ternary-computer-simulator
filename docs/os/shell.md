# The TernDOS shell and its tools

This page is for people who use TernDOS: the prompt, the built-in commands, the programs that come with the system, pipes, background jobs and batch files. Everything here also appears in the built-in help (`HELP`, `HELP name`, `name /?`); this page gives more detail and real output. If you want to write programs, see [writing-programs.md](writing-programs.md).

All examples were run on a freshly built system with `tern run disk.tfs --type "line" ...`. Lines that start with `C:\>` are what the shell printed as prompt, followed by what was typed.

## Starting up

At power-on the kernel starts one shell on each of the three screens (Alt+F1, Alt+F2, Alt+F3 switch between them). A shell is `C:\COMMAND.EXE`.

- On screen 1 the first shell runs `C:\AUTOEXEC.BAT`, which sets the path and prompt and prints the welcome text. It has the same effect as typing those commands; edit the file with `EDIT C:\AUTOEXEC.BAT` to change it. `COMSPEC` is set to `C:\COMMAND.EXE`, `PATH` to `C:\BIN;C:\SAMPLES;C:\` and `PROMPT` to `$P$G`.
- On screens 2 and 3 the shell prints a one-line greeting (`TernDOS, screen 2 of 3. Alt+F1, Alt+F2 and Alt+F3 switch between them.`) and waits.
- When a shell that the system started ends (`EXIT`), the system starts a new one on that screen within a quarter of a second. A shell started by the system (it finds no `COMSPEC`) sets the three variables again, but `AUTOEXEC.BAT` runs only once, in the very first shell; what it set differently (`PATH`, `PROMPT`) is lost after `EXIT`. You cannot leave the system this way.

`COMMAND` can also be started from the prompt: `COMMAND /C line` runs one line and ends; `COMMAND /K line` runs a line and then stays. Programs use `/C` through `system()`. `COMMAND /T` is for `TELNETD`: it reads lines from a pipe and does not repeat them, because the visitor sees already what he types.

## The command line

A line is up to 486 characters and up to 54 words. Letters are case-insensitive in commands, switches and file names (file names keep the case you gave them).

| Element | Meaning |
|---|---|
| `command args` | The command is looked up in this order: built-in; then, for a name without a directory, `NAME.EXE` then `NAME.BAT` in the current directory and along `PATH`; for a name with a directory or drive, exactly there |
| `/X` | A **switch**: a slash and one letter. A switch may stand directly behind a word (`DIR LIB/S`). A switch that a command does not know is refused: `DEL does not know the switch /S. Try HELP DEL` |
| `"text"` | Quotes keep spaces, `<`, `>`, `\|` and `&` in one word: `CALC "5 & -2"` |
| `%NAME%` | Replaced by the value of the environment variable; an unknown variable stays as it is (`%NOPE%x` prints `%NOPE%x`). `%ERRORLEVEL%` is the exit code of the last program. In a batch file `%0`..`%9`, `%*` and `%%` also work |
| `X:` | Alone on a line: changes to drive `X`. Only `C:` and `H:` exist: `There is no drive X. TernDOS has C: (its own disk) and H: (a shared folder)` |
| `a & b` | `a` runs in the background, `b` in front (see below). **`&&` and `\|\|` do not exist**: `&& is not known here, and one & means: in the background. Use two lines; IF NOT ERRORLEVEL 1 tests whether the first command worked` |
| `a \| b \| c` | A pipe: up to 9 stages |

If the command is not found, the shell suggests the closest name:

```
C:\>DIRR
Bad command or file name: DIRR
Did you mean DIR? HELP lists the commands.
```

### Wildcards

`*` stands for any number of characters (also none) and `?` for exactly one; case is ignored; `*.*` matches every name, with or without a dot. **The shell does not expand wildcards: each command does it itself.** `DIR`, `COPY`, `DEL`, `REN`, `TYPE`, `FIND`, `FOR`, `MORE` and `DUMP`... accept them; `ECHO *.C` prints `*.C`. In a `FOR` set a wildcard lists files only, not folders.

```
C:\SAMPLES>FOR %F IN (H*.C T?I*.C) DO ECHO file %F
file HELLO.C
file TRITS.C
```

### Keys at the prompt

At the prompt the shell reads the keys itself (`os/command/line.c`) and keeps a history of 27 lines. A program that reads a line from the console, such as `SORT` or `COPY CON`, gets the kernel's simpler line editor instead (arrows, Home, End, Insert, Delete, Backspace, Esc, 16 lines of history, lines up to 243 characters).

| Keys | Action |
|---|---|
| Tab, Shift+Tab | complete a command or file name; again for the next candidate |
| Up, Down | earlier and later lines |
| F3 | the last line again |
| Left, Right, Home, End | move in the line |
| Ctrl+Left, Ctrl+Right | move by words |
| Ctrl+Backspace | delete a word |
| Esc | empty the line |
| Ctrl+C | give the line up; while a program runs it stops that program |
| Ctrl+Z, Enter | at the start of an empty line, ends typing into a program such as `SORT` or `COPY CON` |
| Alt+F1, F2, F3 | switch between the screens |

## Redirection, pipes and background jobs

| Form | Effect |
|---|---|
| `cmd > file` | standard output into the file, replacing it |
| `cmd >> file` | adds to the end of the file |
| `cmd < file` | standard input from the file |
| `cmd 2> file`, `cmd 2>> file` | error messages into a file |
| `cmd > file 2>&1` | both into one file |
| `> NUL` | throw output away. `NUL`, `CON` and `COM1` (the serial line) are devices in every directory |
| `a \| b` | the output of `a` is the input of `b` |
| `cmd &` | run in the background |

**A pipe runs all of its programs at the same time**; each one reads what the one before it writes through a kernel pipe of 2187 trytes. A program that writes more than that waits until the next one has read; a program at the end of a pipe sees end-of-file when the one before it has ended.

```
C:\>DIR /B C:\BIN | FIND /I ".exe" | SORT /R
CALC.EXE
ASM.EXE
```

Pipes with a program of your own (`COUNT` reads standard input, see [writing-programs.md](writing-programs.md)):

```
C:\>TYPE C:\README.TXT | COUNT
45 lines, 287 words, 2001 trytes
C:\>COUNT < C:\AUTOEXEC.BAT
13 lines, 70 words, 452 trytes
```

The sample `PIPES` shows two programs in a pipe, one generating numbers, one filtering them:

```
C:\>PIPES MAKE 20 | PIPES PRIME
2
3
5
7
11
13
17
19
```

### Background jobs

A program that ends with `&` is started and the prompt returns at once. The shell prints `[pid] started` and, when the program ends, a line `[pid] NAME has ended` (with `with code n` if the code is not 0). At most 18 jobs are followed. A background program does not receive Ctrl+C, and it hears no keys: they belong to the prompt. When it asks for a key or a line from the keyboard, it waits until `KILL` ends it; give it a file instead (`PROG < ANSWERS.TXT &`).

```
C:\>SORT < C:\README.TXT > R.TXT &
[10] started
C:\>PS | FIND /C "COMMAND"
3
[10] SORT has ended
```

A killed job reports the code of an interrupted program, -11: `[7] CRASH has ended with code -11`.

## Environment variables

`SET` shows them, `SET NAME=value` sets, `SET NAME=` removes. Programs the shell starts receive a copy and can read it with `getenv` (see [c-library.md](c-library.md)).

```
C:\>SET
COMSPEC=C:\COMMAND.EXE
PATH=C:\BIN;C:\SAMPLES;C:\
PROMPT=$P$G
```

`SET /A name=expression` calculates (the same operators as `CALC`: `+ - * / %`, shifts `<<` `>>`, `<=>`, the trit operations `& | ^ @`, comparisons, literals `0t...`, `0z...`, `0x...`; names stand for variables; `+= -= *= /= %=` work). Setting a name with `/A` gives no output:

```
C:\>SET /A N=5
C:\>SET /A N+=2
C:\>SET /A N=N*N
C:\>SET N
N=49
```

`PATH` alone shows the search path; `PATH dir;dir` sets it; the current directory always comes first. `PROMPT text` sets the prompt; `PROMPT` alone restores `$P$G`:

| Code | Shows | Code | Shows |
|---|---|---|---|
| `$P` | drive and directory | `$G` | `>` |
| `$N` | drive only | `$L` | `<` |
| `$D` | date | `$B` | `\|` |
| `$T` | time | `$Q` | `=` |
| `$V` | name of the system | `$S` | space |
| `$_` | new line | `$H` | backspace |
| `$E` | escape (for colours: `PROMPT $E[96m$P$G$E[0m`) | `$$` | `$` |

## Batch files

A file whose name ends in `.BAT` holds command lines; its name (without extension) runs it. This file, `TEST.BAT` on the shared drive, uses most features; it was run as `TEST one two`:

```
@ECHO OFF
REM a test
SET /A N=1
:LOOP
ECHO round %N% of %1
SET /A N=N+1
IF NOT %N%==4 GOTO LOOP
FOR %%F IN (a b c) DO ECHO item %%F
FOR /L %%I IN (3,-1,1) DO ECHO count %%I
IF EXIST C:\README.TXT (
  ECHO found
) ELSE (
  ECHO missing
)
IF "%1"=="" ECHO no argument
SHIFT
ECHO now %1 and %*
CALL OTHER.BAT x y
ECHO back
EXIT /B 5
```

```
H:\>TEST one two
round 1 of one
round 2 of one
round 3 of one
item a
item b
item c
count 3
count 2
count 1
found
now two and two
in other: OTHER.BAT x y
back
H:\>ECHO %ERRORLEVEL%
5
```

(`OTHER.BAT` held `ECHO in other: %0 %1 %2`.) Notes:

- `@ECHO OFF` hides the lines that follow; an `@` in front of one line hides that line. `ECHO.` prints an empty line.
- `%1`..`%9` are the arguments, `%0` the name used to run the file, `%*` all arguments from `%1` on (after `SHIFT`, from the new `%1`). Up to 27 arguments are kept.
- Labels are `:name`; `GOTO name` jumps; `GOTO :EOF` jumps to the end of the file.
- `CALL name args` runs another batch file and comes back. **Without `CALL`, the other batch file takes the place of this one.** `CALL` cannot jump to a label in the same file. Batch files can call each other nine levels deep.
- `EXIT /B [code]` ends only the batch file with that code; `EXIT [code]` ends the shell (the system starts a new one on that screen).
- Ctrl+C ends a batch file.

### IF

| Form | True when |
|---|---|
| `IF [NOT] EXIST name command` | the file or directory exists |
| `IF [NOT] [/I] a==b command` | the two strings are equal (`/I`: ignoring case). Quote them when they may be empty: `IF "%1"==""` |
| `IF [NOT] ERRORLEVEL n command` | the last exit code is **n or larger** |
| `IF cond (command) ELSE (command)` | in a batch file the parentheses may span lines |

```
C:\>FIND "main" C:\SAMPLES\HELLO.C > NUL
C:\>IF ERRORLEVEL 1 ECHO none
C:\>IF NOT ERRORLEVEL 1 ECHO found it
found it
C:\>FIND "zzz" C:\SAMPLES\HELLO.C > NUL
C:\>IF ERRORLEVEL 1 ECHO none
none
```

`ERRORLEVEL` is the exit code of the last program. The built-in commands that work on files and directories (`CD`, `DIR`, `TYPE`, `DEL`, `MD`, `RD`, `COPY`, `REN`) and `KILL` also set it: 0 when they worked and 1 when they printed an error (`TYPE C:\NONE` leaves `%ERRORLEVEL%` at 1). The others (`ECHO`, `SET`, `PAUSE`, ...) leave it alone, so one of them can stand between a program and the `IF ERRORLEVEL` that tests it.

### FOR

| Form | Meaning |
|---|---|
| `FOR %X IN (set) DO command` | once for every word of the set; a word with `*` or `?` stands for the files it matches (not folders). In a batch file write `%%X` |
| `FOR /L %X IN (start,step,end) DO command` | counts: `(9,-3,-9)` gives 9, 6, 3, 0, -3, -6, -9 |

The command is one line; to run several, `CALL` another batch file.

## Built-in commands

Built-in commands run inside the shell. `HELP name` shows a page for each. Names marked "also" are alternatives.

| Command | Syntax | What it does |
|---|---|---|
| `CALL` | `CALL name [args]` | runs a batch file and returns |
| `CD`, `CHDIR` | `CD [path]` | shows or changes the current directory; `CD ..`, `CD \`; `H:` changes to the shared folder, `C:` back |
| `CLS` | `CLS` | clears the screen |
| `COPY` | `COPY from [to]`; `COPY a + b [+ ...] [to]` | copies files; without `to`, into the current directory. `*.C *.BAK` renames by pattern; `A+B C` joins; `A+B` adds B to A; `COPY CON NOTE.TXT` copies from the keyboard (Ctrl+Z on an empty line ends); `/Y /V` are accepted and ignored. For drive H `/A` means text, `/B` bytes, `/T` trits in bytes (the name gets `.TRB`); without them COPY goes by name and content, see [file-system.md](file-system.md#forms-of-files-on-drive-h). Between drives it copies; it prints `1 file copied` |
| `DATE [date]` | `DATE`, `DATE 12-26-2026`, `DATE /HOST` | `Today is Thu 2026-12-24`. With a date it sets the clock of the whole system, which goes on from there also while the computer is off; `/HOST` goes back to the time of the host |
| `DEL`, `ERASE` | `DEL name [name ...] [/Q]` | deletes files; `DEL TEMP` (a directory) deletes what is in it after asking; `/Q` does not ask. On C, `UNDELETE` can bring them back |
| `DIR` | `DIR [path ...] [/W] [/S] [/P] [/B] [/A]` | lists a directory: directories first, then files, sizes in trytes, date, time, and the free space. `/W` four names to a row, `/S` with subdirectories, `/P` pauses each screen, `/B` names only, `/A` hidden files too |
| `ECHO` | `ECHO text`; `ECHO ON\|OFF`; `ECHO.` | prints text |
| `EXIT` | `EXIT [code]`; `EXIT /B [code]` | leaves the shell, or only the batch file |
| `FOR` | see above | |
| `GOTO` | `GOTO label` | batch files |
| `HELP` | `HELP [name]` | the list of commands, or a page |
| `IF` | see above | |
| `KILL` | `KILL [pid \| name ...]` | ends programs by number or by name (every program of that name); alone, it lists them. It takes no memory, so it works when a program has taken all of it |
| `MD`, `MKDIR` | `MD path [path ...]` | makes a directory and those on the way |
| `PATH` | `PATH [dir;dir;...]` | shows or sets the search path |
| `PAUSE` | `PAUSE` | waits for a key |
| `PROMPT` | `PROMPT [text]` | sets the prompt |
| `RD`, `RMDIR` | `RD path [/S] [/Q]` | removes an empty directory; `/S` also with contents after asking; `/Q` does not ask |
| `REM` | `REM text` | a remark |
| `REN`, `RENAME` | `REN old new` | gives a new name; the new name has no path; `REN *.TXT *.BAK` |
| `SET` | `SET`, `SET name=value`, `SET name=`, `SET /A name=expression` | variables |
| `SHIFT` | `SHIFT` | moves the batch arguments by one |
| `TIME [time]` | `TIME`, `TIME 13:45`, `TIME /HOST` | `The time is 01:53:27`. Sets it in the same way |
| `TYPE` | `TYPE name [name ...]` | shows text files |
| `VER` | `VER` | `TernDOS 1.0 on a TERN-1: T18 processor, 18-trit words, balanced ternary` |
| `VOL` | `VOL [drive:]` | `Volume in drive C is TERNDOS`; `VOL H:` describes the shared folder |

Examples that ran:

```
C:\>MD WORK\2026\JAN
C:\>CD WORK
C:\WORK>ECHO one> a.txt
C:\WORK>ECHO two> b.txt
C:\WORK>COPY a.txt+b.txt c.txt
C:\WORK>TYPE c.txt
one
two
C:\WORK>COPY *.TXT *.BAK
C:\WORK>REN *.BAK *.OLD
C:\WORK>DIR /B
a.OLD
a.txt
b.OLD
b.txt
c.OLD
c.txt
C:\WORK>CD \
C:\>TREE WORK
C:\WORK
└──2026
   └──JAN
2 folders
C:\>RD WORK
WORK is not empty. RD /S removes it with everything in it
C:\>RD /S /Q WORK
```

(The `TYPE c.txt` output and `DIR /B` listing are shown as printed; the lines for the first copy are left out.) More of the same family:

```
C:\>DEL X.C
C:\>DEL X.C
File not found: X.C
C:\>TYPE
TYPE needs the name of a file. Try HELP TYPE
C:\>CD NOWHERE
Directory not found: NOWHERE
C:\>DIR /W
 Volume in drive C is TERNDOS
 Directory of C:\

[BIN]               [HELP]              [LIB]               [SAMPLES]
AUTOEXEC.BAT        COMMAND.EXE         README.TXT          t.txt
               4 file(s)       37,035 trytes
               4 dir(s)     8,530,029 trytes free
```

## The programs of `C:\BIN`

These are separate programs (`.EXE`), found through `PATH`. All of them answer `name /?` with their help page.

| Program | Syntax | Description |
|---|---|---|
| `ASM` | `ASM file.asm [more.asm ...] [-o name.exe] [-l name.lst] [-q]` | The assembler. Without `-o` the output is `NAME.EXE` of the first source, **in the directory of that source** (`ASM C:\SAMPLES\HI.ASM` writes `C:\SAMPLES\HI.EXE`). `-l` writes a listing, `-q` prints nothing unless there is an error. Up to 27 source files. Include files and the library are found through the environment variable `LIB`. A `.SYM` file of names is written beside the program (`ASM C:\SAMPLES\HI.ASM -o C:\HI2.EXE` made `HI2.EXE` and `HI2.SYM`) |
| `AT` | `AT [month-day-year] hour:minute[:second] command` | Waits until the clock shows this time, then runs the command once. With `&` at the end it waits in the background. It ends with the power, unlike the clock ([clock.md](../hardware/clock.md)) |
| `ATTRIB` | `ATTRIB [+R] [-R] [+H] [-H] [+S] [-S] [name ...] [/R]` | Shows or changes the attributes read-only, hidden and system. `/R` goes into the directories below |
| `BENCH` | `BENCH [CPU] [MEMORY] [DISK] [SCREEN]` | Measures the machine: cycles for nine kinds of instructions with and without the caches and the pipeline, memory and the block mover, the disk, the screen. Its file on the disk is gone afterwards. It is a trusted program, because only those may write `CFG` |
| `BROWSE` | `BROWSE [address \| file]` | Shows pages of HTML from the network or the disk, with links, forms, tables, find, bookmarks (`C:\BOOKMARK.HTM`) and saving. Enter on the name of a picture (PNG, GIF, BMP) fetches it and shows it on the whole screen. No scripts or cookies. Reads `http:` only, not `https:`. Exit code 2 for more than one address |
| `CAL` | `CAL [month] [year] [/S]` | A calendar of a month or a year, 1583 to 9999. The week begins on Monday, with `/S` on Sunday |
| `CALC` | `CALC [expression]` | Calculates in decimal and shows the result as trits and in base 27. Operators `+ - * / %`, `<< >>`, `& \| ^ @` (trit by trit: minimum, maximum, sum without carry, product), `~` (negate every trit), `<=>` (compare: -1, 0, 1), parentheses, literals `0t..`, `0z..`, `0x..`. Without an expression it prompts; the letters A..Z are variables (`N = 7`) and `ANS` is the last result |
| `CC` | `CC file.c [more.c ...] [-S] [-o name.exe] [-I folder] [-D name=value]` | The C compiler. Without `-o` the program is `NAME.EXE` **in the directory of the first source**; `-S` stops at assembly; `-I` adds a place for `#include`, `-D` defines a name; sources may be `.C` or `.ASM`; a name without extension gets `.C`; the library is in `C:\LIB`. Errors are printed as `file(line): error: text`, and the exit code is 1 |
| `CHECK` | `CHECK [exercise [program]]` | Exercises that look at the answer themselves: lists them, shows one, or runs a program in BASIC, Tercet, C or assembly with several inputs and says what is not right yet. The exercises are texts in `C:\EXERCISE` with the lines `title`, `task`, `test`, `give`, `want` and `why`. A program has 20 seconds for a test. Exit code 0 when all tests are right |
| `BOOTABLE` | `BOOTABLE program.EXE [target] [/B] [/R] [/A address]` | Makes a small disk (`.TFS`) that starts the program with the services of the ROM and without TernDOS. `/B`: the boot sector loads it, and nothing else is there. `/R`: a ROM (`.TRYTES`) in place of the BIOS. The disk in the drive stays as it is ([bios.md](bios.md#a-disk-of-its-own)) |
| `CHKDSK` | `CHKDSK` | Checks the disk (see [file-system.md](file-system.md)); exit code 0 when no problem is found, 1 when problems are, 2 when the disk cannot be checked. CHKDSK is a trusted program, because it reads the disk through its ports |
| `CONVERT` | `CONVERT from to [/FROM:form] [/TO:form] [/E:CRLF] [/E:LF] [/R]` | Writes the content of a file in another form: `TEXT TRYTES UTF8 UTF16 UTF16BE LATIN1 CP437 BYTES PACKED TRITS HEX BASE64`. Without `/FROM` the content decides, without `/TO` the ending of the new name. `/E` sets the ends of lines. What does not fit is refused, and the old file stays; `/R` writes a `?` for characters that the other side does not have, and counts them. The forms are in [../spec/12-binary.md](../spec/12-binary.md) |
| `DEBUG` | `DEBUG [program]` | A monitor for memory. `D [address [count]]` dump, `U [address [lines]]` unassemble, `E address value ...` enter, `F address count value` fill, `S address count value` search, `L program` load, `P` list programs, `? expression` calculate, `Q` quit. `BASE`, `ENTRY` and `HERE` are names for the start of the program, its first instruction and where the last `D`/`U` stopped. A negative value is written with a comma in front. DEBUG is a trusted program, so the page guard does not stop it: it can look into other programs and the kernel, and `E` can crash the machine |
| `DIAG` | `DIAG [rounds] [/Q] [word]`, `DIAG /L` | Tests the whole computer: every instruction, all of RAM, ROM and video memory, the picture and every other chip. `/Q` is a quick run of a few seconds with less memory and fewer sectors. `0` rounds: until a key is pressed; several rounds end with a table. A word chooses tests by name; `/L` lists them with what each one does. An error says what came and what should have come. A test that cannot be done here (no shared folder, no wire, nobody who answers a question) is "left out". Nothing is lost: memory is tested word by word and put back, and the clock goes on with the right time. DIAG is a trusted program. Exit code 1 when there were errors. What it cannot see is in [diag.md](diag.md) |
| `DRIFT` | `DRIFT [level]` | A puzzle: each place of a river has a current, left, straight on or right. Turning a row adds 1 to its trits without a carry. The boat has to pass all lights and reach the harbour; the program knows the smallest number of rows that need a turn |
| `DU` | `DU [path ...] [/R]` | Trytes, sectors and files of each directory with everything below it. `/R` shows all levels, not only the first one |
| `DUMP` | `DUMP name [start [count]] [/D] [/T] [/Z]`, or with `/X`, `/I16 /U16 /I32 /F32 /F64` and `/BE` | Shows the trytes of a file, six in a row, in decimal (`/D`), as trits (`/T`) and in base 27 (`/Z`); the default is all three. For files of bytes: `/X` 16 bytes in a row in hexadecimal with their characters, the others as whole or real numbers, `/BE` with the highest byte first. On H these show the bytes of the host file, whatever its name |
| `EDIT` | `EDIT [name] [+line] [second name]` | The text editor and programming environment, below |
| `TIDE` | `TIDE [name] [+line] [second name]` | The editor for Tercet: EDIT with help on every word, completion, marks for mistakes, templates, a list of tests and a debugger. See [the book](../book/2-using/programs/tide.md); the debugger is described in [../toolchain/tercet.md](../toolchain/tercet.md), "Debugging" |
| `TB` | `TB [/RUN] [name] [+line]` | BASIC with windows: writes, runs and steps through programs, see [basic.md](basic.md) |
| `FC` | `FC file file [/B] [/I]` | Compares two files; text by lines. `/B` tryte by tryte (always for programs), `/I` ignores case. Exit code 0: same, 1: different |
| `FIND` | `FIND "text" [name ...] [/I] [/N] [/C] [/V]` | Prints lines that contain a text. `/I` ignores case, `/N` line numbers, `/C` counts, `/V` lines without the text. Reads standard input when no file is named. Exit code 0 when something was found, 1 if not, 2 on an error |
| `GREP` | `GREP "pattern" [name ...] [/I] [/N] [/C] [/V] [/R]` | Prints lines in which a pattern occurs: `.` `*` `+` `?` `[a-z]` `[^a-z]` `^` `$` `\|` and `\` before a character that means itself. The time grows with the length of the line times that of the pattern and never faster. `/R` searches the directories below. Exit code 0 when something was found, 1 if not, 2 on an error |
| `HASH` | `HASH name [name ...] [/T]` | Prints the CRC-32 and the SHA-256 of the bytes in a file, as other computers print them. `/T`: of the `.TRB` file that `COPY /T` would make, for files with any trytes |
| `HEAD` | `HEAD [name ...] [/lines]` | The first 10 lines, or as many as `/lines` says. Reads standard input when no file is named |
| `IMAGE` | `IMAGE in [out] [what to do ...]` | Changes a picture, for example `IMAGE SEA.PNG SEA.PIC FIT 432 288 SHARPEN`. Reads PNG, GIF, BMP and `.PIC`, writes `.BMP` and `.PIC`. The words are done in their order: `BRIGHT n`, `CONTRAST n`, `GREY`, `INVERT`, `BLUR`, `SHARPEN`, `EDGES`, `LEFT`, `RIGHT`, `HALF`, `MIRROR`, `FLIP`, `SIZE w h`, `FIT w h`, `CROP x y w h`, `COLORS n` with `SPREAD`, `PATTERN` or `NEAREST`, `SHOW`. Without `out` it says how large the picture is. For many files, use `FOR`. Exit code 1: a file or the memory was no good, 2: a word was wrong |
| `LINK` | `LINK [TEST [CHIP] \| ECHO \| CHAT \| SEND file \| RECEIVE [folder]]` | Talks to another computer over the serial port: tests the line, a chat, sends and receives files. Without a word it shows the state of the line. Esc or Ctrl+C ends. The port belongs to LINK meanwhile |
| `MEM` | `MEM` | The memory for programs: used, free, the largest free piece, who uses it, and a map |
| `MORE` | `MORE name [name ...]`, `command \| MORE` | Text one screen at a time. Space or PgDn: next screen; Enter or Down: one line; Q or Esc: stop |
| `MOVE` | `MOVE from [from ...] to [/Y]` | Moves files and directories. On one drive only the entry moves. Between C and H the file is copied under another name, read again, compared, renamed, and only then the original is deleted. Asks before it replaces a file, `/Y` does not |
| `NET` | `NET [NAME [name] \| SHARE folder [/W] \| DIR place \| COPY from [to] \| CHAT]` | Works with other computers on the network: who is there, a name for this one, sharing a folder, listing and copying files, a chat. A place is a station and a path, `2:TEXTS\A.TXT` or `ANNA:`. See [network.md](../hardware/network.md) |
| `PACK` | `PACK A archive name [name ...]`, `PACK X archive [directory] [/Y]`, `PACK L archive`, `PACK T archive` | An archiver: repetitions and Huffman codes with three branches, a check sum for every file ([the format](pack-format.md)). `A` adds and replaces, `X` takes out, `L` lists, `T` tests. The old archive stays until the new one is complete; `X` puts a file into its place only when the sum is right, replaces files only with `/Y`, and refuses names that lead out of the directory. Texts shrink to about a third or less, programs to about a half. The sample `PACK` (packed text) has to be started as `C:\SAMPLES\PACK`, because `C:\BIN` comes first in `PATH` |
| `PERF` | `PERF program [arguments]` | Runs a program and shows where its time went: cycles, instructions, sleep, waiting for memory, transfers over the bus. The counters of the bus watcher U26 count for the whole machine, so the system is in them, too. Exit code: the one of the program |
| `PING` | `PING address [times]` | Asks another computer for an answer and measures the time: `PING 10.18.0.2`, `PING ANNA`, `PING example.org`. With only a number, `PING 2`, it asks the station in the language of the TERN-1. The kernel there answers, whatever is running |
| `TRACERT` | `TRACERT address` | The computers on the way to another one, with three times for each |
| `IPCONFIG` | `IPCONFIG [/SERIAL ON\|OFF] [/ROUTE ON\|OFF] [/VIA address\|OFF]` | The own addresses, the gateway, the loopback; switches TCP/IP over the serial cable on and off, and passing on between cable and network ([network.md](../hardware/network.md#a-router-between-the-cable-and-the-network)) |
| `NETSTAT` | `NETSTAT` | Which program has which port of TCP/IP, the connections with their states, and counters |
| `NSLOOKUP` | `NSLOOKUP name [name ...]` | The address of a name: neighbours know their own, names with a point go to the gateway |
| `TELNET` | `TELNET address [port]` | Types at another computer. F10 ends it, Ctrl+C ends the program there |
| `TELNETD` | `TELNETD [port]` | Gives others a prompt on this computer while it runs. **Everybody on the network can come in without a password and do everything** |
| `FTP` | `FTP address [user]` | Gets and puts files: `DIR CD PWD GET PUT MD TEXT BYTES AUTO QUIT` |
| `FTPD` | `FTPD folder [/W]` | Lets everybody on the network list and get the files of one directory; with `/W` also put files there |
| `HTTPD` | `HTTPD folder [port] [/P]` | A web server for one directory, `GET` and `HEAD`. With `/P` the programs in its directory `PROGRAM` make pages, also from forms sent with `POST` |
| `MUTEX` | `MUTEX`, `MUTEX /U name` | The mutexes that programs share by name: who has them and who waits. `/U` unlocks one that stayed locked after its program had ended |
| `PS` | `PS` | The running programs |
| `RESTART` | `RESTART [/M] [/S] [/O]` | Starts the computer again. `/M` into the start menu of the ROM, `/S` into its settings ([bios.md](bios.md)); `/O` switches it off |
| `SHEET` | `SHEET [name]`, `SHEET from to` | A table that calculates: 2,187 rows, 81 columns, numbers, texts and formulas with `+ - * /`, comparisons, `SUM AVG MIN MAX COUNT IF` and ranges. Each formula is worked out after those it needs; a circle is shown as `#CIRC`. Numbers are exact to six places after the point (whole numbers of 36 trits, a million times as large). `.SHT` files are text: the line `TERNSHEET 1`, then `WIDTH B 14` for a column and `B2 =SUM(B1:B1)` for a cell. `.CSV` files are read (with commas, semicolons or tabs) and written, with the results only. With two names it converts one into the other without a screen |
| `SORT` | `SORT [name] [/R] [/N] [/U] [/+column]` | Sorts lines (case does not matter). `/R` reverse, `/N` by numbers, `/U` drop equal lines, `/+n` start at column n |
| `STORE` | `STORE`, `STORE GET program [/Q]`, `STORE ADD file.LIB`, `STORE FROM [computer \| /D]`, `STORE CLEAN [/Y]` | The shared libraries in `C:\STORE`: shows them and how many programs use them, fetches what a program needs, adds one, names a computer to ask, removes what nobody uses. When a program is started and its library is missing, `STORE GET` runs by itself. See [14-shared-libraries.md](../spec/14-shared-libraries.md) |
| `TAIL` | `TAIL [name ...] [/lines] [/+line]` | The last 10 lines, or as many as `/lines` says; `/+5` shows everything from line 5 on |
| `TEE` | `command \| TEE name [name ...] [/A]` | Passes its input on and writes it into files, too. `/A` adds to them. A file that gets no more room keeps its old content, and the output goes on |
| `TERNARY` | `TERNARY [number [number]]` | Balanced ternary on the screen: a number with its trits, trytes, base 27 and on a pair of scales; adding and multiplying two numbers step by step; the truth tables of the logic operations, filled in by the processor itself |
| `TOP` | `TOP [/seconds]` | The running programs, live: share of the processor, memory, processor time. `K` ends the chosen one after a question, `C` `M` `N` choose the order, `F1` shows the help. The share is the difference of the ticks the kernel counts, divided by the time that passed |
| `TOUCH` | `TOUCH name [name ...] [/C]` | Gives files the date and time of now; makes an empty file when there is none (not with `/C`). Files on H that are there are left alone: their date could change only by writing them again |
| `TREE` | `TREE [path] [/F]` | Draws the directories; `/F` with files |
| `UNDELETE` | `UNDELETE [name ...] [/L] [/A]` | Brings deleted files on C back (see [file-system.md](file-system.md#undeleting)). Without a name, or with a wildcard, it asks for each file; `/A` does not ask, `/L` only lists. Exit code 1 when nothing was found or a file could not come back |
| `WEB` | `WEB [address \| file]` | `BROWSE` with a window: a guest of WIN, and with windows of characters at the prompt. See [win.md](win.md) |
| `WC` | `WC [name ...] [/R]` | Counts lines, words and characters. `/R` with the directories below |
| `WEAVE` | `WEAVE [rule]` | A loom: each line of trits follows from the one above by a rule of seven trits, which can be changed while it runs |
| `WHICH` | `WHICH name [name ...] [/A]` | Says whether a name is a command of the shell or which file runs. `/A` lists all of them in the order of the search. Exit code 1 when there is none |
| `XCOPY` | `XCOPY from [to] [/S] [/E] [/D] [/V]` | Copies the files of a directory. `/S` also those below, `/E` empty directories, too, `/D` only what is new or newer, `/V` compares every copy with the original. Attributes are not copied |

Examples:

```
C:\>CALC 42 + 0t1T0
  decimal  48
  trits    000000000 00001TT10     0t1TT10
  base 27  00002U                  0z2U
  trytes   high 0, low 48
  letter   0
C:\>CALC "5 & -2"
  decimal  -4
  trits    000000000 0000000TT     0tTT
  base 27  00000W                  0zW
  trytes   high 0, low -4
C:\>CALC "100 >> 2"
  decimal  11
  trits    000000000 00000011T     0t11T
  base 27  00000B                  0zB
  trytes   high 0, low 11
C:\>CALC "1 <=> 2"
  decimal  -1
  trits    000000000 00000000T     0tT
  base 27  00000Z                  0zZ
  trytes   high 0, low -1
C:\>CALC 0z2D
  decimal  67
  trits    000000000 00001T111     0t1T111
  base 27  00002D                  0z2D
  trytes   high 0, low 67
  letter   C
```

(`>> 2` divides by 3² and rounds to nearest: 100 / 9 = 11.1 gives 11. The first line, `trits`, shows the two trytes of the word: the high one, then the low one.)

```
C:\>PS
  Pid Parent Screen State      Address     Size   CPU time  Name
    0      0      1 ready            0        0       0.00  IDLE
    1      0      1 sleeping         0        0       0.15  SYSTEM
    2      1      1 waiting     745754    51408       0.29  COMMAND
    3      1      2 sleeping    694343    51403       0.00  COMMAND
    4      1      3 sleeping    642932    51403       0.01  COMMAND
    7      2      1 ready       633686     9238       0.09  CRASH
    8      2      1 running     623645    10033       0.02  PS
```

`CPU time` is in seconds. The states are those in [kernel.md](kernel.md).

```
C:\>MEM
(shortened: the table of programs and a map line)
all of it 5579766
in use 190269
free 5389497
free in the RAM 606528
free in the upper RAM 4782969
largest free block 4782961
the kernel uses 272142
```

```
C:\>CHKDSK
Checking drive C: TERNDOS

     19683 sectors of 729 trytes, 14348907 trytes in all
       298 for the system: boot sector, allocation table, kernel
      1637 in 171 files and 4 directories
     17748 free, 12938292 trytes

No problems found.
```

```
C:\>SORT /N n.txt            (the lines were 10, 9, 100)
9
10
100
C:\>SORT n.txt
10
100
9
```

```
C:\>FC C:\HELP\CD.TXT C:\HELP\MD.TXT
***** C:\HELP\CD.TXT
    1: CD [path]          also: CHDIR
    ...
***** C:\HELP\MD.TXT
    1: MD path [path ...]          also: MKDIR
    ...
*****
C:\>FC n.txt n.txt
The files are the same
```

(`FC` shows a block of lines from each file for every difference; the lines are shortened here.)

```
C:\>FIND /N "main" C:\SAMPLES\HELLO.C
---------- C:\SAMPLES\HELLO.C
[8]int main(void)
C:\>FIND /C "ECHO" C:\HELP\ECHO.TXT C:\HELP\IF.TXT
---------- C:\HELP\ECHO.TXT: 6
---------- C:\HELP\IF.TXT: 2
```

```
C:\>DEBUG CALC
  C:\BIN\CALC.EXE: 5892 trytes at BASE = 16964, starts at ENTRY = 16964,
  code 5113, variables 385, stack 6561
DEBUG: ? shows the commands, Q ends.
-U ENTRY 4
    16964  N35           PUSH  B
    16965  N3W           PUSH  A
    16966  Z90 6WV       CALL  21229
    16968  YDW 002       LD    D, [SP+2]
-D BASE 9
    16964  -8662 -8671  -486  4261 -1111     2 -1129     4 -1120  ·········
-? 3+4
  7   0t1T1   0z7
-Q
```

`DEBUG` loads a program without starting it. Its output is the machine code (instructions: address, the trytes in base 27, mnemonic) and memory in decimal.

```
C:\W>CC C:\SAMPLES\HELLO.C
C:\SAMPLES\HELLO.EXE: 2418 trytes
C:\W>CC B.C
B.C(1): error: 'y' is not declared
C:\W>ECHO %ERRORLEVEL%
1
```

(`B.C` held `int main(void) { return y; }`.) The compiler on the machine and `tern cc` on the host compile the same language; the machine's compiler produced a smaller `HELLO.EXE` (2418 trytes) than the host's (2560).

### EDIT

`EDIT` is a full-screen editor with menus, windows, undo, find and replace, syntax colours for C, assembly and batch files, and a build command: F5 compiles and runs the program in the window (`.C`, `.ASM`) or runs the batch file. It works with the keyboard and the mouse.

| Keys | Action |
|---|---|
| F1 | help (Shift+F1: keys; Ctrl+F1: help on the word at the cursor) |
| F2, Shift+F2 | save, save as |
| F3, Ctrl+L | find again (Shift+F3 and Ctrl+Shift+L: find again in the other direction) |
| F4, Shift+F4 | next error after a build, or the output screen of the program; previous error |
| F5, Ctrl+F5, Alt+F5 | compile and run; run; output screen |
| F6 | next window |
| F7 | compile only |
| F10 or Alt | menus |
| Ctrl+Z, Ctrl+Shift+Z | undo, redo (also Alt+Backspace, Alt+Shift+Backspace) |
| Ctrl+X, Ctrl+C, Ctrl+V | cut, copy, paste (also Shift+Del, Ctrl+Ins, Shift+Ins) |
| Ctrl+A, Ctrl+F, Ctrl+G, Ctrl+S, Ctrl+O | select all, find, go to line, save, open |
| Alt+X | leave |
| Alt+Plus, Alt+Minus | make the window larger or smaller |

The help of the editor is `C:\HELP\EDIT.HLP`, a text with links. `EDIT HELLO.C +12` opens at line 12; `EDIT A.C A.H` shows two files. In a window of `DESK` that is smaller than a dialog, the box shows the part of the dialog that has the focus; Tab, PgUp, PgDn, the wheel or a click on its frame move it, and arrows in the frame tell where there is more. Messages and help pages are wrapped to the width of the window.

## Where the commands are described in the system

| What | File on the disk |
|---|---|
| `HELP`, `HELP name`, `name /?` | `C:\HELP\NAME.TXT` for each command and tool |
| keys, batch files, redirection, numbers | `C:\HELP\KEYS.TXT`, `BATCH.TXT`, `REDIRECT.TXT`, `TERNARY.TXT` |
| the editor | `C:\HELP\EDIT.HLP` |
| a first look | `C:\README.TXT` |
