# 3. Run, step, stop

**Level:** School. The first two sections can be read at Start level.
**You need:** [chapter 2](02-the-web-page.md), and one program you can start, for example `C:\SAMPLES\TRITS`.

A real computer cannot be slowed down to one instruction per second. This one can. This chapter is about the controls that make the difference: the clock, the step buttons, breakpoints, the way back, and the hardware switches. At the end you load a program of your own onto the **bare machine**, with no TernDOS at all.

## Run and pause

At the top are **Run** (or **Pause**, the label shows what the next click does), **Step**, **Reset** and **Power**.

| Control | Key | What it does |
|---|---|---|
| Run / Pause | F8 | lets the clock run, or holds it |
| Step | F9 | one step of the kind chosen in the menu beside it |
| Back one instruction | Shift+F9 | undoes the last instruction (needs a recording, see below) |
| Reset | | the processor starts again at the first instruction in ROM. Only while the power is on |
| Power | | switches the whole computer on or off; the button is highlighted while it is off |

If the page has lost its connection to the server, all controls are grey and the honest line at the bottom says so.

## The clock

The slider sets the **clock**: the beat of the machine. It goes from 1 Hz (once a second) to 100 MHz (a hundred million times) in ten steps per factor of ten. At the very end is **As fast as possible**. Next to the slider the page shows what you asked for and what the machine really reaches, for example `runs at 4.98 MHz`, or `stands still`.

| Clock | Good for |
|---|---|
| 1 to 10 Hz | watching single cycles. TernDOS needs *minutes* to react to a key, so do it only with a program you step |
| about 1 kHz and below | every gate is computed every cycle; whatever circuit you open is real at every moment |
| a few MHz | normal use. The default is 5 MHz, the speed of the crystal on the board |
| as fast as possible | the fast engine runs flat out |

If you ask for more than the computer can do, the honest line says so.

## Engines

Three programs inside the simulator can compute the same machine. They give the same results; they differ in how much they look at. Part 5, [chapter on the simulator](../5-inside/README.md), shows how they are kept equal.

| Engine | Computes | Speed, about |
|---|---|---|
| Fast | one instruction at a time, with the exact number of cycles from a timing model | 457 million clock cycles a second |
| Gates | every gate of the processor and the support chips | 71,000 clock cycles a second |
| Transistors | every transistor | 46,000 clock cycles a second |

(Measured with `tern bench` on 2026-12-27 on a computer with other work: your numbers will differ. The real board would run at 5 million cycles a second, so the gate engine is about seventy times slower than the machine it plays.)

In **Hardware**, under **How it is computed**, you choose:

| Choice | Meaning |
|---|---|
| **Automatic** | programs run on the fast engine; whatever circuit you look at is computed gate by gate for real moments, in short bursts |
| **Fast engine only** | no circuits; circuit views stand still |
| **Every gate**, **Every transistor** | the whole processor at that depth, thousands of times slower, nothing skipped |

There is one more choice in **Hardware**: **Video: quick** or **Video: every gate**. In the quick build the video chip and the memory chips are computed as whole parts ("macros"). With **every gate** they are circuits too, made of gates, and only their arrays of memory stay numbers. Programs notice no difference; the gate engine is about 20 % slower with it, and the machine goes on while the new circuit is built. [The video page](../../hardware/video.md) has the numbers.

Rule of thumb: if you want to *see wires*, slow the clock down to 1 kHz or less. If you want to *use the computer*, leave it on Automatic. A view that needs circuits (Processor, Pipeline) offers **Compute the circuits too** when only the fast engine runs.

## Stepping

The small arrow beside **Step** chooses what one step is. F9 repeats that choice.

| Step | One step is |
|---|---|
| Quarter of a clock cycle | the clock goes `-`, `0`, `+`, `0` (needs circuits) |
| Clock cycle | up to the next moment when registers change |
| **Instruction** | one line of assembly (the default) |
| Line of C | up to the next line of C of this function or a caller |
| Line of C, into functions | the same, but also stops in the first line of a function it calls |
| Over a call | one instruction; a call runs to its end |
| Out of this function | until it returns to its caller |

In the Code view the names follow the language you chose, and the keys are the ones known from other debuggers:

| Key | In C | In assembly |
|---|---|---|
| F10 | next line, called functions run | next instruction, calls run |
| F11 | next line, also inside a call | one instruction |
| Shift+F11 | out of the function | out of the function |
| Ctrl+F10 | run to the marked line | run to the marked line |

Stepping while the machine runs pauses it first. After a stop the honest line tells *why* it stopped: pause, step, breakpoint, watchpoint, halt, power off or trap.

## Breakpoints and watchpoints

A **breakpoint** stops the machine *before* a place runs. Click in the margin of the **Code** view, or put the cursor on a line and press F9. Click again to take it away. Ctrl+F9 on a line opens a dialog where you can add a **condition**, such as `A > 5` or `[total] == 3`. The machine stops there only when the condition is true. In a condition a name is the *address* of a global variable, so its value is `[total]`.

The **Breakpoints** tab of the Registers and memory view lists all of them. It can also make the other kinds. Choose **Stop when**:

| Kind | Stops when |
|---|---|
| runs | the code at that place runs |
| changes | the value there changes |
| is written | something writes there |
| is read | something reads there |
| is used as a port | the program uses that port number |

For data you also give a length in trytes. Breakpoints stay on the server and survive a reload of the page.

A **watch** (tab Watches) does not stop the machine. It shows the value of an expression after every stop: `total * 3`, `v[i]`, `p->next->value`, `[SP+2]`. In a watch, a name means a local variable of the running function first, then a global. In a condition it is the address. That difference has caught many people.

### A worked example (School)

Goal: find out how many times the loop in `TRITS` runs, without counting printed lines.

1. Layout **Debug**.
2. A program is in the list only when it has been loaded. So first type `C:\SAMPLES\TRITS` in the Screen pane and let it finish. In **Code**, choose `TRITS, ended` in the Program menu, language **C**. Scroll to `main`.
3. Click the margin at the line `show(i);`. A mark appears.
4. Type `C:\SAMPLES\TRITS` in the Screen pane and press Enter. The machine stops at the breakpoint. The honest line says: *breakpoint*.
5. In **Watches** add `i`. It says `-13`.
6. Press F8 (Run). It stops again, `i` is `-12`. Press F8 twenty-six more times and `i` is 13.

Each stop took one row of the table. You counted 27 stops: -13 to 13 is 27 numbers.

## Step back

Going back needs a **recording**, which makes the machine slower. The first Shift+F9 starts it and tells you so. Each further Shift+F9 undoes the latest instruction: registers, memory, timer, counters and pins all go back, so the same interrupts come again when you go forward. What was *printed, sent or saved* in the meantime is not taken back. **Stop recording** in the step menu brings the full speed back. While recording, the machine stays on the fast engine, because only that engine can record.

## Hardware switches

**Hardware** has a second group, **What the processor has**. Each switch moves one trit of the processor's configuration register, and that trit is a real input of the circuit that uses it.

| Switch | When on |
|---|---|
| Pipeline | up to five instructions at once, each in another stage |
| Forwarding | a fresh result goes straight to the next instruction |
| Branch prediction | the processor guesses where a jump goes |
| Instruction cache, Data cache | recent instructions and data stay close |
| Page guard | stops ordinary programs at memory that is not theirs. TernDOS switches it on at start |
| Carry-select adder | fewer gates in a row, more gates in all. On at the start. Switching rebuilds the processor |
| Large caches | 2,187 places in both caches, which keep the upper RAM too. On at the start. Without them it is 729 places, for the RAM only. Switching rebuilds the processor |
| Math chip | U25 computes numbers with a fraction. Without it programs do the same sums themselves, with the same results. On at the start |
| Wait states, 0 to 8 | extra clock cycles the processor waits for memory on every bus transaction |

Switch things off and everything still works, only slower. The page guard is the exception: with it off, a wild program is no longer stopped. Try `OUTSIDE` (a sample that writes to memory that is not its own) with the guard on and off. The program `SPEED` does a whole series of such comparisons by itself and prints a table; [asm-4](../3-programming/asm-4-the-pipeline.md) uses it.

## Saved moments

A **saved moment** keeps the whole computer as it is now: processor, memory, screen, and drive C. The bookmark button beside Reset opens the dialog.

