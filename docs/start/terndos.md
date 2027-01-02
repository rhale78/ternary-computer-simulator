# TernDOS: the commands

**Level:** Start to School
**Time:** a look-up page: read the tables once, come back when you need one
**You need:** TernarySim running ([first hour](first-hour.md)).
**You will have:** one working example for every command, and a table that says how TernDOS differs from MS-DOS 5.

TernDOS is made to feel like the DOS of 1990, so that what you know from there works, and what is new stands out. It is not a copy and it runs no program of MS-DOS.

Every example was typed into the real machine, except those with a ‡: they need a window and a mouse, another computer, or a picture file. For those the example comes from the help text of the command. `HELP name` in the machine says more about each one; `name /?` does, too.

## The prompt

| You type | What happens |
|---|---|
| a command and Enter | the shell runs it. Capital letters do not matter in commands |
| Tab | completes a command or a file name; again for the next candidate |
| Up, Down | earlier lines (27 are kept). F3 repeats the last one |
| Ctrl+C | gives the line up, or stops the running program |
| `a & b` | `a` runs in the background, `b` in front |
| `a \| b` | the output of `a` is the input of `b` |
| `a > file`, `a >> file`, `a < file` | output into a file, at its end, input from a file |
| `%NAME%` | the value of a variable |
| Alt+F1, F2, F3 | three screens, each with its own shell |

`C:` is the disk of the machine and `H:` a folder of your real computer. There are no other drives. [Part 2 of the book](../book/2-using/04-the-prompt.md) explains the prompt in full.

## Files and directories

| Command | Example | What it does |
|---|---|---|
| `DIR` | `DIR C:\SAMPLES /B` | lists files; `/W` wide, `/P` by page, `/S` with the folders below, `/B` names only |
| `CD` | `CD C:\SAMPLES` | changes the directory; alone it shows where you are |
| `MD` | `MD C:\WORK` | makes a directory, and those on the way |
| `RD` | `RD C:\WORK /S /Q` | removes a directory; `/S` with everything in it |
| `COPY` | `COPY HELLO.C H:` | copies; to the folder of your computer too. `COPY A.TXT+B.TXT C.TXT` joins |
| `XCOPY` | `XCOPY C:\WORK C:\COPY2` | copies the files of a directory, and `/S` those below |
| `MOVE` | `MOVE HELLO.C HI.C` | moves or renames files and directories |
| `REN` | `REN OLD.TXT NEW.TXT` | gives a new name |
| `DEL` | `DEL OLD.TXT` | deletes files. `ERASE` is the same |
| `UNDELETE` | `UNDELETE OLD.TXT` | brings a deleted file of drive C back, if its place is not used again. Works in the directory it was in |
| `TYPE` | `TYPE C:\README.TXT` | shows a text file |
| `ATTRIB` | `ATTRIB NEW.TXT +R` | read-only, hidden, system |
| `TOUCH` | `TOUCH EMPTY.TXT` | new date, or an empty file |
| `TREE` | `TREE C:\SAMPLES` | draws the directories; `/F` with files |
| `DU` | `DU C:\SAMPLES` | how much is in each directory |
| `WHICH` | `WHICH DIR CALC` | says what runs when you type a name |
| `FILES` ‡ | `FILES C:\SAMPLES` | a file manager on a whole screen |
| `PACK` | `PACK A C:\W.PCK C:\WORK\HELLO.C` | packs files into an archive; `PACK L` lists it, `PACK X` takes them out. Not onto drive H |
| `HASH` | `HASH SUM.C` | two check sums: CRC-32 and SHA-256 |
| `IMAGE` ‡ | `IMAGE H:SEA.PNG SEA.PIC FIT 432 288` | changes a picture: size, colours, sharpen, turn. `.PNG`, `.GIF`, `.BMP` in; `.BMP`, `.PIC` out |

Wildcards: `*` for any run of characters, `?` for one. The shell does not expand them; each command does it itself. So `ECHO *.C` prints `*.C`.

## Text

| Command | Example | What it does |
|---|---|---|
| `EDIT` | `EDIT HELLO.C` | the full-screen editor and programming environment: F2 save, F5 run, Alt+X leave |
| `FIND` | `FIND /N "total" SUM.BAS` | lines that contain a text; `/I` ignores case, `/C` counts, `/V` the others |
| `GREP` | `GREP /N "tot" SUM.BAS` | lines that match a pattern |
| `HEAD` | `HEAD /2 SUM.C` | the first lines |
| `TAIL` | `TAIL /2 SUM.C` | the last lines |
| `SORT` | `DIR /B \| SORT /R` | sorts lines; `/R` backwards, `/N` as numbers, `/U` once |
| `WC` | `WC SUM.C` | counts lines, words and characters |
| `FC` | `FC SUM.C PRIMES.C` | shows how two files differ |
| `MORE` | `TYPE C:\README.TXT \| MORE` | one page at a time |
| `TEE` | `ECHO one two \| TEE T.TXT` | shows what it reads and writes it to a file, too |
| `DUMP` | `DUMP SUM.BAS 0 32` | a file as numbers: decimal, trits, base 27 |
| `CONVERT` | `CONVERT SUM.BAS S.TXT /E:LF` | a file in another form: UTF-8, bytes, trits in bytes |
| `CLS` | `CLS` | clears the screen |

