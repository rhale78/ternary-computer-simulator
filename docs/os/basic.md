# BASIC

`BASIC.EXE` is the BASIC of TernDOS. It is a full program of about 11,500 lines of Tern C in `os/bin/basic/`, and it has two modes: it runs a program from a file, or it shows a prompt where you type statements and whole programs. It is made for learning. Its numbers are balanced ternary all the way down, and a few of its rules differ from other BASICs because of that.

Every example in this page was run on the system (`tern run` with `--type`, or `BASIC file.BAS` on a disk image). Where the older specification says something different, the code is right.

## Starting

| You type | What happens |
|---|---|
| `BASIC` | The prompt. A banner, then `Ok`. |
| `BASIC FILE.BAS one two` | Runs the program. What stands behind the file is `COMMAND$` for it: `one two`. The exit code (`%ERRORLEVEL%`) is 0, or 1 after an error. A program stopped with Ctrl+C also gives 1. |
| `BASIC /C FILE.BAS` | Translates the program and does not run it. A mistake is shown as `FILE.BAS(line): error: text`, the form that `EDIT` understands. Exit code 1 for a mistake, 0 for none. A `POKE` or `OUT` gives a warning, also with exit code 0: a wrong place can stop the machine. |
| `BASIC /?` | The help page (`C:\HELP\BASIC.TXT`). |
| `HELP BASIC` | The same page, from the shell. At the BASIC prompt, `HELP` shows it too. |

`BASIC.EXE` lives in `C:\BIN`, so it is found from every directory. It is 99,677 trytes.

