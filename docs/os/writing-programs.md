# Writing programs for TernDOS

This page takes you from `HELLO.C` to a program that uses the whole screen, graphics, the mouse, windows, other processes and pipes. It then walks through the sample programs, lists what goes wrong most often on a ternary machine, and says how to find the line that crashed. Reference material is on other pages: [c-library.md](c-library.md) (every function), [system-calls.md](system-calls.md) (the kernel interface), [shell.md](shell.md) (running programs).

## The tools, and what works today

| Tool | Where | Notes |
|---|---|---|
| `tern cc` | on the host computer | Compiles C to an `.EXE` (and a `.SYM` file of names). `tern cc in.c [more.c more.asm ...] [-o out.exe] [-S] [-O0 \| -O2] [--lib folder]`. `-S` stops at assembly (to `-o`, or to the screen), `-O0` turns the optimiser off, `-O2` makes faster code that is harder to follow |
| `tern asm` | on the host | Assembles: `tern asm in.asm [more.asm ...] [-o out.exe] [--runtime] [--lib folder]`. `--runtime` adds `crt0` and the C library, for an assembly program that starts at `main` |
| `tern dis file.exe` | on the host | Prints the header and the code, with names from the `.SYM` file, or from the folder `symbols` for a program of the system |
| `ASM` | on the machine, `C:\BIN` | The native assembler (see [shell.md](shell.md)) |
| `CC` | on the machine, `C:\BIN` | The native C compiler: `CC file.c [more.c ...] [-S] [-o name.exe] [-I folder] [-D name=value]`. Without `-o` it writes the program next to the source. `EDIT`'s F5 uses it (F5 itself was not run for this page; `CC C:\SAMPLES\HELLO.C` and then `HELLO` were) |
| `EDIT` | on the machine | The editor; F5 builds and runs the file in the window |
| `DEBUG`, `DUMP`, `PS`, `MEM`, `KILL` | on the machine | For looking at and stopping programs |

The simplest way to get a program from the host onto a running machine is the **shared folder**: compile into the folder that you give to `tern run --share`, and run it as `H:\NAME`. Another way is `tern disk put image file.exe C:\SAMPLES\NAME.EXE`. To make it part of every build, put the source in `os/samples/` (or `os/bin/NAME/`); `tern build` compiles every program there and puts the result in `C:\SAMPLES`.

## 1. A first program: HELLO.C

```c
#include <stdio.h>

int main(void)
{
    puts("Hello from a computer that counts in threes!");
    printf("It writes 2026 as %t.\n", 2026);
    return 0;
}
```

```
> tern cc os/samples/HELLO.C -o share/hello2.exe
share/hello2.exe: 2560 trytes, text 2176, data 245, bss 88
```

The compiler reports the size of the program in trytes: **text** is code, **data** is initialised variables and strings, **bss** is zeroed variables. The stack (6561 trytes by default) is added when the program starts. Now start the machine with the folder shared and run it:

```
C:\>H:\hello2
Hello from a computer that counts in threes!
It writes 2026 as 10T10001.
```

`%t` is the ternary format: the digits `10T10001` are balanced ternary with `T` for -1, worth 1·2187 + 0·729 − 1·243 + 1·81 + 0·27 + 0·9 + 0·3 + 1·1 = 2026 (`CALC 2026` shows it too). A compile error looks like this:

```
> tern cc bad.c -o bad.exe
bad.c(5): error: there is no 'unsigned' in balanced ternary: every number carries its sign in its own trits, and a word reaches from -193710244 to 193710244. Use int
bad.c(6): error: 'y' is not declared
bad.c(5): warning: variable 'x' is never used
```

## 2. Arguments, environment, exit code

`main` receives the arguments and may return a code, which the shell stores in `ERRORLEVEL`. The environment is read with `getenv`. This program (`ARGS.C`) prints them:

```c
int main(int argc, char **argv)
{
    int i;
    char *who = getenv("USER_NAME");

    printf("argc = %d\n", argc);
    for (i = 0; i < argc; i++) {
        printf("argv[%d] = %s\n", i, argv[i]);
    }
    printf("PATH = %s\n", getenv("PATH"));
    printf("USER_NAME = %s\n", who ? who : "(not set)");
    return argc;
}
```

```
C:\>SET USER_NAME=Ada
C:\>H:\ARGS one "two words" *.C
argc = 4
argv[0] = H:\ARGS
argv[1] = one
argv[2] = two words
argv[3] = *.C
PATH = C:\BIN;C:\SAMPLES;C:\
USER_NAME = Ada
C:\>ECHO %ERRORLEVEL%
4
```

