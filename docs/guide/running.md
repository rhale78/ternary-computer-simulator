# Running the machine

## Run, pause, reset, power

| Control | Key | Effect |
|---|---|---|
| **Run** / **Pause** | F8 | the main button; its label shows what the next click does |
| **Step** | F9 | one step of the kind chosen in the step menu |
| **Back one instruction** | Shift+F9 | needs a recording, see below |
| Reset | | start again from the first instruction in ROM; works only while the power is on |
| Power | | switch the computer on or off. The button is highlighted while it is off |

All controls are disabled when the page has no connection to the server. The honest line at the bottom then says so.

## Clock speed

The slider sets the clock from 1 Hz up to 100 MHz in ten steps per decade. The position after the last step is **As fast as possible**. Next to it the page shows what you asked for and what the machine really reaches (`runs at 4.98 MHz`), or `stands still`.

| Clock | What it is good for |
|---|---|
| 1 to 10 Hz | watching electrons and single clock cycles; TernDOS needs minutes for a key press |
| 1 kHz and below | the circuits compute every cycle, so every level on screen is real at every moment |
| a few MHz | normal use; the default is 5 MHz, the speed of the crystal on the board |
| as fast as possible | the fast engine runs flat out |

If the clock is more than the computer can do, the honest line says so. While a serial cable or the network is plugged in, a machine without a speed limit does not run ahead, because the other side lives in real time (see [tools.md](tools.md#serial-cable)).

## Engines

Three engines compute the same machine, with the same memory, devices and registers.

| Engine | Computes | Speed, order of magnitude |
|---|---|---|
| Fast | one instruction at a time, with the exact number of cycles from a timing model | 127 to 145 million instructions per second |
| Gates | every gate of the processor and the support chips | about 104,000 to 110,000 clock cycles per second |
| Transistors | every transistor, cell by cell | about 48,000 clock cycles per second |

The choice is in **Hardware**, under **How it is computed**:

| Choice | Meaning |
|---|---|
| **Automatic** | programs run fast; whatever circuit you look at is computed gate by gate for real moments of the program |
| **Fast engine only** | no circuits are computed; circuit views stand still |
| **Every gate** | the whole processor gate by gate, thousands of times slower, nothing skipped |
| **Every transistor** | the same, one level deeper. For single steps and very slow clocks |

In **Automatic** the circuits compute everything when the clock is low enough for them. At a faster clock the fast engine computes most of the time, and in every frame a short burst of real gate cycles shows true values. The honest line then says, for example, "TernDOS runs at 5.00 MHz on the fast engine; 12,400 cycles per second are computed gate by gate and shown here." Nothing shown is invented, but between two bursts you see only some moments.

Which engine the app picks, in short:

| You do | Engine |
|---|---|
| nothing, no circuit view open | fast |
| look at circuits, slow clock | gates, every cycle |
| look at circuits, fast clock | fast, plus bursts of gates |
| step by clock cycle or quarter | gates (needs circuits) |
| step by line, into, over, out | fast |
| record for step back | fast, always |

The Processor and Pipeline views need circuits and offer **Compute the circuits too** when only the fast engine runs. More in [../simulator/engines.md](../simulator/engines.md).

## Stepping

The step menu (the small arrow beside **Step**) chooses what one step is. The choice is kept, and F9 uses it.

| Step | Meaning |
|---|---|
| Quarter of a clock cycle | the clock steps `-`, `0`, `+`, `0`. Needs circuits |
| Clock cycle | everything between two moments when registers change |
| Instruction | one line of assembly (the default) |
| Line of C | until another source line begins in the same function or a caller |
| Line of C, into functions | the same, but stops at the first line of a function it calls |
| Over a call | one instruction, but called functions run to their end |
| Out of this function | until it returns to its caller |

In the **Code** view three buttons and keys do the same, with names that follow the language you chose:

| Key | In C | In assembly |
|---|---|---|
| F10 | next line of C, called functions run | one instruction, calls run |
| F11 | next line, also inside a called function | one instruction |
| Shift+F11 | out of the function | out of the function |
| Ctrl+F10 | run to the marked line | run to the marked line |

The Processor view has its own **Next quarter**, **Next cycle** and **Next instruction** buttons. Stepping while the machine runs pauses it first. After each step the screen updates at once. The honest line says why the machine stopped: pause, step, breakpoint, watchpoint, halt, power off or trap.

## Breakpoints and watchpoints

Set a breakpoint in the **Code** view: click in the margin beside a line, or move to it and press F9. Click again to remove it. The machine stops before that line. In C alone a breakpoint can stand in the middle of a line.

Ctrl+F9 on a line opens a dialog with a condition, on or off, and remove. A condition is an expression, for example `A > 5` or `[total] == 3`; the machine stops only if it is true.

The **Breakpoints** tab of **Registers and memory** lists them all and adds new ones. Choose **Stop when** a name or address:

| Kind | Stops when |
|---|---|
| runs | the code at that place runs |
| changes | the value there changes |
| is written | something writes there |
| is read | something reads there |
| is used as a port | the program uses that port number |

For data you also set a length in trytes. Each entry has a check box to switch it off, and a button to remove it. Breakpoints are kept on the server and survive a reload of the page.

A watch (tab **Watches**) shows the value of an expression at every stop. It does not stop the machine. In a watch a name is the variable, local ones included, and `total` is its value. In a condition a name is the address of a global variable, so its value is `[total]`. Local variables of the present function are listed in the code view ([watching.md](watching.md#code)).

## Step back

Going back needs a recording, which makes the machine slower. The first Shift+F9 (or **Back one instruction** in the step menu) starts the recording and tells you so with a message. From then on each Shift+F9 undoes the latest instruction. Timer, counters and pins go back with it, so on the way forward the same interrupts come again. What was printed, sent or saved in the meantime is not taken back. **Stop recording** in the step menu brings back full speed and drops the way back.

While recording, the automatic mode stays on the fast engine, because only that one can record.

## Hardware switches

**Hardware** (top right) has a second group, **What the processor has**. Each switch acts on the real circuit: it moves one trit of the configuration register, and that trit is an input of the circuit that uses it.

| Switch | Effect when on |
|---|---|
| Pipeline | up to five instructions at once, each in another stage |
| Forwarding | a fresh result goes straight to the next instruction |
| Branch prediction | the processor guesses where a jump will go |
| Instruction cache | recent instructions stay close |
| Data cache | the same for data |
| Page guard | stops ordinary programs at memory that is not their own. TernDOS switches it on when it starts, so it is on after the boot |
| Carry-select adder | fewer gates in a row, more gates in all. On at the start. Switching it rebuilds the processor, which takes a moment |
| Wait states, 0 to 8 | extra clock cycles the processor waits for memory in every bus transaction |

Switch things off and run again; everything still works, only slower. The page guard is the exception: with it off, a program that reaches for memory that is not its own is no longer stopped (try `OUTSIDE`). The program `SPEED` in TernDOS does this by itself and prints a table. The group **How it is computed** also shows the size of the whole board without memory chips and a note when your clock is faster than the circuit could run.

## The clock chip

At the bottom of **Hardware** stands when the clock of the computer takes over the real time.

| Choice | Meaning |
|---|---|
| **Every second** | always right, however fast or slow the machine runs. This is the choice at the start |
| **Every five minutes** | in between the chip counts the cycles of the machine: 5,000,000 make a second |
| **Never** | it only counts. At another speed, or while the machine stands still, it goes wrong. **Sync now** puts it right |

When you have set the clock with `DATE` or `TIME`, a line shows how far it is from the real time. That difference stays, also when the computer is switched off, until `DATE /HOST` takes it away. The chip is explained in [../hardware/clock.md](../hardware/clock.md).

## Saved moments

A **saved moment** (the server calls it a snapshot) keeps the computer as it is now, so that you can come back to it. The bookmark button **Saved moments** beside **Reset** opens the dialog.

| In the dialog | Effect |
|---|---|
| **Name of this moment** and **Save this moment** | saves now. The name is suggested from the program and the time; type your own if you like. The field is off while the computer is off |
| a list, newest first, with a small picture of the screen | click the picture to see it larger. Of graphics moments saved before 24 December 2026 there is no picture |
| **Load** | the machine stands still at that moment. Before it loads, the present moment is saved. Loading into a computer that is off switches it on |
| rename (pencil) | give the moment a name |
| delete (bin) | removes it, after a question |

**Back to where I was.** After a load, a message offers this button. It stays until you use it, close it or load another moment. It loads the moment saved just before, and the machine runs again if it was running. That moment is marked as saved by itself. The next load replaces it, unless you gave it a name of your own.

A moment contains:

| Contained | Not contained |
|---|---|
| processor, registers, memory | drive H, the shared folder: it stays as it is now |
| the screen | the caches and the branch history |
| drive C, with all your files | the recording for **Step back** |
| | the clock speed |

Loading a moment therefore also takes drive C back to that time. Files on drive H are not touched. The same functions are in the interface of the server, see [../simulator/server.md](../simulator/server.md).
