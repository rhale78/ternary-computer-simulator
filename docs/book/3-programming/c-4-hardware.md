# Tern C 4: the hardware from C

**Level:** College.
**You need:** [Tern C 1 to 3](c-1-first-programs.md). Some idea what an interrupt is helps ([Part 1](../README.md) has the machine), but the chapter explains the pieces it uses.

The TERN-1 has devices: a screen, a keyboard, a disk, a timer, sound, 18 pins you can wire to the outside. A C program reaches them in three ways, and the order of this chapter is from the safest to the most direct:

1. **Library functions** (`graph.h`, `pins.h`, `conio.h`): the system looks after the device, you ask.
2. **Ports** with `__in` and `__out`: you talk to the chip itself. Needs a *trusted* program.
3. **Assembly**: next chapters.

## 1. Pins

There are 18 pins on a header called J10, nine in bank A (`PIN_A(0)` to `PIN_A(8)`) and nine in bank B. A pin carries one trit: -1, 0 or +1. A pin is an **output** (your program sets it) or an **input** (the world sets it). The first program that uses a pin owns it until it ends; another program gets `E_DENIED`. Everybody may read.

```c
/* PINS1.C - pin B0 goes through its three levels, and is read back */
#include <stdio.h>
#include <pins.h>

int main(void)
{
    int level;
    int pin = PIN_B(0);

    printf("pin_output: %d\n", pin_output(pin));
    for (level = -1; level <= 1; level++) {
        pin_write(pin, level);
        printf("wrote %2d, read back %2d, all pins now: %t\n", level, pin_read(pin), pins_read());
    }
    printf("pin_wait with no change for 50 ms: %d\n", pin_wait(pin, 50));
    printf("pins_mode on A0 as input: %d\n", pins_mode(PIN_TRIT(PIN_A(0)) * -1));
    return 0;
}
```

```text
H:\>PINS1
pin_output: 0
wrote -1, read back -1, all pins now: T000000000
wrote  0, read back  0, all pins now: 0
wrote  1, read back  1, all pins now: 1000000000
pin_wait with no change for 50 ms: 0
pins_mode on A0 as input: 0
```

`pins_read()` returns **one number for all pins**, one trit per pin, so `%t` shows it. Pin B0 is the tenth trit (the lowest nine are bank A), which is why the `T` and the `1` stand at the left end with nine zeros behind. `pin_wait` sleeps until the pin changes or the time is over (here it was over: 0). A program that polls a pin in a loop wastes the processor; `pin_wait` lets the system wake it.

Open the *Pins* view in the web page ([chapter 2](../2-using/02-the-web-page.md)) while the program runs, and the lamp B0 follows the levels. `C:\SAMPLES\LIGHTS.C` is a running light on A0 to A8 steered by two buttons on B0 and B1, and shows the pattern: `pins_wait` sleeps until a button moves or the time for the next step is up.

**Your own circuit at the pins.** In the *Lab* the group **Computer** has two parts. *From pin* gives the circuit what your program puts on a pin; *To pin* gives your program what the circuit answers. Open the example *Half adder at the computer*, put the screen beside it, and type `\SAMPLES\TRUTH 2 2`: the program tries all nine pairs of trits and prints the truth table of whatever you have built. The lab looks at the pins about 30 times in a second, and only while it is open, so give it a tenth of a second for an answer.

There are also three **counters** (`counter_start`, `counter_wait`...) that count down by themselves and drive a pin: a pulse generator with no program running. The header [`pins.h`](../../../os/lib/pins.h) is the list.

## 2. Graphics

`gr_open()` switches to the 243 × 162 picture screen, one tryte per pixel. A pixel's colour is three trits for red, three for green, three for blue: `GR_RGB(r, g, b)` with each from -13 to 13. `gr_close()` returns to text. Fine graphics (`gr_openfine`) has 648 × 486 pixels, three to a tryte.

