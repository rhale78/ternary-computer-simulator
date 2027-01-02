# The first hour

**Level:** Start. Ten small steps, each about five minutes. Stop after any of them.
**You need:** TernarySim running ([install](install.md)).
**You will have:** used the computer, written a program, looked at its instructions and at the circuits that run them, and tried the desktop.

Type what is in `code` and press Enter. The computer does not care about capital letters.

## 1. Look at the screen

Open `http://localhost:5117`. The page asks whether it may report its frame rate and errors to your own computer. **Accept** and **Reject** do the same for you: the app works either way.

TernDOS starts by itself in the **Screen** pane and shows `C:\>`. That is the **prompt**: the computer waits for you. Click the screen, so that it gets your keys. **Ctrl+Alt** gives the keys back to the page.

## 2. Ask for a list

```text
DIR
```

This lists the files on drive C. Then type `HELP`: every command, in a few lines. `HELP DIR` explains one.

## 3. Calculate in threes

```text
CALC 42 + 0t1T0
```

`0t1T0` is the number 6 written in balanced ternary: one 9, minus one 3. The answer comes in three forms:

```text
  decimal  48
  trits    000000000 00001TT10     0t1TT10
  base 27  00002U                  0z2U
```

`T` is the sign for minus one. [Chapter 1 of the book](../book/1-counting/01-the-balance-scale.md) explains why.

## 4. Run a program that is there

```text
HELLO
```

```text
Hello from a computer that counts in threes!
It writes 2026 as 10T10001.
```

`C:\SAMPLES` holds more than 60 small programs with their source. `DIR C:\SAMPLES` lists them. [Examples](examples.md) shows the same task in five languages.

## 5. Write your own

```text
EDIT SUM.C
```

The editor opens. Type:

```c
#include <stdio.h>

int main(void)
{
    int total = 0;
    int n;
    for (n = 1; n <= 10; n = n + 1) {
        total = total + n;
    }
    printf("The sum of 1 to 10 is %d\n", total);
    return 0;
}
```

Press **F2** to save and **F5** to compile and run. You see `The sum of 1 to 10 is 55`. If you made a typing mistake, the editor jumps to the line. **Alt+X** leaves the editor.

## 6. Stop the machine, and look at what it ran

Type `EDIT COUNT.C` and a loop that never ends:

```c
#include <stdio.h>
int main(void) {
    int n = 0;
    for (;;) { n = n + 1; printf("%d\n", n); }
}
```

Press F2, then F5. Numbers scroll by. Press **Ctrl+Alt** and click **Pause** (or F8). The machine stops between two instructions.

Press **Alt+2**. The **Code** view shows the line that runs now. Very often the pause falls inside the kernel, which is busy printing: then choose `COUNT` in the program list at the top of the view (it says **Follow what runs**). Choose **Both** in its Language menu to see the assembly under each line. F9 steps by one instruction: watch `PC`, the registers and the gold line move.

## 7. Go down to the circuits

Press **Alt+6**: the circuits open at the part of the processor that does the main work of this instruction (**Alt+5** shows the board with its 27 chips). **Alt+7** goes to one gate of it, **Alt+8** to the transistors of that gate. Point at any wire and you see its name and value. The line at the bottom of the page says what was computed for real and what was only worked out. [Why that is honest](limits.md).

Then click **Processor** in the top bar and **Follow this instruction**. Each click on **Next cycle** moves it one stage along the pipeline.

## 8. Open the desktop

Click **Run** (F8) and click the screen. Press Ctrl+C to end the loop, then any key to go back to the editor, then **Alt+X** to leave it. Now type:

```text
WIN
```

You get windows, icons and a mouse pointer. Open **Paint** and draw something. The menu **Picture** loads and changes pictures; `VIEW` shows `.PNG` and `.GIF` files from other computers. F12 opens the program manager, Alt+F12 closes a window.

## 9. A language made for this computer

Close the window "Programs" to end the desktop, then type:

```text
TIDE C:\SAMPLES\GREET.TCT
```

`TIDE` is the editor for **Tercet**. Its first lesson, its help at every word and its debugger are in the menus. Or try BASIC: `TB C:\SAMPLES\PRIMES.BAS`, then F5.

## 10. Test the whole machine

```text
DIAG 1
```

This runs 40 tests: every instruction, all of the memory, each chip. It takes about two minutes at 5 MHz. The last line should say `40 tests, no errors`, with some left out because they need a person.

Then open **Lessons** in the page. A lesson has short tasks, and the live machine stands next to it. A good first one is "One instruction at a time".

## Where next

| You are | Read |
|---|---|
| at school, 9 to 13 years | [the book, part 1](../book/1-counting/README.md), then [part 2](../book/2-using/README.md) |
| a programmer | [Examples](examples.md), then [part 3 of the book](../book/3-programming/README.md) |
| curious about the inside | [part 4 of the book](../book/4-machine/01-electricity-and-three-levels.md) |
| in a hurry | [TernDOS commands](terndos.md) |
