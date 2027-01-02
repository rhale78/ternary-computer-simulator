# TIDE: the editor for Tercet

**Level:** Start to School.
**You need:** [chapter 6, EDIT](../06-edit.md). For the language itself: [Tercet 1](../../3-programming/tercet/1-first-steps.md).

### TIDE

**What it is for.** `EDIT` can write and run a Tercet program. `TIDE` can do more for one: it explains every word of the language, shows what could stand at the cursor, marks mistakes while you write, and stops the program at a line to show what its variables hold. Everything comes from tables on the disk; nothing is asked over a network.

**Syntax.** `TIDE [name] [+line] [second name]`. The ending `.TCT` may be left out.

| Line | Does |
|---|---|
| `TIDE JAR` | opens or begins `JAR.TCT` |
| `TIDE JAR +12` | opens it at line 12 |

If you have never written a program, choose **Help, Your first program**. It is a lesson of ten small steps, done in the editor itself.

**The keys you need first.** Saving, copying and finding work as in EDIT.

| Key | Does |
|---|---|
| F1 | explains the word at the cursor, or the mistake in this line. Shift+F1 lists all words |
| Ctrl+Space or Ctrl+Enter | lists what could stand here |
| F5 | saves, translates and starts the program |
| F4 | goes to the next message, or shows the screen of the program |
| Shift+F7 | runs the tests of the program |
| F2 | lists its functions, classes, watches and tests |
| Alt | the menus; Alt+X leaves |

**Help while you write.**

- Behind a point, TIDE lists by itself what the thing in front of it has. The arrows choose and Enter takes; Tab takes the first one at once. If you just go on typing, the list gets shorter and closes. Enter never takes anything that you have not chosen. *Options, List behind a point* switches it off.
- Inside of the brackets of a call the last row shows the arguments of the function, and the one that you are writing is marked.
- The menu **Insert** writes a whole block, such as `if` or `on change`, together with its `end`.
- When you pause, unknown names and blocks without an `end` are marked, and the last row says what is wrong. F1 there shows the usual cause and a corrected example. *Options, Mark mistakes* switches it off. Names that come from another file with `use` are not known to TIDE, so in such a program it does not mark unknown names.

**The tests.** Shift+F7 runs every `test` block. Those that failed come first in the list, and Enter goes to the line.

**Looking into a running program.** Some mistakes do not give a message: the program runs, and the answer is wrong. Then you want to see what happens.

| Key | Does |
|---|---|
| F9 | sets or removes a **breakpoint**: the program stops when it comes to this line |
| F5 | with a breakpoint in the program: starts it, or goes on after a stop |
| F8 | does one line, and goes into the functions that it calls |
| F10 | does one line; the functions run through |
| Ctrl+F10 | runs up to the line of the cursor |
| F4 | shows the screen of the program; F4 brings you back |
| Ctrl+F9 | stops when the variable at the cursor changes, wherever that happens. For a list, a map or an object the contents count, too (what the list of variables shows). The message names the line that did it and the old value |
| Shift+F9 | lists all watches: awake or not, and how often each has run |
| Shift+F5 | ends the program |

**Example.** This program should print the mean of three weights, 41:

```tercet
fun mean(numbers: list of int) -> int
    var sum = 0
    for n in numbers
        sum = n
    end for
    return sum // numbers.length
end fun
let weights = [41, 38, 44]
say "Mean", mean(weights)
```

It prints

```text
Mean 14
```

Put the cursor on line 4, press F9, and then F5. The program stops there each time round. Press F5 twice more, and this is the screen at the third stop:

```text
  File   Edit   Search   View   Insert   Run   Debug   Options   Help
┌────────────────────────────────── MEAN.TCT ──────────────────────────────────┐
│fun mean(numbers: list of int) -> int                                         ↑
│    var sum = 0                                                               ░
│    for n in numbers                                                          ░
│        sum = n                                                               ░
│    end for                                                                   █
│    return sum // numbers.length                                              ░
│end fun                                                                       ░
│let weights = [41, 38, 44]                                                    ░
│say "Mean", mean(weights)                                                     ░
│                                                                              ░
│                                                                              ░
│                                                                              ↓
└←█░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░→┘
── Variables  F6 goes here and back ────────────────────────────────────────────
 In mean, called from line 9
 n = 44
 sum = 38
 numbers = [41, 38, 44]
 In the whole program
 weights = [41, 38, 44]


 F8 Step  F10 Over  F5 Go on  F4 Screen                   INS  Ln 4 Col 1
```

The line of the cursor has not been done yet. After two rounds `sum` should be 41 + 38 = 79, but it is only 38. So line 4 forgets what was there before: it has to be `sum += n`.

**Good to know.**

- A breakpoint on the first line of a function or a watch means: stop when it runs. That is the way to see who sets off an `on change`: the first line of the lower window says from which line it was called.
- A program that waits, for a key or for the time, runs on while you are back in the editor with F4. A breakpoint that you set then counts at once.
- When you change the text, the program that runs is ended, because its lines would not fit any more.
- For the debugger TIDE makes another program, `DEBUG$$$.EXE`, and removes it afterwards. It is larger and slower than the ordinary one, which stays as it is. Times that you measure while debugging say nothing.
- It stops only in lines of the program itself, not in files that it takes with `use`. A `test` block cannot be debugged.
- The compiler needs a lot of memory. What does not fit into the RAM goes to the upper RAM. A program with windows of its own, such as `SUMS`, takes its time from F5 to its first stop: about 50 seconds with the small caches, where the upper RAM is slower, and less with the large ones. Only on a computer without the upper RAM do such programs have to be translated at the prompt: leave TIDE and type `TCT /R` and its name.
- F6 goes to the variables and back, so that you can look through a long list.

## Exercises

1. Which key starts a program and stops at its first line?
2. A watch `on change(count)` runs, and you do not know why. How do you find out?

**Answers**

1. F8.
2. F9 on the line `on change(count)`, then F5. The lower window says `In the watch of line ..., called from line ...`.

Back to [the programs of `C:\BIN`](README.md).