## Programs and languages

| Command | Example | What it does |
|---|---|---|
| `CALC` | `CALC 42 + 0t1T0` | a calculator for whole numbers: answers in decimal, trits and base 27 |
| `CC` | `CC SUM.C` | translates Tern C into `SUM.EXE`; `/B` adds checks of indexes and memory |
| `ASM` | `ASM SUM.ASM` | translates assembly |
| `TCT` | `TCT /R SUM.TCT` | translates a Tercet program; `/R` also runs it |
| `CHECK` | `CHECK DIGITS MY.BAS` | tests your answer to an exercise; `CHECK` alone lists the exercises |
| `TERCET` ‡ | `TERCET SUM.TCT SUM.C` | the first step of `TCT` alone: Tercet to Tern C |
| `BASIC` | `BASIC SUM.BAS` | runs a BASIC program; alone: a prompt |
| `TB` ‡ | `TB SUM.BAS` | BASIC with windows: edits, runs step by step, explains. `TB /RUN SUM.BAS` runs at once |
| `TIDE` ‡ | `TIDE C:\SAMPLES\GREET.TCT` | the editor for Tercet, with help and a debugger |
| `DEBUG` ‡ | `DEBUG HELLO` | looks into memory; `U` shows instructions |
| `SHEET` ‡ | `SHEET` | a table that calculates, with formulas like `=B2*1.19` |
| `TERNARY` ‡ | `TERNARY 6` | shows a number as trits, trytes and base 27, and on a pair of scales. `HELP TERNARY` is the short guide to numbers here |

## The system

| Command | Example | What it does |
|---|---|---|
| `HELP` | `HELP COPY` | the list of commands, or one command |
| `VER` | `VER` | version of TernDOS and the machine |
| `VOL` | `VOL H:` | the name of a disk |
| `DATE`, `TIME` | `TIME 13:45` | show or set |
| `CAL` | `CAL 12 2026` | a calendar; `/S` begins on Sunday |
| `AT` | `AT 23:59 ECHO hi` | waits for a time, then runs the command once |
| `SET` | `SET /A N=6*7` | variables; `/A` calculates |
| `PATH` | `PATH C:\BIN;C:\SAMPLES` | where programs are looked for |
| `PROMPT` | `PROMPT $P$G` | the text before the cursor |
| `PS` | `PS` | lists the running programs |
| `TOP` ‡ | `TOP /2` | the same, again every 2 seconds |
| `KILL` | `KILL 12` | ends a program by number or name |
| `MEM` | `MEM` | memory for programs: used, free, who has it |
| `MUTEX` | `MUTEX` | the locks that programs hold |
| `BENCH` | `BENCH CPU` | clock cycles for nine kinds of instruction, with and without caches and pipeline |
| `PERF` | `PERF CALC 2+3` | where the time of a program goes: instructions, sleep, waiting for memory, transfers |
| `CHKDSK` | `CHKDSK` | checks the file system |
| `DIAG` | `DIAG 1` | tests the whole machine: 40 tests, every chip |
| `EXIT` | `EXIT` | ends the shell (a new one starts at once) |

## Batch files

A file that ends in `.BAT` holds command lines. Its name runs it.

| Command | Example | What it does |
|---|---|---|
| `ECHO` | `ECHO hello` | prints text; `ECHO OFF` stops the lines being shown |
| `REM` | `REM a remark` | does nothing |
| `PAUSE` | `PAUSE` | waits for a key |
| `IF` | `IF EXIST A.TXT ECHO yes` | tests a file, a text or the exit code |
| `FOR` | `FOR %F IN (A B C) DO ECHO %F` | does a command for each; `FOR /L` counts |
| `GOTO` | `GOTO END` | jumps to a label `:END` |
| `CALL` | `CALL OTHER.BAT x y` | runs another batch file and comes back |
| `SHIFT` | `SHIFT` | `%2` becomes `%1`, and so on |
| `EXIT /B` | `EXIT /B 5` | ends a batch file with an exit code; `%ERRORLEVEL%` has it |

Inside a batch file use `%%F` for the variable of `FOR`. There is no `&&` and no `||`: use two lines and `IF NOT ERRORLEVEL 1`. [Part 2, chapter 5](../book/2-using/05-batch-and-redirection.md) has examples.

## The network

Between machines inside the simulation, and, if you open the [gateway](../guide/internet.md), to the internet. `HELP INTERNET` lists them.

This version carries no encryption: use no real passwords.


