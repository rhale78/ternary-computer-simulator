# Unit 15: Files, folders and batch files

**Level:** School (11 to 14).
**Time:** about 50 minutes, then 20 minutes for the worksheet.
**You need:** the machine. Read this first: the commands change files of the **simulated** disk C. They cannot touch the real computer. The page can back up drive C first (**Files**, **Back up**).
**You will have:** a teenager who creates a folder and a file, copies and removes it, and writes a **batch file**: a program made of commands.

```mermaid
flowchart TD
    R[C:\ the root] --> N[NOTES]
    R --> S[SAMPLES]
    R --> B[BIN]
    N --> A[A.TXT]
```

*Figure 1: A disk is a tree of folders and files.*

## The aim

A **file** is a named piece of memory that stays when the power is off. Your teenager manages files with the commands of a DOS-like prompt, then makes the computer do several things with one word.

## What to say and do

**1.** Do these in order. The machine answered like this in a real run:

```text
C:\>MD NOTES
C:\>ECHO Three places > NOTES\A.TXT
C:\>TYPE NOTES\A.TXT
Three places
C:\>COPY NOTES\A.TXT B.TXT
        1 file copied
C:\>DIR NOTES
 Volume in drive C is TERNDOS
 Directory of C:\NOTES

A.TXT                       14   2026-12-27  01:50
               1 file(s)           14 trytes
               0 dir(s)     8,345,592 trytes free
C:\>REN B.TXT C.TXT
C:\>DEL C.TXT
C:\>DIR C.TXT
 Volume in drive C is TERNDOS
File not found: C.TXT
C:\>
```

| You typed | It did |
|---|---|
| `MD NOTES` | made a folder `NOTES` |
| `ECHO Three places > NOTES\A.TXT` | wrote the words into a new file; the sign `>` sends the answer into a file |
| `TYPE NOTES\A.TXT` | showed the file |
| `COPY NOTES\A.TXT B.TXT` | copied it |
| `DIR NOTES` | listed the folder: the file is 14 trytes long |
| `REN B.TXT C.TXT`, `DEL C.TXT` | renamed and deleted the copy |

2. Ask: "Where does the file live?" On the disk, in sectors. Sectors of this disk are 729 trytes each (`CHKDSK` says so); the next stage looks at them.
**3.** Make a **batch file**: a text file of commands that you start by its name. `>>` adds a line to a file.

```text
C:\>ECHO ECHO Good morning > MORNING.BAT
C:\>ECHO CALC 6 * 7 >> MORNING.BAT
C:\>TYPE MORNING.BAT
ECHO Good morning
CALC 6 * 7
C:\>MORNING
C:\>ECHO Good morning
Good morning
C:\>CALC 6 * 7
  decimal  42
  trits    000000000 00001TTT0     0t1TTT0
  base 27  00002N                  0z2N
  trytes   high 0, low 42
  letter   *
C:\>
```

`MORNING.BAT` holds two lines. Typing `MORNING` ran both: first the `ECHO`, then the `CALC`.
4. Let your teenager write a batch file that greets by name and prints a table of three sums.
5. Look at what **else** the prompt can do with `>` and `|`: `TRITS | MORE` shows a long listing one page at a time. The chapter [Pipes, redirection, batch files](../../../book/2-using/05-batch-and-redirection.md) has the rest.

> **Compare with binary.** Files do not care how the machine counts. Text is stored one character in each tryte, and a tryte holds 19,683 values, more than the 256 of a byte. This is why a program can show characters from many languages; the book shows how in [the binary world](../../../book/3-programming/binary.md).

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| `File not found` | Wrong folder or drive | `DIR` first |
| `>` replaces a file | One sign overwrites, two add | `>` makes a new file; `>>` adds to it |
| The batch file does not start | It has no `.BAT` | The name must end in `.BAT` |
| A file is gone | `DEL` is forever | Use `DEL` only on files you made. Back up drive C first from **Files** |

## How to see that it was understood

Ask: "Write a batch file that shows today's folder and then the sum 7 + 5." (`DIR` and `CALC 7 + 5`, two lines.)

**Next:** [worksheet 15](15-files-and-batches-worksheet.md), then [unit 16, review and project](16-review-4-and-project.md).
