# DIAG, the self test

`DIAG` tests the computer from inside, with the instructions and ports that every program has. The commands are in [shell.md](shell.md) and in `HELP DIAG`; the window is described in [win.md](win.md). This page says what the tests look at, what they cannot see, and how to add one.

## The tests

`DIAG /L` prints this list from the program itself. A `*` marks the tests of the quick run, `DIAG /Q`.

| Group | Tests |
|---|---|
| Processor | arithmetic, logic, multiply and divide, jumps, loads and stores, special registers, traps and modes, page map, exchange by threads, pipeline and caches |
| Memory | RAM three times (every trit, addresses, march), upper RAM, ROM, video memory |
| Picture | registers of the video chip, two pictures to look at, page flip |
| Board | both interrupt chips and the timer, counters, pins, wires on the header, block mover, disk four times, drive H, clock twice, secret numbers, keyboard and mouse, sound, serial port, network, math chip, binary coprocessor |

- **Every instruction runs alone** between two pictures of all registers (`os/bin/diag/step.asm`), in every form it has. So a register that should have stayed as it was is checked as well. A PC test compares this with the list of the assembler and fails when a form is not covered.
- **March** walks over free RAM six times, twice backwards. Each walk wants to find what the last one left and writes something else. Then 27 trytes whose addresses differ in one trit are written at once.
- **Page map** needs no real virtual memory: it enters pages into the guard by hand, for one instruction, and looks where a load, a store or a jump ends up.
- **Exchange by threads** lets three threads swap four numbers through one cell. If SWP could be interrupted between reading and writing, a number would get lost sooner or later. A run without an error is therefore strong evidence and no proof.
- **Second interrupt chip** rings line 10 with the block mover, line 9 with the alarm and line 2 with an order that the disk refuses, and looks who wins.
- **Disk, orders and limits** sends fourteen wrong orders. None of them could write anywhere if the chip took it for a right one. It writes a sector directly, but only one that belongs to a file of its own.

- **Disk, copies by itself** gives the disk controller its order 3. It writes six sectors into a file of its own, reads them back without the file system, and goes on only when all six lie in a row. Then it copies two of them inside the file, looks at all six, and asks for two copies that would write over their own source. The chip must refuse both and change nothing.
- **Math chip** gives U25 the same numbers as the library functions that work without it, and compares the results trit by trit: twelve edge cases with each other, then numbers of all sizes. It also looks at STATUS after results that do not fit, and at interrupt line 11. An empty socket is no error. The test is left out then, and says why.
- **Binary coprocessor** gives U27 numbers of all sizes and compares with the functions of `binary.h` that calculate by themselves. Products and quotients check each other: quotient times divisor and the rest give the first number again. At the end come eight bytes whose CRC-32 is known.

## What it changes

Everything goes back to what it was. The clock is set to other times for a few milliseconds, in a full run twice for about a second; other programs that ask for the time then get a wrong one. A clock that was set by hand can lose up to a second. While WHEEL and EVENTS are read, one movement of the mouse can get lost.

## What it cannot see

- **The wires of the monitor and of the loudspeaker.** No port reads them. "Pictures on the screen" reads the video memory back, and the rest is for your eyes and ears; a single run asks whether you hear a tone.
- **The change of a picture in the middle of a frame.** A program cannot read where the beam is. "Page flip" checks that START changes, that the right picture is on show, and that the times between two changes fit whole frames.
- **Lines 12 to 17** have no device. The test sees only that they are quiet.
- **Whether secret numbers can be guessed.** It sees only that every trit takes all three levels about equally often.
- **The far end of a cable.** The serial port listens to itself inside the chip. With a network cable plugged in, the network test only looks, because the other computers would hear it.
- **Itself.** Code that does the testing lies in RAM and runs on the processor under test. A broken machine can also just stop.

## A test for a new chip

**A test only does what is harmless even if the chip misunderstands it.** Wrong orders are the dangerous ones: a newer chip may know an order that was wrong before. In December 2026 this happened with order 3 of the disk.

1. Write `void test_name(void)` in `os/bin/diag/chips.c`. It calls `note()` when all is well, `fail()` with what came and what should have come, or `skip()` when the chip is not there.
2. Add the prototype at the end of `diag.h`.
3. Add a line to the table in `main.c`: group, `QUICK`, `ASKS` or 0, the name (26 characters at most) and what it does (48 at most).

`DIAG /L`, the table after several rounds and the window follow from the table. Two PC tests need a new number or name: `Tests` in `DiagTests.cs`, and the list in `BootTests.cs` if the test shall run on the gates.