| Command | Example | What it does |
|---|---|---|
| `IPCONFIG` | `IPCONFIG` | the addresses of this computer |
| `PING` | `PING 127.0.0.1 2` | `127.0.0.1 answers: 32 bytes there and back in 8 ms, time to live 64` |
| `TRACERT` | `TRACERT 127.0.0.1` | the way of a datagram |
| `NSLOOKUP` | `NSLOOKUP localhost` | the address of a name: `localhost  127.0.0.1` |
| `NETSTAT` | `NETSTAT` | which program uses which port |
| `NET` ‡ | `NET SHARE C:\SAMPLES` | shares a folder with other machines; `NET COPY`, `NET CHAT` |
| `LINK` ‡ | `LINK CHAT` | talks over the serial plug |
| `FTP`, `FTPD` ‡ | `FTPD C:\SAMPLES` | gets and puts files; serves a directory |
| `TELNET`, `TELNETD` ‡ | `TELNET ANNA` | types on another machine; lets others type on this one |
| `HTTPD` ‡ | `HTTPD C:\WEB 80` | a web server for one directory |
| `BROWSE`, `WEB` ‡ | `BROWSE C:\WEB\INDEX.HTM` | shows pages of HTML with pictures; `WEB` in a window |

## The desktop and the small windows

| Command | What it opens |
|---|---|
| `WIN` ‡ | the desktop: windows, icons, a mouse. Paint, Notes, a calculator, a clock, Files, Terminal |
| `DESK` ‡ | windows made of text, for the screen without graphics |
| `CALENDAR`, `TASKS`, `CARDS`, `CHART`, `LOGIC`, `MUSIC`, `CHARMAP`, `VIEW` ‡ | the programs of the group Extras: a calendar with notes, a to-do list, a box of cards, charts, a lab for ternary gates, a music box, all the signs, pictures |
| `DRIFT`, `WEAVE` ‡ | a puzzle with a boat on a river; a loom that weaves rows of trits |

## TernDOS against MS-DOS 5

The right-hand column is the list of commands of MS-DOS 5.0 in [Microsoft's knowledge base article Q71986](https://jeffpar.github.io/kbarchive/kb/071/Q71986/). I compared the names by eye; where this page says "missing" it means there is no program of that name in `C:\BIN` and no built-in command.

### Same

Same name and same job (the switches may differ): `DIR CD MD RD COPY DEL ERASE REN TYPE CLS DATE TIME VER VOL SET PATH PROMPT ECHO PAUSE REM IF FOR GOTO CALL SHIFT EXIT ATTRIB XCOPY MORE SORT FIND FC TREE UNDELETE CHKDSK MEM DEBUG EDIT HELP`. `COMMAND` starts a shell, and `COMMAND /C line` runs one line.

### Different

| What | MS-DOS 5 | TernDOS |
|---|---|---|
| numbers | bits, bytes (8 bits) | trits, trytes (9 trits). `DIR` shows sizes in trytes |
| drives | `A:` to `Z:` | `C:` and `H:` only |
| `&` | not a command character | runs the left command in the background |
| `&&`, `\|\|` | not in DOS 5 either | still not there: use `IF NOT ERRORLEVEL 1` |
| pipes | `a \| b` ran `a` to the end first, through a temporary file (as I know it) | all programs of a pipe run at the same time, through a pipe of 2,187 trytes |
| wildcards | the command expands them | the same: each command does it, the shell does not |
| editing a line | `DOSKEY` is a program | built in: Tab completes, 27 lines of history |
| `EDIT` | a text editor | also compiles and runs C and assembly (F5) with the errors marked |
| `QBASIC` | BASIC in windows | `TB` and `BASIC` |
| the graphical shell of DOS 5 | a shell with windows | `WIN` (graphics) and `DESK` (text) |
| `DEBUG` | a monitor | a smaller monitor; `U` lists instructions |
| `MOVE` | not in DOS 5 | built in `MOVE` |
| names of files | 8.3 | names keep the case you gave; capital letters do not matter when you look for them |

### Missing

Nothing like these is in TernDOS: `FORMAT FDISK SYS LABEL DISKCOPY DISKCOMP BACKUP RESTORE REPLACE RECOVER SUBST JOIN ASSIGN APPEND PRINT MODE CHCP KEYB GRAPHICS GRAFTABLE EXPAND EDLIN EXE2BIN COMP EMM386 FASTOPEN NLSFUNC SETVER SHARE MIRROR UNFORMAT BREAK CTTY VERIFY` and `CONFIG.SYS`. There is one disk, made by the build, and no memory manager or country settings. Programs that need them have nothing to wait for.

### Extra

TernDOS has these, and DOS 5 has not: `CALC CC ASM TCT TERCET TB TIDE BASIC` (languages), `WIN DESK`, `GREP HEAD TAIL WC TEE TOUCH DU WHICH HASH PACK CONVERT DUMP IMAGE VIEW`, `PS TOP KILL PERF MUTEX DIAG BENCH AT CAL`, the network programs, the programs of the Extras group, and the boot of three screens at once. The reason is not that DOS 5 was lacking, but that this computer is made for looking inside.
