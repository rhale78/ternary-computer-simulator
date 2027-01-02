# A tour of the samples in `C:\SAMPLES`

**Level:** all levels. Each row of the table says who it is for.
**You need:** nothing. Start a C or BASIC sample by typing its name (a Tercet sample with `TCT /R name.TCT`); `C:\SAMPLES` is on the search path.

`C:\SAMPLES` is the folder of programs that come with TernDOS. Every one is a **complete program with its source**: type `EDIT C:\SAMPLES\RACE.C` to read it, `RACE` to run it, `CC` to rebuild it. Reading a good small program is the fastest way to learn a language. This page tells which sample teaches what, shows the real output of those that print text, and says where the book explains the idea.

New programs are added to the system from time to time. **This page is built to be extended**: section 1 is a table with one row per program, section 3 is the recipe for adding a row, and a program that deserves more than a row gets a short section of its own in section 2.

## 1. All samples at a glance

Levels: **S** = Start (8 to 11), **H** = School (12 to 17), **C** = College, **A** = Advanced.

| Program | Language | Level | What it shows | Chapter |
|---|---|---|---|---|
| `HELLO` | C | S | The first program: compile it with `CC`, run it | [C 1](c-1-first-programs.md) |
| `HI` | assembly | H | The first program in assembly: a system call | [Asm 1](asm-1-first-instructions.md) |
| `GUESS` | BASIC | S | The computer thinks of a number; `INPUT`, `IF`, `DO ... LOOP`. With 1 to 100, seven questions always suffice | [BASIC 1](basic-1-first-steps.md) |
| `TABLE` | BASIC | S | The multiplication table in decimal and in balanced ternary; `PRINT USING` | [BASIC 1](basic-1-first-steps.md) |
| `PRIMES` | BASIC | S | The sieve of Eratosthenes; an array with `DIM` | [BASIC 2](basic-2-deeper.md#3-files) |
| `HANOI` | BASIC | H | The towers of Hanoi; a `SUB` that calls itself | [BASIC 2](basic-2-deeper.md#3-files) |
| `WORDS` | BASIC | H | Counts lines, words and letters of a text file; `OPEN`, `LINE INPUT #`, `EOF` | [BASIC 2](basic-2-deeper.md#3-files) |
| `SINE` | BASIC | H | Draws the sine and cosine; `SCREEN 1` | [BASIC 2](basic-2-deeper.md#3-files) |
| `DRAW` | BASIC | S | A drawing board with the keys or the mouse; `INKEY$` | [BASIC 2](basic-2-deeper.md#3-files) |
| `WEIGH` | BASIC | H | Six weights (1, 3, 9, 27, 81, 243 grams) are enough for everything from 1 to 364 grams; the trits of the number say which pan each weight goes on | [BASIC 2](basic-2-deeper.md#3-files) |
| `CHIMES` | BASIC | H | A clock tower that strikes the hour; `PLAY` takes a tune as a text, `TYPE`, `SUB` | [BASIC 2](basic-2-deeper.md#6-sound) |
| `CHAT` | BASIC | H | Writes to another computer over the serial cable; `OPEN "COM1:"`, `LOC`, `PLAY "MB"` | [BASIC](../../os/basic.md#the-serial-port) |
| `GARDEN` | BASIC | H | Plants that grow by a rule and a butterfly; `DRAW`, `GET` and `PUT` | [BASIC 2](basic-2-deeper.md#5-pictures) |
| `TILES` | BASIC | S | Eight tiles and a gap, to be pushed into order; one array is the whole game | [BASIC 2](basic-2-deeper.md) |
| `CARAVAN` | BASIC | H | A caravan that grows with everybody it meets; its places are kept in a ring | [BASIC 2](basic-2-deeper.md) |
| `MOLES` | BASIC | H | A garden with moles, and in the second one with holes too, which count -1; a `SUB` that calls itself | [BASIC 2](basic-2-deeper.md) |
| `PANTRY` | BASIC | H | What is in the pantry and what must be bought; `TYPE`, `STRING * 12`, a `TRIT` field, a file `FOR RANDOM` | [BASIC 2](basic-2-deeper.md#3-files) |
| `ROSES` | BASIC | C | Flowers from one formula each; `SCREEN 2`, `WINDOW`, `VIEW`, `PALETTE` | [BASIC 2](basic-2-deeper.md#5-pictures) |
| `FINDBUG` | BASIC | H | A program with a mistake, to find with the breakpoints and watches of TB | [TB](../2-using/programs/tb.md) |
| `TRITS` | C | H | Numbers in balanced ternary: decimal, ternary, base 27 | [C 2](c-2-ternary-c.md) |
| `FLOATS` | C | A | What is inside a floating point number of 18 trits; `FLOATS /T` times the math chip against the software | [C 2](c-2-ternary-c.md), [C 4](c-4-hardware.md#5-two-chips-that-do-the-work-the-disk-and-the-math-chip) |
| `SCALE` | C | S | A balance scale game: you write a number in balanced ternary without knowing | [C 2](c-2-ternary-c.md) |
| `ADDER` | C | C | Adds the way the processor does, one trit at a time, with gates | [C 2](c-2-ternary-c.md) |
| `PACKED` | C | C | The same text with one to seven characters in a tryte | [C 2](c-2-ternary-c.md) |
| `SORTS` | C | C | Four sorting methods to watch; quicksort with three heaps and one `branch` | [C 2](c-2-ternary-c.md) |
| `TICTAC` | C | H | Tic-tac-toe, a square is a trit; the computer looks at every game | [C 2](c-2-ternary-c.md) |
| `LIFE` | C | H | Conway's Game of Life with a third state (a cell that has just died fades) | [C 4](c-4-hardware.md) |
| `MAZE` | C | H | Digs a maze with a random walk and finds the way out | [C 4](c-4-hardware.md) |
| `MANDEL` | C | C | The Mandelbrot set without floating point: multiples of 3 to the -8 | [C 4](c-4-hardware.md) |
| `PAINT` | C | S | Draw with the mouse; 27 colours of one trit per colour | [C 4](c-4-hardware.md) |
| `FINE` | C | C | Fine graphics, 648 × 486: a window glides over a picture | [C 4](c-4-hardware.md) |
| `KOI` | C | H | Fish that swim over a pond: with one picture they flicker, with two they do not | [C 4](c-4-hardware.md) |
| `PASCAL` | C | C | Pascal's triangle modulo 3, with the `^` operator on 18 trits at once | [C 2](c-2-ternary-c.md) |
| `TUMBLE` | C | H | A game in five rooms where gravity is a trit: down, up, or none in the mist; `TUMBLE /D` shows a way through | [C 4](c-4-hardware.md) |
| `WARREN` | C | C | A maze seen from inside, dug anew each time; curtains of + and - let only the opposite charge through | [C 4](c-4-hardware.md) |
| `POISE` | C | H | A game for two computers on a cable (or against the machine, or two at one keyboard): a stone on a pair of scales and the weights 1, 3, 9, 27, each of them left, right or beside. So a position is a number of four trits | [C 4](c-4-hardware.md) |
| `DIGIT` | C | C | Draw a digit with the mouse, and a small net says which one it is; every weight is a trit | [C 2](c-2-ternary-c.md) |
| `TUNE` | C | S | Plays the Ode to Joy (sound) | [BASIC 2](basic-2-deeper.md#6-sound) |
| `BELLS` | C | S | Three bells, left, middle and right, ring all their orders; each note dies away by itself (sound) | [C 4](c-4-hardware.md) |
| `EGG` | C | H | An egg timer with a window: buttons, a field, a loop of events | [Writing programs](../../os/writing-programs.md#7-programs-with-windows) |
| `CARPET` | C | H | Writes a picture file for `VIEW` and Paint; two trits decide the colour of a pixel | [Writing programs](../../os/writing-programs.md#11-the-samples) |
| `LIGHTS` | C | H | A running light on pins A0 to A8, steered by two buttons | [C 4](c-4-hardware.md) |
| `TRUTH` | C | C | Prints the truth table of a circuit that you have built in the Lab, through the pins | [C 4](c-4-hardware.md) |
| `PULSE` | C | C | Pulses of any width from a counter chip, without the program's help | [C 4](c-4-hardware.md) |
| `PIPES` | C | C | Three processes joined by pipes: numbers, primes, print | [C 3](c-3-files-and-the-system.md) |
| `THREADS` | C | C | Six threads count primes, each on its own line of the screen | [C 3](c-3-files-and-the-system.md) |
| `RACE` | C | C | Two threads, one counter, and additions that get lost | [C 3](c-3-files-and-the-system.md) |
| `SPIN` | C | C | The same loss, and a lock of one word made with the one-step exchange `SWP`; three races side by side | [Part 5, chapter 5](../5-inside/05-threads-and-locks.md#3b-swp-the-exchange-in-one-step) |
| `LOCKS` | C | C | The same problem with two processes, and a lock by name | [C 3](c-3-files-and-the-system.md) |
| `PHILO` | C | C | Five philosophers at a round table: deadlock and how to avoid it | [C 3](c-3-files-and-the-system.md) |
| `OUTSIDE` | C | C | A program that reaches for memory that is not its own, and is stopped | [Part 2](../2-using/11-troubleshooting.md) |
| `OVERRUN` | C | C | One mistake seen four ways: written behind the end of a variable, an index check, the marks around a block of `malloc`, a strict block | [section 2](#overrun-one-mistake-seen-in-four-ways) |
| `CULPRIT` | C | C | Three threads fill a table, and one writes too far. The bus watcher says which one | [watch-chip](../../hardware/watch-chip.md) |
| `SPEED` | C | A | A table of cycles with one more processor feature on in each column | [Asm 4](asm-4-the-pipeline.md) |
| `STALLS` | assembly | A | Three loops to watch in the pipeline view | [Asm 4](asm-4-the-pipeline.md) |
| `GREET` | Tercet | S | The first program: `ask`, `if`, a text with `{name}` | [Tercet 1](tercet/1-first-steps.md) |
| `HILO` | Tercet | S | Guess my number; `<=>` and `match` with three arms | [Tercet 1](tercet/1-first-steps.md) |
| `BIRTHDAY` | Tercet | H | Whose birthday comes next? A table in a text, `from_csv`, a class with a date, `use dates` | [section 2](#birthday-and-grains-two-tercet-samples) |
| `GRAINS` | Tercet | C | Grains of rice on a chess board: `big` numbers that fit no register, a class for any type (`class Memory of T`) | [section 2](#birthday-and-grains-two-tercet-samples) |
| `LIARS` | Tercet | H | A puzzle for three values: `maybe` means not found out yet | [Tercet 3](tercet/3-choices-and-loops.md) |
| `PLANETS` | Tercet | H | A `table` and questions to it, in one line each | [Tercet 4](tercet/4-lists-maps-comprehensions.md) |
| `SHAPES` | Tercet | H | Classes: a parent, children that replace a method, sorting by it | [Tercet 6](tercet/6-classes-roles-choices.md) |
| `JAR` | Tercet | C | Who has been at the biscuits? A program that watches its own variables and names the line: `on write`, `on read`, `on erased` | [Tercet 7](tercet/7-programs-that-watch.md#10-kinds-of-events) |
| `BANK` | Tercet | C | Decimal money, and a bank that watches itself: `on data`, `when`, `live`, `together` | [Tercet 7](tercet/7-programs-that-watch.md) |
| `DIARY` | Tercet | C | A file that another program writes to; `on input from file` | [Tercet 8](tercet/8-the-machine.md) |
| `TALK` | Tercet | C | A chat for two computers with a serial cable: `on input from serial`, `send_serial`, `on error` | [Tercet 8](tercet/8-the-machine.md#the-serial-cable) |
| `WEBCLOCK` | Tercet | C | A page that a program makes for `HTTPD /P`: `use web`, the fields of a form | [The Internet](internet.md) |
| `LAMPS` | Tercet | C | Pins: a three-way switch moves a lamp; `live`, `every`, `on interrupt` | [Tercet 8](tercet/8-the-machine.md) |
| `SUMS` | Tercet | H | A calculator without a key for the result; every label follows the fields | [Tercet 9](tercet/9-windows-and-graphics.md) |
| `SUNSET` | Tercet | H | A drawing on a canvas; a click plants a tree | [Tercet 9](tercet/9-windows-and-graphics.md) |
| `MOTHS` | Tercet | C | A game: arrow keys, a timer and watches on distances | [Tercet 9](tercet/9-windows-and-graphics.md) |
| `RELAY` | Tercet | C | One sum, four ways: places in a list, a pointer, a function in C (`RELAY.C`), one in assembly (`RELAY.ASM`), with the cycles of each | [Pointers](../../toolchain/tercet.md#pointers) |
| `SHEEP` | Tercet | C | A flock in C: structs, a chain, C that calls Tercet, and a watched place that shows where C writes too far | [Functions in C](../../toolchain/tercet.md#functions-in-c-and-assembly) |
| `STAIRS` | Tercet | H | Ways up a staircase, found one at a time with `yield` | [Tercet 5](tercet/5-functions-and-errors.md#functions-that-give-one-value-after-the-other) |
| `LANTERNS` | Tercet | C | A picture on the whole screen: `graphics double`, `screen.show()`, keys and the mouse | [Tercet 9](tercet/9-windows-and-graphics.md#6-the-whole-screen) |
| `ICICLES` | Tercet | C | A game on the whole screen: `held("left")`, and only what moves is drawn again | [Tercet 9](tercet/9-windows-and-graphics.md#6-the-whole-screen) |

Every sample is listed in the source folder `os/samples/`. If the folder has a program that is not in this table, it is new: see section 3. Three files there are data and not programs: `PLANETS.CSV` and `DIGITS.CSV` are tables for `CHART` and `SHEET`, and `ODE.MUS` is a piece for `MUSIC` (the Ode to Joy that `TUNE` plays).

## 2. Programs worth a closer look

Each section: what to type, what you see, and what to look for in the source.

### TRITS: numbers in balanced ternary

```text
C:\>TRITS 100 -7
  decimal          ternary  base27   the sum
      100            11T01      4S   81 + 27 - 9 + 1
       -7              T1T       T   -9 + 3 - 1
```

The "sum" column is the whole idea of balanced ternary: each trit is +1, 0 or -1 times a power of three, and a negative number needs no sign, it just has `T`s. 100 is 81 + 27 - 9 + 0 + 1. `TRITS` alone counts from -13 to 13.

### FLOATS: a number with a point

```text
C:\>FLOATS 0.1
number     exp. mantissa
0.1        00T1 10T010T010T010   0.900000 * 3^-2  = 0.10000002
```

A `float` is one word: 4 trits of exponent (`00T1`), 14 of mantissa. 0.1 is 0.9 times 3 to the power of minus two, and the closest number the format has is 0.10000002. [The reference](../../toolchain/tern-c.md#floating-point) explains the format.

`FLOATS /T` asks a second question: how much does the math chip U25 help? It adds, subtracts, multiplies and divides, once with the chip and once with the software of the library, and then sums 1/1000² + 1/999² + ... + 1 both ways (a real run, two wait states):

```text
C:\>FLOATS /T
Clock cycles       chip  software
  a + b              60       147
  a - b              61       192
  a * b              76       153
  a / b              97       375

1/1000^2 + 1/999^2 + ... + 1/4 + 1
  software  1.6439341   937561 cycles
  chip      1.6439341   301826 cycles, 3.1 times as fast
The results are the same in every trit.
```

Look for two things in the source: the chip is asked by the compiler's own calls and not by the program, and the last line is checked, not hoped for. [Tern C 4](c-4-hardware.md#5-two-chips-that-do-the-work-the-disk-and-the-math-chip) says where the time goes.

### ADDER: the way the processor adds

```text
C:\>ADDER 25 38
    25 =      10T1
    38 =      111T

place    a  b  carry in    half  c1    sum  carry out
    1    1  T      0       0     0     0    0
    3    T  1      0       0     0     0    0
    9    0  1      0       1     0     1    0
   27    1  1      0       T     1     T    1
   81    0  0      1       0     0     1    0
  243    0  0      0       0     0     0    0
  729    0  0      0       0     0     0    0
 2187    0  0      0       0     0     0    0
 6561    0  0      0       0     0     0    0

The gates say 63, the processor says 63.
```

The program adds 25 and 38 trit by trit, using only the operations that circuits have (a *half adder*, a carry). Look at the row for place 27: 1 + 1 = 2, which is `1T` (a carry of 1 and a sum trit of T), so the carry moves up to place 81. A column for each place. Then it asks the real processor, and the answers agree: 63.

### PACKED: characters in a tryte

A tryte holds 19,683 different values, enough for several characters. `PACKED` shows the schemes:

```text
C:\>PACKED
"TERNARY" has 7 characters.

Characters per tryte              Trytes   Address  Read again
base 64, seven in three trytes         4    622153  TERNARY
base 64, two                           5    622321  TERNARY
small letters, three              does not have 'T'
capitals, three                        4    622657  TERNARY
ASCII, two                             5    622825  TERNARY
Unicode, one                           8    622993  TERNARY
bytes, seven in four                   5    623161  TERNARY
digits, four                      does not have 'T'
digits and signs, three           does not have 'T'
Unicode, one per word                 16    623665  TERNARY

A text that names its packing begins with a mark: -3280 0.
It has 6 trytes and says "CAPITALS".
```

Seven letters can fit in 4 trytes with the right packing (compared with 8 for one letter per tryte). A scheme only works if the letters are in its alphabet: "small letters, three" has no `T`.

### PIPES and RACE

Both are in [Tern C 3](c-3-files-and-the-system.md) with their real output.

### SPIN: a lock made of one instruction

Two threads add 1 to one counter, 18,000 times each. The sample runs the same race three times with three kinds of door (a real run, one of many; the numbers change a little each time, because the timer strikes in other places):

```text
C:\>SPIN
Two threads add 1 to the same counter, 36000 times together.

look, then close    counter  30526, 3516 ms: 5474 lost
exchange            counter  36000, 2772 ms, 250437 times in vain: correct
exchange and yield  counter  36000, 1696 ms,      8 times in vain: correct
```

The first door looks whether it is open and closes it in a second step, and in between the timer can strike: 5,474 additions are lost. The second makes both steps one, with `__swap(&door, 1)`, which the compiler turns into the instruction `SWP`. That is correct, but the thread before the closed door runs in circles 250,437 times and keeps the processor from the one inside, so it needs a lot of time. The third lets the others run first (`thread_yield`) and is both correct and faster. In the source look at `enter()` and at the long comment on top. [Part 5, chapter 5](../5-inside/05-threads-and-locks.md#3b-swp-the-exchange-in-one-step) explains why the library's own mutex does not use `SWP`.

### OVERRUN: one mistake, seen in four ways

A name of nine letters is copied into room for eight. `OVERRUN` shows what can be done about it. Build it with the index checks, then run the four cases (a real run):

```text
C:\>CC /B C:\SAMPLES\OVERRUN.C
C:\SAMPLES\OVERRUN.EXE: 6400 trytes
C:\>OVERRUN 1
Annabelle is 101 years old. She was 42.
C:\>OVERRUN 2
C:\SAMPLES\OVERRUN.C(40): index 8 is outside of the array: it has 8 elements, 0
to 7
C:\>OVERRUN 3
Copied: Annabelle
heap: the block of 9 trytes, made at offset 137 was written behind its end
heap: free at offset 160 has found it
C:\>OVERRUN 4
OVERRUN was stopped: memory that is not its own at offset 7
```

| Case | What happens | Why |
|---|---|---|
| 1 | nobody notices, and her age is wrong | the copy goes through **pointers** (`*to++ = *from++`), and a pointer does not know how much room there is |
| 2 | the program stops before it writes | the loop uses `ann.name[i]`, and the compiler knows that `name` has 8 elements (this needs `/B`) |
| 3 | the marks round a block of `malloc` show it later, when the block is freed | the checked heap, mode `HEAP_MARKED`: found afterwards, and not at the instruction |
| 4 | the program stops at that very instruction | the strict heap: the block ends where forbidden memory begins (it costs at least 1,458 trytes a block and two system calls) |

**What is never checked.** An index of an array is checked when the compiler knows the size. A pointer is not: `p[i]` and `*(p + i)` stay as they are, and so does an array that is a parameter, because `int a[8]` in a parameter list is a pointer. Case 1 is therefore the usual case in real programs, and the library functions (`strcpy`, `sprintf`) are made of pointers too. The only safe habit is to know the length and to carry it along.

> **And in binary?** C on a binary machine has just the same hole, and it is the origin of the buffer overflow, the most common security hole in the history of computers. Binary machines have since added the same kinds of helpers (canaries on the stack, address sanitizers, guard pages after a block, which is what the strict heap does). Nothing about this depends on the base. What is special here is only how small it all is, so that you can read the whole thing.

### PRIMES, TABLE and HANOI: BASIC

`PRIMES` finds 303 primes up to 2,000 and says `That took  0.55 seconds.` (a real run). `TABLE` prints this table, then the multiplication table of one trit:

```text
C:\>BASIC C:\SAMPLES\TABLE.BAS
    x   1   2   3   4   5   6   7   8   9  10
    ------------------------------------------
    1    1   2   3   4   5   6   7   8   9  10
    ...
   10   10  20  30  40  50  60  70  80  90 100

The whole table for one trit:
   - x - = +   - x 0 = 0   - x + = -
   0 x - = 0   0 x 0 = 0   0 x + = 0
   + x - = -   + x 0 = 0   + x + = +
```

The second table is the lesson: minus times minus is plus, anything times 0 is 0, and **nothing carries**. Multiplying trit by trit has nine entries, and every one is a single trit. A binary computer's table has four entries (0 or 1 times 0 or 1), and the ternary table of nine entries is the whole multiplication of two numbers in this system, apart from adding up the columns.


### The Tercet samples

The Tercet samples are **texts**: translate and run one with `TCT /R C:\SAMPLES\NAME.TCT` (for example `TCT /R C:\SAMPLES\GREET.TCT`), or open it with `EDIT`. The programs with a window, `SUMS`, `SUNSET` and `MOTHS`, take 20 to 30 seconds to translate. All of them are explained, with output, in [the Tercet part](tercet/README.md). The outputs of those that print text, as the machine wrote them:

`GREET`, with `Ada` typed:

```text
H:\>TCT /R GREET.TCT
What is your name? Ada
Hello, Ada! Your name has 3 letters.
```

`LIARS`:

```text
Ada lies, Cleo is honest, Bert lies
11 steps; without maybe it would be 15, for all ways to fill in the answers
```

`SHAPES`:

```text
a square with an area of 2.25
a box with an area of 12
a circle with an area of 12.5664
together: 26.8164
```

`PLANETS`, with `10` typed:

```text
H:\>TCT /R PLANETS.TCT
From the lightest to the heaviest:
  Mercury       0.055
  Mars          0.107
  Venus         0.815
  Earth         1.000
  Uranus       14.500
  Neptune      17.100
  Saturn       95.200
  Jupiter     317.800
Without a moon: Mercury and Venus
Moons of all planets: 288
How old are you? 10
On Mars you would be 5.3.
On Jupiter you would be 0.8.
On Saturn you would be 0.3.
On Uranus you would be 0.1.
On Neptune you would be 0.1.
```

`BANK`:

```text
Ada brings 1200.50
  Ada: 0.00 -> 1200.50
  Ada is rich now
  the bank holds 1200.50
Ada gives Bert 300.25
  Ada: 1200.50 -> 900.25
  Bert: 0.00 -> 300.25
Bert wants to pay 999.99
  No: Bert has only 300.25
Ten times ten cents are exactly 1.00
The bank has grown by 1200.50
```

The first line of `LIARS` is the answer to its puzzle; `SHAPES` sorts three shapes by the area that each class works out for itself; `PLANETS` shows that `{p.mass:9.3}` is a width and three places; `BANK` has nobody say "now print the total": its watches do.

### BIRTHDAY and GRAINS: two Tercet samples

`BIRTHDAY` keeps six people in a table inside the text, reads the table with `from_csv`, and sorts the people by the days to their next birthday. The module `dates` knows the calendar. The output depends on the day that you run it; this is from 2026-12-27:

```text
H:\>TCT /R C:\SAMPLES\BIRTHDAY.TCT
Today is Sunday, 27 December 2026.

1. Nikolay Brusentsov   in 42 days   Setun, a ternary computer
2. Konrad Zuse          in 177 days  the first computer that ran a program
3. Alan Turing          in 178 days  what a computer can do at all
4. Grace Hopper         in 347 days  the first compiler
5. Ada Lovelace         in 348 days  the first program, on paper
6. Jan Lukasiewicz      in 359 days  yes, no and maybe

Born on a Sunday: Alan Turing, Grace Hopper, Ada Lovelace.
```

Look for `next_birthday`: a person born in February has had the birthday this year or not, and `plus_months` does the calendar. `GRAINS` is about numbers that fit no register: one grain of rice on the first square of a chess board, two on the second, four on the third.

```text
H:\>TCT /R C:\SAMPLES\GRAINS.TCT
square  1: 1
square  2: 2
square  3: 4
square 32: 2.147.483.648
square 64: 9.223.372.036.854.775.808
together : 18.446.744.073.709.551.615

40 people can stand in a row in 815915283247897734345611269596115894272000000000
 ways.
That number has 48 digits, and 10 different ones.
```

An `int` stops at 193,710,244. A `big` has as many digits as it needs, so the last square holds 2⁶³ grains and the whole board 2⁶⁴ − 1. The class `Memory of T` keeps what was worked out once, for any type `T`: it is the sample of the generic classes of [Tercet 6](tercet/6-classes-roles-choices.md). (The long line is wrapped by the 80 columns of the screen.)

### The other Tercet samples

`SUMS`, `SUNSET`, `MOTHS`, `LANTERNS`, `ICICLES`, `LAMPS`, `TALK` and `DIARY` need more than a typed line, so they are told here with what was really run. `JAR` needs only `TCT /R JAR.TCT`; its output is in chapter 7.

**`JAR`: who has been at the biscuits?** A program that watches itself with `on write(jar)`, `on read(prices)` and `on erased(guest)`, and books each loss on the line that caused it. Its output, with the explanation, is in [Tercet 7, section 10](tercet/7-programs-that-watch.md#which-line-did-it).

**`SUMS`: a calculator without an equals key.** It opens a window with two fields; the four labels below are `live` values that follow the fields (chapter [Tercet 9](tercet/9-windows-and-graphics.md)). Started with `TCT /R SUMS.TCT` (about 30 seconds to translate), the window is:

```text
┌                    Sums                [x] ┐
│                                            │
│  First number    12                        │
│                                            │
│  Second number   0.75                      │
│                                            │
│                                            │
│  Sum          12.75                        │
│  Difference   11.25                        │
│  Product      9                            │
│  Quotient     16                           │
│                                            │
│                                            │
│  [ Swap  ]   [ Close  ]                    │
│                                            │
│                                            │
└────────────────────────────────────────────┘
```

Type another number into a field and the four lines change at once. A field that holds no number makes the labels `?`. Look in the source for `live a = first.text.trim().to_real()`: it is `nothing` while the text is no number.

**`SUNSET`: a drawing.** A window with a canvas: a sky in six bands, a sun, trees at random places. A colour is three trits, written `0t++0`: red, green, blue. A click on the ground plants a tree (`on sky.mouse(m) where m.button = 1 ...`), and the label counts the trees. The picture is in colour, so no text can show it; see [Tercet 9](tercet/9-windows-and-graphics.md#4-a-canvas).

**`MOTHS`: a game.** You hold a lamp, and a moth flies towards bright light and away from dark light. The arrow keys move the lamp, Space turns its switch (`+` bright, `0` out, `-` dark light). Lead the moth to the flower and keep it away from the flames; each flower brings a new flame. It uses `on key`, a timer (`every 150 ms`) and a watch on distances: [Tercet 8](tercet/8-the-machine.md) and [9](tercet/9-windows-and-graphics.md). The moth's flight is random, so no two runs are alike.

**`LANTERNS`: the whole screen.** Paper lanterns rise over a lake and are seen in the water. Space or a click lets one go, the left and right arrows turn the wind, Esc ends. It draws in a hidden picture and shows it when it is complete, about 15 times in a second.

**`ICICLES`: keys that are held.** A snowball breaks icicles, and you catch what falls with a sledge. The arrow keys work as long as they are down, because the program asks `held("left")` for every picture instead of waiting for `on key`. The first version drew everything anew each time and managed two or three pictures in a second. Now it wipes out and draws only what moves, up to 40 times in a second. Compare it with `LANTERNS`, which goes the other way.

**`STAIRS`: a series.** Type a number of stairs. The program lists ways to climb them with jumps of 1, 2 or 3, never the same jump twice in a row. After nine ways it stops asking, and the function that finds them stops searching.

**`TALK`: a chat over a cable.** Join two computers with the serial cable (`LINK` in [the system tools](../2-using/programs/system-tools.md) tells how) and start `TCT /R C:\SAMPLES\TALK.TCT` on both. What you type appears on the other screen behind `>`. An empty line ends it. When a character is damaged on the way, it says how many. The tests run it with a cable whose other end sends an escape sequence, and none of it reaches the screen.

**`LAMPS`: pins.** It reads a three-way switch at pin 1 (`-` backward, `0` stop, `+` forward) and moves one lamp along the pins 4, 5 and 6 every 200 ms. It prints `backward`, `stop` or `forward` when the switch moves. It needs a switch: open the view **Pins** of the web page next to the screen (the name at the top of a pane), where pin 1 is `A1`. Set `A1` to `+` or `-` and watch the three lamps at `A4` to `A6`; the screen says `forward` or `backward`. It ends with Ctrl+C (`on interrupt(break) do stop`).

**`DIARY`: a file that somebody else writes to.** It creates `C:\DIARY.LOG`, then waits (`on input(x) from file(name)`) and says every new line with the time. It ends on a key, or on a line that begins with `bye`. Because a key ends it, another program has to write the lines; in WIN you use a second window. Here a batch file started it as a background job (`&`) and wrote the lines itself:

```text
@ECHO OFF
DIARY > D.OUT &
CAL > NUL
CAL > NUL
CAL > NUL
CAL > NUL
CAL > NUL
CAL > NUL
CAL > NUL
CAL > NUL
CAL > NUL
CAL > NUL
CAL > NUL
CAL > NUL
ECHO good morning >> C:\DIARY.LOG
CAL > NUL
CAL > NUL
CAL > NUL
CAL > NUL
CAL > NUL
CAL > NUL
ECHO bye >> C:\DIARY.LOG
CAL > NUL
CAL > NUL
CAL > NUL
CAL > NUL
CAL > NUL
CAL > NUL
CAL > NUL
CAL > NUL
TYPE D.OUT
ECHO ALLDONE
```

The output of the background job, with `TYPE D.OUT`:

```text
Waiting for lines in C:\DIARY.LOG. A key ends it.
 0:50  good morning
 0:50  bye
2 new lines
```

The `CAL > NUL` lines only give the background job time to start and to notice each line. The time is the real time of the computer. Note `0:50` and not `00:50`: the sample asks for `{clock.hour:02}`, and the padding is a blank in this version.

## 3. Adding a program to this page

A new program joins in three steps. Nothing else in the book needs to change.

1. **Add one row** to the table in section 1: name, language, level (S/H/C/A), what it shows in one sentence, and the chapter that explains the idea. Keep the table in the order of the language, then the level.
2. If the program prints text, **run it for real** and add a section to part 2: what to type, the output pasted as it came, and what to look for in the source. Use this layout:

   ```text
   ### NAME: a few words

   (the command, as a code block, with the real output)

   (two to five sentences: what to look for in the source)
   ```

3. If it needs a hardware view (Pins, Video, Pipeline) or a second machine, say so in one line. If it has graphics only, use the trick of [BASIC 2, section 5](basic-2-deeper.md#5-pictures): read the picture back with `POINT` or `gr_get` and print a map.

A program that teaches a new idea, such as a new library, may deserve a chapter. Then add it to the list in [README](README.md) and link the chapter from the row.

## Exercises

1. Which sample would you start a nine-year-old with? And a first-year college student who wants to understand threads?
2. In the `ADDER` output, what is `1 + 1` in balanced ternary, and what does the program do with the carry?
3. Why does `PACKED` say that "small letters, three" does not have `T`?
4. Find a sample in `os/samples/` that is not in the table of section 1, and add its row.

**Answers**

1. `GUESS`, `DRAW`, `PAINT` or `TUNE` for the child (small programs, fast reward). `RACE` then `THREADS` and `PHILO` for threads.
2. 2 is `1T` in balanced ternary: a sum trit of T (-1) and a carry of 1 into the next place. In the row for place 27 of the output, `sum` is `T` and `carry out` is `1`.
3. The scheme packs three small letters into a tryte, and the capital `T` is not one of the small letters. Capitals have a scheme of their own.
4. If the table is complete, there is none: as this page was written, the table lists all 62 programs of the folder. The three data files are not programs.

Next: [Part 3 index](README.md).
