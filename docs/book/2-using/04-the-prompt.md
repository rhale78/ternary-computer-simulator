# 4. The prompt: talking to TernDOS

**Level:** Start for sections 1 to 4, School from "Wildcards" on.
**You need:** [chapter 1](01-start-the-machine.md).

The prompt `C:\>` is a conversation. You type a line, the computer does what it says, and writes a new prompt. All transcripts in this chapter were typed on a freshly built system; they are real output, not drawings. Where a result depends on the clock (the time, the free space), yours will differ a little.

## A command is a word and what you want from it

```
C:\>ECHO Hello, TERN-1
Hello, TERN-1
```

`ECHO` is the **command**. `Hello, TERN-1` is its **argument**: what it should work on. Commands do not care about capital letters. File names keep the capitals you gave them, but also do not care when you look for them.

Some commands are **built into** the shell (`COMMAND.EXE`, the program that reads your lines). `ECHO`, `DIR`, `COPY`, `CD`, `TYPE` and some more are of this kind. All other words are the names of **programs**: `CALC` means the file `CALC.EXE`. The shell looks for it in this order:

1. a built-in command of that name;
2. a file `NAME.EXE`, then `NAME.BAT`, in the current folder and then in every folder of the **path**;
3. if you typed a folder or a drive in front (`C:\SAMPLES\HELLO`), exactly there.

```
C:\>PATH
PATH=C:\BIN;C:\SAMPLES;C:\
```

That is why `HELLO` works from every folder: `C:\SAMPLES` is on the path. A command the shell cannot find is not a disaster:

```
C:\>DIRR
Bad command or file name: DIRR
Did you mean DIR? HELP lists the commands.
```

A command that is wrong in another way says what is wrong, and where to read more:

```
C:\>TYPE
TYPE needs the name of a file. Try HELP TYPE
C:\>DEL NOPE.TXT
File not found: NOPE.TXT
C:\>CD NOWHERE
Directory not found: NOWHERE
```

## Asking for help

`HELP` alone lists every command in groups. `HELP name` explains one. `name /?` does the same. These texts are files in `C:\HELP`, one per command (`C:\HELP\COPY.TXT`), and you can read them with `TYPE`.

```
C:\>HELP DATE
DATE [month-day-year]

Shows the date, or sets it: DATE 12-26-2026, also 12/26/26 or 2026-12-26.
It holds for all programs and for the dates of files. The clock has a battery:
it goes on from there, also when the computer is off and on again.

DATE /HOST takes date and time from the computer that runs this simulation
again.

AT waits for a date and a time and then runs a command.
```

Other pages of help: `HELP KEYS`, `HELP BATCH`, `HELP REDIRECT`, `HELP TERNARY`, `HELP MUTEX`.

## Keys at the prompt

| Key | What it does |
|---|---|
| Up, Down | earlier lines (the shell remembers 27) |
| F3 | the last line again |
| Tab, Shift+Tab | finishes a command or file name; press again for the next candidate |
| Left, Right, Home, End | move in the line. Ctrl+Left and Ctrl+Right move by words |
| Backspace, Ctrl+Backspace | delete a letter, delete a word |
| Esc | empties the line |
| Ctrl+C | gives the line up, or stops the program that runs |
| Alt+F1, F2, F3 | three screens; each has its own shell and its own programs |

Try the three screens: type `CALC 1+1` on screen 1, press Alt+F2, type `PS`. The list shows `COMMAND` three times, one for each screen.

## The disk and the folders

