# 5. Pipes, redirection and batch files

**Level:** School.
**You need:** [chapter 4](04-the-prompt.md): you can make files and folders and you know what the path is.

Typing the same ten lines every day is boring. A computer should do that. This chapter shows three ways to make TernDOS do more with less typing: send output somewhere else (**redirection**), join programs end to end (**pipes**), and write down a list of commands once (**batch files**).

## Where the output goes

Every program has three channels, set by the system when it starts:

| Channel | Number | Normal source or goal |
|---|---|---|
| standard input | 0 | the keyboard |
| standard output | 1 | the screen |
| standard error | 2 | the screen |

A command line can connect them to files:

| Write | Meaning |
|---|---|
| `cmd > file` | output into the file, replacing what was there |
| `cmd >> file` | output added to the end of the file |
| `cmd < file` | input read from the file |
| `cmd 2> file`, `cmd 2>> file` | the error messages into a file |
| `cmd > file 2>&1` | both channels into one file |
| `cmd > NUL` | throw the output away. `NUL` exists in every folder |

```
C:\>ECHO a > T1.TXT
C:\>ECHO b >> T1.TXT
C:\>TYPE T1.TXT
a
b
C:\>SORT < T1.TXT
a
b
C:\>DIR C:\NOPE > NUL
File not found: C:\NOPE
C:\>TYPE NOPE.TXT 2> ERR.TXT
C:\>TYPE ERR.TXT
File not found: NOPE.TXT
```

Look at the middle line. `> NUL` threw the *output* away, but the *error message* still came to the screen. That is the point of having two channels: you can hide the output of a command and still see that it went wrong.

### Programs that read the keyboard

`SORT` with no file reads standard input, which is the keyboard: type lines, and end the input with **Ctrl+Z** at the start of an empty line. It then writes the lines sorted. `COPY CON NOTE.TXT` does the same with a file as the goal. These two programs use the kernel's small line editor: the arrows work, the history is 16 lines.

## Pipes

`a | b` connects the output of `a` to the input of `b`. No file is made in between. Up to nine programs can stand in a row.

```
C:\>TYPE C:\README.TXT | FIND /I /C "trit"
3
C:\>TYPE T1.TXT | SORT /R
b
a
```

The first line says: show the text of README; give it to FIND; count (`/C`) the lines that have the word "trit", ignoring case (`/I`). The answer is 3.

A long one, three programs in a row:

```
C:\>DIR /B C:\BIN | FIND /I ".exe" | SORT /R
XCOPY.EXE
WIN.EXE
WHICH.EXE
...
ASM.EXE
```

(shortened; there are about seventy names). `DIR /B` lists names, `FIND` keeps the lines with `.exe`, `SORT /R` writes them backwards. The sample `PIPES` shows two *programs of one author* working together, one that makes numbers and one that filters them:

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

**All programs of a pipe run at the same time.** Each one reads what the one before writes, through a buffer of the kernel (2187 trytes). When the buffer is full, the writer waits; when it is empty, the reader waits; when the writer has ended, the reader sees the end of the file. In Part 5, [the kernel](../5-inside/README.md) shows how that is done.

## Programs in the background

An `&` at the end starts the program and gives the prompt back. The shell says `[number] started`, and `[number] NAME has ended` later (with `with code n` when the exit code is not 0). Background programs get no Ctrl+C. Use `KILL name` or `KILL number`; `KILL` alone lists what you can kill. The shell follows 18 background jobs at most.

```
C:\>KILL
KILL needs the number or the name of a program. These are running:
    2  COMMAND           screen 1, 54,756 trytes
    3  COMMAND           screen 2, 54,751 trytes
    4  COMMAND           screen 3, 54,751 trytes
```

## Batch files

A **batch file** is a text file whose name ends in `.BAT`. Each line is a command, as if you typed it. The name of the file (without the ending) starts it. You write one with `EDIT` (chapter 6).

`TEST.BAT`, written for this book, uses most of the features. We typed it on drive H and ran `TEST one two`:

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

`OTHER.BAT` held one line: `ECHO in other: %0 %1 %2`.

Line by line:

| Line | What it does |
|---|---|
| `@ECHO OFF` | do not print the commands, only what they write. The `@` hides this very line. (Without it you would see every line before it runs.) |
| `REM a test` | a remark; nothing happens |
| `SET /A N=1` | a variable with a number |
| `:LOOP` | a **label**: a place that `GOTO` can jump to |
| `ECHO round %N% of %1` | `%N%` is the variable; `%1` is the first argument of the batch file (`one`) |
| `IF NOT %N%==4 GOTO LOOP` | jump back as long as N is not 4. This is a loop |
| `FOR %%F IN (a b c) DO ...` | once for each word; in a batch file the variable is written `%%F` |
| `FOR /L %%I IN (3,-1,1) DO ...` | counts: start, step, end |
| `IF EXIST ... ( ... ) ELSE ( ... )` | in a batch file the brackets may span lines |
| `SHIFT` | moves the arguments by one: `%1` becomes what was `%2` |
| `%*` | all arguments, from the first on |
| `CALL OTHER.BAT x y` | runs another batch file and **comes back**. Without `CALL`, the other file takes the place of this one |
| `EXIT /B 5` | ends only the batch file, with the code 5 |

Other rules:

* Arguments are `%0` (the name used) to `%9`; 27 are kept.
* `GOTO :EOF` jumps to the end of the file.
* Batch files can call each other nine levels deep.
* Ctrl+C ends a batch file.
* `EXIT` (without `/B`) ends the shell. The system starts a new one on that screen.

### Testing results: ERRORLEVEL

Every program ends with a number, its **exit code**. 0 means: fine. `IF ERRORLEVEL n` is true when the last code was **n or larger**. `FIND` for example gives 0 when it found something and 1 when it did not:

```
C:\>FIND "main" C:\SAMPLES\HELLO.C > NUL
C:\>ECHO %ERRORLEVEL%
0
C:\>FIND "zzz" C:\SAMPLES\HELLO.C > NUL
C:\>ECHO %ERRORLEVEL%
1
```

The built-in commands that work with files and folders (`CD`, `DIR`, `TYPE`, `DEL`, `MD`, `RD`, `COPY`, `REN`) also set it, and `KILL`. Others leave it alone. The shell has no `&&` and no `||`; it tells you so, and says to use two lines and `IF NOT ERRORLEVEL 1`.

### A useful batch file

This one copies all text files of a folder to a backup folder on drive H. If you forget the folder, it explains itself.

```
@ECHO OFF
REM SAVE.BAT - copy the .TXT files of a folder to H:\BACKUP
IF "%1"=="" GOTO HELP
MD H:\BACKUP
FOR %%F IN (%1\*.TXT) DO COPY %%F H:\BACKUP > NUL
ECHO done
GOTO :EOF
:HELP
ECHO usage: SAVE folder
```

```
H:\>SAVE
usage: SAVE folder
H:\>SAVE C:\HELP
done
```

(The first version of this file printed `1 file copied` once per file. The `> NUL` after `COPY` sends those away.) A batch file that sets `PATH` or `PROMPT` for the whole session belongs to `AUTOEXEC.BAT`; read it with `TYPE C:\AUTOEXEC.BAT` and change it with `EDIT C:\AUTOEXEC.BAT`. It runs once, when the first shell starts.

## Exercises

1. Write a batch file `HI.BAT` that prints `Hello`, then the first argument if there is one, otherwise `nobody`.
2. Use a pipe to count how many lines `C:\README.TXT` has. (`FIND /C` counts lines that contain a text; `/V` turns it around. Which text does no line contain?)
3. Write a batch file that counts down from 5 to 1 with `FOR /L` and then prints `liftoff`.
4. What is `%ERRORLEVEL%` after `TYPE NOPE.TXT`? After `TYPE C:\README.TXT`?
5. What is the difference between `A > F` and `A >> F` when you run it twice?
6. A friend writes `DIR C:\NOPE > NUL` and complains that the error message still appears. Explain.

## Answers

1. `@ECHO OFF` / `ECHO Hello` / `IF "%1"=="" ECHO nobody` / `IF NOT "%1"=="" ECHO %1`.
2. `TYPE C:\README.TXT | FIND /C /V "@@@"` prints `45`: the number of lines that do *not* contain `@@@`, which is every line.
3. `FOR /L %%I IN (5,-1,1) DO ECHO %%I` and then `ECHO liftoff`.
4. 1 after the error and 0 after the working `TYPE`.
5. `>` empties the file first. After two runs `>` leaves one copy of the output and `>>` two.
6. `> NUL` redirects standard output (channel 1) only. The message goes to standard error (channel 2). To hide both: `DIR C:\NOPE > NUL 2>&1`.
