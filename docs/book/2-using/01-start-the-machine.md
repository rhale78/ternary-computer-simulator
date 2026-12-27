# 1. Start the machine

**Level:** Start (age 8 to 11). The last two sections are for School (12 to 17).
**You need:** a grown-up who can start a program on the computer, once. Nothing else.

In this chapter you switch on a computer that does not exist. It lives inside your real computer, and it counts in threes. You will type a command, see the answer, and write your first line of a program.

## What you are starting

TERN-1 is a **simulated** computer: a program on your real computer pretends to be another computer, down to its wires. It has a screen, a keyboard and a disk, like the one you know. Its numbers are different. Your computer counts with two signs, 0 and 1. This one has three: minus, zero and plus. Part 1 of this book tells you why that works. You can use the machine without reading it.

Its operating system is called **TernDOS**. An operating system is the first program on a computer. It lets you start other programs and keep your files.

## Step 1: ask a grown-up to start it

On a Windows computer, open the folder of TernarySim and start the file `start.cmd` (on Linux: `./start.sh` in a terminal; [the install page](../../start/install.md) has all the steps and options). The first time it takes a few minutes, because it builds what is missing. Then a web browser opens with the address `http://localhost:5117`.

(`localhost` means: this very computer. Nobody else sees the page.)

If the page does not open, a grown-up can type the address into the browser by hand. If something is wrong, [chapter 11](11-troubleshooting.md) has a table of what can go wrong.

## Step 2: look at the page

You see this, roughly:

```
+-----------------------------------------------------------------------------+
| TERN-1  Computer Lessons Lab Files   Run Step Reset Power   clock ...       |
+-----------+-----------------------------------------------------------------+
| the rail  |  Screen                      |  Circuits                        |
| 1 .. 8    |  (the screen of the machine) |  (its wires, drawn live)         |
+-----------+-----------------------------------------------------------------+
| a line that says what is really being computed                              |
+-----------------------------------------------------------------------------+
```

You only need one part for now: the **Screen**. It is the black area with letters. If the area says that the computer is switched off, click the **Power** button at the top, or the button **Switch it on**. Then wait a moment. The computer starts the way a real one does.

## Step 3: the first words

After a moment the screen says:

```
TernDOS 1.0 on a TERN-1: T18 processor, 18-trit words, balanced ternary

Welcome! This computer thinks in three states: minus, zero and plus.
Four things to try:

   CALC 42 + 0t1T0      a sum in decimal and in balanced ternary
   DIR C:\SAMPLES       small programs, with their source code
   WIN                  a desktop with windows, icons and the mouse
   HELP                 all commands, and what they do

C:\>
```

That is a real screen of the machine. The last line is the **prompt**. It means: I am ready, tell me what to do. The `C:\` says which disk you are on. Disk C is the disk inside the computer.

## Step 4: click on the screen and type

Click on the black screen once. From now on the computer gets every key you press. (To give the keys back to the page, press **Ctrl** and **Alt** together.)

Type this, letter by letter, and press **Enter** at the end:

```
CALC 2 + 2
```

The computer answers:

```
  decimal  4
  trits    000000000 000000011     0t11
  base 27  000004                  0z4
  trytes   high 0, low 4
```

`decimal 4` is the answer, the way you write it. The other lines show the same four in the computer's own ways. `0t11` means: one three and one one, so 3 + 1. You will learn to read this in Part 1.

Capital letters or small letters do not matter. `calc 2 + 2` works as well.

## Step 5: try more commands

| You type | The computer |
|---|---|
| `HELP` | shows a list of all commands |
| `DIR` | shows what is on the disk |
| `CALC 12 * 12` | answers `decimal  144` |
| `CALC 0t1T0` | `decimal  6`. `T` stands for minus one: 9 - 3 + 0 |
| `TRITS` | prints the numbers from -13 to 13 the way the machine writes them |
| `HELLO` | starts a program that was made for you. It lives in the folder `C:\SAMPLES`, and the computer looks there by itself |

The last one prints:

```
Hello from a computer that counts in threes!
It writes 2026 as 10T10001.
```

When you type a word the computer does not know, it does not break. It says so, and often guesses what you wanted:

```
C:\>DIRR
Bad command or file name: DIRR
Did you mean DIR? HELP lists the commands.
```

Useful keys:

| Key | What it does |
|---|---|
| Up arrow | brings back the line you typed before, so you can change it |
| Tab | finishes a name for you. Type `C:\SAMPLES\HEL` and press Tab |
| Backspace | takes back one letter |
| Ctrl+C | stops a program that runs and runs |

## Step 6: your first program

A **program** is a list of orders for the computer. You write it in a language. The computer's compiler turns it into numbers the processor understands. You will write a very small one now.

Type:

```
EDIT HI.C
```

A new screen opens: the **editor**. It is like a notepad. Type these lines exactly (the computer is strict about the dots and the quotes):

```
#include <stdio.h>
int main(void)
{
    puts("My name is Ada");
    return 0;
}
```

Now press **F5**. The computer translates your text, and starts the program. You see `My name is Ada`. Press **F4** to see the output screen again, and **Alt+X** to leave the editor. (If the computer asks whether to save, answer yes.)

You have written a program in the language called **Tern C**. [Part 3](../3-programming/README.md) teaches it, and an easier language, BASIC, too.

Your file `HI.C` is now on the disk. Type `DIR` and look for it.

## For School: what happened under your fingers

1. The browser sent each key to a program on your computer, the **server**.
2. The server pushed the key into the keyboard chip of the simulated machine.
3. The processor of the machine ran TernDOS, which was waiting for a key. TernDOS drew the letter on the screen.
4. When you pressed Enter, TernDOS looked for a command called `CALC`. It found a file `CALC.EXE` in the folder `C:\BIN`, loaded it into memory, and started it.

So `CALC` is not magic. It is a program like yours, only older. Everything in `C:\BIN` is such a program, and [the program pages](programs/README.md) describe all of them.

## For School: switching off

The **Power** button switches the machine off. All that was in its memory is gone, like on a real computer. The files on the disk stay. **Reset** starts it again without switching it off.

If you want to keep a moment exactly as it is, including what is in memory, use **Saved moments** (the bookmark button next to Reset). It is described in [chapter 3](03-run-step-stop.md#saved-moments).

## Exercises

1. Which command shows the number 7 in the ways of the computer? Find out what `CALC 7` shows in the line `decimal`, and the line that starts with `trits`.
2. Type `CALC 0t111`. What number is it? Then try `CALC 0t1T`. Can you tell what `T` does?
3. Type `HELP`, pick any command you do not know, and type `HELP` and its name. Write down what it does.
4. Change your program so that it says two lines. (Add a second `puts("...");` line.)
5. What happens if you leave out the `;` at the end of the `puts` line? Try it. What does the compiler tell you?

## Answers

1. `CALC 7` prints `decimal  7` and, in the `trits` line, `0t1T1`, which is 9 - 3 + 1. (The tool prints the same number in three forms.)
2. `0t111` is 13: 9 + 3 + 1. `0t1T` is 2: 3 - 1. `T` is a digit of value minus one. A trit has three values: `T` (minus one), `0` and `1`.
3. Any command works. For example `HELP DATE` says that `DATE` shows today's date.
4. Add the line `puts("Nice to meet you");` below the first `puts`. F5 shows two lines.
5. The compiler stops and says what it found missing. On the machine we got `BAD.C(4): error: ';' expected after the statement, found 'return'`. The number is the line. The editor takes you there; chapter 6 shows how.
