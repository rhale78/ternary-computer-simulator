# More programs for files and text

**Level:** Start to School.
**You need:** [chapter 4](../04-the-prompt.md) and [chapter 5](../05-batch-and-redirection.md) (pipes). The layout of each section is described in the [index](README.md).

These small programs were added later than the ones of [files and text](files-and-text.md). Each does one job and is meant to sit in a pipe. Every program answers `NAME /?` with its help page, which is the shortest truth.

All sessions here use two small files on drive H, made with `EDIT`:

```text
NOTES.TXT:  line one / line two / the quick brown fox / line four / last line here   (5 lines)
WORDS.TXT:  colour / grey / Gray tone / color chart                                    (4 lines)
```

The output below is what the machine printed. Dates, sizes and free space will be different on your computer.

| Program | One line | Section |
|---|---|---|
| `HEAD`, `TAIL` | the first or last lines of a text | [below](#head-and-tail) |
| `WC` | counts lines, words, characters | [below](#wc) |
| `GREP` | lines that match a pattern | [below](#grep) |
| `TEE` | copies a pipe into a file | [below](#tee) |
| `WHICH` | what runs when you type a name | [below](#which) |
| `CAL` | a calendar | [below](#cal) |
| `ATTRIB` | read-only, hidden, system | [below](#attrib) |
| `TOUCH` | new date, or a new empty file | [below](#touch) |
| `XCOPY`, `MOVE` | copy and move many files, also folders | [below](#xcopy-and-move) |
| `DU` | how much is in each folder | [below](#du) |
| `PACK` | files into one archive and out again | [below](#pack) |

### HEAD and TAIL

**What it is for.** Look at the beginning or the end of a long text without reading all of it.

**Syntax.** `HEAD [name ...] [/lines]`, `TAIL [name ...] [/lines] [/+line]`, or the same at the end of a pipe. Ten lines if you do not say.

**Example.**

```text
H:\>HEAD NOTES.TXT /2
line one
line two
H:\>TAIL NOTES.TXT /2
line four
last line here
H:\>TAIL NOTES.TXT /+4
line four
last line here
```

`/+4` means "from line 4 on". `PS | TAIL /+2` is the list of programs without its heading.

### WC

**What it is for.** Counts. A character is a tryte, as everywhere in TernDOS.

**Syntax.** `WC [name ...] [/R]`, or `command | WC`.

**Example.**

```text
H:\>WC NOTES.TXT
    lines     words     chars
        5        13        63  NOTES.TXT
```

### GREP

**What it is for.** Finds lines by a **pattern**, not only by plain text as `FIND` does. `.` is any character, `x*` is any number of x, `[abc]` is one of these, `a|b` is a or b, `^` and `$` are the start and the end of the line.

**Syntax.** `GREP "pattern" [name ...] [/I] [/N] [/C] [/V] [/R]`. `/I` ignores capitals, `/N` shows line numbers, `/C` only counts, `/V` shows the other lines, `/R` goes into all folders below. Put the pattern in quotes, because `|` and `^` mean something to the shell. The exit code is 0 when something was found, 1 when not, 2 after an error.

**Example.**

```text
H:\>GREP "colou?r|gr[ae]y" WORDS.TXT /I /N
[1]colour
[2]grey
[3]Gray tone
[4]color chart
H:\>GREP "line" NOTES.TXT /C
4
H:\>GREP "line" NOTES.TXT /V
the quick brown fox
```

`colou?r` found both spellings, `gr[ae]y` found grey and Gray (because of `/I`). `/V` is the way to say "everything but".

### TEE

**What it is for.** Shows what comes through a pipe *and* keeps a copy in a file, like a T-piece in a water pipe.

**Syntax.** `command | TEE name [name ...] [/A]`. `/A` adds to the end of the file.

**Example.**

```text
H:\>TYPE WORDS.TXT | TEE COPY1.TXT | WC
    lines     words     chars
        4         6        34
```

`WC` counted the four lines that came through, and `COPY1.TXT` now holds them.

### WHICH

**What it is for.** Tells you what runs when you type a name: a command of the shell, or which program or batch file.

**Syntax.** `WHICH name [name ...] [/A]`. `/A` lists all of them, in the order in which the shell looks. The exit code is 1 when nothing of that name exists.

**Example.**

```text
H:\>WHICH DIR
DIR is a command of the shell
H:\>WHICH CALC
C:\BIN\CALC.EXE
```

### CAL

**What it is for.** A calendar for a month or a year, from 1583 to 9999. Weeks begin on Monday; `/S` begins them on Sunday.

**Syntax.** `CAL [month] [year] [/S]`. A month is a number or three letters.

**Example.**

```text
H:\>CAL 3 2027
     March 2027     
Mo Tu We Th Fr Sa Su
 1  2  3  4  5  6  7
 8  9 10 11 12 13 14
15 16 17 18 19 20 21
22 23 24 25 26 27 28
29 30 31            
                    
```

### ATTRIB

**What it is for.** Protects a file against change and deletion (read-only, `R`), hides it from `DIR` (`H`), or marks it as part of the system (`S`).

**Syntax.** `ATTRIB [+R] [-R] [+H] [-H] [+S] [-S] [name ...] [/R]`. `+` sets, `-` takes away. Each attribute is one trit: 1 sets, T takes away, 0 leaves it.

**Example.**

```text
H:\>ATTRIB +R NOTES.TXT
H:\>ATTRIB NOTES.TXT
R--  NOTES.TXT
```

The `R` in the first place of `R--` says the file is read-only. `ATTRIB -R NOTES.TXT` gives it back.

### TOUCH

**What it is for.** Gives a file the date and time of now, or makes a new empty file.

**Syntax.** `TOUCH name [name ...] [/C]`. `/C` does not make new files. On drive H a file that is there keeps its date, because the host computer can only change it by writing the whole file again.

**Example.**

```text
H:\>TOUCH FRESH.TXT
H:\>DIR FRESH.TXT
 Directory of H:\

FRESH.TXT                    0   2026-12-26  00:46
               1 file(s)            0 trytes
               0 dir(s)
```

### XCOPY and MOVE

**What it is for.** `COPY` copies files; `XCOPY` copies a whole folder, with the folders in it (`/S`, `/E` also empty ones), only what is new (`/D`), and can read each copy again to compare it (`/V`). `MOVE` moves files and folders, or gives one another name. Between drive C and drive H a moved file is copied, compared, and only then deleted.

**Syntax.** `XCOPY from [to] [/S] [/E] [/D] [/V]` and `MOVE from [from ...] to [/Y]`. When the file is there already, `MOVE` asks; `/Y` replaces without asking. Drive H cannot hold every content: `HELP XCOPY` tells which.

**Example.**

```text
H:\>MD BACK
H:\>XCOPY WORDS.TXT BACK
H:\WORDS.TXT
        1 file copied
H:\>MOVE FRESH.TXT BACK
        1 moved
H:\>DIR /B BACK
FRESH.TXT
WORDS.TXT
```

### DU

**What it is for.** How much is in each folder, with all that is below it: trytes, sectors of 729 trytes, and the number of files. `DU C:\ /R | SORT /R /N` shows the largest first.

**Syntax.** `DU [path ...] [/R]`.

**Example.**

```text
H:\>DU C:\SAMPLES
    trytes  sectors   files  folder
    646576      950     127  C:\SAMPLES
```

The numbers change when samples are added.

### PACK

**What it is for.** Puts files (and folders) into one archive, `.PAK`, to keep or to send, and takes them out again. Each file has a check sum, and `PACK X` writes a file only when its check sum is right.

**Syntax.** `PACK A archive name [name ...]` adds, `PACK L archive` lists, `PACK T archive` tests, `PACK X archive [directory] [/Y]` takes out (not over files that are there, except with `/Y`). The exit code is 0 when all went well.

**Example.**

```text
H:\>PACK A SAVE C:\SAMPLES\HELLO.C C:\SAMPLES\HI.ASM
       296       136   45%  HELLO.C
       815       238   29%  HI.ASM
      1111       374   33%  in all
H:\>PACK L SAVE
      size    packed        date       time   name
       296       136   45%  2026-12-25 23:50  HELLO.C
       815       238   29%  2026-12-25 23:50  HI.ASM
H:\>PACK T SAVE
      1111       374   33%  2 files
good  HELLO.C
good  HI.ASM
2 files, all good
```

The third column is the size after packing. Do not confuse `PACK` with the sample `PACKED`, which is about packing text into trytes in memory.

## Exercises

1. How do you list the five last names of `DIR C:\SAMPLES /B`?
2. Which `GREP` line shows the lines of `NOTES.TXT` that begin with `line`?
3. What is the difference between `MOVE A.TXT B.TXT` and `COPY A.TXT B.TXT`?

**Answers**

1. `DIR C:\SAMPLES /B | TAIL /5`. It printed `TUNE.C`, `TUNE.EXE`, `TUNE.SYM`, `WEIGH.BAS` and `WORDS.BAS`.
2. `GREP "^line" NOTES.TXT` (the `^` means the start of a line; it printed `line one`, `line two` and `line four`, not `last line here`).
3. `MOVE` leaves one file with the new name; `COPY` leaves two. In a run, `COPY WORDS.TXT W2.TXT` and then `MOVE W2.TXT W3.TXT` left `W3.TXT` and `WORDS.TXT`, and no `W2.TXT`.

Next: [Programs with a screen of their own](screens-and-puzzles.md).