A first session (the `Ok` lines are the prompt's own):

```
C:\>BASIC
BASIC for TernDOS. HELP shows the words, SYSTEM leaves.
Ok
PRINT 1 < 2, 2 < 1, 5 XOR 3
 1            -1             8
Ok
PRINT 0t+0-, TRIT$(8), TRIT(8,0)
 8            +0-           -1
Ok
SYSTEM
C:\>
```

## The prompt

A line that begins with a number is stored in the program. Any other line runs at once. The number may be 1 to 9,999,999; a stored line with the same number replaces the old one, and a number with nothing behind it removes the line.

| Command | What it does |
|---|---|
| `RUN` | Translates the whole program and runs it from the first line. All variables start empty. |
| `RUN 100` | Runs from line 100 (the whole program is still translated first). |
| `RUN "X"` or `RUN X` | Loads `X.BAS`, then runs it. |
| `LIST`, `LIST 10-50`, `LIST 20`, `LIST 20-`, `LIST -50` | Shows lines. |
| `NEW` | Removes the program and all variables. |
| `LOAD "X"` | Loads `X.BAS`. The `.BAS` is added when the name has no extension. Quotes are optional. |
| `SAVE "X"` | Saves. Without a name, uses the name of the program that was loaded. |
| `DELETE 10-20` | Removes lines. It needs numbers: `DELETE` alone gives an error, and `NEW` removes everything. |
| `RENUM 100, 5` | Numbers the lines from 100 in steps of 5. Without numbers it is `RENUM 10, 10`. GOTO and GOSUB targets follow. |
| `FILES`, `FILES *.TXT` | Lists files; the default pattern is `*.BAS`. |
| `EDIT`, `EDIT 120` | Saves the program and starts `EDIT.EXE` on it (at line 120 when that line exists), then loads it again. A program without a name goes through a temporary `NONAME.BAS`. |
| `CONT` | Goes on after Ctrl+C or `STOP`. |
| `TRON`, `TROFF` | Shows the line number in square brackets before each line that runs, or stops doing so. |
| `SYSTEM`, `BYE`, `QUIT` | Leave BASIC. Ctrl+Z at an empty prompt leaves, too. |

`LIST`, `RUN` and the other commands of this table work only at the prompt, alone on their line. In a program they give `RUN works only at the prompt, alone on its line`.

A short session with a stored program:

```
10 FOR I = 1 TO 3
20 PRINT I, SQR(I)
30 NEXT
RUN
 1             1
 2             1.414213562
 3             1.732050808
Ok
RENUM 100, 5
Ok
LIST 100-105
100 FOR I = 1 TO 3
105 PRINT I, SQR(I)
Ok
SAVE "T"
Ok
NEW
Ok
FILES
T.BAS
```

Ctrl+C stops a running program. The message is `Stopped in line 10` and `CONT` goes on; at the prompt itself Ctrl+C shows `^C`. A statement typed at the prompt can use the variables of the stopped program.

`TRON` after a stop shows the line numbers as the program goes on:

```
10 PRINT "A": STOP: PRINT "B"
RUN
A
Stopped in line 10
Ok
CONT
B
```

### Files without line numbers

A file may have no line numbers at all. `LOAD` and `RUN` lend the numbers 10, 20, 30 ... so that `LIST` and `EDIT` work, and `SAVE` leaves them out again unless a `GOTO` refers to one. A file where only some lines have numbers is numbered upwards by one from the last given number; if there is no room (`I cannot number the lines of this file: there is no room before line n`) the load fails. Without numbers, a line may begin with a label, `name:`, which `GOTO` and `GOSUB` can use. The samples in `C:\SAMPLES\*.BAS` have no numbers. A comment begins with `REM` or with an apostrophe `'`.

Error messages name the line as the file shows it: for a file without numbers, the position in the file.

### Keys at the prompt

The prompt reads lines as the shell does: Up and Down bring back the last nine lines, Esc empties the line. See `HELP KEYS`. Ctrl+C is read as a key, not as a signal, so a program can be stopped only where it looks at the keyboard. It does so at least every nine jumps back (`PATIENCE` in `run.c`), and during `SLEEP`.

## The language

### Names and types

| Name | Type | Holds |
|---|---|---|
| `N` | real | a real number (36 trits, see below) |
| `N%` | whole | a whole number of 18 trits, -193,710,244 to 193,710,244 |
| `N$` | text | up to 19,683 characters |

A name is made of letters, digits, the underscore and points, and begins with a letter or an underscore; case does not matter and only the first 30 characters count. `!` and `#` behind a name mean a real number, and `&` a whole one like `%` (`N%` and `N&` are two variables). A name without such a character is a real number, unless the program says something else in one of these ways:

| Written | Means |
|---|---|
| `DEFINT I-N, X` | names that begin with these letters are whole numbers from here on. `DEFLNG` does the same with `&`, `DEFSTR` makes them texts, `DEFSNG` and `DEFDBL` real numbers again. It must be the first word of a line of the main program, and it counts for the lines behind it, those of a `SUB` too. |
| `DIM N AS INTEGER` | `N` is a whole number in this `SUB` or in the main program (with `SHARED`: everywhere). The types are `INTEGER` and `LONG` (both the whole number of 18 trits), `SINGLE` and `DOUBLE` (both the real number of 36 trits), `STRING`, `STRING * 20` (always 20 characters: a longer text is cut, a shorter one gets spaces), `TRIT` (a whole number that can only be -1, 0 or 1) and each [`TYPE`](#records) of the program. Also in `REDIM`, `STATIC` and `SHARED`, for parameters, and for the result: `FUNCTION F (T AS STRING) AS INTEGER`. |

`N` and `N%` are the same variable while `N` is a whole number by `DEFINT` or `AS INTEGER`, as in QBasic. A name that is not a word of BASIC and not used before makes a new variable, empty (0 or the empty text). Arrays need `DIM`, or are made on first use with indices 0 to 10. The type of `a + b` is the larger one of the two (text < whole < real), because the three types are three trits in that order (`TEXT -1`, `WHOLE 0`, `REAL 1` in `basic.h`).

Constants:

| Written | Is |
|---|---|
| `42`, `-7` | whole when it fits, else real |
| `3.14`, `1E5`, `1.5E-3` | real |
| `"text"` | text; there is no escape for a quote mark |
| `0t1T0`, `0t+0-` | whole, in trits: `1`, `+` for plus one; `T`, `t`, `-` for minus one. 1 to 18 digits. `0t+0-` is 8 |
| `0z1M` | whole, base 27, digits `M`..`Z` for -13..-1, `0`..`9`, `A`..`D` for 10..13 |
| `0x1F`, `&H1F`, `&O17`, `&B101` | whole, hexadecimal, octal and binary. `&HFFFF` is 65,535: a word has 18 trits, so nothing wraps to -1 at 16 bits |
| `&T1T0`, `&T+0-` | the same as `0t1T0` and `0t+0-`, for those who like `&H` |

A `TRIT` gets its value only by `=`, where it is checked (`A TRIT is -1, 0 or 1, but not 5`); `INPUT` and `READ` into one are refused. The words `CHAIN`, `COMMON`, `DRAW`, `GET`, `OPTION`, `PALETTE`, `PLAY`, `PUT`, `TYPE`, `VIEW` and `WINDOW` came later than the first programs. They are words of BASIC only at the beginning of a statement, so `type = 5` still names a variable, and a `SUB` with such a name is called and not the statement.

These forms also work in `VAL`, `INPUT` and `DATA`. `+` and `-` are digits of `0t` and `&T` only when the first digit is one of them, so `FOR I=0TO9` and `0XOR 1` still read as you expect.

A whole number that grows past 193,710,244 does not wrap; it stops the program with `The result is too large for whole numbers (193710244 is the limit)`. A number with a point is a real. `X% = 7.6` rounds to 8.

### Records

```
TYPE Person
  who AS STRING * 8
  age AS INTEGER
END TYPE
DIM p AS Person, all(1 TO 3) AS Person
p.who = "Ann": p.age = 30
all(2) = p
all(2).age = all(2).age + 1
PRINT all(2).who; all(2).age; LEN(p)
```

Output: `Ann      31  10`. A `TYPE` stands in the main program, each field on a line of its own. A field can be a record itself (`p.home.x`). Whole records work in `=`, `SWAP`, `GET #`, `PUT #`, as parameters (`SUB Show (p AS Person, all() AS Person)`), in `SHARED` and `COMMON`, and in `LEN`, which gives the size in a file: 2 trytes for a whole number, 4 for a real, 1 for a `TRIT`, n for a `STRING * n`. Anywhere else BASIC asks for a field. Like all values, a record is copied when it goes to a `SUB`; an array of records is shared with it.

### Operators

From the weakest to the strongest:

| Rank | Operators |
|---|---|
| 1 | `OR`, `XOR` |
| 2 | `AND` |
| 3 | `NOT` |
| 4 | `=` `<>` `<` `>` `<=` `>=` |
| 5 | `+` `-` (also joins texts with `+`) |
| 6 | `MOD` |
| 7 | `\` (whole division) |
| 8 | `*` `/` |
| 9 | the sign, `-x` |
| 10 | `^` |

Brackets go 30 deep. `7 \ 2` is 3 and `-7 \ 2` is -3 (towards zero). `7 MOD 3` is 1 and `-7 MOD 3` is -1. `/` always gives a real: `7 / 2` is 3.5. `2 ^ -1` is 0.5. A power of 0 or of a negative number needs a whole exponent. Texts can be compared with the six comparison signs; `-` and `*` on texts give `I can add texts, but not subtract or multiply them`.

### What is different from other BASICs

| Topic | Here | Other BASICs |
|---|---|---|
| True and false | **true is 1, false is -1**. A comparison gives one of the two. | true is -1, false is 0 |
| Zero as a truth value | `IF`, `WHILE` and `UNTIL` take a number **above 0** as true. 0 and negative numbers are false. | any non-zero is true |
| `AND`, `OR`, `NOT` | work trit by trit: minimum, maximum, sign turned around | bit by bit |
| `XOR` | the **sum of each pair of trits without carry**: `1 XOR 1` is -1, `5 XOR 3` is 8 | bit by bit exclusive or |
| `BRANCH` | a three-way choice on the sign of a number | none |
| `TRIT$(n)`, `TRIT(n, i)` | the trits of a number as `+0-` text, and one trit by place | none |
| `0t`, `&T`, `0z` constants, `BASE27$` | balanced ternary and base 27 | only `&H` and `&O`, which work here, too |
| `INTEGER` and `LONG` | the same type, 18 trits | 16 and 32 bits |
| Numbers | balanced ternary reals with 10 decimal digits shown | binary floating point |
| `STR$(5)` | `" 5"`, with the room for the sign, as `PRINT` shows it | the same in most BASICs |
| Variables in a `SUB` | belong to the `SUB`, unless named in `SHARED` or made with `DIM SHARED` | static or global |

Why true is 1 and false is -1: a comparison makes three trits, one each for "less", "equal" and "greater", with `WHEN(less, equal, greater)` in `basic.h`. With true as 1 and false as -1, the trit-by-trit `NOT`, `AND` and `OR` give the right answer on comparisons. Examples:

```
PRINT 3 = 3, 3 > 5, 3 <> 3
 1            -1            -1
PRINT 5 AND 3, 5 OR 3, 5 XOR 3, NOT 5
-4             12            8            -5
PRINT 1 < 2 AND 2 < 3
 1
```

`5` is `+--` in trits and `3` is `0+0`. `AND` takes the lower trit of each place (`0--`, which is -4), `OR` the higher (`++0`, which is 12), `XOR` adds them without carry (`+0-`, which is 8), and `NOT` turns each sign around (`-++`, which is -5). `1 XOR 1` is `-1` because `+` plus `+` is `-` with a carry that is dropped.

Truth of numbers in conditions:

```
IF 5 THEN PRINT "five is true"
five is true
IF 1 THEN PRINT "one true" ELSE PRINT "one false"
one true
IF 0 THEN PRINT "zero true" ELSE PRINT "zero false"
zero false
IF -1 THEN PRINT "minus true" ELSE PRINT "minus false"
minus false
```

A condition must be a number: `A condition must be a number, such as the result of a comparison`.

#### BRANCH

`BRANCH x` jumps by the sign of `x`. The three parts may come in any order and any of them may be left out; a missing part does nothing. Each can stand on its own line or after a colon. It is the statement `branch` of Tern C, and the interpreter uses that in `run.c` to carry out `O_BRANCH`.

```
FOR N = -1 TO 1
  BRANCH N
    NEGATIVE: PRINT "minus";
    ZERO: PRINT "zero";
    POSITIVE: PRINT "plus";
  END BRANCH
NEXT
minuszeroplus
```

### Statements

| Statement | Form and notes |
|---|---|
| `LET` | `LET A = 1` or `A = 1`. |
| `CONST` | `CONST LIMIT = 3`. A constant cannot be changed. |
| `DIM` | `DIM A(5), N$(2), M(1 TO 2, 0 TO 2), T AS STRING, C(9) AS INTEGER`. Up to 4 indices; the lowest is 0, or 1 behind `OPTION BASE 1`. `DIM SHARED` makes an array or variable known in every `SUB`; only in the main program. |
| `REDIM` | `REDIM A(20)` gives an array a new size; the old values are lost. Without it, a second `DIM` is `This array has its size already. REDIM gives it a new one`. |
| `OPTION BASE` | `OPTION BASE 1`: `DIM A(10)` has the elements 1 to 10 from here on. |
| `TYPE` | see [Records](#records). |
| `SWAP` | `SWAP A$, B$` exchanges two variables of the same type. |
| `PRINT`, `?` | `PRINT A; B, C`. `;` joins, `,` goes to the next column that is a multiple of 14. `TAB(n)` goes to column n, on the next line when the cursor is past it, and `SPC(n)` prints n spaces; both take 0 to 19,683. A number is printed with a space for its sign. `PRINT #1, ...` writes to a file. |
| `PRINT USING` | `PRINT USING "##.## ####"; 3.14159; 42`. See the table below. |
| `WRITE` | `WRITE a$, b` and `WRITE #1, a$, b`: with commas, texts in quotes, numbers without spaces, so that `INPUT #` reads the same values again. |
| `LSET`, `RSET` | `LSET a$ = "x"` puts a text to the left or right end of `a$`. `a$` keeps its length. |
| `MID$(a$, s, n) =` | `MID$(a$, 2, 3) = "xyz"` changes characters inside `a$`; its length stays. |
| `INPUT` | `INPUT A, B$`, `INPUT "Name"; N$` (adds `? `), `INPUT "Name", N$` (no question mark), `INPUT #1, A$`. At most 9 variables in one statement. |
| `LINE INPUT` | `LINE INPUT "text"; A$` or `LINE INPUT #1, A$`: a whole line into a text variable. |
| `READ`, `DATA`, `RESTORE` | `DATA hello, 42`; `RESTORE` or `RESTORE label`. Reading past the end gives `There are no more DATA to read`. |
| `IF` | One line: `IF c THEN a ELSE b`; `THEN 100` means `GOTO 100`. Block: `IF c THEN`, `ELSEIF c THEN`, `ELSE`, `END IF` (or `ENDIF`). |
| `SELECT CASE` | `SELECT CASE x`, then `CASE 1, 2`, `CASE 5 TO 9`, `CASE IS > 9`, `CASE ELSE` (the last), `END SELECT`. |
| `BRANCH` | see above. |
| `FOR` | `FOR I = 1 TO 10 STEP 2` ... `NEXT` or `NEXT I`. The end and step are worked out once. |
| `WHILE` | `WHILE c` ... `WEND`. |
| `DO` | `DO` ... `LOOP`, with `WHILE c` or `UNTIL c` after `DO` or after `LOOP`. |
| `EXIT` | `EXIT FOR`, `EXIT DO`, `EXIT WHILE`, `EXIT SELECT`, `EXIT SUB`, `EXIT FUNCTION`. |
| `GOTO`, `GOSUB`, `RETURN` | to a line number or a label. `ON x GOTO a, b, c` and `ON x GOSUB a, b, c`. A jump cannot go into or out of a `SUB`. `RETURN 100` forgets the place of the `GOSUB` and goes to line 100. |
| `ON TIMER`, `ON KEY`, `ON COM`, `ON PLAY` | see [Events](#events). |
| `SUB`, `FUNCTION`, `CALL` | `SUB Hi (W$)` ... `END SUB`; `FUNCTION Twice (X)` ... `END FUNCTION`, the value is assigned to the function's name. Call with `CALL Hi("world")`, or `Hi "world"`, or use the value as `Twice(21)`. At most 18 parameters, where a record counts with each of its fields; arrays are passed as `A()`. A `SUB` may call itself; 1,000 calls inside each other is the limit. |
| `DECLARE` | `DECLARE SUB Hi (W$)`. It is not needed. When it does not agree with the first line of the `SUB`, the translation says so. |
| `CHAIN`, `COMMON` | `CHAIN "NEXT"` goes on with another program. Both programs name variables in `COMMON a, b$, c(), p AS Person`; the first variable of one becomes the first of the other, whatever its name is. All other variables are lost. Open files stay open. `CHAIN "NEXT", 100` begins in line 100. |
| `SHARED` | In a `SUB`: `SHARED a, b()` uses those variables of the main program. |
| `STATIC` | In a `SUB` or `FUNCTION`: `STATIC N, T$, A(10)`. These variables keep their values until the next call. `SUB Count STATIC` does it for all variables of the `SUB`. |
| `CLEAR` | Empties all variables and arrays, closes the files, forgets the `GOSUB`s and lets `READ` begin again. Constants stay. Numbers behind it (`CLEAR , , 2000`) are read and ignored. Only in the main program. |
| `DEFINT`, `DEFLNG`, `DEFSNG`, `DEFDBL`, `DEFSTR` | see [Names and types](#names-and-types). |
| `ON ERROR GOTO`, `RESUME`, `ERROR` | see [Looking after errors](#looking-after-errors). |
| `DEF FN` | `DEF FNA(X) = X * X`. A function of one line; its other names belong to the main program. |
| `END`, `STOP`, `SYSTEM` | End the program; stop it (`CONT` goes on); leave BASIC. |
| `OPEN` | `OPEN "F.TXT" FOR INPUT AS #1` (also `OUTPUT`, `APPEND`). Files 1 to 9. `FOR RANDOM AS #1 LEN = 40` opens a file of records of 40 trytes, `FOR BINARY` one that is read and written tryte by tryte; both make the file when it is missing. Without `LEN` a record has 128 trytes, and without `FOR` the file is one `FOR RANDOM`. `OPEN "COM1:"` is [the serial port](#the-serial-port). The old form `OPEN "R", #1, "F.DAT", 40` works, too; the letters are `I`, `O`, `A`, `R` and `B`. |
| `GET #`, `PUT #` | `GET #1, 7, p` reads record 7 into a variable or a whole record, `PUT #1, , p` writes the next one. Shorter values are filled up with zeros. What lies behind the end is read as zeros, and `EOF` is true then. A text needs a fixed length in a `RANDOM` file; in a `BINARY` file `GET` reads as many characters as the text has. |
| `SEEK` | `SEEK #1, 7`: the next record, or the next place in other files, from 1. |
| `CLOSE` | `CLOSE #1, #2`, or `CLOSE` for all. They are closed at the end of the program, too. |
| `KILL`, `NAME` | `KILL "F.TXT"` removes a file, `NAME "A.TXT" AS "B.TXT"` gives it another name. |
| `MKDIR`, `CHDIR`, `RMDIR` | `MKDIR "BOX"` makes a directory, `CHDIR` goes there, `RMDIR` removes an empty one. |
| `SHELL` | `SHELL "DIR"` runs a command and comes back; `SHELL` alone gives the prompt of TernDOS until `EXIT`. As a function, `SHELL("DIR")` gives the exit code. |
| `ENVIRON` | `ENVIRON "NAME=value"` sets a variable of the environment for the programs that `SHELL` starts. |
| `RESET` | the same as `CLOSE` for all files. |
| `CLS` | clears the screen. |
| `LOCATE` | `LOCATE row, col`, counted from 1. Each may be missing: `LOCATE , 5` stays in its row. A third number shows (1) or hides (0) the cursor: `LOCATE , , 0`. |
| `WIDTH` | `WIDTH 40` ends the lines of the text screen after 40 characters, `WIDTH 80` makes them whole again. `WIDTH #1, 72` does it for the lines of a file, until it is closed. The screen itself has only one size, so `WIDTH 80, 50` gives `The screen has 25 rows and 80 columns`. |
| `COLOR` | `COLOR text, back` with -13 (black) to 13 (white); `COLOR , back` changes only the second. A third number, the border of old screens, is read and does nothing. In pictures, colours are -9841 to 9841; `RGB(r, g, b)` makes one with each part from -13 to 13. |
| `SLEEP` | `SLEEP 1.5` waits that many seconds; without a number it waits for a key. An [event](#events) ends both. |
| `BEEP`, `SOUND` | `SOUND hertz, milliseconds[, side[, envelope]]` (QBasic counts 18.2 in a second). `side` is -1 left, 0 both, 1 right. `envelope` is a ternary number of 16 trits, read from the right: 1 louder, 0 stay, T softer; they share the time of the note, which begins loud. `SOUND 440, 900, 1, 0tTTTTTTTTTTTTT` dies away on the right. After `PLAY "MB"` they are played behind the program, and `SOUND 0, 0` ends all music. |
| `RANDOMIZE` | `RANDOMIZE 7`; without a number the seed comes from the system (`dos_random`). Each `RUN` starts with seed 1, so the same program gives the same numbers again. This is as in QBasic. |
| `PLAY` | `PLAY "T120 O3 L8 C D E- F# G4. > C P4"`: notes `A` to `G` with `#`, `+` or `-`, a length behind each or from `L`, points, octaves `O0` to `O6` (the A of `O3` has 440 Hz), `<` and `>`, `T` fourths in a minute, `P` or `R` pause, `N1` to `N84` by number, `MN`, `ML`, `MS` for normal, tied and short. `MB` and `MF` switch the [music behind the program](#music-behind-the-program) on and off. |
| `SCREEN` | `SCREEN 1` for pictures of 243 x 162 points in 19,683 colours, `SCREEN 2` for 648 x 486 points in 27 colours (-13 to 13), `SCREEN 0` for text. |
| `FLIP` | for pictures that move without flickering, in `SCREEN 1`. After the first `FLIP` everything is drawn in a second picture that nobody sees; each `FLIP` after it shows what was drawn, from the next frame of the screen on, and gives the program the other picture (draw everything again, from `CLS` on). `SCREEN 1` or the end of the program ends it. In `SCREEN 2`, and while another screen shows a picture, there is only one: then `FLIP` waits for the next frame. |
| `PALETTE` | `PALETTE 5, RGB(13, 0, 0)` gives colour 5 another look, in text and in `SCREEN 2`. `PALETTE` alone, and the end of the program, bring the usual ones back. |
| `PSET` | `PSET (x, y), colour`. |
| `LINE` | `LINE (x1, y1)-(x2, y2), colour, B` (box) or `BF` (filled box). `LINE -(x, y)` goes on from the last point. |
| `CIRCLE` | `CIRCLE (x, y), r, colour, F`; `F` fills. |
| `PAINT` | `PAINT (x, y), fill, border` fills an area. |
| `STEP` | `LINE (10, 10)-STEP(20, 5)`, `PSET STEP(1, 0)`: counted from the first point of the statement or, without one, from the last point drawn. |
| `DRAW` | `DRAW "BM100,80 C200 U10 E5 R3"`: `U D L R E F G H` with a length, `M x,y` and `M +x,-y`, `B` without a line, `N` and back, `C` colour, `S` size in fourths, `A` quarters of a turn, `TA` a turn in degrees (-360 to 360), `P fill,border`. `"X" + VARPTR$(a$)` does what stands in `a$`. |
| `GET`, `PUT` | `GET (0, 0)-(20, 10), a%` keeps a piece of the picture in an array of numbers, `PUT (50, 50), a%` shows it there; `PUT (50, 50), a%, 7` leaves out the points of colour 7. The modes of QBasic work, too: see [PUT with a mode](#put-with-a-mode). When the array is too small, the message says how many elements it needs. |
| `VIEW` | `VIEW (x1, y1)-(x2, y2), colour, border`: only this part is drawn in, and (0, 0) is its corner. `VIEW SCREEN` leaves the coordinates as they are; `VIEW` alone ends it. |
| `WINDOW` | `WINDOW (-1, -1)-(1, 1)` gives the picture or the `VIEW` coordinates of your own, real numbers with y going up; `WINDOW SCREEN` has y going down, `WINDOW` alone ends it. |
| `POKE`, `OUT` | `POKE address, value` (a tryte, -9841 to 9841), `OUT port, value`. They reach into the machine; nothing stops a bad address, so `BASIC /C` warns. BASIC is a trusted program (see [writing-programs.md](writing-programs.md), "Trusted programs"). |
| `TRON`, `TROFF` | trace on and off. |
| `DATE$ =`, `TIME$ =` | `DATE$ = "12-26-2026"` (also `12/26/2026`, `12-26-26`, and `2026-12-26` as the function gives it; 1980 to 2099), `TIME$ = "13:45:00"` (also `"13:45"` and `"13"`). Anything else is an `Illegal function call`, `ERR` 5. They set the clock of the whole system, which goes on from there also while the computer is off, as `DATE` and `TIME` at the prompt do; `TIMER` goes on as before. |

#### Events

An event is something that happens while the program does something else. BASIC then goes to a line, as if a `GOSUB` stood in front of the next statement, and `RETURN` comes back.

| Statement | When the lines are called |
|---|---|
| `ON TIMER(s) GOSUB 100` | every `s` seconds, also parts of one: `ON TIMER(.5)` |
| `ON KEY(n) GOSUB 100` | when this key is pressed: 1 to 10 are F1 to F10, 30 and 31 are F11 and F12, 11 is up, 12 left, 13 right, 14 down, and 15 to 25 are your own |
| `ON COM(1) GOSUB 100` | when characters wait at `COM1` |
| `ON PLAY(n) GOSUB 100` | when the [music behind the program](#music-behind-the-program) goes from `n` notes to fewer |

An event has three states, one for each value of a trit:

| Statement | State |
|---|---|
| `TIMER ON` | the lines are called |
| `TIMER STOP` | it is remembered once, and the lines are called after the next `ON` |
| `TIMER OFF` | it is forgotten. All events begin so |

The same goes for `KEY(3)`, `COM(1)` and `PLAY`. While the lines of an event run, this event is as with `STOP`, so it never comes inside itself; other events do. `ON TIMER(1) GOSUB 0` takes the lines away again.

```basic
ON TIMER(1) GOSUB clock
ON KEY(1) GOSUB help
TIMER ON: KEY(1) ON
DO: SLEEP: LOOP UNTIL INKEY$ = CHR$(27)
END
clock: LOCATE 1, 70: PRINT TIME$;: RETURN
help: LOCATE 3, 1: PRINT "Esc ends this": RETURN
```

- `KEY 15, CHR$(4) + "S"` makes `KEY(15)` out of Ctrl+S. The first character is a sum: 1 is Shift, 4 Ctrl, 8 Alt.
- A key with an event does not reach `INKEY$` or `INPUT$`.
- The event comes between two statements, never inside one. `SLEEP` ends when one comes. `INPUT` does not: the event waits until Enter.
- The lines must be in the main program. An event also comes while a `SUB` runs, and goes back into it.
- When the program is late by more than one round of the timer, the lost rounds are not made up for.
- A program with such a line is translated with a look for events in front of each statement, and is a little slower. Other programs pay nothing.

#### PUT with a mode

| Mode | Each trit of the picture becomes |
|---|---|
| `PSET` | that of the piece |
| `PRESET` | that of the piece with its sign turned around: a negative |
| `AND` | the lower of the two |
| `OR` | the higher of the two |
| `XOR` | exchanged: where black is, the colour of the piece appears; where that colour is, black; all else stays |

`XOR` twice brings the old picture back, so a figure can move over a background. This is the reason why it is not the `XOR` of numbers: a sum without carry would need three times.

#### The serial port

`OPEN "COM1:9600,N,8,1" FOR RANDOM AS #1` opens the [serial port](../hardware/serial.md) as a file. `FOR INPUT` only reads, `FOR OUTPUT` only writes.

| Word | With `COM1` |
|---|---|
| `PRINT #1, a$` | sends the text and the end of a line, `CHR$(10)`, as in every file of TernDOS. QBasic sends `CHR$(13)`: for a device that wants it, write `PRINT #1, a$; CHR$(13);`. The whole statement goes out when it is complete. |
| `INPUT #1, a, b$`, `LINE INPUT #1, a$` | wait until the value or the line is there. `CHR$(10)`, `CHR$(13)` and both together end a line. |
| `INPUT$(5, #1)` | waits for five characters and gives them as they are. |
| `LOC(1)`, `EOF(1)` | how many characters have come and wait; true when there is none. |
| `LOF(1)` | how many can be sent without waiting: half a second of them, 729 at most. |
| `CLOSE #1` | sends what is left and frees the port. The end of the program, an error and the end of BASIC do that, too. After Ctrl+C at the prompt or in TB the program can go on, so the port stays open until `CLOSE`, `NEW` or the next `RUN`. |
| `GET`, `PUT`, `SEEK` | do not work with it. |

Ctrl+C ends the waiting in all of them. `CONT` begins the statement again: `PRINT #` sends only what was still missing, but the characters that an interrupted `INPUT` had taken are gone. The options behind `COM1:` stand in the order of QBasic, and each may be missing:

| Option | Accepted |
|---|---|
| speed | 600 to 185,000 trits a second, counted at 5 MHz. `COM1:` alone is 61,728, the speed of `LINK` and of `COPY`. **Both sides need the same.** 300 and less are too slow for the chip. |
| parity | only `N`: the chip adds a check trit of its own to each character |
| data | only `8`: a character is a whole tryte in any case |
| stop | only `1` |
| `BIN`, `LF`, `RS`, `CD0`, `CS0`, `DS0`, `OP0` | accepted, and change nothing: they describe how this port is |
| `RB2187`, `TB729` | smaller numbers, too: the queues have this size |
| all others, such as `CS1000` or `ASC` | refused with a message, `ERR` 64 |

| `ERR` | Message | When |
|---|---|---|
| 55 | `COM1 is open already` | a second `OPEN` in the same program |
| 57 | `COM1: a character has arrived damaged. Have both sides the same speed?` | while reading; the character is lost |
| 68 | `COM1 is in use by another program or by IPCONFIG /SERIAL` | `OPEN` |
| 69 | `COM1: more has come than its queue can hold. Some characters are lost` | more than 2,187 have waited |

A program that listens and does something else, too:

```basic
OPEN "COM1:" FOR RANDOM AS #1
DO
  k$ = INKEY$
  IF k$ <> "" THEN PRINT #1, k$;
  IF LOC(1) > 0 THEN PRINT INPUT$(LOC(1), #1);
LOOP UNTIL k$ = CHR$(27)
```

`CHAT.BAS` in `C:\SAMPLES` does this with whole lines.

#### Music behind the program

After `PLAY "MB"` the notes of `PLAY`, `SOUND` and `BEEP` go into a queue, and the program goes on while they sound. `PLAY(0)` tells how many are still to come, with the one that sounds; 0 means silence. The queue has 243 places (32 in QBasic); when it is full, the program waits for a place. `PLAY "MF"` waits until the queue is empty, and from then on for each note.

```basic
PLAY "MB T160 O3 L8"
DO
  IF PLAY(0) < 4 THEN PLAY "C E G >C <G E"      ' never let it run dry
  n = n + 1: PRINT n
LOOP WHILE INKEY$ = ""
```

`ON PLAY(3) GOSUB more` calls lines when fewer than three notes are left, see [Events](#events).

The music ends with the program, with an error and with Ctrl+C, within a fifth of a second. To hear the last notes, end the program with `PLAY "MF"`. What was played by a line at the prompt goes on until the next `RUN`, `NEW` or `SYSTEM`. The notes are played by a [thread](kernel.md#threads), which exists only while there are some; from the first one on, a program that works much with texts is a little slower, because `malloc` has to look out for two threads.

#### Looking after errors

`ON ERROR GOTO 100` (or a label) sends the program to line 100 when a statement fails, instead of ending it. `ON ERROR RESUME NEXT` simply goes on with the next statement, and the program looks at `ERR` itself. The line must be in the main program. `ERR` is then the number of the error and `ERL` the line, or the position of the line in a file without numbers. One of these ends the work on the error:

| Statement | Goes on |
|---|---|
| `RESUME`, `RESUME 0` | with the statement that failed, from its beginning |
| `RESUME NEXT` | with the statement behind it |
| `RESUME 200` | in line 200 (or at a label) of the main program. All `SUB`s that were running are left |
| `ON ERROR GOTO 0` | not at all: the program ends with the message of the error. Outside of the handler, it switches the handler off |

```
10 ON ERROR GOTO 100
20 OPEN "NOTES.TXT" FOR INPUT AS #1
30 PRINT "open"
40 END
100 IF ERR = 53 THEN PRINT "no such file": RESUME 40
110 ON ERROR GOTO 0
```

A `SUB` or `FUNCTION` can look after its own errors: `ON LOCAL ERROR GOTO oops`, where `oops:` stands in the same `SUB`, or `ON LOCAL ERROR RESUME NEXT`. It counts until the `SUB` ends, and goes before the handler of the main program. An error in a `SUB` that was called from there, and that has no handler of its own, comes here, too; then the call is the statement that has failed. `RESUME` works in a `SUB` only behind an `ON LOCAL ERROR`.

An error in the handler itself ends the program. Ctrl+C is not an error. A statement typed at the prompt never goes to the handler, only the program does. When the condition of an `IF` or a `CASE` fails, `RESUME NEXT` goes on with the first statement behind it, as in QBasic. `ERROR 11` does as if error 11 had happened, and `ERROR 200` makes an error of your own with the message `Error 200`; the numbers go from 1 to 255.

The numbers are those of QBasic (`trouble.c`):

| Number | Error | Number | Error |
|---|---|---|---|
| 1 | `NEXT` without `FOR` | 52 | the file is not open, or no such number |
| 2 | a `DATA` item of the wrong kind | 53 | file not found |
| 3 | `RETURN` without `GOSUB` | 54 | the file is open for something else |
| 4 | no more `DATA` | 55 | the number belongs to another open file |
| 5 | a value that makes no sense, and all others | 57 | the disk or device failed |
| 6 | the number is too large | 58 | exists already |
| 7 | not enough memory, too many calls | 61 | the disk is full |
| 9 | outside of the array | 62 | the end of the file or of the input |
| 10 | the array has its size already | 64 | not a valid name |
| 11 | divided by zero | 67 | too many open files |
| 13 | a text instead of a number (only by `ERROR 13`) | 70 | access denied |
| 14 | the text is too long | 75, 76 | a directory, or no such one |
| 59 | the record is longer than `LEN` | 63 | a record number below 1 |
| 20 | `RESUME` without an error | | |

`PRINT USING` fields:

| Field | Meaning |
|---|---|
| `#` | a digit |
| `.` | the point |
| `,` | before the point: commas between thousands |
| `+` | a sign, always shown |
| `-` | behind a field: a minus sign there |
| `^^^^`, `^^^^^` | with an exponent of two or three digits |
| `**` | two places, and stars instead of the spaces in front |
| `$$` | two places, one of them for a `$` in front of the number |
| `**$` | both |
| `!` | the first character of a text |
| `&` | the whole text |
| `\   \` | as many characters as from one `\` to the other, both included |
| `_` | the next character as it is |

A field has at most 40 places. Two runs: `PRINT USING "##.## ####"; 3.14159; 42` shows ` 3.14   42`, and `PRINT USING "\    \ !"; "ABCDEFGH"; "xyz"` shows `ABCDEF x`.

### Functions

| Function | Result |
|---|---|
| `ABS(n)`, `SGN(n)` | absolute value; -1, 0 or 1. Stay whole for a whole argument. |
| `INT(n)` | rounds down (`INT(-2.5)` is -3). |
| `FIX(n)` | cuts the part after the point (`FIX(-2.5)` is -2). |
| `CINT(n)` | rounds to a whole number: `CINT(2.5)` is 3, `CINT(-2.5)` is -3. `CLNG` is the same. |
| `CSNG(n)`, `CDBL(n)` | a real number. There is only one size of them. |
| `SQR`, `SIN`, `COS`, `TAN`, `ATN`, `EXP`, `LOG` | as usual; angles in radians. `SQR` of a negative number and `LOG` of 0 or below give an error. |
| `CBRT(x)`, `LOG2(x)`, `LOG3(x)` | the cube root, also of negative numbers; the logarithms to base 2 and 3, exact for powers of 2 and 3. |
| `PI` | 3.141592654. |
| `RND`, `RND(n)` | a real from 0 up to, not including, 1. `RND(0)` gives the last one again, `RND(-5)` begins the row that belongs to -5, and a number above 0 changes nothing. |
| `TIMER` | seconds since the computer was switched on, as a real (milliseconds divided by 1000). |
| `RGB(r, g, b)` | a picture colour. |
| `LEN(t)` | number of characters; of a record, its size in a file. |
| `LEFT$(t, n)`, `RIGHT$(t, n)`, `MID$(t, start [, n])` | parts of a text; the first character is 1. |
| `INSTR(start, t, find)` | place of `find` in `t` from `start`, or 0. `INSTR(t, find)` begins at 1. |
| `CHR$(n)`, `ASC(t)` | character and its number (0 to 9,841). |
| `STR$(n)`, `VAL(t)` | number to text (with a space for the sign) and back. `VAL` gives 0 for a text that is no number. |
| `UCASE$`, `LCASE$`, `LTRIM$`, `RTRIM$`, `TRIM$` | as the names say; `TRIM$` takes the spaces off both ends. |
| `REPLACE$(t$, old$, new$)` | puts `new$` for every `old$`. |
| `PART$(t$, ";", n)`, `PARTS(t$, ";")` | part `n` of a text that is divided by `;`, counted from 1, and how many parts there are. A part that is not there is empty. |
| `LIKE(t$, pattern$)` | 1 when all of the text fits the pattern, otherwise -1. `?` is one character, `*` any number, `#` a digit, `[a-z]` one of these, `[!a-z]` none of these. |
| `SPACE$(n)`, `STRING$(n, c)` | `n` spaces; `n` times the first character of `c`. |
| `HEX$(n)`, `OCT$(n)`, `BASE27$(n)` | the number in base 16, 8 and 27. |
| `TRIT$(n)`, `TRIT$(n, width)` | the trits of `n` as `+`, `0` and `-`, at least `width` of them. `TRIT$(8)` is `+0-`, `TRIT$(-5)` is `-++`, `TRIT$(5, 6)` is `000+--`. |
| `TRIT(n, place)` | the trit of `n` at the place, 0 being the last one: -1, 0 or 1. `TRIT(8, 0)` is -1. Places 0 to 17. |
| `LBOUND(a, i)`, `UBOUND(a)` | smallest and largest index of an array (`i` is the number of the index; `UBOUND(A)` and `LBOUND(M, 1)` were run). |
| `INPUT$(n)`, `INPUT$(n, #1)` | waits for `n` characters from the keyboard, without showing them; reads `n` characters from a file or from `COM1`, line ends included. |
| `INKEY$` | the key that was typed, or the empty text. A key without a character gives `CHR$(0)` and the key code as two characters. |
| `ERR`, `ERL` | the number and the line of the last error that the program looked after, see [Looking after errors](#looking-after-errors). |
| `EOF(n)` | **1 at the end of file #n, -1 otherwise**. |
| `LOF(n)`, `LOC(n)`, `SEEK(n)` | size of file #n in trytes; the last record that was read or written; the next one. |
| `PLAY(0)` | how many notes are still to come [behind the program](#music-behind-the-program). |
| `POS`, `POS(0)`, `CSRLIN` | the column and the row of the cursor, from 1. |
| `FREEFILE` | the smallest file number that is not in use. |
| `FRE(0)` | trytes of memory that are free. |
| `COMMAND$` | what stood behind the name of the file: `BASIC X.BAS one two`. |
| `ENVIRON$("PATH")`, `ENVIRON$(1)` | a variable of the environment by its name; the first one as `NAME=value`. |
| `SHELL(t)` | runs a command and gives its exit code. |
| `VARPTR$(a$)` | only for `DRAW` and `PLAY` behind `X`. |
| `DATE$`, `TIME$` | `2026-12-24`, `04:50:55`. They can be set, too: `DATE$ = "12-26-2026"`. |
| `POINT(x, y)` | the colour of a point; needs `SCREEN 1` or `SCREEN 2`. |
| `HELD(code)` | 1 while the key with this code is down, otherwise -1. For games: `IF HELD(37) THEN X = X - 1` moves as long as the arrow is pressed. Codes: 37 left, 38 up, 39 right, 40 down, 32 space, letters and digits as `ASC("A")` and `ASC("0")`. |
| `STICK(n)`, `STRIG(n)` | a gamepad, when it is switched on in the view **Pins** of the page. `STICK(0)` and `STICK(1)` are the left stick: -1 left or up, 0 in the middle, 1 right or down; 2 and 3 are the right one. `STRIG(0)` is 1 for the button A and -1 for B, `STRIG(1)` X and Y, 2 the shoulders (right, left), 3 start and select, 4 the triggers (right, left). Older BASICs give numbers from 1 to 200 for a stick; three are enough here. |
| `MOUSE(0)`, `MOUSE(1)`, `MOUSE(2)` | column or x, row or y, and the buttons (1 is the left one). In a picture the position is in points, else in letters. |
| `PEEK(address)`, `INP(port)` | read a tryte of memory, read a port. |

More examples, run on the system:

```
PRINT INT(-2.5), FIX(-2.5), CINT(2.5), CINT(-2.5), SGN(-3), ABS(-4)
-3            -2             3            -3            -1             4
PRINT HEX$(255), BASE27$(100), STR$(5), STR$(-5)
FF            4S             5            -5
PRINT TRIT$(5), TRIT$(-5), TRIT$(5, 6), TRIT(5, 0), TRIT(5, 2)
+--           -++           000+--        -1             1
PRINT "A" + "B", LEFT$("HELLO", 2), MID$("HELLO", 2, 3), RIGHT$("HELLO", 2), INSTR("HELLO", "LL")
AB            HE            ELL           LO             3
PRINT 7 \ 2, -7 \ 2, 7 MOD 3, -7 MOD 3, 7 / 2, 2 ^ 10, 2 ^ -1
 3            -3             1            -1             3.5           1024
     0.5
```

A program with a `SUB`, a `FUNCTION`, `DEF FN`, `DATA`, `SELECT CASE`, an array and a trapped mistake at the end:

```
DEF FNA(X) = X * X
CONST LIMIT = 3
DIM A(5), N$(2), M(1 TO 2, 0 TO 2)
FOR I = 1 TO LIMIT: A(I) = FNA(I): NEXT
PRINT A(1); A(2); A(3), UBOUND(A), LBOUND(M, 1)
SELECT CASE 7
  CASE 1, 2: PRINT "low"
  CASE 5 TO 9: PRINT "middle"
  CASE IS > 9: PRINT "high"
  CASE ELSE: PRINT "other"
END SELECT
READ A$, B
PRINT A$, B
DATA hello, 42
CALL Hi("world")
PRINT Twice(21)
SUB Hi (W$)
  PRINT "hello, "; W$
END SUB
FUNCTION Twice (X)
  Twice = X * 2
END FUNCTION
PRINT A(9)
```

Output:

```
 1  4  9       5             1
middle
hello          42
hello, world
 42
Line 42: The index 9 is outside of the array (0 to 5)
```

(The `SUB` and `FUNCTION` may stand after the line that uses them: all of them are found before the program is translated.)

## Editing with EDIT

`EDIT` (`C:\BIN\EDIT.EXE`) is the text editor of TernDOS. It knows BASIC: the keywords, numbers, strings and comments of a `.BAS` file have their own colours. **Options, Syntax colours** switches the colours off, and **Colour scheme** offers four: Night blue, Blackboard, Paper and Amber. Help for the keys: `EDIT` then F1, or `C:\HELP\EDIT.TXT`.

| Key | Menu item | Effect on a `.BAS` file |
|---|---|---|
| F5 | Compile and run | saves, **checks** the program with `BASIC /C`, and runs it if the check finds no mistake |
| F7 | Translate only | saves and checks, and does not run |
| Ctrl+F5 | Run | runs the file as it is, **without** checking. A mistake then shows when BASIC reaches it |
| Enter, F4 | | with a mistake listed: go to its line. F4 again goes to the next one |

A mistake appears in a list under the text in the form `FILE.BAS(line): error: text`, which is what `BASIC /C` prints (see the first table of this page). The screen of the program stays available under **Output screen** (F4 when no mistake is listed, or Alt+F5). Ctrl+C stops a check that takes long. From the BASIC prompt, `EDIT` and `EDIT 120` start the editor on the program in memory. There F5 and Ctrl+F5 save the program, end the editor and run the program at the prompt, as `RUN` does; F7 ends the editor and only looks for mistakes. The memory has no room for a second BASIC beside the one of the prompt, so the prompt starts `EDIT /B`, and the exit codes 81 (run) and 80 (check) tell it what to do.

## Numbers: the balanced ternary floating point format

This part is for students who want to know how a real number is stored. Whole numbers are the machine's own words (18 trits). Real numbers are made by software, with whole-number instructions only; the processor has no floating point. The source is `os/bin/basic/real.h` (the format), `real.c` (+ - * /), `series.c` (SQR, EXP, LOG, SIN, COS, TAN, ATN) and `decimal.c` (to and from text).

### The format

A real is two words, 36 trits:

```
+--------------------+-----------+-----------+
| high: 18 trits     | low: 9    | exp: 9    |
+--------------------+-----------+-----------+
|      mantissa, 27 trits        | exponent  |

value = mantissa / 3^26 * 3^exp  =  d.dddddddddddddddddddddddddd * 3^exp
```

Each `d` is one trit: `-`, `0` or `+`. The first one stands before the point and is worth 1; the next one is worth 1/3, then 1/9, and so on. In C it is `struct real { int high; char low; char exp; }`.

Rules:

| Rule | Consequence |
|---|---|
| A real that is not zero is **normal**: its first trit is not 0. | The mantissa lies between 0.5 and 1.5 (in absolute value), so every number has one form. Numbers sort by their trits: compare exponents, then mantissas. |
| Zero is all trits 0. | There is one zero, not +0 and -0. |
| No sign bit and no bias. | The sign of the number is the sign of its first trit. Turning the sign around is inverting every trit. The exponent is a signed tryte, -9,841 to 9,841. |
| Cutting trits off rounds to the nearest. | The trits behind any place add up to less than half a unit of that place. There are no guard, round and sticky bits and no rounding mode, and cutting twice is as good as cutting once. Rounding never carries to the left, so it never makes a number "not normal". |

The largest number has more than 4,600 decimal digits (3^9841 is about 10^4695). 27 trits are about 12.9 decimal digits; `real.h` says up to 12 decimal digits are right, and `PRINT` shows 10 (`SHOWN` in `decimal.c`) so that `0.1 + 0.2` prints as `0.3`.

What the format cannot do: a half is `0.1111...` for ever in this base, as a third is in binary, and a tenth has no end in any of them. So `0.1` is stored with a rounding error in the last trit.

### Worked example: the number 10

In balanced ternary, 10 is `+0+`: 1 times 9, plus 0 times 3, plus 1. Normalised, the first trit goes before the point: `1.01` times 3^2, because (1 + 0/3 + 1/9) times 9 is 10. So the mantissa is `+0+` followed by 24 zero trits, and the exponent is 2, which is `+-` in trits (3 - 1).

| Part | Trits | Value as a number |
|---|---|---|
| high (18) | `+0+000000000000000` | 3^17 + 3^15 = 129,140,163 + 14,348,907 = **143,489,070** |
| low (9) | `000000000` | **0** |
| exp (9) | `0000000+-` | **2** |

The program that shows this is a short C program, `rd.c` (one `show` function that parses a text with `real_parse`, prints `high`, `low` and `exp` as numbers and as trits with `__trit`, and prints the number back with `real_format`). It is compiled together with the three source files and put on a disk image:

```
tern cc rd.c os/bin/basic/real.c os/bin/basic/decimal.c os/bin/basic/series.c -o RDEMO.EXE
tern disk put disk.tfs RDEMO.EXE RDEMO.EXE
tern run disk.tfs --type RDEMO --seconds 8
```

Output for the texts `10`, `0.5`, `-2.5`, `0.1` and `1`:

```
10: high 143489070 low 0 exp 2
  +0+000000000000000 000000000 0000000+- printed 10
0.5: high 193710244 low 9841 exp -1
  ++++++++++++++++++ +++++++++ 00000000- printed 0.5
-2.5: high -107616802 low -9841 exp 1
  -+---------------- --------- 00000000+ printed -2.5
0.1: high 116226147 low -5905 exp -2
  +0-0+0-0+0-0+0-0+0 -0+0-0+0- 0000000-+ printed 0.1
1: high 129140163 low 0 exp 0
  +00000000000000000 000000000 000000000 printed 1
```

Reading them:

| Number | Why |
|---|---|
| `10` | as worked out above. The measured `high` is 143,489,070. |
| `1` | `1.000...` times 3^0: one `+`, then zeros. `high` is 3^17. |
| `0.5` | 0.5 is 1.5 times 3^-1, and 1.5 is `1.1111...` (every trit `+`: 1 + 1/3 + 1/9 + ... = 1.5). So all 27 trits are `+` and the exponent is -1. The last trit is cut where the series goes on, so the stored value is 0.5 up to the last trit; `PRINT` rounds it to 10 digits and shows 0.5. |
| `-2.5` | the same trits as 2.5 with every sign turned around: 2.5 is 0.8333 times 3, and negating inverts the trits. There is no sign bit to set. |
| `0.1` | 0.1 is 0.9 times 3^-2, and 0.9 is `+0-0+0-0...` (1 - 1/9 + 1/81 - ... = 1 - (1/9) / (1 + 1/9) = 0.9). The pattern never ends, so the 27 trits are cut and rounded. |

### How accurate it is

The tests (`RealTests.cs`, with `RealCheck.c` run inside the machine) compare the software reals with the doubles of the host, which have about ten more binary digits. They run 25,000 cases for each of `+ - * /` and 4,000 for each function. The unit is half the last trit relative to the smallest mantissa, 3.93e-13; every result must be within the stated number of units of it. A separate test prints 3,000 numbers and reads them back: they are right in all ten digits, and the number read back is within three units of the printed one.

## TB, BASIC with windows

`TB.EXE` (`C:\BIN`, 156,478 trytes, sources in `os/bin/tb/`) is an editor that runs the program it shows. `TB HANOI.BAS` opens a program, `TB HANOI.BAS +12` goes to a line, `TB /RUN HANOI.BAS` starts it at once, and `TB HANOI.BAS /CMD one two` sets `COMMAND$`. The language is the one of `BASIC.EXE`, because it is the same interpreter; only the prompt is missing.

| Part | What it does |
|---|---|
| Program window | The main program and each `SUB` and `FUNCTION` have the window for themselves. **F2** lists them, Shift+F2 goes to the next one. `SUB Name` and Enter opens a new one. They are saved in one file. |
| Line check | When the cursor leaves a changed line, the words of BASIC get capitals, operators get spaces, and a mistake turns the line red. The bottom row says what is wrong. **Options** switches both off. |
| Immediate window | **F6** goes there. A line runs as soon as Enter is pressed, and knows the variables of a program that has stopped. |
| Output screen | The program has the whole screen. **F4** shows it again. |
| Help | **F1** explains the word under the cursor, Shift+F1 lists all words. Each page of `C:\HELP\TB.HLP` has an example. |

| Key | Does |
|---|---|
| Shift+F5, F5 | starts the program; goes on |
| Ctrl+F5 | looks for mistakes in the whole program |
| F8, F10 | one statement; the same, with a `SUB` as one |
| F7 | runs to the cursor |
| F9 | sets or removes a breakpoint |
| Ctrl+C | stops a program that runs |

The menu **Debug** has more: up to 6 watches (expressions whose values are shown at each stop), **Set next statement**, and **Calls**, which shows who has called the `SUB` that runs. An error, a `STOP`, Ctrl+C or a breakpoint leaves the variables as they are, so they can be looked at and changed, and F5 goes on. After an error F5 tries the statement again.

What TB does not do: a changed program cannot go on, it has to start anew (Ctrl+Z before the cursor leaves the line keeps the stopped one). **Find** looks only at the piece that is shown. A step in a program with pictures switches the screen each time.

How it is made: the wrappers `basic.c`, `token.c`, `state.c`, `draw.c`, `music.c`, `edit.c` and `menu.c` in `os/bin/tb/` include the sources of `os/bin/basic/` and `os/bin/edit/`, so there is one interpreter and one editor. `engine.c` is the only file that knows both sides. For breakpoints and steps the translator puts an operation `O_HERE` in front of each statement, but only for TB; `BASIC.EXE` runs without it.

## How it works inside

For advanced students. The path of a program through the files is the comment at the top of `basic.h`:

| File | Job |
|---|---|
| `program.c` | keeps the program as **text**, one `struct line` per line: number, where its code begins, first DATA item, text. Typing, `LIST`, `LOAD`, `SAVE`, `DELETE`, `RENUM`. |
| `token.c` | cuts a line into tokens: word (a number from the table `K_...` in the keyword list), name, whole, real, string, sign. Names are in capitals. Knows `0t`, `0z`, `0x`. |
| `names.c` | variables, arrays, labels, `SUB`s and `FUNCTION`s. Looks everything up once, while the program is translated. |
| `express.c` | translates expressions: one function for each rank of operators, each calling the next. |
| `state.c`, `inout.c`, `block.c` | translate simple statements; `PRINT`, `INPUT`, `READ`; `IF`, `FOR`, `SELECT`, `BRANCH`, `SUB` and the other blocks. |
| `compile.c`, `code.c` | put the whole program into code and improve it a little. |
| `record.c` | `TYPE`: makes single variables out of records. |
| `run.c` | the machine that carries the code out. |
| `function.c`, `math.c` | functions on texts, on the machine, and on numbers. |
| `text.c` | texts and arrays. |
| `screen.c`, `using.c`, `input.c`, `files.c`, `picture.c`, `draw.c`, `music.c`, `chain.c` | what the statements for output, input, files, pictures, music and `CHAIN` do. |
| `events.c` | `ON TIMER`, `ON KEY`, `ON COM`, `ON PLAY`. |
| `classic.c` | directories, `SHELL`, the environment, `LSET`, `MID$ =`. |
| `real.c`, `series.c`, `decimal.c` | numbers with a point. |
| `main.c` | the prompt, the commands, errors. |

### Translation

`RUN` does not interpret the text of the lines each time. `compile_program()` in `compile.c` goes over the lines once and puts **code** into one array of whole numbers, `code[]`, of `CODE_SIZE` = 39,366 words. Code is a list of operations (`O_PUSH`, `O_ADD`, `O_JUMP`, `O_FOR` ... in `basic.h`) with their operands behind them. `O_DO` carries the address of a C function for the statements that need no special operation. A line typed at the prompt is translated the same way into the space behind the program (`compile_direct`), and is gone when it has run.

The types of all values are known when the code is made, so no operation has to look at what it got: there are `O_ADD` and `O_ADDREAL`, `O_COMPARETEXT` and so on, and `convert()` puts in the conversions. The translation also does a little:

| Improvement | Where |
|---|---|
| Constants are converted once, not each time the program passes. | `convert` in `code.c` |
| A comparison followed by a conditional jump becomes one operation, `O_UNLESSCOMPARE`. The comment says this saves a third of the time of a loop. | `emit_test` in `code.c` |
| Operations on constants are folded. A place that something may jump to is marked with `no_fold()`. | `fold`, `no_fold` |
| `GOTO` and `GOSUB` to a label that is not known yet are chained and filled in at the end of the translation. | `chain`, `land_all`, `labels_resolve` |

Names turn into addresses: a variable of the main program is a cell in a table of 2,187 cells, a local variable of a `SUB` is a place in the frame on the stack. `SUB`, `FUNCTION` and `DEF FN` lines are found first, by `find_routines()`, which is why they can stand after their first use.

**Records do not exist while a program runs.** `p AS Person` makes the variables `P.WHO` and `P.AGE`, and an array of records makes an array for each field. `all(2) = p` becomes one assignment for each field; `record.c` goes over the index in the text once for each of them. The machine in `run.c` knows nothing of this, and a field is as fast as any other variable. The price: a function in the index of a whole record is called once for each field.

`VIEW` and `WINDOW` cost nothing in programs without them. When the translation meets one of the two behind points that it has translated already, it begins once more with `mapped` set, and then the coordinates are real numbers and pass through `do_point_map`. Events work the same way: the first `ON TIMER` or one of its relatives starts the translation once more with `eventing` set, and then an `O_EVENT` stands in front of each statement.

### The machine

`run.c` has a program counter `pc`, a stack of `STACK_CELLS` = 3,645 values, and, inside a `SUB`, a frame pointer `bp`. A `union cell` is the unit on the stack: a whole number, a real, a pointer to a text, a pointer to an array, or an address. The main loop is one `switch` on the operation. The three-way jump `O_BRANCH` is a `branch` statement of Tern C. After every nine jumps back (`PATIENCE`) it looks at the clock and at the keyboard (for Ctrl+C), and output that waits in a buffer is shown at least every 50 ms. `GOSUB` and `SUB` calls are counted: 1,000 of each at the most. `CONT` needs only the `struct machine` (pc, sp, bp, counts), which is saved when a program stops.

An error leaves the main loop with a `longjmp`, wherever it happens. With `ON ERROR`, `trap()` puts the machine in order: the stack goes back to the height it has between two statements of the running `SUB`, and the program counter to the handler. For `RESUME`, the translator keeps a list of the places in the code where statements begin and end (`mark()` in `code.c`), but only for a program with the word `RESUME` in it; `mark_around()` finds the place before or behind the failed operation. `STATIC` variables are cells of the main program that only their `SUB` can name.

### Texts and arrays

`text.c`. A text is a `struct text`: a use count, a length, links to the previous and next text, and the characters with a 0 behind them. Texts are **shared, not copied**: `uses` counts who refers to one, and a function that changes a text (`UCASE$`) makes its own copy first when `uses` is more than 1. The empty text is a null pointer. All texts hang on one chain, so that the end of a run can free them all at once (`free_values`). At most 19,683 characters.

An array is a `struct array`: type, number of indices (up to 4), the lowest index and count for each, and `data`, which holds **2 trytes for each element, 4 when it is a real**; a text element is a pointer. The data of an array may not be larger than 800,000 trytes (`There is not enough memory for an array of this size`). Each element is checked on use: `The index 9 is outside of the array (0 to 5)`. `REDIM` frees the data and makes new empty data; arrays given to a `SUB` are shared with their owner.

### Reals

The functions of `series.c` first bring the number into a small range by an exact rule (for `EXP` and `LOG`, powers of 3, which are just a change of the exponent), then use a short polynomial. The constants are worked out to 50 digits and rounded to 27 trits. `RND` is a linear congruential generator on one word, `seed * 48271564 + 11`, where whatever goes past 18 trits is lost; it runs through all 387,420,489 words before it repeats (`math.c`).

### Speeds

The sources and tests state only these numbers:

| What | Figure | Source |
|---|---|---|
| A program of 1,000 lines with 2,000 statements, from `BASIC BIG` to its last output | under 10 seconds of machine time at 5 MHz (the test fails above it) | `A_program_of_a_thousand_lines` in `PromptTests.cs` |
| A comparison with a jump | one operation instead of two, "a third of the time of a loop" | comment in `code.c` |
| Output waits in a buffer | shown at least every 50 ms | comment in `screen.c` |

## Errors

A mistake stops the program and writes the message to the error output (the screen), with the line:

```
C:\>BASIC Z.BAS
before
Line 30: I cannot divide by zero
30 PRINT 1 / a
C:\>ECHO %ERRORLEVEL%
1
```

For a mistake found while translating, a caret shows where the translator was:

```
C:\>BASIC T3.BAS
Line 10: I do not know the statement PRNT
PRNT 1
     ^
```

(`T3.BAS` was a program without line numbers whose tenth line was `PRNT 1`; the number is the position in the file.) In a file check:

```
C:\>BASIC /C P.BAS
P.BAS(3): error: I do not know the statement PRNT
```

A program can look after its errors itself, see [Looking after errors](#looking-after-errors). Because `RUN` translates the whole program first, a mistake in a line that is never reached is found anyway. At the prompt, the message is shown and the prompt returns; a stopped program stays available for `CONT` only when it stopped, not after a mistake. The messages are written to help a student; some of the common ones:

| Message | When |
|---|---|
| `I do not know the statement X` | a word that is no statement |
| `I expected a number here, not a text` | `a = "text"` |
| `I cannot divide by zero` | `/`, `\` or `MOD` by 0 |
| `There is no square root of a negative number`, `There is a logarithm only for numbers above 0` | `SQR`, `LOG` |
| `The result is too large for whole numbers (193710244 is the limit)` | whole overflow |
| `The number is too large` | a real beyond the exponent range |
| `The index n is outside of the array (a to b)` | array access |
| `There are no more DATA to read`, `There is no more input` | `READ`, `INPUT` at the end |
| `RETURN without GOSUB`, `This NEXT was reached without its FOR` | wrong order |
| `There is no label X`, `Line n refers to line m, which is not there` | a jump to nothing |
| `A jump cannot go into or out of a SUB or FUNCTION` | |
| `Drawing needs SCREEN 1 or SCREEN 2 first` | pictures |
| `Another program is showing a picture` | `SCREEN 1` while another program holds the graphics screen |
| `The file #n is not open`, `Files have the numbers 1 to 9` | files |
| `The file has come to its end. EOF tells that before` | reading past the end |
| `The disk is full`, `The file could not be written to its end. Is the disk full?` | writing |
| `I cannot open NAME: reason` | `OPEN`, `LOAD` |
| `Line n of this file is too long (242 characters are the limit)` | `LOAD` |
| `There is nothing to go on with` | `CONT` after a mistake or the end |

## Limits

| What | Limit | Where |
|---|---|---|
| Whole number | -193,710,244 to 193,710,244 | 18 trits |
| Real | about 12 digits kept, 10 shown; exponent -9,841 to 9,841 | `real.h`, `decimal.c` |
| Text | 19,683 characters | `text.c` |
| Line | 242 characters | `program.c` |
| Line number | 1 to 9,999,999 | `program.c` |
| Names in a program | 1,200 | `names.c` |
| Variables (cells of the main program) | 2,187 | `names.c` |
| `SUB`s and `FUNCTION`s | 99 | `names.c` (100 places, the first one is not used) |
| Labels, and jumps to labels | 300 and 1,500 | `names.c` |
| Parameters of a `SUB` | 18, a record counts with each field | `names.c` |
| Indices of an array | 4 | `basic.h` |
| Elements of an array | 800,000 trytes in all (2 per whole or text, 4 per real) | `text.c` |
| Blocks inside each other | 32 | `block.c` |
| Brackets inside each other | 30 | `express.c` |
| Calls of `SUB`s inside each other; `GOSUB`s without `RETURN` | 1,000 each | `run.c` |
| Code | 39,366 words | `basic.h` |
| Stack | 3,645 values | `basic.h` |
| Open files | 9 (numbers 1 to 9) | `files.c` |
| Variables in one `INPUT` or `READ` | 9 | |
| Field of `PRINT USING` | 40 places | `using.c` |
| History of the prompt | 9 lines | `input.c` |
| Keys waiting while a program runs | 81 | `input.c` |
| Picture | 243 x 162 points, 40 letters in 20 rows; `SCREEN 2` 648 x 486 points, 108 letters in 60 rows | `picture.c` |
| `TYPE`s, and their fields in all | 40 and 500 | `record.c` |
| Variables in `COMMON` | 100 | `chain.c` |

## Known gaps

What is not there, and why it stays so.

| Gap | Reason, or what there is instead |
|---|---|
| No `FIELD`, `MKI$`, `CVI` and their relatives | They pack numbers into texts. A `TYPE` with `GET` and `PUT` does the same without packing. |
| `LSET` does not copy records | Records of the same `TYPE` are copied with `=`. |
| No `LOCK`, `UNLOCK` | TernDOS has no call that locks a part of a file. |
| No `ON PEN`, `ON STRIG`, no `PEN`, `STICK`, `STRIG` | The computer has no light pen and no joystick. |
| No `KEY ON`, `KEY LIST`, `KEY 1, "text"` | There is no row of function keys on the screen. `ON KEY(1) GOSUB` is what programs need. |
| No `DEF SEG`, `VARPTR`, `VARSEG`, `BLOAD`, `BSAVE`, `CALL ABSOLUTE` | They are about segments and machine code of another processor. |
| No `LPRINT` | There is no printer. |
| No `VIEW PRINT`, `SCREEN(row, col)`, `DEF FN` over several lines, `EQV`, `IMP` | Rare. A `FUNCTION` does what a long `DEF FN` did. |
| Only `SCREEN` 0, 1 and 2 | These are the pictures that the hardware has. |
| A picture is one program's at a time | `Another program is showing a picture`. The hardware has one picture. |
| `ON ERROR GOTO` leads only into the main program | `ON LOCAL ERROR GOTO` is for a `SUB`. |
| `POKE` and `OUT` have no guard | That is what they are for. `BASIC /C` and the help warn. |
| A text in the middle of a statement that fails is given back only at the end of the run | Thousands of trapped errors in one run cost some memory. A list of such texts would slow down all programs. |
| 10 digits shown, 12 kept | The last two are not exact after some steps. |

## Samples

The disk has fourteen programs in `C:\SAMPLES`. They have no line numbers and begin with comments that say what is new in each:

| File | What it shows |
|---|---|
| `GUESS.BAS` | `INPUT`, `IF`, `DO ... LOOP`: the computer thinks of a number. |
| `HANOI.BAS` | a `SUB` that calls itself. |
| `PRIMES.BAS` | `DIM`, `CONST`, the sieve of Eratosthenes, `TIMER`. |
| `TABLE.BAS` | a loop inside a loop, `PRINT USING`; the multiplication table in decimal and in balanced ternary. |
| `WEIGH.BAS` | six weights make every number from 1 to 364 grams: the trits of the number tell which. |
| `WORDS.BAS` | `OPEN`, `LINE INPUT #`, `EOF`: counts lines, words and letters. |
| `SINE.BAS` | `SCREEN 1`, drawing a curve. |
| `DRAW.BAS` | a drawing board: arrow keys or the mouse, colours, `PAINT`. |
| `PANTRY.BAS` | `TYPE`, `STRING * 12`, `TRIT` and a file `FOR RANDOM`: what is there and what has to be bought. |
| `CHIMES.BAS` | `PLAY`: a clock tower plays a tune and strikes the hour. |
| `CHAT.BAS` | `OPEN "COM1:"`, `LOC`, `PLAY "MB"`: a talk with another computer over the serial cable. |
| `ROSES.BAS` | `SCREEN 2`, `VIEW`, `WINDOW`, and colours that move with `PALETTE`. |
| `GARDEN.BAS` | `DRAW`, and a butterfly that flies with `GET` and `PUT`. |
| `TILES.BAS`, `CARAVAN.BAS`, `MOLES.BAS` | three small games with the arrow keys: `INKEY$` with two characters, arrays, a `SUB` that calls itself, `BRANCH`. |
| `FINDBUG.BAS` | a program with a mistake, and how to find it with the breakpoints and watches of TB. |

Output of `BASIC C:\SAMPLES\TABLE.BAS` (the end of it, with the table of one trit):

```
The whole table for one trit:
   - x - = +   - x 0 = 0   - x + = -
   0 x - = 0   0 x 0 = 0   0 x + = 0
   + x - = -   + x 0 = 0   + x + = +
```

See also [shell.md](shell.md) for running programs and `HELP`, [writing-programs.md](writing-programs.md) for programs in C, and [kernel.md](kernel.md) for the screen and keyboard that BASIC uses.
