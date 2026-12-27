# TB: BASIC with windows

**Level:** Start to School.
**You need:** [chapter 6, EDIT](../06-edit.md) and [BASIC 1](../../3-programming/basic-1-first-steps.md).

### TB

**What it is for.** `BASIC` has a prompt: you type a line, it answers. `TB` is for programs that are longer than a few lines. It is an editor that **runs the program it shows**, stops it where you say, and shows what the variables hold. The language is exactly the one of `BASIC`, because it is the same interpreter. The full reference, with every key and menu, is [the BASIC reference, section "TB"](../../../os/basic.md#tb-basic-with-windows); this page is for your first quarter of an hour.

**Syntax.** `TB [/RUN] [name] [+line]`.

| Line | Does |
|---|---|
| `TB HANOI.BAS` | opens or begins the program |
| `TB HANOI.BAS +12` | opens it at line 12 |
| `TB /RUN HANOI.BAS` | runs it at once; the text is there behind it |

**The keys you need first.**

| Key | Does |
|---|---|
| Shift+F5 | starts the program; F5 goes on after a stop |
| F4 | shows the screen of the program; any key brings you back |
| F9 | sets or removes a breakpoint on the line of the cursor |
| F8 / F10 | one statement; F10 takes a `SUB` as one step |
| F2 | lists the `SUB`s and `FUNCTION`s; each has a window of its own |
| F6 | the immediate window: a line runs when you press Enter |
| F1 | explains the word under the cursor |
| Alt | the menus; Alt+X leaves |

**Example: the sample FINDBUG.** The program should print the mean and the middle value of seven weights, 41 and 40. `TB FINDBUG.BAS` opens it with the instructions as its first lines:

```text
  File   Edit   View   Search   Run   Debug   Options   Help
┌──────────────────────────────── FINDBUG.BAS ─────────────────────────────────┐
│' FINDBUG.BAS - a program with a mistake, to practise finding one in TB.      ↑
│' It should print the mean and the middle value of seven weights: 41 and 40.  █
│' The mean is right, but the middle value is not.                             ░
│'                                                                             ░
│'   1  Shift+F5 runs it. Look at the output; any key brings you back.         ░
│'   2  F2 shows the SUBs and FUNCTIONs. Open Middle, go to the line with      ░
│'      "Middle =" and press F9: a breakpoint. Shift+F5 stops there.           ░
│'   3  Debug, Add watch: count, and once more: w(3). F6 goes to the immediate ░
│'      window. Type  FOR i = 0 TO 6: PRINT w(i);: NEXT                        ░
│'      One pair is still in the wrong order. So Sort stops too early.         ░
│'   4  In Sort, look at where the two loops end. Put a breakpoint into the    ░
│'      inner loop and press F8, step by step: which pair is never compared?   ░
│'   5  Repair the line and press Shift+F5.                                    ░
│' The answer stands in the last lines of the main program.                    ░
│                                                                              ↓
└←█░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░→┘
├───────────────────────────────── Immediate ──────────────────────────────────┤
│                                                                              ↑
│                                                                              █
│                                                                              ░
│                                                                              ↓
└←█░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░→┘
 F1 Help  F2 SUBs  F4 Output  F5 Run  F6 Window           INS  Ln 1 Col 1
```

Press Shift+F5 and look at the output of the program:

```text
Mean   41
Middle 44
```

The mean is right, the middle value is not. The instructions in the program lead you through the search:

1. F2, open `Middle`, put the cursor on the line with `Middle =`, press F9, then Shift+F5. The program stops there.
2. **Debug, Add watch**: `count`, and once more: `w(3)`. The last rows of the screen show `count = 7` and `w(3) = 44`.
3. F6 goes to the immediate window. Type `FOR i = 0 TO 6: PRINT w(i);: NEXT`. It prints ` 35  38  40  44  47  52  31`: the last weight is not in its place. So `Sort` stops too early.
4. In `Sort` the inner loop runs `FOR i = 0 TO last - 2`; the pair `w(last - 1), w(last)` is never compared. Change it to `FOR i = 0 TO last - 1`.
5. **Debug, Clear breakpoints**, then Shift+F5. Now the program prints:

```text
Mean   41
Middle 40
```

**Good to know.** TB was called QB before 2026-12-27. A disk made before then may still have the old `QB.EXE` next to the new program; it works as it did. When the cursor leaves a changed line, TB gives the words of BASIC capitals and spaces, and a mistake turns the line red. A program that was changed cannot go on from where it stopped: start it again. The other samples that TB is good for: `CHIMES`, `GARDEN`, `PANTRY` and `ROSES` in [the tour of the samples](../../3-programming/samples.md).

## Exercises

1. Which key shows the output of the program when TB has put the text back?
2. In `FINDBUG`, why is the mean right but the middle value not?

**Answers**

1. F4.
2. The mean only adds up the weights, and the order does not matter. The middle value needs the weights **sorted**, and `Sort` leaves the last pair uncompared, so the weights are sometimes still in the wrong order.

Back to [the programs of `C:\BIN`](README.md).
