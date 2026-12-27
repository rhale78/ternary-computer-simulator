# Programs with a screen of their own

**Level:** Start to School.
**You need:** [chapter 4](../04-the-prompt.md). The layout of each section is described in the [index](README.md).

The programs on this page fill the whole text screen and are driven by keys. A book page cannot press keys, so each section shows the screen **as the program draws it at the start** (captured from the machine with `tern run`) and lists the keys from the help page of the program (`NAME /?` or F1 in the program). Colours cannot be shown in text.

| Program | For | Leave with |
|---|---|---|
| [`TOP`](#top) | the running programs, live | Esc |
| [`TERNARY`](#ternary) | numbers and trits, step by step | Esc |
| [`SHEET`](#sheet) | a table that calculates | Ctrl+Q |
| [`WEAVE`](#weave) | a loom of three colours | Esc |
| [`DRIFT`](#drift) | a puzzle with a river | Esc |
| [`BENCH`](#bench) | measures the machine | (ends itself) |
| [`TB`](tb.md) | BASIC with windows and a debugger | Alt+X |

### TOP

**What it is for.** `PS` prints the list of programs once; `TOP` shows it again and again, with the share of the processor that each program used since the last look. `IDLE` is what the processor does when nobody else wants it.

**Syntax.** `TOP [/seconds]`.

**Keys.** Up and Down choose a program, `K` or Del ends it (after a question), `C` puts the busiest first, `M` the largest, `N` by number, Space looks again now, F1 helps, Esc or `Q` leaves.

**Example.** On a freshly started system:

```text
 TOP   02:41:21    on for 0:00:03    6 programs
 Processor  ▓░░░░░░░░░░░░░░░░░░░░░░░░░   3%
 Memory     █░░░░░░░░░░░░░░░░░░░░░░░░░  3% of 5579 K, 5381 K free

  Pid Screen State       CPU %   Memory   CPU time  Name
    5      1 running     2.8    17907       0.09  TOP
    1      1 sleeping    0.0        0       0.30  SYSTEM
    2      1 waiting     0.0    54756       0.13  COMMAND
    4      3 sleeping    0.0    54751       0.01  COMMAND
    3      2 sleeping    0.0    54751       0.00  COMMAND
    0      1 ready      97.1        0       3.30  IDLE

 ↑↓ choose  K end it  C busiest  M largest  N number  F1 help  Esc leave
```

`TOP` itself uses 2.8 %, `IDLE` the rest. A shell that ends is started again by the system.

### TERNARY

**What it is for.** Shows a number as trits, trytes and base 27, and on a pair of scales. The help page `HELP TERNARY` is also the short guide to numbers on this machine: `0t1T0` is ternary, `0z2D` is base 27, `0x1F` is hexadecimal.

**Syntax.** `TERNARY [number [number]]`.

**Keys.** Arrows choose a trit, `T`, `0`, `1` set it, `-` turns the sign. F2 asks for another number, F3 adds and F4 multiplies two numbers step by step, F5 fills the truth tables of the logic operations with the processor itself, `A` and `B` change the numbers.

**Example.** `TERNARY 6`:

```text
 TERNARY  a number

  6             = another one   arrows choose a trit   T 0 1 set it   - turns

  place           17 16 15 14 13 12 11 10  9  8  7  6  5  4  3  2  1  0
  worth                                                 ... 27  9  3  1
  trits            0  0  0  0  0  0  0  0  0  0  0  0  0  0  0  1  T  0
                    3^0 = 1                                           ▲
  base 27             0        0        0        0        0        6

  trytes   high 0, low 6        0 * 19683 + 6
  written  0t1T0   0z6

  sum      9 - 3

 F1 Help  F2 Number  F3 Add  F4 Multiply  F5 Logic  A B change  Esc Leave
```

6 is `1T0`: 9 minus 3. On the scales the stone 6 and the weight 3 lie on one side and the weight 9 on the other: `9 = 6 + 3`, as the screen says.

### SHEET

**What it is for.** A table that calculates, for numbers, texts and formulas. The files are `.SHT` (text) or `.CSV` (read and written with the results only, so other programs can read them).

**Syntax.** `SHEET [name]` opens the screen. `SHEET from to` turns a `.SHT` into a `.CSV` or the other way, **without** a screen.

**Keys.** Type a number, text or a formula and press Enter. A formula begins with `=`: `=B2*1.19`, `=SUM(B1:B9)`, `=IF(A1<0,"debt",A1)`; `AVG MIN MAX COUNT` work like `SUM`. `$B$2` stays when copied. F2 changes a cell, F7 and F8 insert and delete rows, Ctrl+C, Ctrl+X, Ctrl+V copy, cut and paste, Ctrl+Z undoes, Ctrl+S saves, Ctrl+Q leaves. Errors are shown as `#CIRC`, `#DIV`, `#TEXT`, `#REF`, `#BIG`.

**Example.** The sample table `PLANETS.CSV` (copy it to drive H first: `H:`, then `COPY C:\SAMPLES\PLANETS.CSV H:`), opened with `SHEET PLANETS.CSV`:

```text
 SHEET  H:\PLANETS.CSV
 A1     Planet
         A         B         C         D         E         F         G         H
   1 Planet    Diameter in km
   2 Mercury        4879
   3 Venus         12104
   4 Earth         12756
   5 Mars           6792
   6 Jupiter      142984
   7 Saturn       120536
   8 Uranus        51118
```

And the same table turned into a `.SHT` without the screen:

```text
H:\>SHEET PLANETS.CSV PLANETS.SHT
H:\>TYPE PLANETS.SHT
TERNSHEET 1
A1 Planet
B1 Diameter in km
A2 Mercury
B2 4879
```

(the file goes on with one pair of lines for each planet). A cell with a formula is written `B10 =SUM(B2:B9)`.

### WEAVE

**What it is for.** A loom. Each new line of trits is made from the line above by a rule of seven trits: the sum of the trit above and its two neighbours is a number from -3 to 3, and the rule says for each sum whether the new trit is T, 0 or 1. There are 2,187 rules, and some make cloths worth looking at.

**Syntax.** `WEAVE [rule]`, a number from -1093 to 1093. Try `WEAVE 100`, `WEAVE -299` and `WEAVE 758`.

**Keys.** Left and Right choose a trit of the rule, `T`, `0`, `1` set it, Space chooses another rule by chance, `-` turns the rule around, `S` starts again with a single 1, `R` starts by chance, `P` stops and goes on, Esc leaves.

**Example.** The last two lines of the screen of `WEAVE 100` show the rule that was chosen, as the sum on the left and the new trit on the right:

```text
 rule 100   3:0  2:0  1:1  0:1  -1:T  -2:0  -3:1
 F1 Help  Arrows T 0 1 Rule  Space Another  S R Start  P Stop  Esc Leave
```

The picture itself is made of coloured blocks and cannot be shown in text.

### DRIFT

**What it is for.** A puzzle. A boat starts at the top of a river and must pass every light `v` and end in the harbour `H`. In each row the current under it moves the boat one place to the left (`<`), to the right (`>`) or not at all (`v`). Rocks `###` and the banks stop it. You can **turn** a row: every current in it changes in a circle, `<` to `v`, `v` to `>`, `>` to `<`. Each row therefore has three positions, none more than one turn from another, which is the idea of a trit that goes round.

**Syntax.** `DRIFT [level]`.

**Keys.** Up and Down choose a row, Left and Right turn it, Enter lets the boat go, `U` puts all rows back, `N` and `P` choose the next and previous level, Esc leaves. The way the boat would take now is marked, and the first line says how many rows you have turned and how many are needed. There is always a way.

**Example.** Level 1 as it begins (the marked place is `*>*`):

```text
 DRIFT  level 1   rows turned 0, needed 3

                                       B
    row ► │ < ### v  >  v  >  v  v ### v  >  v ### v  >  v  v  v  > │
          │ v  <  <  <  < ### v  <  v ### v  <  >  >  <  <  >  >  v │
          │ >  <  > ### v  <  v  >  > *>* >  <  < ### v  >  >  v  v │
          │ >  >  > ### >  v  <  <  v  <  <  > ### v ### <  <  <  < │
          │ >  v  >  <  v ### v  >  >  < ### <  <  v  v  <  <  >  > │
          │ v  >  >  v  <  >  v  >  v  < ### v ###### v  >  >  >  v │
          └─────────────────────────── H ───────────────────────────┘

 F1 Help  Arrows choose and turn a row  Enter Go  U Undo  N P Level  Esc Leave
```

### BENCH

**What it is for.** Measures this machine: cycles for nine kinds of instruction, with and without the caches and the pipeline; memory and the block mover; the disk; the screen. It switches the features of the processor off only in moments when nothing else runs, and it is a trusted program for that reason.

**Syntax.** `BENCH [CPU] [MEMORY] [DISK] [SCREEN]`, alone all four.

**Example.** `BENCH CPU` (the clock speed is that of the simulated machine; it varies a little):

```text
H:\>BENCH CPU
TERN-1 with 4.99 MHz
Switched off: nothing
Cycles per instruction        as it is   no caches no pipeline     neither
  sum, needs the last one         1.02        3.00        5.02        7.00
  load a word                     1.05        5.67        5.05        8.97
  load and use it at once         1.56        4.49        5.05        7.97
  store a word                    2.96        5.67        7.05        8.97
  multiply                       20.06       20.01       24.09       26.03
  divide                         20.06       20.01       24.09       26.03
  branch, always the same         2.22        6.37        5.42        7.52
  branch, by chance               1.56        4.48        5.11        7.55
  call and return                 4.03        8.99        6.02        8.99
H:\>
```

Compare "load a word" with "load and use it at once": with the pipeline on, the second has to wait for the word. Without the caches a load takes 5 to 6 cycles. The sample `SPEED` in `C:\SAMPLES` switches the features on one after the other; [Assembly 4](../../3-programming/asm-4-the-pipeline.md) explains the pipeline.

## Exercises

1. In `TERNARY 6`, which weights does the screen put on the scales, and on which sides?
2. How do you make `SHEET` write `PLANETS.CSV` from `PLANETS.SHT` without opening the screen?
3. `TOP` shows `IDLE` with 97 %. Is the machine slow?

**Answers**

1. The weight 9 on one side; the stone 6 and the weight 3 on the other. That is `9 = 6 + 3`, the same as `sum 9 - 3` for the number 6.
2. `SHEET PLANETS.SHT P2.CSV`: with two names it converts and leaves. `TYPE P2.CSV` then printed `Planet,Diameter in km`, `Mercury,4879`, and so on, one planet to a line.
3. No. `IDLE` runs when no other program wants the processor, so 97 % means the machine has almost nothing to do.

Next: [TB, BASIC with windows](tb.md).