Quotes group words and are removed. **The shell does not expand `*.C`**: the program receives it as typed. Programs that accept wildcards use `find_first` / `find_next` from `dos.h` (see [system-calls.md](system-calls.md)) or `path_match`.

## 3. Text in, text out: a filter

A filter reads standard input and writes standard output, so it works with redirection and pipes. `getchar` returns an `int`: keep it in an `int` (a `char` cannot hold `EOF`, which is -9842).

```c
#include <stdio.h>
#include <ctype.h>

int main(int argc, char **argv)
{
    int c;
    int lines = 0;
    int words = 0;
    int trytes = 0;
    int inside = 0;

    while ((c = getchar()) != EOF) {
        trytes++;
        if (c == '\n') {
            lines++;
        }
        if (isspace(c)) {
            inside = 0;
        } else if (!inside) {
            inside = 1;
            words++;
        }
    }
    printf("%d lines, %d words, %d trytes\n", lines, words, trytes);
    return words == 0;
}
```

```
C:\>TYPE C:\README.TXT | COUNT
45 lines, 287 words, 2001 trytes
C:\>COUNT < C:\AUTOEXEC.BAT
13 lines, 70 words, 452 trytes
```

Both numbers agree with the directory: `README.TXT` is 2001 trytes. When the program reads from the keyboard (no redirection), the kernel's line editor collects each line; Ctrl+Z at the start of an empty line is end-of-file.

## 4. The whole screen: conio

`printf` scrolls; a full-screen program writes cells directly with `conio.h`: call `con_open()`, draw with `con_text`, `con_fill`, `con_box`, `con_window`..., read keys with `con_key`, and call `con_close()` before leaving. The complete `SCREEN.C` is listed in [c-library.md](c-library.md). Its main loop:

```c
for (;;) {
    con_printf(24, 9, ATTR(BLACK, CREAM), "keys so far: %-5d", n);
    key = con_key();
    if (KEY_CODE(key) == KEY_ESC) {
        break;
    }
    n++;
    con_printf(24, 11, ATTR(BLACK, CREAM), "last: code %-4d char %-4d", KEY_CODE(key), KEY_CHAR(key));
}
```

A key event carries both the character and the key code. A program (`KEYS.C`, four `con_key` calls printing `KEY_CODE`, `KEY_CHAR`, `HAS_SHIFT`, `HAS_CTRL`) was run and the keys `a`, `B`, Enter were typed:

```
C:\>H:\KEYS
code 65 char 97 shift 0 ctrl 0
code 66 char 66 shift 1 ctrl 0
code 13 char 13 shift 0 ctrl 0
```

The code of a letter key is the capital letter whether or not Shift is held; the character is what would be typed. Use `KEY_CODE` for arrows and function keys, `KEY_CHAR` for text. To wait for a key **or** something else, poll with `con_keyready()` and do the work in between; to avoid burning the processor, call `dos_sleep(10)` or `dos_yield()` in the loop.

## 5. Graphics

`gr_open()` switches the screen to the picture of 243 × 162 pixels (one tryte each; 27 levels per colour channel); `gr_close()` returns to text. `gr_openfine()` opens 648 × 486 pixels in 27 colours instead, three in a tryte. For speed, take `gr_address(x, y)` and write trytes yourself: rows are 243 trytes apart. Use `gr_waitframe()` to draw in step with the screen (60 frames per second).

Something large that moves flickers, because the screen also shows the moments when it is wiped out and not yet drawn again. `gr_double(1)` ends that: from then on you draw in a second picture out of sight, and `gr_show()` puts it on the screen when it is finished.

```c
gr_double(1);                   /* 0: no second picture now, but all this works all the same */
while (!con_keyready()) {
    gr_clear(GR_BLUE);          /* everything anew: this picture is the one from before the last */
    gr_disc(x++, 80, 20, GR_YELLOW);
    gr_show();                  /* waits for the start of a frame */
}
```

The full `PICTURE.C` is in [c-library.md](c-library.md). `LIFE`, `MANDEL`, `PAINT`, `PASCAL` and `SORTS` are the larger examples.

A graphics program should end with `gr_close()` — but if it crashes, the kernel switches the console back to text mode itself and prints the crash message.

## 6. The mouse

`con_mouse(&m)` (or `dos_mouse`) returns the position as text cell `m.col`, `m.row` and as pixel `m.px`, `m.py`, the `buttons` (a sum: left 1, right 3, middle 9) and the `wheel` movement since the last call. It reports only for the console that is on the screen. `PAINT`, `LIFE` and `MANDEL` use it:

```c
struct mouse m;

while (!con_keyready()) {
    if (con_mouse(&m)) {
        con_printf(2, 3, ATTR(CYAN, BLACK), "cell %2d,%2d  buttons %2d  wheel %2d  ", m.col, m.row, m.buttons, m.wheel);
    }
}
```