```c
/* GRAPH1.C - draw in graphics, then read the picture back as text */
#include <stdio.h>
#include <graph.h>

#define ROWS 16
#define COLUMNS 56

int main(void)
{
    int x;
    int y;
    char map[ROWS][COLUMNS + 1];

    gr_open();
    gr_box(10, 8, 101, 61, GR_RED);         /* x, y, width, height: an outline */
    gr_disc(60, 38, 14, GR_RED);            /* a filled circle: centre, radius */
    for (y = 0; y < ROWS; y++) {
        for (x = 0; x < COLUMNS; x++) {
            map[y][x] = gr_get(x * 2 + 10, y * 4 + 8) == GR_RED ? '#' : '.';
        }
        map[y][COLUMNS] = 0;
    }
    gr_close();
    for (y = 0; y < ROWS; y++) {
        puts(map[y]);
    }
    return 0;
}
```

```text
H:\>GRAPH1
###################################################.....
#.................................................#.....
#.................................................#.....
#.................................................#.....
#.......................###.......................#.....
#...................###########...................#.....
#..................#############..................#.....
#.................###############.................#.....
#.................###############.................#.....
#..................#############..................#.....
#...................###########...................#.....
#.......................###.......................#.....
#.................................................#.....
#.................................................#.....
#.................................................#.....
###################################################.....
```

The picture exists only while the program is in graphics mode, so the program reads it back with `gr_get` into a text map before it calls `gr_close`. You see a box (its outline) and a disc, in a map where each character stands for a pixel sampled every second column and fourth row. Because a pixel is just a tryte in memory, `gr_address(x, y)` returns the address, and a fast loop can write pixels directly. The samples `PAINT`, `MANDEL`, `LIFE` and `MAZE` draw this way ([tour](samples.md)).

### Pictures that move

Let a disc move: wipe it out, draw it a little further on, and again. It **flickers**. The reason is time. The screen is drawn 60 times in a second, always from the same memory, whether your program has finished or not. At 5 MHz there are 83,349 cycles between the start of one frame and the next. A picture has 243 × 162 = 39,366 pixels, or 19,683 words, and only to copy a background of that size costs about 100,000 cycles, even with the block mover. So a program that draws a whole picture needs several frames for it, and in between the screen shows it half finished: the background is there and the disc is not. Your eye sees that as flicker.

The remedy is not more speed but a second picture. The program draws in one that nobody sees. When it is finished, the video chip is told to read from there, and the program goes on in the other one. That is a single number in a register (START), and the kernel changes it in the short pause when the beam has finished one frame and has not begun the next.

```c
gr_double(1);                           /* from now on we draw out of sight */
for (x = 20; x < 220; x++) {
    gr_clear(GR_BLUE);
    gr_disc(x, 80, 20, GR_YELLOW);
    gr_show();                          /* finished: show it, and give me the other one */
}
```

Three things to know:

- The picture you get back holds what was there **two** pictures ago. Draw everything anew, or remember what you have to wipe out in each of them.
- `gr_show` waits for the start of a frame. A drawing that takes 1.2 frames is shown for 2, so there are 60, 30, 20, 15 ... pictures in a second and nothing in between.
- `gr_double` returns 0 when there is no second picture: in fine graphics, where one takes 104,976 of the 177,147 trytes of video memory, and while a program on another screen shows graphics. The program works all the same, with flicker.

**Why not three pictures?** Then the program would not have to wait for the start of a frame: it could begin the next picture at once. That helps a fast machine that is nearly always finished in time. Here a picture takes two to four frames, and the wait is only the rest of the last one. For that small gain each picture would be seen later, and every program would have to keep three pictures in mind.

The sample `KOI` shows the difference: three fish swim over a pond, and the space bar changes between one picture and two. Both ways it makes 20 pictures a second; only one of them flickers. In BASIC the statement is `FLIP` ([basic.md](../../os/basic.md)).

## 3. Ports and trusted programs

Every device has **ports**: numbered places the processor reaches with the instructions `IN` and `OUT` instead of `LD` and `ST`. In C these are `__in(port)` and `__out(port, value)`. The ports of all devices are listed in [devices.md](../../simulator/devices.md); the base numbers of a few of them:

| Device | Ports from |
|---|---|
| block mover | -13 to -5 |
| pins | 0 |
| interrupt controller | 9 |
| second interrupt controller | 126 |
| timer | 18 |
| keyboard | 27 |
| mouse | 36 |
| video | 45 |
| disk | 54 |
| host bridge | 63 |
| clock | 69 to 76 |
| sound | 81 |
| serial | 90 |
| system port | 99 |
| network | 108 |
| counters | 117 |
| math chip | 144 (a program asks the kernel with `INT 34` instead, see section 5) |
| binary coprocessor | 135 (with `INT 35`, or `u32_order` in `binary.h`) |

An ordinary program may not use `IN` and `OUT`, because a wrong write could ruin the disk or confuse another program. TernDOS stops it, and says what to do. A few harmless ports (the clock, the keys held down, the mouse position, random numbers, the speed, the palette) are served for it by the kernel.

```c
/* PORTS1.C - talk to chips with IN and OUT (a trusted program) */
#include <stdio.h>

int main(void)
{
    int first;
    int later;
    volatile int spin;

    asm(".equ __trusted, 1");
    printf("clock port: %d kHz\n", __in(103));
    first = __in(72);                 /* milliseconds since the machine started */
    for (spin = 0; spin < 20000; spin++) {
    }
    later = __in(72);
    printf("20000 empty loops took %d ms of machine time\n", later - first);
    printf("pin A0 now: %d\n", __in(0));
    return 0;
}
```

The first two lines are what the line `asm(".equ __trusted, 1");` buys. Run it, and then run the same program with that line taken out:

```text
H:\>PORTS1
clock port: 5000 kHz
20000 empty loops took 1 ms of machine time
pin A0 now: 0
H:\>PORTS2
clock port: 5000 kHz
20000 empty loops took 2 ms of machine time
PORTS2 was stopped: forbidden instruction at offset 56
If it has to do that, its source needs the line  asm(".equ __trusted, 1");
```

Without the line, reading the clock still works (a harmless port), but reading port 0, the pins, is refused at the instruction. The line `.equ __trusted, 1` is written into the header of the `.EXE` file, and the system believes it. That is protection against mistakes, not against a program that wants to cause trouble.

A note about the "2 ms": the reference page for the clock chip says its time comes from the system clock of the computer that runs the simulator, not from the 5 MHz of the simulated machine ([devices.md](../../simulator/devices.md)). That is the likely reason why 20,000 rounds took only 2 ms; it was not tested a second way. The simulator runs the loop faster than the 5 MHz machine would, so the number says more about the host than about the TERN-1. For timing a program on the machine's own time, use `clock()` from `time.h`.

## 4. The block mover

The processor needs a few instructions to copy one tryte. A copy of 20,000 trytes in a C loop is 20,000 rounds. The **block mover** is a small chip that takes the bus and copies, fills, or searches memory itself while the processor waits. You give it an order and ask when it is done. In C the helper is `dos_blockmove`, and the order is a struct:

```c
struct blockmove {
    int to;                 /* address of the first row */
    int from;               /* the same for the source; not used by a fill */
    int count;              /* trytes in a row */
    int rows;
    int to_step;
    int from_step;
    int fill;               /* 0 copy, 1 fill with value */
    int value;              /* one tryte */
};
```

Fill 3,000 trytes with the value 7, copy them somewhere else, and compare:

```c
/* DMA1.C - the block mover: fill 3000 trytes, copy them, compare */
#include <stdio.h>
#include <string.h>
#include <dos.h>

int main(void)
{
    static char source[3000];
    static char target[3000];
    struct blockmove fill;
    struct blockmove copy;

    memset(&fill, 0, sizeof(fill));
    fill.to = (int)source;
    fill.count = 3000;
    fill.rows = 1;
    fill.fill = 1;
    fill.value = 7;
    printf("fill: %d\n", dos_blockmove(&fill));

    memset(&copy, 0, sizeof(copy));
    copy.to = (int)target;
    copy.from = (int)source;
    copy.count = 3000;
    copy.rows = 1;
    printf("copy: %d\n", dos_blockmove(&copy));
    printf("source[0]=%d source[2999]=%d target[0]=%d target[2999]=%d\n", source[0], source[2999], target[0], target[2999]);
    printf("equal: %d\n", memcmp(source, target, 3000) == 0);
    return 0;
}
```