A disk is a tree. Its root is `\`. Folders (directories) hold files and other folders. The sign `\` separates the names on the way. `..` means the folder above, `.` this folder.

TernDOS has two drives:

| Drive | What it is |
|---|---|
| `C:` | the system disk. It is *inside* the simulated computer. Your programs, `C:\BIN`, `C:\SAMPLES` |
| `H:` | a folder of your **real** computer, shared with the simulated one. It is the way for files in and out. It exists only if the simulator was started with a shared folder (the web app always has one) |

To change drive, type its letter and a colon. A drive that is not there is explained:

```
C:\>H:
Drive H: is not there. It is a shared folder, and this simulation was started without one
```

(We got this when we ran `tern run` without `--share`. The web page always has the shared folder.) Another letter says:

```
There is no drive X. TernDOS has C: (its own disk) and H: (a shared folder)
```

### Working with folders

This is a complete small session. We make a folder tree, write two files, join them, copy by pattern and tidy up:

```
C:\>MD WORK\2026\JAN
C:\>CD WORK
C:\>ECHO one> a.txt
C:\>ECHO two> b.txt
C:\>COPY a.txt+b.txt c.txt
        2 files joined
C:\>TYPE c.txt
one
two
C:\>COPY *.TXT *.BAK
a.txt
b.txt
c.txt
        3 files copied
C:\>REN *.BAK *.OLD
C:\>DIR /B
2026
a.OLD
a.txt
b.OLD
b.txt
c.OLD
c.txt
C:\>CD \
C:\>TREE WORK
C:\WORK
└──2026
   └──JAN
2 folders
C:\>RD WORK
WORK is not empty. RD /S removes it with everything in it
C:\>RD /S /Q WORK
```

(The prompt after `CD WORK` is `C:\WORK>`; it is left as `C:\>` above because we captured only the output of each line.)

What the built-in commands of this session did:

| Command | What it does |
|---|---|
| `MD path` | makes a folder, and every folder on the way |
| `CD path` | goes to it. `CD ..` up, `CD \` to the root. `CD` alone shows where you are |
| `ECHO text> file` | writes the text into a file ([next chapter](05-batch-and-redirection.md)) |
| `COPY a+b c` | joins two files into a new one. `COPY a+b` adds b to the end of a |
| `COPY *.TXT *.BAK` | copies all matching files, giving the copies another ending |
| `REN old new` | gives a new name; the new name has no path. Wildcards work |
| `DIR /B` | names only. Folders come first |
| `TREE path` | draws the folders |
| `RD path` | removes an empty folder. `/S` removes with contents, after a question; `/Q` does not ask |
| `DEL name` | deletes files. Deleted files on drive C can come back: see `UNDELETE` in [the file tools](programs/files-and-text.md) |
| `TYPE name` | shows a text file |

`DIR` shows the free space, sizes in **trytes** (one tryte holds one character), and dates:

```
C:\WORK>DIR
 Volume in drive C is TERNDOS
 Directory of C:\WORK

a.txt                        4   2026-12-25  19:58
b.txt                        4   2026-12-25  19:58
c.txt                        8   2026-12-25  19:58
               3 file(s)           16 trytes
               0 dir(s)    10,803,780 trytes free
