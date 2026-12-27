# The programs of the group Extras

**Level:** Start to School.
**You need:** [chapter 10, WIN and DESK](../10-win.md).

The group **Extras** of the WIN desktop holds nine programs that are processes of their own. Each runs at the prompt as well, with windows made of characters, and that is how the screens below were captured. Each has a help page (`HELP CHART`, or F1 in its window). The reference with all limits is [the WIN page](../../../os/win.md#the-programs).

| Program | What it is for | Keeps |
|---|---|---|
| [`CALENDAR`](#calendar) | a month at a glance, with notes for each day | `C:\CALENDAR.TXT` |
| [`CARDS`](#cards) | a box of cards: addresses, books, records | a `.CSV` file |
| [`CHARMAP`](#charmap) | every character that can be drawn, to copy | nothing |
| [`CHART`](#chart) | lines, bars or a pie from a table | nothing |
| [`LOGIC`](#logic) | three switches and four ternary gates | `.LGC` files |
| [`MUSIC`](#music) | three voices on a grid, played | `.MUS` files |
| [`TASKS`](#tasks) | a list with three states | `C:\TASKS.TXT` |
| [`VIEW`](#view) | pictures: `.PIC`, `.PNG`, `.GIF` and `.BMP`; and [`IMAGE`](#image), its twin for the prompt | nothing |
| [`WEB`](browse.md#web) | pages of the web and of the disk | `C:\BOOKMARK.HTM` |

The files are texts, so you can write them with `EDIT` or look at them with `TYPE`. A mouse click works in WIN and at the prompt; the keys are listed for each program. The screens are what the program draws when it starts; the programs that need a file were started with one from drive H.

### CALENDAR

**What it is for.** A month at a time, with a note for each day. The grey numbers at the left are the weeks of the year (ISO 8601).

**Syntax.** `CALENDAR [file]`.

**Keys.** Click a day or use the arrows; PgUp and PgDn change the month (with Ctrl the year); Ctrl+T is today; Ctrl+G goes to any date from 1583 to 9999. Type a note into the field and press Enter. Ctrl+F finds a word in the notes. A double click on a note on the right goes to its day.

**Example.** `MYCAL.TXT` was written by hand, one line for each note, the date first:

```text
2026-12-31 Fireworks
2026-12-28 Return the library book
2027-01-02 Back to work
```

`CALENDAR MYCAL.TXT`:

```text
┌                                  Calendar                              [x] ┐
│ Calendar  Help                                                             │
│                                                                            │
│ [ < ] [ > ]  December 2026  [ Today  ]  Sunday, 27 December 2026           │
│                                                                            │
│      Su   Mo   Tu   We   Th   Fr   Sa                                    ░ │
│ 49   29   30    1    2    3    4    5                                    ░ │
│                                                                          ░ │
│ 50    6    7    8    9   10   11   12                                    ░ │
│                                                                          ░ │
│ 51   13   14   15   16   17   18   19                                      │
│                                         New note                           │
│ 52   20   21   22   23   24   25   26                                      │
│                                                   [   Add   ]  [ Delete  ] │
│ 53  [27]  28   29   30   31    1    2                                      │
│          ▀▀▀            ▀▀▀       ▀▀▀   Today. Later notes:                │
│  1    3    4    5    6    7    8    9   28 Dec  Return the library book  ░ │
│                                         31 Dec  Fireworks                ░ │
│                                         2 Jan   Back to work             ░ │
│                                                                          ░ │
│                                                                          ░ │
│                                                                            │
└────────────────────────────────────────────────────────────────────────────┘
```

The bars under 28 December, 31 December and 2 January mark days with notes; `[27]` is today (the screen was taken on 27 December 2026). The notes that follow are listed on the right.

### CARDS

**What it is for.** A box of cards. All cards have the same fields, up to eight, and at most 600 cards. The file is a `.CSV` table, so `SHEET`, `CHART` and other computers can read it.

**Syntax.** `CARDS [file]`; without a file it opens `C:\CARDS.CSV`.

**Keys.** Ctrl+N a new card, Ctrl+D deletes the chosen one (after a question). The field Find shows only the cards that have that text in any field. The menu Sort orders by a field, numbers by value. File, New asks for the names of the fields.

**Example.** `CARDS PLANETS.CSV`, the table of the planets:

```text
┌                            Cards - PLANETS.CSV                         [x] ┐
│ File  Cards  Sort  Help                                                    │
│                                                                            │
│ Find                                   8 cards                             │
│                                                                            │
│ Mercury    4879                     ░  Planet      Mercury                 │
│ Venus     12104                     ░                                      │
│ Earth     12756                     ░  Diameter in 4879                    │
│ Mars       6792                     ░                                      │
│ Jupiter  142984                     ░                                      │
│ Saturn   120536                     ░                                      │
│ Uranus    51118                     ░                                      │
│ Neptune   49528                     ░                                      │
│                                     ░                                      │
│                                     ░                                      │
│                                     ░                                      │
│                                     ░                                      │
│                                     ░                                      │
│                                     ░                                      │
│                                     ░                                      │
│                                                                            │
│ [  New card  ]  [   Delete   ]                                             │
│                                                                            │
└────────────────────────────────────────────────────────────────────────────┘
```

### CHARMAP

**What it is for.** To look up a character and copy it: Greek, Cyrillic, arrows, lines, blocks. The line below the table gives the number of the character and how to write it in a C program.

**Syntax.** `CHARMAP`.

**Keys.** Choose a group on the left and a character with a click or the arrows. Click again, or Enter, to add it to the text below; Copy puts the text into the clipboard, Ctrl+V pastes it elsewhere. In WIN fewer characters are drawn than at the prompt.

**Example.**

```text
┌                               Characters                           [x] ┐
│ Characters  Help                                                       │
│  Keyboard         ░                                                    │
│  Latin            ░   !  "  #  $  %  &  '  (  )  *  +  ,  -  .  /  0   │
│  More Latin       ░                                                    │
│  Greek            ░   1  2  3  4  5  6  7  8  9  :  ;  <  =  >  ?  @   │
│  Cyrillic         ░                                                    │
│  Signs            ░   A  B  C  D  E  F  G  H  I  J  K  L  M  N  O  P   │
│  Arrows, maths    ░                                                    │
│  Lines            ░   Q  R  S  T  U  V  W  X  Y  Z  [  \  ]  ^  _  `   │
│  Blocks           ░                                                    │
│                   ░   a  b  c  d  e  f  g  h  i  j  k  l  m  n  o  p   │
│                   ░                                                    │
│                   ░   q  r  s  t  u  v  w  x  y  z  {  |  }  ~         │
│                   ░                                                    │
│                   ░                                                    │
│                   ░                                                    │
│                   ░                                                    │
│                                                                        │
│  Number 33, hexadecimal 21, in a C text: !                             │
│                                                                        │
│  Text                                [  Add   ] [  Copy  ] [ Clear  ]  │
│                                                                        │
└────────────────────────────────────────────────────────────────────────┘
```

The group Keyboard is the one shown; `!` is number 33, hexadecimal 21.

### CHART

**What it is for.** Draws the numbers of a table as lines, bars or a pie. The table is a text with commas: the names of the columns in the first line, then a row for each line (its name first, then numbers). Columns that are not numbers are left out; at most 6 columns and 243 rows.

**Syntax.** `CHART [file]`.

**Keys.** Ctrl+L, Ctrl+B and Ctrl+P choose lines, bars or pie. The boxes on the right choose the columns. Ctrl+O opens a file, F5 reads it again. The mouse on a line or a bar shows the numbers of that row.

**Example.** `CHART PLANETS.CSV`, with lines (a pie shows the first column only, with 12 slices at most):

```text
┌                            Chart - PLANETS.CSV                         [x] ┐
│ File  View  Help                                                           │
│ (•) Lines  ( ) Bars  ( ) Pie                                               │
│                                                                            │
│  150000 ▀                                                  [x] Diameter in │
│                                    ▀                                       │
│                                  ▀▀ ▀▀                                     │
│                                       ▀▀                                   │
│                                 ▀▀     ▀▀                                  │
│  100000                                 ▀▀                                 │
│                                          ▀▀                                │
│                                                                            │
│                                                                            │
│                               ▀▀                                           │
│   50000                                       ▀▀▀▀▀▀                       │
│                              ▀▀                                            │
│                                                                            │
│                                                                            │
│               ▀▀▀▀▀▀▀▀▀▀▀▀▀                                                │
│       0  ▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀                    │
│        Mercury      Earth      Jupiter     Uranus                          │
│                                                                            │
│                                                                            │
└────────────────────────────────────────────────────────────────────────────┘
```

Lines between planets are a poor choice for these data, because the planets are not in any order; the bars are better. The program does not know that, and says so by drawing what you ask for.

### LOGIC

**What it is for.** A laboratory for the ternary gates of [Part 4](../../4-machine/02-gates.md). Three switches A, B, C and four gates G1 to G4. A wire shows its value: `+` red, `0` grey, `-` blue (colours cannot be shown here). The table shows the chosen gate in all 27 cases.

**Syntax.** `LOGIC [file.lgc]`.

**Keys.** Click a switch to turn it through `-`, `0`, `+`, or press `A`, `B`, `C`. Click a gate to choose it, then its kind in the list: `MIN MAX` (the smaller and the larger), `NMIN NMAX` (the same, turned around), `SUM CONS` (the sum without carry, and the carry), `ANY`, `MUL SAME`, `STI PTI NTI`. The buttons 1 and 2 choose where the inputs come from. A click on a case of the table sets the switches to it. The menu Examples has a half adder and others; File saves a circuit as a short text.

**Example.**

```text
┌                                   Logic                                [x] ┐
│ File  Examples  Help                                                       │
│                                                 (•) G1 ( ) G2 ( ) G3 ( ) G4│
│  A 0▀▀▀▀▀▀▀▀▀▀▀▀▀                                                          │
│         ▀▀  G1                                  none         █ [  1: A   ] │
│            SUM   0                              MIN                        │
│         ▀▀                                      MAX            [  2: B   ] │
│  B 0▀▀▀▀ ▀▀▀▀▀▀▀ ▀                              SUM                        │
│                   ▀  G2                         CONS                       │
│                     CONS ▀0                                                │
│                   ▀                             G1 for every A, B, C       │
│  C 0                                                 C -     C 0     C +   │
│                               G3                    - 0 +   - 0 +   - 0 +  │
│                              none                -  + - 0   + - 0   + - 0  │
│                                                  0  - 0 +   -   +   - 0 +  │
│                                        G4        +  0 + -   0 + -   0 + -  │
│                                       none                                 │
│                                                  A across, B down          │
│                                                                            │
│ G1 = SUM( A, B ): the sum without the carry                                │
│                                                                            │
└────────────────────────────────────────────────────────────────────────────┘
```

The first gate G1 is `SUM(A, B)`, the sum without carry. The table says: with `A` across and `B` down, `-` plus `-` is `+` (the sum of two minus ones is minus two, which a trit shows as plus one with a carry), and the same table is there three times, once for each value of `C`, because `G1` does not use `C`.

### MUSIC

**What it is for.** A music box with three voices, on a grid. Four steps are a quarter, a page has eight quarters, at most eight pages.

**Syntax.** `MUSIC [file.mus]`.

**Keys.** Click into the grid to set a note and again to take it away; with the button held down you draw a line. On the grid: arrows, Space sets or takes a note, PgUp and PgDn change the page. Equal notes side by side sound as one long note; leave a step free to hear a note twice. F5 plays from this page, F6 from the beginning. For each voice the tone is soft (triangle), bright (square) or noise.

**Example.** `MUSIC ODE.MUS`, the Ode to Joy that the sample `TUNE` plays, page 1 of 4:

```text
┌                              Music - ODE.MUS                           [x] ┐
│ File  Music  Help                                                          │
│    (•) Voice 1   ( ) Voice 2   ( ) Voice 3   ( ) soft (•) bright ( ) noise │
│                                                                            │
│    ▀▀  ▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀    │
│    ▀▀▀▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀    │
│    ▀▀   ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀    │
│    ▀▀   ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀▀▀▀▀▀▀ ▀▀▀▀▀▀▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀    │
│    ▀▀   ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀▀▀▀▀▀▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀▀▀▀▀▀▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀    │
│    ▀▀  ▀▀▀▀▀▀ ▀▀▀▀▀▀▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀▀▀▀▀▀▀ ▀ ▀ ▀ ▀ ▀    │
│    ▀▀  ▀▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀▀▀▀▀▀▀ ▀    │
│    ▀▀▀▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀ ▀    │
│    ▀▀   ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀    │
│    ▀▀  ▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀ ▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀ ▀    │
│    ▀▀   ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀    │
│    ▀▀   ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀    │
│    ▀▀   ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀ ▀    │
│    ▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀    │
│                                                                            │
│    [  Play  ]   [ < ]  Page 1 of 4   [ > ]     [ - ]  Speed 120   [ + ]    │
│                                                                            │
│    Click sets a note or takes it away. Equal notes in a row sound as one.  │
│                                                                            │
└────────────────────────────────────────────────────────────────────────────┘
```

If you end `MUSIC` with `KILL` while it plays, the system silences its voices.

### TASKS

**What it is for.** A list of things to do, where each task has **one of three states**: to do, unsure, done. That is one trit.

**Syntax.** `TASKS [file]`; without a file it uses `C:\TASKS.TXT`.

**Keys.** Type a task into the field and press Enter. Enter or a double click on a task: the next state. The buttons To do, Unsure, Done, Change, Up, Down and Delete work on the chosen task. Show chooses all tasks or one state. The menu Tasks, Remove all that are done shortens the list.

**Example.** The file is a text: a sign (`-` to do, `0` unsure, `+` done), a space, the task. `MYTASKS.TXT`:

```text
- Write the report
0 Ask about the budget
+ Buy tea
- Call Ada
```

`TASKS MYTASKS.TXT`:

```text
┌                              Tasks                           [x] ┐
│ Tasks  Help                                                      │
│                                                                  │
│ New task                                           [    Add    ] │
│                                                                  │
│ to do   Write the report                           [   To do   ] │
│ unsure  Ask about the budget                                     │
│ done    Buy tea                                    [  Unsure   ] │
│ to do   Call Ada                                                 │
│                                                    [   Done    ] │
│                                                                  │
│                                                    [  Change…  ] │
│                                                                  │
│                                                    [    Up     ] │
│                                                                  │
│                                                    [   Down    ] │
│                                                                  │
│                                                    [  Delete   ] │
│                                                                  │
│ Show  (•) all  ( ) to do  ( ) unsure  ( ) done                   │
│                                                                  │
│ 2 to do, 1 unsure, 1 done                █████                   │
└──────────────────────────────────────────────────────────────────┘
```

The last line counts: 2 to do, 1 unsure, 1 done.

### VIEW

**What it is for.** Shows pictures: `.PIC` as Paint writes them, and `.PNG`, `.GIF` and `.BMP` from other computers. `.JPG` cannot be read. Of a GIF that moves you see the first picture. A picture larger than 432 × 288 is made smaller when it is opened, and the changes are made to this smaller one. `VIEW` mixes the colours from dots in the 21 colours of Paint, in squares of 4 × 4 or freely. **Save as `.PIC`** keeps those dots, and Paint can change them. **Save as `.BMP`** keeps the 19,683 colours that the machine knows, for other computers.

**Syntax.** `VIEW [file]`.

**Keys.** PgDn and PgUp: the next and the previous picture of the folder. F5: a slide show, another picture every five seconds; F5 stops it. `+` and `-` make the picture larger or smaller; arrows (or the mouse) move a picture that is larger than the window. Ctrl+Z takes back the last change, up to nine, while there is memory.

The menu **Change** makes a picture brighter, sharper, smaller and so on. **Cut to what is visible** keeps the part in the window: make the picture larger with `+` first and pull the part you want into the window.

**Example.** Run the sample `CARPET` (it writes `CARPET.PIC`: a carpet of nine squares, each a carpet of nine squares, and so on) and open the file with `VIEW`. Pictures from other computers reach the machine through drive H: copy a `.PNG` into the folder `data/share`, and it is there as `H:`.

### IMAGE

**What it is for.** Changes a picture from the prompt, with all its pixels, where `VIEW` works on a smaller copy. It also shows how many pixels a picture has. It reads `.PNG`, `.GIF`, `.BMP` and `.PIC`, and writes a `.BMP` for other computers or a `.PIC` for Paint.

**Syntax.** `IMAGE in [out] [what to do ...]`. Without `out` it only says how large the picture is. The words are done in the order you write them.

| Word | Does |
|---|---|
| `BRIGHT n`, `CONTRAST n` | -26 to 26 steps; as a percent, 100 changes nothing |
| `GREY`, `INVERT` | no colours; each colour the other way round |
| `BLUR`, `SHARPEN`, `EDGES` | each pixel with the eight around it |
| `LEFT`, `RIGHT`, `HALF` | a quarter turn to the left, to the right, half a turn |
| `MIRROR`, `FLIP` | left and right, top and bottom change places |
| `SIZE w h`, `FIT w h` | this size; or the largest one inside it, with the same shape |
| `CROP x y w h` | only this part. 0 0 is the upper left corner |
| `COLORS n` | only the n colours that suit it best, 1 to 27 |
| `SPREAD`, `PATTERN`, `NEAREST` | for `COLORS`: how to mix the colours, or not to mix them |
| `SHOW` | the picture on the whole screen. S: more pixels or more colours |

The machine knows 27 steps of each of red, green and blue. So a `.BMP` from here has fewer colours than the file it came from.

**Exit code.** 0 done, 1 a file or the memory was no good, 2 a word was wrong.

**Example.** On the machine, after `CARPET`:

```text
H:\>IMAGE CARPET.PIC
CARPET.PIC: 243 x 243 pixels
H:\>IMAGE CARPET.PIC B.BMP FIT 162 162 INVERT BLUR
CARPET.PIC: 243 x 243 pixels
B.BMP: 162 x 162 pixels
H:\>IMAGE CARPET.PIC X.BMP BOGUS
IMAGE does not know the word BOGUS. IMAGE /? shows them all
```

The pictures below were made with `IMAGE CARPET.PIC A.BMP FIT 162 162`, then with `INVERT BLUR`, and with `COLORS 3 PATTERN` (a `.BMP` of the machine, turned into `.PNG` for this page):

![The carpet: a large dark blue square in the middle, eight smaller squares around it, and red, orange and purple squares, on yellow.](image-carpet.png)
![The same carpet with the colours turned around and blurred: a large yellow square on dark blue.](image-carpet-changed.png)
![The same carpet in three colours, mixed in a pattern: orange, red and violet.](image-carpet-colors.png)

*Figure 1: The picture of `CARPET`, after `FIT`; after `INVERT BLUR`; after `COLORS 3 PATTERN`.*

**What `IMAGE` costs.** Reading a PNG takes seconds of the machine's time, not milliseconds: [the page about WIN](../../../os/win.md) has the measured times. A large picture is slow. That is the machine, not a fault.

## Exercises

1. Which sign in `TASKS.TXT` means "unsure"?
2. Why does a `.CSV` file made by `CARDS` also work in `CHART`?
3. In `LOGIC`, which gate kind gives the sum without a carry, and which the carry?

**Answers**

1. `0`, because the three states are the three trits: `-` to do, `0` unsure, `+` done.
2. Both read tables written as text with commas; `CHART` draws the columns that hold numbers.
3. `SUM` and `CONS`, as the list in the help page and the first gate of the screen above (`SUM(A, B)`) show.

Back to [the programs of `C:\BIN`](README.md).