(`MOUSE.C`; it compiles. The headless runner has no mouse, so its output was not captured.)

## 7. Programs with windows

With `<gui.h>` a program has windows, buttons, fields, lists and pictures. In WIN they are windows of the desktop. At the prompt the library draws the same windows with characters, and the mouse and the keys work there too. The program is the same and need not know where it runs.

This is a complete one, `C:\SAMPLES\EGG.C`:

```c
/* EGG.C - an egg timer with a window. In WIN it is a window of the desktop, at the prompt one made of characters. */

#include <stdlib.h>
#include <stdio.h>
#include <dos.h>
#include <gui.h>

enum { LABEL = 1, SECONDS, START, LEFT, SAY };          /* numbers for the controls, as you like */

int window;
int length = 180;                       /* seconds */
int end;                                /* the time at which it rings, or 0 while it does not run */

void show(void)
{
    char say[40];
    int left = end ? (end - dos_millis() + 999) / 1000 : length;

    sprintf(say, "%d:%02d", left / 60, left % 60);
    gui_text(window, SAY, say);
    gui_value(window, LEFT, 100 * left / length);
    gui_text(window, START, end ? "&Stop" : "&Start");
    gui_enable(window, SECONDS, end == 0);
}

int main(void)
{
    struct gui_event e;
    int result;

    if (gui_start() < 0) {
        return 1;
    }
    window = gui_window("Egg timer", 30, 7);
    gui_control(window, LABEL, GUI_LABEL, 2, 1, 9, 1, "Se&conds");
    gui_control(window, SECONDS, GUI_FIELD, 11, 1, 6, 1, "180");
    gui_control(window, START, GUI_BUTTON, 19, 1, 9, 1, "&Start");
    gui_control(window, LEFT, GUI_BAR, 2, 3, 26, 1, "");
    gui_control(window, SAY, GUI_LABEL, 2, 5, 10, 1, "");
    show();

    while ((result = gui_wait(&e, end ? 200 : -1)) >= 0) {
        if (result == 0) {              /* nothing happened for 200 milliseconds */
            if (dos_millis() - end >= 0) {
                end = 0;
                dos_beep(880, 300);
                gui_message("Egg timer", "The egg is ready.", "&OK");
            }
            show();
        } else if (e.kind == GUI_CLOSE) {
            break;
        } else if (e.kind == GUI_CHANGE && e.id == SECONDS) {
            length = atoi(e.text);
            length = length < 1 ? 1 : length > 3600 ? 3600 : length;
            show();
        } else if (e.kind == GUI_CLICK) {
            end = end ? 0 : dos_millis() + 1000 * length;
            show();
        }
    }
    gui_end();
    return 0;
}
```

Start it with `EGG` at the prompt, or in WIN with a double click in the group "Samples".

**One loop does everything.** `gui_wait` sleeps until something happens and fills in the event: what (`kind`), in which window, at which control (`id`). Then the program changes what it has to change and waits again. While it sleeps it takes no time of the processor. The second argument is the longest time to wait in milliseconds; when it is over, `gui_wait` returns 0. A clock, a game or a music program does its work then. -1 waits for ever.

**Places are cells** of 6 × 14 pixels in WIN and of one character at the prompt. A window of up to 78 × 22 cells fits on both. Look at your program in both, because the letters of WIN are narrower: a text that fits in WIN may be cut at the prompt.

**The numbers of the controls are yours.** They come back in the events. `gui_control` with a number that exists moves this control, and with 0 for the width it takes it away.

**The rules that save you trouble:**

- `GUI_CLOSE` closes nothing. The program decides, and can ask first when something is not saved.
- An `&` marks the key of a button, of a check box or of the control behind a label: `"&Start"` is Alt+S. Do not give the same letter to a menu.
- `gui_enable(window, id, 0)` for what makes no sense at the moment is better than a message afterwards.
- Do not draw a canvas again at every event. WIN keeps the picture; draw only what has changed.
- `gui_load` and `gui_save` tell the user what went wrong. An old file stays as it was until the new one is complete.
- Check the number of things **before** you put the next one into an array, also when a file is read. Somebody will have a larger file.

**A menu** is one text. A line that begins with a space is an entry, and `-` is a line between entries. The key behind the tab works by itself. The event has the number of the line in the text, counted from 0 with the titles and the lines:

```c
gui_menu(window, "&File\n &Open\tCtrl+O\n -\n &Leave\n");      /* Open is 1, Leave is 3 */
```