| In the dialog | Effect |
|---|---|
| **Save this moment** | saves now, with a name you can give |
| the list, newest first | each entry has a small picture of the screen |
| **Load** | the machine stands still at that moment. The present moment is saved first |
| pencil, bin | rename, delete (after a question) |

After a load a button **Back to where I was** appears and stays until you use it or load another one.

| A moment contains | It does not contain |
|---|---|
| processor, registers, memory, screen, drive C with all your files | drive H (it stays as it is), the caches and branch history, the recording for Step back, the clock speed |

So loading a moment also takes your files on drive C back to that time. Keep that in mind before you load one after hours of work.

## A program with no operating system

Sometimes you want the machine and nothing else. **The bare machine** has your program, the processor, and nothing in between: no keyboard handler, no timer, nobody to print letters. It is how a processor is first brought up, and the best place to watch single instructions. Part 3 has the full chapter ([bare.md](../3-programming/bare.md)); here is how to load one.

Open it with the processor button beside Reset, or with `Your own, without TernDOS` in the program list of the Code view. In the window you can:

* write assembly, or numbers (the trytes themselves, separated by blanks, with `2000:` to say where the next ones go),
* take one of the six examples,
* or choose a file from drive H, drive C or your own computer, and press **Load**.

**Load address** is where the first tryte goes; 1000 if you leave it empty. **Start** is a label or an address; without one it is `_start`.

**Starts from** says where your program is when the computer is switched on:

| Starts from | What happens |
|---|---|
| Memory | it is in RAM already; the processor stands before its first instruction. The quickest way |
| Disk | the way TernDOS starts: BIOS, then boot sector, then your program (243 sectors at most) |
| ROM | your program replaces the BIOS (about 9,800 trytes at most) |

Try this program, the first example. It adds 12 and 30:

```
_start:
        LD   A, [first]
        LD   B, [second]
        ADD  A, B
        ST   [sum], A
        HLT

first:  .word 12
second: .word 30
sum:    .word 0
```

Nothing runs until you step or press Run. Step four times: `A` gets 12, then `B` gets 30, then `A` becomes 42 (watch the gold underline fade), then 42 is stored. `HLT` with interrupts held off ends the program. The same file can be run from a command line, without the browser:

```
tern run --bare os/bare/ADD.ASM
```

and it prints (we ran it):

```
The program has ended after 5 instructions and 25 cycles.

A                42  000 000 000 000 0+- --0  00002N
B                30  000 000 000 000 00+ 0+0  000013
C                 0  000 000 000 000 000 000  000000
...
SP            1,000  000 000 000 00+ +0+ 00+  0001A1
PC            1,011  000 000 000 00+ +0+ ++0  0001AC
S +  C 0
```

The columns are: name, value, the 18 trits in six groups of three (`+` is plus one, `-` minus one, `0` zero), and the value in base 27. `A` holds 42, written `0+- --0`. Exercise 3 asks you to read it.

## Exercises

1. Set the clock to 10 Hz. Press F8. Type `CALC 1 + 1` in the screen pane. How long does it take? Set the clock back to 5 MHz. Why is it so slow?
2. Add the watch `i * 2` while `TRITS` is stopped at the breakpoint of the worked example. What does it show when `i` is 4?
3. The register line of the bare example says `A = 42` and shows `0+- --0` in its last six trits. Work out the number from the trits.
4. Step through `ADD.ASM`, then use Shift+F9 to go back to the start. What does the page say the first time?
5. Load a saved moment, then press **Back to where I was**. What do you end up with?

## Answers

1. At 10 Hz TernDOS needs minutes: it runs about 10 instructions a second, and handling one key takes thousands. At 5 MHz the clock beats half a million times faster.
2. It shows 8. A watch calculates with the values of the variables, so any sum of them works. (A condition is different: there a name stands for the address of a global variable.)
3. The six trits, from the highest place to the lowest, are `0 + - - - 0`. The places are worth 243, 81, 27, 9, 3 and 1. So the number is 81 - 27 - 9 - 3 = 42.
4. The first Shift+F9 starts the recording, and says so with a message. Only instructions that ran after the recording began can be undone.
5. The state from just before the load, saved by the page; the machine runs again if it was running.
