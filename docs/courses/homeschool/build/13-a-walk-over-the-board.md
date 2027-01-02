# Unit 13: A walk over the board

**Level:** School (11 to 14).
**Time:** about 55 minutes, then 20 minutes for the worksheet.
**You need:** the machine running, and a free hand to point at the screen.
**You will have:** a teenager who can name the main chips of the TERN-1, say who talks to whom, and see a program as it uses them.

```mermaid
flowchart LR
    CPU[U1 processor T18] --> BUS[the bus]
    BUS --> RAM[RAM banks]
    BUS --> ROM[U7 ROM]
    BUS --> VID[U8 video]
    BUS --> DSK[U12 disk]
    BUS --> KEY[U11 keyboard and mouse]
    TIM[U10 timer] --> IRQ[interrupt controllers]
    IRQ --> CPU
```

*Figure 1: The board in one picture. Everything talks over the bus; the interrupt controller lets chips ask the processor for attention.*

## The aim

A computer is a **board of chips**. This unit opens the lid. It names the chips, and shows that the program you wrote in unit 9 uses them without your noticing.

## What to say and do

1. Open the page, section **Computer**. The right half shows the **Circuits**: the board. Click **Board** if it is not on.
2. Do the lesson **A walk over the board** (section Lessons, track *How the computer works*): "The parts", "Where, what and how", "Three trytes at a time" and "Slow enough to see".
3. Name the chips. The board has positions U1 to U27. The ones to know:

   | Chip | What it is | Think of it as |
   |---|---|---|
   | U1 | the **T18 processor** | the brain: it does the instructions |
   | U4 to U6, U20 to U22 | **RAM** banks | the memory in which programs and numbers live |
   | U7 | **ROM** | a memory that only reads: the first program that runs |
   | U8 | **video** controller | turns video memory into a picture |
   | U9 and U24 | **interrupt controllers** | collect "I need attention" calls |
   | U10 | **timer** | a clock that interrupts every so often |
   | U11 | **keyboard and mouse** port | what you type arrives here |
   | U12 | **disk** controller | files |
   | U19 | **block mover** | copies memory by itself |
   | U25 | **math chip** | floating-point numbers |
   | U26 | **bus watcher** | counts what goes over the bus, and sees who writes where |
   | U27 | **binary coprocessor** | calculates the way other computers do, with 0 and 1 |

   (The whole table is in [board.md](../../../hardware/board.md).)
4. Ask: "When you typed `CALC 2 + 2` which chips did you use?" The keyboard (U11), the processor (U1), the RAM, the video (U8) for the answer. Maybe the disk (U12) to load `CALC`.
**5.** Look at the machine from **inside** with two commands:

```text
C:\>VER
TernDOS 1.0 on a TERN-1: T18 processor, 18-trit words, balanced ternary
C:\>PS
  Pid Parent Screen State      Address     Size   CPU time  Name
    0      0      1 ready            0        0       0.05  IDLE
    1      0      1 sleeping         0        0       0.30  SYSTEM
    2      1      1 waiting     741766    54756       0.14  COMMAND
    3      1      2 sleeping    686362    54751       0.00  COMMAND
    4      1      3 sleeping    630958    54751       0.01  COMMAND
    5      2      1 running     618565    12355       0.03  PS
C:\>
```

`VER` names the system. `PS` lists the **processes**: programs that are alive. `IDLE` and `SYSTEM` are the system's own. Three `COMMAND` programs are the three screens (Alt+F1, F2, F3). The `PS` program that you just typed is the one `running`. The others are asleep, because nobody typed there.
6. Ask your teenager to start a long program, for instance `LOCKS`, in one screen and `PS` in another. (Switch screens with Alt+F2.)

> **Compare with binary.** The board of a binary computer has the same chips under the same names; the difference is not in the layout but inside every chip, which holds trits instead of bits. This board is **simulated**: the whole thing is a program, down to every transistor (about 450,000 of them). Real chips are much more complicated than these.

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| Too many views in the page | The page can show eight levels | Start with the rail on the left: click **Board** |
| Confusing U numbers | They are only names | Make a card for the five main chips |
| "Where is the hard disk?" | It is not a chip | It is a file of your computer, which U12 reads |

## How to see that it was understood

Ask your teenager to draw the board from memory with six chips and arrows, and to tell what happens when you press a key. Key → U11 → a request to the interrupt controller → the processor reads the key → the program does something → U8 shows it.

**Next:** [worksheet 13](13-a-walk-over-the-board-worksheet.md), then [unit 14](14-one-instruction-at-a-time.md).