```

`DIR /W` is four names to a row, `/S` goes into subfolders, `/P` waits after each screen, `/A` shows hidden files.

> **Who carries the data?** When `COPY` copies a file from drive C to drive C, it does not carry the trytes itself. It asks the disk chip (U12) to copy sector to sector inside the disk: not a tryte goes over the bus into memory, and the other programs keep their speed. This is the system call `dos_filecopy` ([system calls](../../os/system-calls.md), number 108). On the way to drive H, or from a pipe, the disk cannot do that, and `COPY` reads and writes the data in pieces of ten sectors, as a program would. Why the difference matters is the subject of the lesson *Moving blocks without the processor* in the page, and of [the disk chip](../../hardware/disk.md).

## Wildcards

`*` stands for any number of characters, also none. `?` stands for exactly one. `*.*` matches everything. **The shell does not expand them. Each command does it itself.** That is why the command `ECHO *.C` prints `*.C`:

```
C:\>ECHO *.C
*.C
C:\>DIR C:\SAMPLES\*.BAS /B
CHAT.BAS
CHIMES.BAS
DRAW.BAS
FINDBUG.BAS
GARDEN.BAS
GUESS.BAS
HANOI.BAS
PANTRY.BAS
PRIMES.BAS
ROSES.BAS
SINE.BAS
TABLE.BAS
WEIGH.BAS
WORDS.BAS
```

`DIR`, `COPY`, `DEL`, `REN`, `TYPE`, `FIND`, `FOR`, `MORE` and `DUMP` accept wildcards. Programs you write yourself can too (see [Tern C](../3-programming/c-3-files-and-the-system.md)).

## Environment variables

The shell keeps a list of named texts, the **environment**. Every program it starts gets a copy.

```
C:\>SET
COMSPEC=C:\COMMAND.EXE
PATH=C:\BIN;C:\SAMPLES;C:\
PROMPT=$P$G
```

`SET NAME=value` sets, `SET NAME=` removes. Write `%NAME%` anywhere in a line and the shell puts the value there; an unknown name stays as it is:

```
C:\>SET /A N=5
C:\>SET /A N+=2
C:\>SET /A N=N*N
C:\>SET N
N=49
C:\>ECHO %NOPE%x and %N%
%NOPE%x and 49
```

`SET /A` calculates with the same operators as `CALC` (including `<<`, `>>`, and the trit operations; see [the CALC page](programs/languages-and-tools.md)).

## Changing the prompt

`PROMPT text` changes the prompt. Codes with a dollar sign stand for things that change:

| Code | Shows | Code | Shows |
|---|---|---|---|
| `$P` | drive and folder | `$G` | `>` |
| `$N` | drive only | `$L` | `<` |
| `$D`, `$T` | date, time | `$B`, `$Q` | `\|`, `=` |
| `$V` | name of the system | `$S`, `$_` | space, new line |
| `$E` | the escape character, for colours (`PROMPT $E[96m$P$G$E[0m`) | `$$` | `$` |

`PROMPT` alone gives back `$P$G`.

## Programs that run beside each other

If you end a line with `&` the program is started in the background and the prompt comes back at once. `PS` shows the list of programs, `KILL` ends one by number or by name.

```
C:\>SORT < C:\README.TXT > R.TXT &
[10] started
C:\>PS | FIND /C "COMMAND"
3
[10] SORT has ended
```

(The first line is the number of the process, which will differ.) A background program does not receive Ctrl+C; use `KILL`.

## Exercises

1. Make a folder `DIARY` with two files `MON.TXT` and `TUE.TXT` (use `ECHO text> file`). Join them into `WEEK.TXT`.
2. List the names of the programs of `C:\SAMPLES` that end in `.BAS`.
3. Change the prompt so that it shows the time and then `>`. Put it back.
4. What does `DIR C:\HELP\C*.TXT /B` list? Predict first, then try.
5. Which command shows the largest free block of memory? (Hint: [the system tools](programs/system-tools.md).)
6. Type `ECHO %PATH%`. Then `PATH C:\SAMPLES`. Now type `CALC 1+1`. What happens, and how do you repair it?

## Answers

1. `MD DIARY`, `CD DIARY`, `ECHO monday> MON.TXT`, `ECHO tuesday> TUE.TXT`, `COPY MON.TXT+TUE.TXT WEEK.TXT`. `TYPE WEEK.TXT` shows both lines.
2. `DIR C:\SAMPLES\*.BAS /B` (see the transcript above).
3. `PROMPT $T$G`, then `PROMPT` alone.
4. The help pages of the commands that begin with C: `CAL.TXT`, `CALC.TXT`, `CALENDAR.TXT`, `CALL.TXT`, `CARDS.TXT`, `CC.TXT`, `CD.TXT`, `CHARMAP.TXT`, `CHART.TXT`, `CHKDSK.TXT`, `CLS.TXT`, `CONVERT.TXT`, `COPY.TXT`. (The exact list can grow when somebody adds a help page.)
5. `MEM`.
6. `ECHO %PATH%` prints `C:\BIN;C:\SAMPLES;C:\`. After the change, `CALC` is found nowhere: the output is `Bad command or file name: CALC`, with a wrong guess `Did you mean CALL?`. Repair: `PATH C:\BIN;C:\SAMPLES;C:\`, or start the shell again (`EXIT`; the system starts a new one, which sets the path anew).