**A picture** is a `GUI_CANVAS`. `gui_fill`, `gui_line`, `gui_circle`, `gui_draw` and `gui_dots` draw in it, in pixels. A click on it comes as `GUI_MOUSE`: `a` and `b` are the place and `text[0]` the buttons that are down. The release comes too, so remember whether the button was down before.

All functions are in [c-library.md](c-library.md#guih). The programs `TASKS` (short, a list and a few buttons), `CHART` (a canvas) and `LOGIC` (a canvas that answers to clicks) in `os/bin` are larger examples. How it works inside: [spec 11](../spec/11-guest-windows.md).

## 8. Processes and pipes

`spawnl(P_WAIT, path, name, arg, ..., NULL)` runs a program and returns its exit code; `P_NOWAIT` starts it in the background and returns the process number, which `dos_wait(pid)` later turns into the exit code. `system("DIR /B")` runs a command line through the shell. Programs started this way get your environment variables and the same console.

To control the **handles** of the child, build the three handles yourself and call `spawn_with`. The pattern from `CAPTURE.C` (listed in [c-library.md](c-library.md)) starts `CALC` with its output going into a pipe that the parent reads with `fgets`:

```
C:\>CAPTURE
child said:   decimal  42
child said:   trits    000000000 00001TTT0     0t1TTT0
child said:   base 27  00002N                  0z2N
child said:   trytes   high 0, low 42
child said:   letter   *
exit code 0
```

The rule that makes this work: **a pipe's reader sees the end of the file only when every copy of the write handle is closed.** The parent holds `pipe[1]` too; close it right after the child has been started (`dos_close(pipe[1])`), or the loop never ends. A child inherits the handles you give it and keeps its own copies.

Processes share nothing but the disk, pipes and (by design, as `LOCKS` shows) any memory they agree on. Each program has its own pages of memory, and the page guard of the processor stops a program that reaches into the pages of another one (section 11, `OUTSIDE.C`). Memory that two programs agree to share has to be memory that both may use; `LOCKS` is a trusted program for that reason.

### Threads

A program can also do several things at once in **one** memory. `thread_start(function, argument)` starts a thread, `thread_join(number)` waits for its end and returns its result. The functions are in [`thread.h`](c-library.md#threadh).

Threads share all variables. That is what makes them handy, and dangerous: `counter++` is three instructions, and the timer can switch to another thread between any two of them. The sample `RACE` shows how additions get lost that way. So whatever several threads change belongs between `mutex_lock` and `mutex_unlock`.

`MAIL.C` below has one thread that writes and one that reads. The box between them holds three letters. Whoever finds it full, or empty, sleeps with `cond_wait` until the other one has changed that:

```c
#include <stdio.h>
#include <thread.h>

#define ROOM 3

int box[ROOM];
int first, count;                 /* where the oldest letter lies, and how many there are */
mutex_t key;                      /* for all of the above */
cond_t came, went;

int writer(void *nothing)
{
    for (int letter = 1; letter <= 100; letter++) {
        mutex_lock(&key);
        while (count == ROOM) {
            cond_wait(&went, &key);         /* gives the key back while it sleeps */
        }
        box[(first + count) % ROOM] = letter;
        count++;
        cond_signal(&came);
        mutex_unlock(&key);
    }
    return 0;
}

int main(void)
{
    int sum = 0;
    int thread = thread_start(writer, NULL);
    for (int i = 0; i < 100; i++) {
        mutex_lock(&key);
        while (count == 0) {
            cond_wait(&came, &key);
        }
        sum += box[first];
        first = (first + 1) % ROOM;
        count--;
        cond_signal(&went);
        mutex_unlock(&key);
    }
    thread_join(thread);
    printf("100 letters, sum %d\n", sum);
    return 0;
}
```

```
C:\>MAIL
100 letters, sum 5050
```

Four rules avoid most trouble:

1. Hold a mutex for a short time, and never while waiting for a key.
2. Take two mutexes in the same order everywhere. Otherwise two threads can wait for each other for ever, a **deadlock**: see the sample `PHILO`, and `PS` or the view "Operating system", which name the threads that are stuck.
3. Call `cond_wait` in a `while` loop. Something may have changed again before the thread gets its turn.
4. The end of `main` ends all threads. Use `thread_join` first if their work should be finished.

A thread has a stack of 2187 trytes, a third of what `main` has. For deep recursion or large local arrays use `thread_start_with`, which takes the size.

## 9. Ternary features of the language

`TRITS.C` and `TICTAC.C` use the type `trit` (values -1, 0, 1); `ADDER.C` uses `__trit(x, i)` (trit *i* of a word), `__cons` and `^`. The three-way compare and the `branch` statement turn one comparison into a three-way jump. The compiler turns this function

```c
int sign(int a, int b)
{
    branch (a <=> b) {
        neg:  return -1;
        zero: return 0;
        pos:  return 1;
    }
    return 7;
}
```

into one comparison and one three-way branch (`tern cc sign.c -S`):

```
sign:
        LD    A, [SP+2]
        LD    B, [SP+4]
        CMP   A, B
        BR3   .L2, .L4
        MOV   A, 0          ; the zero case falls through
        RET
.L2:    MOV   A, -1         ; negative
        RET
.L4:    MOV   A, 1          ; positive
        RET
```

(lines with the `.line` directives are left out.) `CMP` sets the processor's sign; `BR3` jumps to the first label if it was negative, to the second if positive, and goes on if zero. A binary machine needs two conditional jumps. `SORTS.C` uses `branch` to split quicksort's numbers into three heaps in one step; the heap in the middle is already in place.

## 10. A program in assembly

An assembly program has no C library unless you ask for it. `HI.ASM`:

```
        .equ  EXIT, 1
        .equ  WRITE, 15
        .equ  SCREEN, 1                 ; handle 1 is where a program writes its results

        .text
_start:
        MOV   A, WRITE                  ; write(SCREEN, text, length)
        MOV   B, SCREEN
        MOV   C, text
        MOV   D, end - text             ; the assembler works out the length
        INT   33

        MOV   A, EXIT                   ; exit(0)
        MOV   B, 0
        INT   33

        .data
text:   .tryte "Hello from assembly!\n"
end:
```

A system call is the number in `A`, the arguments in `B`, `C`, `D`, `E` and `INT 33`. On the machine itself:

```
C:\W>ASM C:\SAMPLES\HI.ASM -o HI.EXE
HI.EXE: 39 trytes
C:\W>HI
Hello from assembly!
```

## 11. The samples

All of them are in `C:\SAMPLES` with their source (capital letters in the file names) and also in `os/samples/` in the repository.

| Sample | What it teaches |
|---|---|
| `HELLO.C` | The smallest program, and `%t`. `CC HELLO.C`, then `HELLO` (or F5 in `EDIT`) |
| `HI.ASM` | The same in assembly: how a system call is made (`INT 33`, number in `A`, arguments in `B`..`E`), `.equ`, `.text`, `.data`, `.tryte` |
| `TRITS.C` | Numbers in balanced ternary. Without arguments it counts from -13 to 13 and shows each number as trits, in base 27 and as a sum; `TRITS 100 -7` shows those numbers. Uses `trit`, `branch`, `__trit` |
| `FLOATS.C` | What is inside a `float`: exponent and mantissa as trits. `FLOATS 0.2 -1e6` shows those numbers. A third added three times is exactly 1, a tenth added ten times is not. `FLOATS /T` measures the four operators with the math chip and without it |
| `PACKED.C` | The same text packed in ten ways with `pack.h`, from one character per word to seven in three trytes: how many trytes each needs and where it lies, so that the memory view of the simulator can show it (Text, then the packing). `PACKED 3.14` shows which packings have which characters |
| `ADDER.C` | Adds two numbers the way the processor does, one trit at a time with five gates: sum without carry (`^`), `__cons` for the carry, and an "any" gate. It prints a table of every place and checks its answer against the processor's (`The gates say 63, the processor says 63.`) |
| `TUNE.C` | Sound: plays the Ode to Joy with `dos_beep` and `dos_sleep`. The notes are a string, the pitch a table of seven frequencies |
| `TRUTH.C` | Prints the truth table of a circuit in the Lab of the page: gives all combinations of trits on A0, A1, … and reads the answers on B0, B1, … One count goes through all rows, because a number is just its trits |
| `LIGHTS.C` | The pins of the board: a running light on nine outputs, and two buttons that steer it. Sleeps in `pins_wait` instead of looking at the buttons again and again. Watch it in the view "Pins" |
| `PULSE.C` | Pulses of any width that a counter makes while the program sleeps; a second counter counts the pulses. `PULSE` makes two in a second, `PULSE 100` a hundred |
| `OUTSIDE.C` | A program that writes through a pointer to memory that is not its own, and is stopped by the page guard of the processor with `memory that is not its own`. It shows why a pointer is only a number and who stands between a program and the rest of the memory. Run it, then switch the page guard off in the simulator (panel "Hardware") and run it again |
| `OVERRUN.C` | One mistake, writing behind the end of an array, in four ways: `OVERRUN 1` nobody notices and Ann is suddenly some other age, `2` an index check (`CC /B`) stops it before it writes, `3` the marks around a block of `malloc` show it when the block is freed, `4` a strict block stops it at the instruction itself |
| `LOCKS.C` | Why programs that share something need a lock. It is a trusted program (`asm(".equ __trusted, 1");`), because two processes use one memory and `DI` is an instruction of the kernel. Two processes (started with `spawnl`) add to one counter 9,000 times each; the race is run three times: without a lock (`17030`, "970 additions are lost" once, `18000` another time — the loss depends on where the time slices fall), with interrupts off, and with Peterson's lock made of ordinary memory (1981). The sample matches the kernel's own locks in [kernel.md](kernel.md) |
| `THREADS.C` | Six threads look for prime numbers, each in its own part of the numbers, and draw six bars on one screen. One mutex guards the screen and the common count; `thread_join` collects the results |
| `RACE.C` | A counter that two threads add to, without and with a mutex. The first line loses a different number of additions in each run (`counter  779809, 2458 ms: 220191 lost`), the second one none. Nothing is arranged: the timer strikes between the load and the store |
| `SPIN.C` | The simplest lock: one word and the instruction `SWP`, in C `__swap(&door, 1)`. Two threads add to one counter behind three doors. The first door is looked at and then closed, in two steps, and additions are lost (`counter  27237, 3238 ms: 8763 lost`). The second is closed with the exchange and loses none, but the waiting thread runs in circles 271,501 times. The third lets others run first when the door is closed: 13 times in vain, and done in 1.7 instead of 2.9 seconds |
| `PHILO.C` | Five philosophers and five forks. Every philosopher is a thread, every fork a mutex. After some seconds each holds the left fork and waits for the right one: a deadlock. `PHILO SAFE` takes the forks in the order of their numbers and goes on for ever |
| `PIPES.C` | Three processes in a row connected by pipes: one makes numbers, one keeps the primes, the third prints them. The first two only use `printf` and `fgets`; `PIPES MAKE 200 \| PIPES PRIME` does the same from the shell. It shows `dos_pipe`, `spawn_with`, `fdopen` and why the write ends must be closed. It prints `78 primes came through two pipes.` |
| `SPEED.C` | What makes a processor fast? Five small jobs, each run six times with one more processor feature (instruction cache, data cache, pipeline, forwarding, branch prediction) switched on through register `CFG`; the table shows the cycles for each. Uses inline `asm` and `clock`. It is a trusted program, because only a trusted program may write `CFG` |
| `STALLS.ASM` | Three loops written to be watched in the pipeline view of the simulator; the stalls that `SPEED.C` measures, one by one |
| `FINE.C` | Fine graphics, 648 × 486 pixels: a window glides over a picture of straight threads that seem to draw curves. Only the window is copied (`gr_copy`), and the strips it leaves come back from a saved picture (`gr_clip`, `gr_draw`) |
| `KOI.C` | Three koi swim over the leaves of a pond, each picture drawn anew. Space changes between one picture, where they flicker, and two (`gr_double`, `gr_show`); the text shows how many pictures a second that makes, about 20 both ways |
| `LIFE.C` | Conway's Game of Life with a third state: a cell is a trit (1 lives, 0 empty, T has just died and fades). Keeps the number of neighbours for each cell and corrects it only where something changes, about ten times faster than counting again. Graphics, the mouse (it makes life) and keys |
| `MANDEL.C` | The Mandelbrot set with scaled whole numbers, which are much faster than `float`: numbers are multiples of 1/6561 (3 to the power of -8), and a shift right by eight trits puts the point back after a multiplication, rounding correctly. Draws sharper in steps of three; arrows move, `+` and `-` zoom by three, a click zooms to that place |
| `MAZE.C` | Digs a maze with a stack and finds the way out by flooding from the entrance, each cell remembering where the "water" came from. Text-mode `conio` (`con_paint`, `con_fill`) |
| `PAINT.C` | Draw with the mouse: left button draws, right button rubs out, 27 colours (each colour channel one trit: off, half, full), brush sizes `1` `2` `3`. Graphics with `gr_fill`, `dos_mouse` |
| `EGG.C` | An egg timer with a window: a field, a button, a bar, and an event loop that wakes up five times in a second only while the time runs. Explained in [section 7](#7-programs-with-windows) |
| `CARPET.C` | Writes a picture file, `CARPET.PIC`, for `VIEW` and Paint. A pixel lies in a square of the carpet when a trit of x and the same trit of y are both 0 |
| `PASCAL.C` | A triangle of triangles from one gate: every pixel is the trit sum modulo 3 of the three pixels above it. `^` does that for 18 trits at once, so 14 words hold a line of 243 pixels. Writes straight into the picture with `gr_address` |
| `TUMBLE.C` | A game in five rooms: light all lamps, then the door opens. Up turns gravity round, Down turns it back, and in the mist nothing pulls. Pictures with `gr_sprite`, held keys with `dos_held`, the gamepad with `pin_read`, places in thirds of a dot. `TUMBLE /D` plays by itself with the ways in `TUMBLE.H`, which `tools/tumble/solve.mjs` has found by trying everything |
| `WARREN.C` | A maze seen from inside, about 26 pictures a second. For each of 81 strips a ray goes from cell to cell until it meets a wall; places are 729ths of a cell, so `>> 6` rounds to the cell. Two pictures with `gr_double`, and each remembers what it shows, so only the difference is drawn. Curtains of + and - let you through when you carry the opposite charge. `WARREN /D` walks by itself |
| `POISE.C` | A game for two computers. Shows a small protocol without confirmations: both sides say again and again how many moves there were and the last one, so a lost message does no harm and silence means that the other one is gone. What comes in is checked against the rules before it is used. `POISE /W` waits, `POISE 1` joins |
| `DIGIT.C` | Draw a digit with the mouse and let go: a net of 54 units names it, and you see which units have found something. All 17,496 weights of the first table are -1, 0 or +1, eighteen in a word, and `__dot` works on eighteen at once, without a multiplication. The weights are in `DIGITNET.H`. `tools/digit/train.mjs` made them on a PC from drawings that a program had invented; it names 98.6 % of 10,000 other drawings of that kind. Nobody has measured it with real handwriting |
| `BELLS.C` | Three bells, one on the left, one in the middle, one on the right, ring all six orders. The program only strikes them: `dos_side` and `dos_envelope` tell the sound chip the rest. |
| `SCALE.C` | A game with a balance scale: weights of 1, 3, 9, 27 and 81 grams; a weight in the right pan is a 1, in the left a T, on the table a 0, so you write the stone's weight in balanced ternary. text-mode `conio` (`con_text`, `con_printf`, `con_put`) and `dos_beep` |
| `SORTS.C` | Four ways of sorting, drawn in graphics: the last, a three-way quicksort, deals numbers into three heaps with one `branch` (the heap in the middle is done) |
| `TICTAC.C` | Tic-tac-toe where a square is a trit (0 empty, 1 you, -1 the computer); a row of three equal non-zero trits is the *consensus* (`__cons`) of the three. The computer searches every game, so you can at best draw |

`PLANETS.CSV` and `DIGITS.CSV` are tables for `CHART`, `ODE.MUS` is a piece for `MUSIC`.

`LOCKS` does not always lose the same additions; a run on the system gave:

```
C:\>LOCKS
Two processes count to 18000 together.

without a lock    17030  970 additions are lost
interrupts off    18000  correct
Peterson's lock   18000  correct
```

and another run, a moment later, `without a lock    18000  correct`. The race is real, and rare.

### Trusted programs

TernDOS runs every program as an **ordinary** program unless its `.EXE` file says it is **trusted**. An ordinary program may use its own memory, memory that everybody may use, video memory, and may read the memory of the system. It may not use the instructions `HLT`, `RETI`, `EI`, `DI`, `MTS`, `IN` and `OUT`. A few harmless ports are read and written for it by the kernel (the keys held down, the mouse position, the clock, random numbers, the speed, the palette); for any other port or instruction it is stopped:

```
NAME was stopped: forbidden instruction at offset N
If it has to do that, its source needs the line  asm(".equ __trusted, 1");
```

A program that really needs these (a debugger that looks into other programs, a program that writes `CFG`, one that sets interrupts) says so. In C, put this line in `main`:

```c
asm(".equ __trusted, 1");
```

In assembly, write `.equ __trusted, 1`. The assembler writes it into the header of the `.EXE` file. A trusted program may use every instruction and every address. Nobody checks the claim, so the protection is against mistakes, not against a program that wants to do damage. `BASIC`, `BENCH`, `DEBUG`, `CHKDSK`, `LOCKS` and `SPEED` are trusted. Most programs, including `ASM`, `CC` and `EDIT`, are not.

## 12. Common mistakes on a ternary machine

Each of these was run (the program `GOTCHA.C` prints the first group; its output is in [c-library.md](c-library.md)).

| Mistake | What happens | Do this instead |
|---|---|---|
| `char c = getchar();` then `while (c != EOF)` | `EOF` is -9842, which does not fit a tryte: stored in a `char` it becomes 9841, a real character, and the loop never ends | keep it in an `int` |
| Using `x & 1` to test odd or even | `&` is the trit-wise **minimum**: `5 & 1` is -4 | `x % 2`; for odd numbers the result may be -1: `x % 2 != 0` |
| Using `>> 1` as "divide by two" | it divides by **3** and rounds to nearest | `x / 2` |
| `unsigned` | compile error | `int`; there is no unsigned arithmetic, because a word already reaches both ways |
| Relying on the order of function arguments `f(next(), next())` | arguments are evaluated **right to left**: `printf("%d %d\n", next(&k), next(&k))` printed `2 1` | evaluate into variables first |
| `trit t = 5;` | keeps only the lowest trit: `t` is -1 | store -1, 0 or 1 |
| `INT_MAX + 1` | wraps to `INT_MIN` (-193,710,244), as `char` 9841 + 1 wraps to -9841 | check ranges; use two words for bigger counts |
| `time()` for dates | counts from 2026, works only 2019..2032 | use `dos_gettime` for the calendar date |
| `printf("%u")`, `%p` | print the signed value | |
| Forgetting that `dos_alloc` memory is not cleared | garbage; `calloc` clears | `calloc` or `memset` |
| `sizeof` as bytes | it counts trytes: `int` is 2 | |
| A pipe that never ends | the parent keeps its copy of the write end | close it (section 8) |
| Deep recursion | the stack is 6561 trytes by default. A runaway recursion ends with `stack overflow`, but only when the next timer tick finds the stack pointer below its floor, so variables may have been overwritten before the message | recursion with a bound; ask for a bigger stack with `.equ __stack, n` in an assembly source |
| Writing through a bad pointer | the page guard stops a write into a page that is not yours: `NAME was stopped: memory that is not its own`, or `null pointer` for page 0 (addresses up to 364), or `store into memory of the system` for a negative address. A write past the end of a `dos_alloc` block, but still inside your own pages, is not stopped; it is reported only when the program ends (`OVER wrote outside the memory it was given.`), and only if it damaged the label of a block | check array bounds yourself |
| Leaving the screen in graphics or `conio` mode | `gr_close` and `con_close` put it back; a crash is cleaned up by the kernel | always close |
| Output order with `spawn` | buffered output of the parent comes before the child's: `spawnv` and `spawn_with` flush stdio first | call `fflush` yourself if you use `dos_write` directly |

## 13. Finding the line that crashed

A stopped program says where:

```
C:\>CRASH div
CRASH was stopped: division by zero at offset 163
```

The **offset** is counted from the start of the image, the number the `.SYM` file uses. The listing of the program (`tern dis crash.exe`, which reads `crash.sym` beside it) shows the source line and the instruction at that offset:

```
; crash.c:14
    145  AN0 330 000  MOV A, __str_crash_2
    148  N3W          PUSH A
    149  YCZ 002      LD A, [X+2]
    151  N3W          PUSH A
    152  Z90 0X7      CALL strcmp
    154  1QM 004      ADD SP, 4
    156  TN0          AND A, A
    157  ZCX 01M      JNE 173
    159  1N0 00A      MOV A, 10
    161  YC6 00W      LD B, [FP-4]
    163  UU1          DIV A, B
```

Offset 163 is `DIV A, B`, the division `10 / zero` of line 14 of `CRASH.C` (a `; file:line` marker precedes the instructions of each source line; this is an excerpt of the listing). A message that says `at address` instead of `at offset` means the processor was outside the program (for instance, after a jump to bad data or a negative address): `CRASH neg` jumps to -5000 and prints `jump out of its memory at address -5000`.

**Mistakes that do not crash** are the worse ones. Build with `CC /B`: then a wrong index stops the program with file and line, and a block of `malloc` that was written over is reported ([tern-c.md](../toolchain/tern-c.md#index-checks), [`heap.h`](c-library.md#heaph)). `SET HEAP=STRICT` makes the second kind stop at the instruction, too.

Other help: `DEBUG program` loads without starting, and `U ENTRY 20` unassembles; `PS` and `MEM` show what runs and how much memory it takes; `DUMP name` shows the trytes of a file. [kernel.md](kernel.md) lists every crash message and its cause.

## The programs of this page

`COUNT.C`, `ARGS.C`, `KEYS.C`, `SCREEN.C`, `PICTURE.C`, `MOUSE.C`, `CAPTURE.C`, `MAIL.C`, `CRASH.C`, `GOTCHA.C`, `OVER.C` and `CALLS.C` were written to produce the output on these pages. The ones that matter for learning (`COUNT`, `ARGS`, `SCREEN`, `PICTURE`, `CAPTURE`, `MAIL`) are listed in full on these pages or in [c-library.md](c-library.md); `CRASH`, `GOTCHA`, `OVER`, `KEYS` and `CALLS` are shown only as far as their output needs, and none of them is part of the system disk. Every output block is copied from a run. Only `MOUSE.C` was not run, for want of a mouse.
