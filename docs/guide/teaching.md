# Teaching and studying with TernarySim

This page says which lesson fits which course, and gives things to try with what you should see. It is for teachers and for students who study alone.

## How the lessons work

Open the **Lessons** section, or the layout **Study** (lesson beside circuits). A lesson has short steps with text on the left and the working machine on the right. A step can open a view, move the camera to a part, set the clock, start a program and wait until you have done what it asks. Buttons marked as actions prepare the machine for you; a task is checked by the app itself, for example "the screen shows `Hello from a computer`" or "the clock is at most 10 Hz". Progress is kept on your computer. Nothing you do in a lesson can break the machine: **Reset** starts it again.

One machine belongs to one server, and every browser on that server looks at the same machine. In a class, each student should start TernarySim on their own computer ([how](start.md)). There is no password: on a computer that several people use at the same time, everybody can reach the machine of everybody else. Start it with `-NoInternet` in class: then the [internet gateway](internet.md#lock-it-off-for-a-school) is locked off, and a student cannot switch it on in the page. It has no filter for content. Machines that students join with `NET` or `LINK` work all the same, and a student who may start programs can also start TernarySim without the option. For a demonstration, one screen is enough.

Lessons come in three tracks, 30 lessons in all, about five hours if done in one go.

| Track | Lesson | Minutes | Idea |
|---|---|---|---|
| First steps | Counting with three digits | 8 | trits, negative numbers without a sign, trytes and words, rounding |
| | Three voltages and a switch | 9 | two kinds of transistor, the inverter from inside, no current at rest |
| | Gates with three answers | 8 | NOT, AND, OR, SUM, choosing one of three, binary gates |
| | An adder from five gates | 10 | carry from place to place, on paper, in the circuit and in a program |
| | Keeping a trit | 8 | a ring that remembers, two latches, why the clock has four steps |
| How the computer works | A walk over the board | 8 | the chips, three groups of wires, who talks to whom |
| | One instruction at a time | 10 | stop, registers, steps, instruction form, less equal greater |
| | From C to the screen | 10 | read, run, see the instructions, follow a letter to the pixels |
| | From memory to the screen | 8 | character generator, one line after another, a sync wire with three states, catching the beam |
| | Many programs, one processor | 8 | processes, the timer beat, interrupts, the idle process |
| | Locks, from C to transistors | 12 | a lost update, taking turns, kernel locks, the interrupt gate |
| | Keeping programs apart | 10 | a wild pointer, pages, the page guard, kernel mode, what protection costs |
| | One letter too many | 12 | a buffer overrun, three guards against it, and the hole that stays open |
| | Two threads and one counter | 15 | threads, an addition lost between load and store, caught in the running machine, a mutex, a deadlock |
| | A clock with an alarm | 12 | a chip that knows the date, one alarm for all programs, leap years |
| | A bridge to your own computer | 10 | drive H, the smallest chip that keeps something, where the machine ends |
| | Pins and counters | 9 | a lamp on a wire, a switch that interrupts, pulses without a program |
| | A program without a system | 10 | the bare machine: five instructions step by step, how a program ends, a loop, writing to the screen by hand |
| | Moving blocks without the processor | 10 | a chip that borrows the bus, copying and filling blocks, when it is worth it |
| | Who carries the data? | 12 | the program, the block mover or the disk alone: all three measured |
| Going deeper | Five instructions at once | 12 | pipeline, forwarding, stalls |
| | Guessing the way | 7 | branch prediction with one trit per entry |
| | Memory is far away | 8 | wait states, caches, two addresses with one place |
| | How fast can it run? | 8 | critical path, two adders, one wire with many readers |
| | One beat for everyone | 8 | clock tree, clock skew, the race between two registers |
| | From a memory cell to a chip | 12 | the cell, the decoder, what one trit costs |
| | A picture made by gates | 12 | counters ahead of the beam, a window instead of shift registers |
| | More pages than memory | 14 | virtual memory, a missing page, a tiny kernel that moves pages |
| | Numbers with a point | 12 | rounding, the math chip against software |
| | Is ternary better? | 7 | an honest comparison |

**Programs that students write** can be checked by the machine itself. `CHECK` at the prompt lists twelve exercises, from "Say hello" to "In balanced ternary". `CHECK DIGITS` shows the task, and `CHECK DIGITS MY.BAS` runs the program with several inputs and stops at the first answer that is not right: what was typed, what was expected, what came, and a hint. It takes BASIC, Tercet, C and assembly, and nothing leaves the computer. To make an exercise of your own, copy one of the short texts in `C:\EXERCISE` and change it (`HELP CHECK`).

## Which lesson for which course

| Course | Use | Add |
|---|---|---|
| Number systems, first year | Counting with three digits | `CALC` and `TRITS` in TernDOS; the Registers view with the notation set to trits |
| Digital logic, first year | the whole track First steps | the **Lab** and its seven exercises, from "Add two trits" to "Find the fault" |
| Introduction to programming | From C to the screen | `EDIT`, F5, the Code view with **Both**; `BASIC` for the first programs |
| Computer organisation | A walk over the board, One instruction at a time, A program without a system, From memory to the screen, Five instructions at once | the Registers and Pipeline views |
| Operating systems | Many programs, one processor; Locks; Keeping programs apart; Two threads and one counter | the Operating system view; `PS`, `PIPES`, `LOCKS`, `RACE`, `PHILO`, `OUTSIDE`; the interrupt example in the logic analyser; the page guard in the circuits |
| Computer architecture | the track Going deeper | **Performance**, the comparison, the logic analyser |
| Graduate seminar, hardware | Going deeper, then the pages of [../hardware/README.md](../hardware/README.md) | the Processor view; capturing a misprediction, a cache miss and a carry chain |
| Ternary logic, any level | Gates with three answers, Guessing the way, Is ternary better? | the Lab: MUX3, consensus, a counter through -, 0, + |

## First year: things to try

| Try | You should see |
|---|---|
| Type `CALC 25` and `CALC -25` | the result in decimal, trits and base 27; the trits of -25 are those of 25 with every trit turned around |
| Type `TRITS` | numbers from -13 to 13 in balanced ternary |
| Registers view: change the notation in **Settings** | the same number as decimal, trits and base 27; a tooltip always shows all three |
| Click a trit cell of a register while the machine stands | the trit steps to the next level, so the value changes by the weight of that place; a gold underline fades |
| Lab: build the half adder, set both switches to `+` | S is `-` and C is `+`; together `+-`, which is 3 - 1 = 2 |
| Lab: open **A 3-trit ripple adder**, change A and B | negative numbers need nothing extra |
| Circuits: search `adder`, double-click until you reach a full adder, then a gate | the inspector shows the truth table with the current row marked; at level 8 the transistors that conduct |
| Pause the machine, step an instruction four times | `PC` moves by the length of each instruction, and one register or one memory place changes |
| Type `ADDER 25 38` | the sum, worked out trit by trit with the same gates as the processor |
| Write and run a program (see the README) and step through it in the Code view | each line of C with the instructions it became |
| Set the clock to 10 Hz and enable **Electrons** in **Show** | dots move along wires only while a value changes; at rest nothing moves |

## Second year: processes, memory and the pipeline

**Interrupts and processes.** Type `PS` and open the Operating system view. Start `PIPES`. You should see the processes change state, and the share of time each uses. Then open the logic analyser, choose the example **Interrupt**, and capture: IRQ goes to `+`, then TRAP, then the program counter jumps to the interrupt vector. The lesson on processes says the timer beats a hundred times a second and a program gets a slice of nine beats.

**A lost update.** Type `LOCKS`. Two processes add to one counter 9,000 times each, and the first line reports that additions are lost. Every run loses a different number. The last line shows two processes that manage with ordinary memory, with the method of Peterson. Open `TYPE C:\SAMPLES\LOCKS.C | MORE` to read how.

**A deadlock.** Type `PHILO`. Five threads take forks, and after some seconds nobody moves any more. The Operating system view shows which thread waits for the mutex of which other one, and says that it is a circle. `PHILO SAFE` changes only the order in which the forks are taken. Good exam question: why is that enough?

**A wild pointer.** Type `OUTSIDE`. The program writes through a pointer to address 400,000, where nothing belongs to it, and the system stops it: `OUTSIDE was stopped: memory that is not its own`. The page guard of the processor did that, not the kernel. Open **Hardware** and switch **Page guard** off, then type `OUTSIDE` again: now the write succeeds. Open the guard in the circuits (`u1/core/guard`) to see the 27 entries and the three comparators. The lesson "Keeping programs apart" goes through the same steps.

**The pipeline.** Type `SPEED` with all features on. It runs five small jobs and switches one feature on after another. Read a row from left to right: the empty loop starts at about 21 cycles and ends near 4.

| Experiment | Do | See |
|---|---|---|
| Stalls | start `C:\SAMPLES\STALLS`, open the Pipeline view, clock at 10 Hz | three loops take turns; a gap in the diagram where an instruction needs a value that is not there yet |
| Forwarding | `ADD A, 5` then `ADD A, 7` has no gap with forwarding on; switch **Forwarding** off in **Hardware** and run `STALLS` again | gaps appear. A load followed by a use stalls even with forwarding, by one cycle |
| Pipeline off | switch **Pipeline** off | everything still works, but one instruction at a time |

## Advanced: prediction and caches

**Branch prediction.** The predictor has 27 entries of one trit each. Circuits: search `history` and go to `u1/core/predictor/history`. `+` means taken lately, `-` not taken, `0` not sure. One exception moves a firm `+` only to `0`. Questions to ask students:

- Why does a loop that runs 100 rounds cost one wrong guess per run after the predictor has learned it?
- Why is the loop with a random `if` in `SPEED` hardly helped?

Check with the logic analyser: example **Wrong guess at a branch**. WRONG goes to `+` when the execute stage finds out; the program counter jumps, and the instructions fetched in the meantime are thrown away. The lesson says that costs two cycles. In **Performance**, look at the group **Jumps and interrupts** with **Branch prediction** on and off.

**Caches.** Each cache holds 729 trytes with one place per address. Addresses 729 apart share a place. Experiments:

| Experiment | Do | See |
|---|---|---|
| Fetch cost | set **Wait states** to 2 and both caches off, run `SPEED` | every fetch over the bus takes three cycles, which hides the rest |
| Hits and misses | open the Caches view and type `DIR C:\LIB` | entries fill and flash; hit and miss counts rise |
| Working-set size | the quiz in the lesson, a loop over 1,000 words | few hits: the data are 2,000 trytes and the cache holds 729 |
| Cache miss in waves | logic analyser, **Cache miss** | MISS goes to `+`, the pipeline waits until READY; count the cycles |
| All at once | Performance, **What do the features bring?**, program `TREE`, **Add one feature after the other** | stacks one below the other; the view names the part that changed most |

## Graduate and PhD level

| Topic | Do | See or ask |
|---|---|---|
| Critical path | Circuits, **Show**, **Slowest path** | the gates that limit the clock; which unit holds them |
| Adder choice | **Hardware**, **Carry-select adder** off (it is on when the computer starts) | fewer gates and transistors in the board facts, a lower clock limit in the note |
| Fan-out | go to `u1/core/special/reset_buffer` | the lesson tells why one reset flip-flop reading 383 inputs held the clock down |
| Engines agree | run the same program on **Fast engine only** and on **Every gate**, and compare cycles per instruction in **Performance** | the timing model of the fast engine and the gates give nearly the same figure; see [../simulator/engines.md](../simulator/engines.md) |
| Hazards at the gates | Processor view, **Follow this instruction** on a load followed by its user | the tab **The way of ...** lists what happened to each, and **Control lines** lists every control line with its value |
| Carry chain | logic analyser, **An addition runs through the carry chain** | several carries in a row that are not 0 |
| Verilog | see [../hardware/verilog.md](../hardware/verilog.md) | the processor exported for other tools |
| Write your own | `tern` command line, [../simulator/command-line.md](../simulator/command-line.md); [../hardware/describing-circuits.md](../hardware/describing-circuits.md) | new circuits in C# |

## Ternary logic

Ternary is not only a different counting base. Things that are easier here:

| Idea | Where to see it |
|---|---|
| a sign is a trit, so one comparison gives less, equal or greater | the lesson **One instruction at a time**: after `CMP A, B` the flag S is `-`, `0` or `+`; `BR3` branches three ways; in Tern C the statement is `branch` |
| rounding is truncation | **Counting with three digits** |
| three states for a predictor entry fit exactly | **Guessing the way** |
| selecting one of three | the Lab: build a selector from detectors; the exercise **SUM out of selectors** |
| the cost | **Is ternary better?**: fewer wires, more transistors, less margin against noise. The lesson names three people who tried: Fowler, the team of the Setun and Knuth's remark |

Discussion question: a ternary inverter takes more transistors than a binary one. Where does the extra information per wire pay off, and where does it not?

## What the app does not do

State this to students early: the model is at switch level, not analog; RAM, ROM, disk, video, keyboard and mouse, the sound and system chip, the shared folder behind the host bridge, the part of the clock chip that brings the real time, the serial socket (j9), the frame memory and socket (j7) of the network are behaviour, not transistors; so are the cache banks (23 such parts in all, listed in [../hardware/board.md](../hardware/board.md)); and at a fast clock only some moments are computed by the gates. The line at the bottom of the page says which. See the README, section "What is simulated, and how".
