# 12. Quick reference card

**Level:** all. Print it, or keep it open.
**You need:** nothing; each line points to the chapter that explains it.

## Page

| Key | Action |
|---|---|
| F8 | run / pause |
| F9, Shift+F9 | step, step back |
| F10, F11, Shift+F11, Ctrl+F10 | (Code view) over, into, out, run to line |
| F9 on a line, Ctrl+F9 | (Code view) breakpoint, breakpoint with a condition |
| Alt+1 .. Alt+8 | depth 1 to 8 |
| Ctrl+Alt | give the keys back to the page |
| Ctrl+Shift+C, Ctrl+Shift+V | copy the screen, type the clipboard |
| F1 | help |

## Prompt

| Key | Action |
|---|---|
| Up, Down, F3 | earlier lines, the last line |
| Tab | complete |
| Esc | empty the line |
| Ctrl+C | stop |
| Ctrl+Z, Enter (empty line) | end of input |
| Alt+F1, F2, F3 | screens 1 to 3 |

## Commands (built in)

| Command | Use |
|---|---|
| `HELP [name]`, `name /?` | list of commands, one page |
| `DIR [path] [/W /S /P /B /A]` | list files |
| `CD`, `MD`, `RD [/S /Q]` | go to a folder, make one, remove one |
| `COPY a b`, `COPY a+b c` | copy, join. For H: `/A` text, `/B` bytes, `/T` every tryte |
| `REN old new`, `DEL name [/Q]` | rename, delete |
| `TYPE name` | show a text |
| `ECHO text`, `SET`, `PATH`, `PROMPT`, `CLS`, `VER`, `VOL`, `DATE`, `TIME` | text, variables, search path, prompt |
| `KILL [pid or name]` | end a program |
| `EXIT [/B] [code]` | end the shell, or only a batch file |
| `IF`, `FOR`, `GOTO`, `CALL`, `SHIFT`, `REM`, `PAUSE` | batch files ([chapter 5](05-batch-and-redirection.md)) |

## Redirection

| Write | Meaning |
|---|---|
| `> f`  `>> f`  `< f` | output to file, add to file, input from file |
| `2> f`  `2>&1` | errors to file, errors with the output |
| `> NUL` | throw away |
| `a \| b` | pipe |
| `cmd &` | background |
| `%NAME%`, `%ERRORLEVEL%` | variable, last exit code |
| `*` `?` | wildcards (each command expands them itself) |

## Programs of `C:\BIN` ([index](programs/README.md))

| Program | Use |
|---|---|
| `EDIT name` | editor. F5 run, F7 translate, F4 next error, F2 save, Alt+X leave |
| `CC file.c [-S] [-o x.exe]` | C compiler |
| `ASM file.asm [-l x.lst]` | assembler |
| `BASIC [file.BAS]` | BASIC |
| `CALC expr` | calculator: decimal, trits, base 27 |
| `DEBUG [program]` | monitor: D, U, E, F, S, L, P, ?, Q |
| `DUMP name [/D /T /Z]` | numbers of a file. `/X` for bytes |
| `CONVERT a b [/FROM:x /TO:y]` | another form: UTF8, BYTES, TRITS, HEX... |
| `HASH name [/T]` | CRC-32 and SHA-256 |
| `FIND "t" [/I /N /C /V]` | lines with a text |
| `SORT [/R /N /U /+n]` | sort lines |
| `FC a b [/B /I]` | compare |
| `MORE name` | page by page |
| `TREE [path] [/F]` | folders as a tree |
| `FILES [folder]` | file manager |
| `UNDELETE [name] [/L /A]` | bring files back |
| `PS`, `MEM`, `MUTEX`, `CHKDSK` | look at the system |
| `DIAG [rounds] [/Q] [word]` | test the computer; `/Q` is the quick run |
| `IMAGE in [out] [words]` | change a picture (`.PNG`, `.GIF`, `.BMP`, `.PIC`) |
| `CC /B file.c` | compile with checks of indexes and memory |
| `NET`, `PING`, `LINK` | network and serial cable |
| `WIN`, `DESK` | windows |

## Numbers

| Form | Example | Value |
|---|---|---|
| decimal | `42` | 42 |
| trits (`T` is -1) | `0t1T0` | 6 |
| base 27 (digits `0`-`9`, `A`-`D`, `M`-`Z`) | `0z1M` | 14 |
| hexadecimal | `0x1F` | 31 |
| a character | `'A'` | 65 |

A tryte is 9 trits: -9,841 to 9,841. A word is 18 trits (two trytes): -193,710,244 to 193,710,244. A sector is 729 trytes; the disk has 19,683 sectors.

Powers of 3: 1, 3, 9, 27, 81, 243, 729, 2,187, 6,561, 19,683.

## Checked

Every value on this card was seen on the machine or is in the reference pages: [../../os/shell.md](../../os/shell.md), [../../guide/running.md](../../guide/running.md), `HELP`.

## Exercises

1. Without looking, write down the key that runs a program in `EDIT`. Check it here.
2. What does `0z1M` say in decimal? (Hint: the page above.) Check with `CALC`.
3. Which line of the card tells you how to see only the names of a folder?

## Answers

1. F5.
2. 14: 1 × 27 + M, and M is -13.
3. `DIR [path] [/W /S /P /B /A]`: the switch `/B`.
