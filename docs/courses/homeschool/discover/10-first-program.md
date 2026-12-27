# Unit 10: A first program in BASIC

**Level:** Start (8 to 11).
**Time:** about 50 minutes (two sittings are fine), then 15 minutes for the worksheet.
**You need:** unit 9 done, the machine running.
**You will have:** a child who has written, saved and run a program that asks a name, counts, and repeats.

```mermaid
flowchart TD
    A[Write the text of the program] --> B[Save it]
    B --> C[Run it]
    C --> D{It did what you meant?}
    D -- no --> A
    D -- yes --> E[Show it to someone]
```

*Figure 1: Every program is written this way. Even the big ones.*

## The aim

A **program** is a list of orders written down, like the paper machine of unit 7. This unit uses **BASIC**, a language in the style of the 1980s home computers. It is the gentlest on this machine: it reads like English.

## What to say and do

1. At the prompt, type `EDIT MYNAME.BAS` and press Enter. The editor opens, with an empty page.
2. Type this program, line by line. Let your child type and you read aloud.
3. Press **F5**. The editor saves the file, checks it and runs it. When the program is over, the screen says `MYNAME.BAS has ended with code 0. Press any key to return to EDIT.` (**F1** opens the help, **Alt+X** leaves the editor.)
4. Type your name when it asks.
5. Read the program together, with the table below.
6. Change something: "times 3" to "times 5", and run it again. This is how programmers learn.

The program:

```basic
' MYNAME.BAS - the computer asks your name and counts for you
PRINT "What is your name?"
INPUT n$
PRINT "Hello, "; n$; "!"
PRINT "Your name has"; LEN(n$); "letters."
FOR i = 1 TO 3
  PRINT i; "times 3 is"; i * 3
NEXT i
```

This is what the machine printed in a real run. The name `Ada` was read from a file, so it does not show here; on your screen it will:

```text
H:\>BASIC MYNAME.BAS < ANS.TXT
What is your name?
? Hello, Ada!
Your name has 3 letters.
 1 times 3 is 3
 2 times 3 is 6
 3 times 3 is 9
```

| Line | What it does |
|---|---|
| `' MYNAME.BAS ...` | The apostrophe starts a note for people. The computer skips it |
| `PRINT "What ..."` | Writes the words between the quotation marks |
| `INPUT n$` | Waits for you to type, then keeps it in a box named `n$` (the `$` says: it holds words) |
| `PRINT "Hello, "; n$; "!"` | Writes the pieces one after another |
| `LEN(n$)` | How many letters are in the box |
| `FOR i = 1 TO 3 ... NEXT i` | Does the lines between three times, with `i` being 1, then 2, then 3 |

> **Look closer.** Every number is printed with a space in front. On this machine a number can be negative, so BASIC leaves room for its sign. That is why ` 1 times 3 is 3` starts with a blank.

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| A message with a line number and a `^` under a word | A typing mistake; BASIC checks everything before it runs | Look at the word under the `^`. Fix it, press F5 again |
| `PRNT` instead of `PRINT` | Letters in the wrong order | The message says "I do not know the statement" |
| Forgetting the quotation marks | The computer thinks the words are boxes | Quote words, never quote boxes |
| The program is gone | The file was not saved | F5 saves. If the editor is closed, `EDIT MYNAME.BAS` opens it again |

## How to see that it was understood

Ask your child to change the program so that it counts to 5 and says something else. Then ask what `n$` is. "A box with my name inside" is the right answer.

**Next:** [worksheet 10](10-first-program-worksheet.md), then [unit 11, a guessing game](11-guessing-game.md).