```text
H:\>DMA1
fill: 0
copy: 0
source[0]=7 source[2999]=7 target[0]=7 target[2999]=7
equal: 1
```

`count` is the length of a row and `rows` how many rows, so a rectangle of the screen is a fill with `rows` > 1 and `to_step` set to the gap between rows. The block mover is why `memcpy` is fast for large blocks. How much faster?

```c
/* DMA2.C - copy 20000 trytes: a C loop against the block mover */
#include <stdio.h>
#include <string.h>
#include <time.h>
#include <dos.h>

#define SIZE 20000

static char from[SIZE];
static char to[SIZE];

int main(void)
{
    struct blockmove job;
    int began;
    int i;
    int loop_ms;
    int mover_ms;

    began = clock();
    for (i = 0; i < SIZE; i++) {
        to[i] = from[i];
    }
    loop_ms = clock() - began;

    memset(&job, 0, sizeof(job));
    job.from = (int)from;
    job.to = (int)to;
    job.count = SIZE;
    job.rows = 1;
    began = clock();
    dos_blockmove(&job);
    mover_ms = clock() - began;

    printf("C loop:      %d ms\n", loop_ms);
    printf("block mover: %d ms\n", mover_ms);
    return 0;
}
```

```text
H:\>DMA2
C loop:      40 ms
block mover: 10 ms
```

40 ms against 10 ms for 20,000 trytes, four times as fast. (An older version of the machine gave 181 against 10: the compiler makes better loops now, and the mover has to ask for the bus and give it back in bursts of 27 moves.) The times come from `clock()`, which counts milliseconds of the machine. The loop copies `to[i] = from[i]` one tryte at a time; the other way calls `dos_blockmove` once. A version that talks to the chip by hand, and draws windows on the graphics screen, is `os/bare/DMA.ASM`; it is the subject of [Programs without an operating system](bare.md).

## 5. Two chips that do the work: the disk and the math chip

The block mover is not the only chip that can take work from the processor. Two more do it, and a C program meets them without ever writing `IN` or `OUT`.

**The disk copies.** Reading a file and writing it again sends every tryte over the bus twice, although nobody wants to look at it. The disk controller has a command that copies a sector from one place of the disk to another through its own buffer, and no tryte comes into memory. In C that is `dos_filecopy(from, to, count)`, which `COPY` and the file manager use. It needs two open files of drive C and a place at the start of a sector, and it answers 0 when the disk cannot do it (drive H, a pipe, the middle of a sector). Then you read and write, as ever. Here both ways, one after the other:

```c
/* DCOPY.C - copy a file of 72,900 trytes twice: the program reads and writes, and the disk copies by itself */
#include <stdio.h>
#include <string.h>
#include <time.h>
#include <dos.h>

#define ROOM 7290                       /* ten sectors: a multiple of 729 */
#define PIECES 10

static char buffer[ROOM];

int main(void)
{
    int source;
    int target;
    int began;
    int i;
    int done;

    source = dos_open("C:\\SRC.DAT", O_CREATE);
    for (i = 0; i < ROOM; i++) {
        buffer[i] = i % 100;
    }
    for (i = 0; i < PIECES; i++) {
        dos_write(source, buffer, ROOM);
    }
    dos_close(source);

    source = dos_open("C:\\SRC.DAT", O_READ);
    target = dos_open("C:\\BY_READ.DAT", O_CREATE);
    began = clock();
    while ((done = dos_read(source, buffer, ROOM)) > 0) {
        dos_write(target, buffer, done);
    }
    printf("read and write: %5d ms\n", clock() - began);
    dos_close(source);
    dos_close(target);

    source = dos_open("C:\\SRC.DAT", O_READ);
    target = dos_open("C:\\BY_DISK.DAT", O_CREATE);
    began = clock();
    while ((done = dos_filecopy(source, target, ROOM)) > 0) {
    }
    printf("the disk copies: %5d ms\n", clock() - began);
    dos_close(source);
    dos_close(target);
    dos_delete("C:\\SRC.DAT");
    return 0;
}
```

```text
H:\>DCOPY
read and write:   121 ms
the disk copies:   29 ms
H:\>FC C:\BY_READ.DAT C:\BY_DISK.DAT
The files are the same
H:\>DEL C:\BY_READ.DAT C:\BY_DISK.DAT
```

Four times as fast for 72,900 trytes, and `FC` says that the two copies are the same. The processor has the bus in between, so another program keeps nine tenths of its speed while a big file is copied. The price of the trick is in the disk chip, not in your program: more than half of its gates only decide whether an order may be carried out (Part 4, chapter 10). Windows has the same idea for storage that can copy inside itself, called offloaded data transfer, and most programs never ask for it.

**The math chip calculates.** A `float` of this machine is an 18-trit word, and the compiler turns `a + b` into a call of a small program. If the math chip U25 is in its socket, that program asks the chip instead, with the trap `INT 34`; if the socket is empty, the chip answers 0 and the library calculates itself, for the rest of the program. You write the same C in both cases (`math_chip(0)` in `<math.h>` leaves the chip alone). Comparing, and changing between whole numbers and floats, stay in software, because they are as short as the way to the chip. The sample `FLOATS` measures the four operators:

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

The chip is two to four times as fast, and gives the same answer, trit for trit. A sum takes the chip only 4 cycles; most of the 60 you see are the way there: the call, the trap and at least five accesses to ports. So the gain is greater for a quotient (the chip needs 34 cycles) than for a sum. A word on honesty: this is the place where the simulated machine and a real one differ most. A real floating point unit is inside the processor and takes a few cycles, with no trap in between.

> **And in binary?** Both ideas are old and general. The first PC could have an 8087 in an empty socket, and the program found out whether it was there, as the library does here when it asks port 148. A hard disk has had its own controller since the 1980s. Ternary adds nothing to either idea. The one place where the base shows is rounding: in balanced ternary, cutting trits off is rounding to the nearest, so the chip needs no extra bits and no rule for halves (Part 6, chapter 6).

## 6. Why not always use the ports?

| Level | You get | You risk |
|---|---|---|
| library (`pins.h`, `graph.h`) | the system shares the device between programs | nothing |
| `__in`/`__out` in a trusted program | all of the device, at full speed | you may break what the system or another program was doing |
| bare machine (no system) | everything | you must write everything yourself, even the keyboard |

Use the library whenever it has the function. Go down a level when you must.

## Exercises

1. In `PINS1.C`, which pin is written, and why does `pins_read()` print `T000000000` when level -1 is written?
2. Which line must a program have to use `__in(0)`? What does the system print without it?
3. `DMA2.C` shows the loop at 40 ms for 20,000 trytes. How many trytes is that per millisecond, and per millisecond for the block mover (10 ms)?
4. Draw (on paper) the map that `GRAPH1.C` would print if the box were drawn at `gr_box(20, 8, 101, 61, ...)` instead of at x = 10.
5. Why does `GRAPH1.C` read the picture before calling `gr_close()`?

**Answers**

1. `PIN_B(0)`. Bank B is pins 9 to 17, so B0 is the tenth trit of the number that `pins_read()` returns; with -1 on it, that trit is `T`, and the nine pins of bank A are 0.
2. `asm(".equ __trusted, 1");` in `main`. Without it: `NAME was stopped: forbidden instruction at offset N`, plus the hint to add that line.
3. About 500 trytes per millisecond for the loop (20,000 / 40) and about 2,000 per millisecond for the block mover (20,000 / 10). The mover is 4 times faster, and the gain is larger for a long block than for a short one, because the mover starts slowly.
4. The same picture, with the box's left edge at column 5 (x = 20, sampled every second dot from x = 10: (20 - 10) / 2) and its right edge at column 55 (x = 120), the last column of the map. The disc stays where it is. A real run printed `.....###...` for the top row, with the 51 `#` of the top edge starting at column 5.
5. `gr_close()` returns to text mode and the picture is gone. The program must read it while it exists.

Next: [Assembly 1: first instructions](asm-1-first-instructions.md).
