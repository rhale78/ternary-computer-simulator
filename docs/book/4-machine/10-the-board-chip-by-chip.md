# 10. The board, chip by chip

**Level:** College (the first part is School).
**You need:** chapters 6 and 7.
**You will have:** a map of the whole computer: twenty-seven chips, what each one is for, how they are wired, which ones are made of gates and which are simulated by behaviour, and where to look for each pin.

## The simple story

The processor is only one chip. A computer needs memory to remember, a clock to keep time, a way to read the keyboard and show a picture, and something to talk to the outside. The TERN-1 puts all of this on one **board**, with twenty-seven chips called U1 to U27 (U for "unit") and a few passive parts.

Look at the drawing first. It is made from the design (the boxes are placed by hand, the taps are read from the netlist):

![The board with its buses](schematics/board.svg)

Six **buses** (shared wires) run across it. A bus is a road that every chip can drive onto; at any moment only one chip speaks, the others listen. Chapter 11 shows how they take turns.

## The twenty-seven chips

| Ref | What it is | Made of | Job in one line |
|---|---|---|---|
| U1 | **T18 processor** | gates (5,251<!--=u1.bare-->; 6,091<!--=u1.fast.bare--> with carry-select adders) | runs the program |
| U2 | system controller | gates (84<!--=u2.bare-->) | turns the crystal into the clock, makes the reset, picks which device is addressed |
| U3 | memory controller | gates (308<!--=u3.bare-->) | one bus transaction becomes three trytes in three RAM banks |
| U4, U5, U6 | RAM banks | macro, or gates | 531,441 trytes each: 1,594,323 trytes of RAM in all |
| U7 | ROM | macro, or gates | 19,683 trytes of fixed program: the BIOS |
| U8 | video controller | macro, or gates | 177,147 trytes of picture memory and 9 ports |
| U9 | interrupt controller | gates (152<!--=u9.bare-->) | nine lines in, one request and a vector number out |
| U10 | interval timer | gates (211<!--=u10.bare-->) | an 18-trit counter that ticks at an exact period |
| U11 | keyboard and mouse | gates (502<!--=u11.bare-->) | key and pointer events; your real keyboard is the one macro in it |
| U12 | disk controller | gates (1,320<!--=u12.bare-->) | sectors of a disk, moved over the bus by the chip itself, and copied on the disk |
| U13 | host bridge | gates (59<!--=u13.bare-->) | files on the real computer under the simulator |
| U14 | sound, system port | gates (1,831<!--=u14.bare-->) | sound, debug port, random numbers |
| U15 | serial port | gates (343<!--=u15.bare-->) | one wire out, one wire in |
| U16 | network controller | gates (540<!--=u16.bare-->) | whole frames between RAM and a network |
| U17 | counters | gates (786<!--=u17.bare-->) | three counters that measure and make pulses |
| U18 | pins | gates (369<!--=u18.bare-->) | 18 pins that a program can set and read |
| U19 | block mover | gates (763<!--=u19.bare-->) | copies, fills and searches memory without the processor (DMA) |
| U20, U21, U22 | upper RAM banks | macro, or gates | 1,594,323 trytes each: 4,782,969 trytes of upper RAM in all |
| U23 | clock and calendar | gates (607<!--=u23.bare-->) | date, time and an alarm |
| U24 | second interrupt controller | gates (152<!--=u24.bare-->) | nine more lines, 9 to 17: the clock alarm, the end of a block move, the math chip |
| U25 | math chip | gates (949<!--=u25.bare-->) | numbers with a point: add, subtract, multiply, divide |
| U27 | binary coprocessor | gates (1,662<!--=u27.bare-->) | calculates with 32 bits, as other computers do, and makes checksums |
| U26 | bus watcher | gates (1,424<!--=u26.bare-->) | reads along on the bus: counts transfers, and calls when somebody touches a certain place in memory |

The gate counts are the ones that the design reports for the board with carry-select adders (the board the web page starts with); bus drivers are not counted in them. Only U1 is different with ripple adders, and the number given first is that one: the whole board has 17,349<!--=board.gates--> gates, 3,360<!--=board.flops--> flip-flops and 449,615<!--=board.transistors--> transistors, and 18,189<!--=fast.gates--> gates and 470,255<!--=fast.transistors--> transistors with carry-select adders.

A **macro** is a part that the simulator runs as ordinary code instead of gate by gate; it is the only way to simulate 6.4 million trytes of RAM without 57 million cells. The board has 24 macros: the six cache banks inside U1, the three RAM chips, the three upper RAM chips, the ROM, the video controller, and then the parts that are really the outside world: your keyboard and mouse (and the queue of their keys) in U11, the disk (`platter`) in U12, the folder on the real computer in U13, the random numbers and the log in U14, the frame memory of U16, the clock of the real computer in U23, the two sockets of the serial and network cables and the pin header J10. Everything else is made of the gate cells of chapters 2 and 3, and drawn at gate level by `tern export verilog`.

Until 2026-12-26 the keyboard, disk and system chips were macros as a whole, and so were the memory chips and the video controller in every build. Now only the outside is a macro there. With the switch **Video: every gate** on the Hardware page the RAM, the ROM and the video controller become circuits, too, and only the arrays of their cells stay numbers. The price is time: the board then needs 195.0 ns, and the crystal of 200 ns leaves only 2.5 % ([video.md](../../hardware/video.md)).

> **And in binary?** A real board has the same split. The processor, the controllers and the glue are logic; the RAM is a separate chip of billions of cells that nobody draws gate by gate. The simulator also keeps the outside world as code, because a keyboard, a disk file and a network cable are not circuits. Binary has nothing that makes this part easier: one RAM chip of 531,441 trytes has 4.8 million cells whichever base a cell uses.

## Chip by chip

For every chip there is a picture made from the netlist (inputs on the left, outputs on the right) and a table of pins in chapter 13. Here is what to know about each.

### U1: the T18

![U1, block level](schematics/chip-u1-t18.svg)

The processor of chapters 6 and 7. Its pins: the address bus A (18 trits out), the data bus D (27 trits, in and out), RW, SIZE, SPACE (the three transaction trits), READY (in), the interrupt request IRQ and its vector VEC (4 trits), HOLD and HLDA (the DMA handshake), STOP and STOPPED (the same for a debugger), LENT (somebody else has the bus), CFG (5 trits from the switches), CFLUSH, RST, CLK and the outputs HALTED and RETIRE (for the lamps and the instruction counter).

### U2: the system controller

![U2](schematics/chip-u2-system-controller.svg)

Three jobs. **Clock:** the 5.000 MHz crystal x1 and one STI inverter make a sine wave at XI; a ternary buffer with two thresholds cuts it into −, 0, +, 0 (chapter 4). **Reset:** the button sw3 drives RST to +; two flip-flops in a row make RESET stay + for two more cycles after the release, so every chip sees it end in the same cycle. **Port decoding:** a port number is 9k + r; the decoder checks that the upper trits are 0 (one more trit, trit 5, tells the chips from k = 14 on from the others) and wakes the chip whose k matches with one of the `SEL_*` lines (see the table in chapter 11).

The measured limit of the clock is 189.1<!--=board.ns--> ns (5.29<!--=board.mhz--> MHz) with ripple adders and 152.5<!--=fast.ns--> ns (6.56<!--=fast.mhz--> MHz) with carry-select adders, so the 5 MHz crystal leaves a margin of 7 % even for the slower board ([timing.md](../../hardware/timing.md)). U2 also puts out the signal that tells the processor to forget its caches, when another chip has written into memory.

### U3: the memory controller

![U3](schematics/chip-u3-memory-controller.svg)

One transaction of the processor is turned into work for three RAM banks at once. The address is written 3 × row + t, where t is the lowest trit. Bank − holds the addresses with t = −1, bank 0 with t = 0, bank + with t = +1. Three trytes in a row (A, A+1, A+2) always lie in three different banks, so one transaction moves all three, whatever the alignment. Binary machines with 2 or 4 banks pay a second trip for misaligned addresses. One incrementer makes row + 1 and one MUX3 per bank picks row or row + 1; the data is rotated into place by one row of selectors per direction. U3 also reads the **memory map** off the address (chips 4 to 6: RAM; 7: ROM; 8: video; 20 to 22: upper RAM) and holds the **wait-state counter** (chapter 11).

| Trit 14, trit 13 of the address | Region | Centre | Size |
|---|---|---|---|
| 0, 0 | RAM | 0 | 3¹³ = 1,594,323 trytes (3 banks of 3¹²) |
| 0, − | ROM | −1,594,323 | 3⁹ = 19,683 trytes |
| 0, + | video memory | +1,594,323 | 3¹¹ = 177,147 trytes |
| +, any | upper RAM | +4,782,969 | 3¹⁴ = 4,782,969 trytes (3 banks of 3¹³) |

Unmapped reads give 0, unmapped writes and writes to ROM are ignored; the processor starts at the centre of the ROM. By convention the kernel uses negative RAM, programs positive RAM, and address 0 is never handed out, so a NULL pointer stays invalid.

### U4, U5, U6: RAM

![One RAM bank](schematics/chip-u4-u6-ram-bank.svg)

Three identical chips: bank − (U4), 0 (U5), + (U6). In the quick build each is a macro; with every gate it is a **memory cell with a decoder**: two address trits raise one of nine wires, the lines and columns pick one cell of the array out of 531,441, and only the array itself is a number. A gate for every tryte that looked at all twelve address trits would be far larger than the cells, so the address is cut into pieces ([video.md](../../hardware/video.md#inside-a-memory-chip)). Each has 12 trits of row address, a SELECT, READ and WRITE and a 9-trit tryte in and out.

### U20, U21, U22: the upper RAM

![One bank of the upper RAM](schematics/chip-u20-u22-upper-ram-bank.svg)

The same three times more: one more trit of row address, so three times as many trytes in each chip. The chips came on 2026-12-26, for programs that do not fit into the RAM. In the wiring only two things were new: U3 looks at trit 14 of the address before it looks at trit 13, and a 13th wire goes to the rows. The caches of the processor keep it like the RAM, so a program is as fast there as anywhere. That was not always so: until 2027-01-01 the **small** caches were the standard. Their entries remember 14 trits of an address, and those cannot tell the upper RAM apart. So every access there goes over the bus, and a program is 1.8 to 2.7 times slower. You can still build them in and see it ([chapter 7](07-hazards-caches-guard-traps.md#small-and-large-caches)).

### U7: ROM

![U7](schematics/chip-u7-rom.svg)

19,683 trytes. It holds the first program that the processor runs after a reset (the BIOS, Part 5).

### U8: video controller

![U8](schematics/chip-u8-video.svg)

177,147 trytes of picture memory plus 9 ports (eight are in use: MODE, START, CURSOR, SHAPE, FRAME, PALETTE INDEX, PALETTE DATA, BORDER) and the pins that carry the picture to the monitor connector j5. It is a macro in the quick build, and a circuit with every gate: counters that follow the beam, a fetch that reads the picture memory, and a part that turns trits into dots. The beam is explained in chapter 12.

### U9: interrupt controller

![U9](schematics/chip-u9-interrupt-controller.svg)

Nine lines, nine trits in a tryte: trit i of a port belongs to line i. Per line, a latch PENDING and a flip-flop ENABLED (gate picture: [gate-interrupt-line.svg](schematics/gate-interrupt-line.svg)). Details in chapter 11. Nine lines were soon too few: see U24.

### U10: timer

![U10](schematics/chip-u10-timer.svg)

An 18-trit down-counter that counts once per clock cycle, with COUNT (port 18), RELOAD (19) and CONTROL (20). It ticks line 0 with period RELOAD exactly and no drift. Counting down needs no comparison: the end is where the sign changes.

### U11, U12 and U14: circuits with an outside

![U11](schematics/chip-u11-keyboard-mouse.svg) ![U12](schematics/chip-u12-disk.svg)

![U14](schematics/chip-u14-system-port.svg)

Keyboard and mouse (U11, ports 27 to 29 and 34 to 40, lines 1 and 3), the disk (U12, ports 53 to 58, line 2) and the system port (U14: sound at 81 to 84, system at 97 to 103). Until 2026-12-26 these three were macros, and the hardware pages said nothing about their insides. Now they are gates, with one macro each for what no circuit can be: `keys` (your real keyboard and mouse), `platter` (the disk, which is a file on your computer) and `outside` (true chance, the clock speed you chose, the log of the host). The contract is `docs/spec/02-machine.md`, and the pages [keyboard-and-mouse.md](../../hardware/keyboard-and-mouse.md), [disk.md](../../hardware/disk.md) and [sound-and-system.md](../../hardware/sound-and-system.md) show the parts.

The disk is now one of the big chips of the board (1,320<!--=u12.bare--> gates), and nearly two thirds of them only say no: a wrong order is refused before it has touched anything. It also moves the trytes itself. A program says which sectors and which place in RAM, and the chip takes the bus (chapter 11), moves 27 times three trytes, lets the processor have it for a while, and goes on. A sector takes about 1,470 cycles, which is 0.29 ms, or 811 when the processor sleeps meanwhile and needs no pause; a real disk would also move a head and wait for the sector to come round, and this one does not. Command 3 **copies on the disk**: the sector goes into the buffer of the drive and out again to its new place, and no tryte goes over the bus.

> **And in binary?** Real disk controllers did this long ago. The first PCs had a DMA chip that moved the bytes while the processor went on, and today every disk has its own small processor. The copy on the disk has a real cousin, too: a copy inside an SSD, or the "offloaded data transfer" that some network storage offers, moves data without it passing the computer. Nothing in it is ternary. What is the same everywhere is the price: the controller needs many gates for the questions "can this order work?".

### U13: the host bridge

![U13](schematics/chip-u13-host-bridge.svg)

The way to files on the real computer, and the smallest chip with a register of its own: 19 flip-flops. A program writes the address of a request block to port 64 and then the word 1 to port 63. The detector `order` looks at all 18 trits of that word, because only 1 is an order. It starts the part `folder`, which is the one macro in the chip, and empties the caches; one cycle later the flip-flop `done` pulses line 4. A good chip to begin with, because all of it fits into one drawing. More in [host-bridge.md](../../hardware/host-bridge.md).

### U15 to U19: gate-level devices

![U15](schematics/chip-u15-serial.svg) ![U16](schematics/chip-u16-network.svg)

![U17](schematics/chip-u17-counters.svg) ![U18](schematics/chip-u18-pins.svg)

![U19](schematics/chip-u19-block-mover.svg)

Serial port, network controller, counters, pins and block mover. Chapters 11 and 12 explain how each works. The block mover U19 can also ring when it has finished (line 10 of U24), if the program asks for that in trit 3 (the fourth trit) of its CONTROL port.

### U23: the clock

![U23](schematics/chip-u23-clock.svg)

It divides the clock of the board by 5,000,000 and counts seconds, minutes, hours, days, weekdays, months and years (ports 69 to 76), each with a carry to the next. A table in gates knows the lengths of the months. Port 68 has five switches in one word: + turns one on, - off, and 0 leaves it alone. One alarm compares date and time as one number of 29 trits. When it rings, the chip holds line 9 (of U24) up until the program turns the alarm off, and the processor takes an interrupt. Until 2026-12-26 no line was free for it, and the kernel had to look once a second.

A real clock chip has a crystal and a battery of its own. Here the simulator plays them: the part `receiver` brings the time of your computer. All of it is in [clock.md](../../hardware/clock.md).

### U24: the second interrupt controller

![U9 and U24](schematics/chip-u9-interrupt-controller.svg)

The same design as U9, a second copy. The processor has one wire IRQ and a vector number, and U9 had nine lines, all taken. U24 has nine more, numbered 9 to 17, with the vectors −19 to −27, and its ports 126 to 128 mean the same as the ports 9 to 11 of U9. Where both ask at once, U9 wins, and among lines the lowest wins. Today four lines are used: **9** is the alarm of the clock U23 (it stays while the alarm rings), **10** is the end of a block move of U19, **11** is the math chip U25. Lines 12 to 17 are wired to nothing and read 0. Chapter 11 shows how the two controllers take turns.

> **And in binary?** The PC did the same in 1984: the AT added a second 8259 interrupt controller behind the first one, for lines 8 to 15. Today's PCs have the APIC, which has hundreds of lines and sends them to several processors. Ternary changes nothing here. The reason is only that nine lines are the width of a tryte.

### U25: the math chip

![U25](schematics/chip-u25-math.svg)

A processor of whole numbers can calculate with a point, too, but it needs a small program for every `+` (the program is `os/lib/float.c`). U25 does it in gates, as the coprocessor sockets of the 1980s did: write the numbers to A and B, an order to COMMAND, wait until STATUS is no longer above 0, read RESULT. Ports 144 to 148, line 11. It has one adder and one shifter and uses them again and again: a sum takes 4 cycles, a product 16, a quotient 34. It has 949 gates and 108 flip-flops, and it gives, trit for trit, the same answers as the program. The switch sw4 takes it out of its socket: then the ports read 0 and a program that asks sees that no chip is there. More in [math-chip.md](../../hardware/math-chip.md). The speed-up is measured by the sample `FLOATS /T` (Part 3, [samples](../3-programming/samples.md)).

> **And in binary?** The 8087 of 1980 was the same idea in a socket, and it was a chip about as big as the processor. Today the floating point unit sits inside the processor and handles several numbers at once. The one thing that a ternary chip must do differently is rounding: a balanced number is rounded by cutting off, and no tie ever has to be settled (chapter 6 of Part 6).

### U27: the binary coprocessor

![U27](schematics/chip-u27-binary.svg)

The one chip of this board that thinks in binary. Its registers hold only − and +, for 0 and 1, and it calculates with 32 of them: and, or, exclusive or, sums, products, quotients, shifts. Write a ternary number to its port and it becomes binary in 18 steps, one for each trit; ask for it and it comes back in 32, one for each bit. The port BYTES takes two bytes of a file and puts them into a CRC-32, the checksum of ZIP and PNG files.

One thing in there is better in ternary, even for binary numbers: the carry. Two bits stop a carry, make one or pass it on. Those are three answers, so one trit says it all, where a binary chip needs two wires ([binary-chip.md](../../hardware/binary-chip.md)).

### U26: the bus watcher

![U26](schematics/chip-u26-watch.svg)

This chip does nothing with the bus. It only reads along, and that is enough for two jobs. It **counts**: instructions, fetches, loads, stores, cycles of waiting and of sleep. And it **watches** three places in memory. When a transfer touches one of them, line 12 calls the processor. Ports 149 to 156. A bug that writes into the wrong place is hard to find, because the damage shows only later, somewhere else. U26 tells who it was, also when it was the disk controller. The sample `CULPRIT.C` shows it, the command `PERF` shows the counters, and [its own page](../../hardware/watch-chip.md) tells how it is built.

> **And in binary?** The 80386 of 1985 got four registers for this, DR0 to DR3, inside the processor. There they see what the caches answer, too, and stop right behind the instruction. But they do not notice what other chips write. For each address the 80386 needs two bits to say "write" or "read and write", and one pattern has no meaning. Here one trit says read, write or both.

## The passive parts

| Ref | Part | Job |
|---|---|---|
| x1 | crystal, 5.000 MHz | clock source (c1, c2 load it; r1 is the feedback resistor) |
| sw1 | 5 switches, 3 positions each | CFG: the five processor features (chapter 7) |
| sw2 | 2 switches, 3 positions | wait states W |
| sw3 | push button | reset (r2 pulls the line to −5 V; c3 debounces it) |
| sw4 | 1 switch, 2 positions | the power of U25: + the math chip is there, − its socket is empty |
| j1 | 4-pin DIN | power in: +9 V, 0, −9 V |
| vr1, vr2 | 7805, 7905 | the +5 V and −5 V rails |
| d1, d2, d3 | lamps | power (green), disk (red), halted (red) |
| j5 | 11-pin DIN | monitor: RED, GREEN, BLUE (3 trits each), SYNC |
| j7 | network socket | TX, RX, carrier wires, station number |
| j9 | serial socket | TX, RX, SENSE |
| j10 | 24 pins | the 18 pins of U18 and OUT/IN of the three counters |
| rn1 to rn6 | resistor networks | pull the data wires to 0 V so that an empty address reads as 0 |

Regulators and connectors are parts with names and values; they are not simulated electrically. Two 100 nF capacitors per chip decouple the supplies.

## Which wires go where

The wire picture below was generated from the elaborated netlist: each row is a net that is shared by several chips (a bus wire or a control wire), each column a chip.

![Shared nets and the chips they touch](schematics/board-wires.svg)

## Try it

1. Open the simulator's view of the board (Part 2) and click a chip. The same hierarchy of names appears: `u1/core/execute/alu`.
2. Run `tern export verilog TERN1 -o folder` and open `TERN1.v`. Find the instance `u3` and list its ports; they are the pins in chapter 13.

## Exercises

1. Which chips are connected to the interrupt controllers U9 and U24, and on which line? (Use the table of chapter 11.)
2. At which address does the processor start after a reset? Write the number as a power of three. Which region is that?
3. Why does U3 have three banks and not two or four? What goes wrong with an address that is "misaligned" in a binary memory?
4. (College) U2 decodes ports: port = 9k + r. For port 108, which k and r? Which chip answers?
5. (College) Which chips of the board are made of gates and which are macros? (Use the table.)
6. (College) Why do rn1 to rn6 pull the data wires to 0 V instead of to +5 V?

## Answers

1. Line 0: U10 timer; 1: U11 keyboard; 2: U12 disk; 3: U11 mouse; 4: U13 host bridge; 5: U15 serial; 6: U16 network; 7: U17 counters; 8: U18 pins. On U24: 9: U23 clock alarm; 10: U19 block mover finished; 11: U25 math chip; 12: U26 bus watcher. Lines 13 to 17 are free.
2. At the centre of the ROM: −1,594,323 = −3¹³. The ROM covers this centre ± 9,841.
3. Three trytes (an instruction fetch of up to 3 trytes, or a word and a bit more) at consecutive addresses always differ in the lowest trit, and so lie in the three different banks. In a binary memory with 2 or 4 banks, three bytes that start at an odd place straddle a boundary and need a second trip.
4. 108 = 9 × 12 + 0: k = 12, r = 0. The network controller U16 (its registers are ports 106 to 112; r = 0 is port 108, COMMAND).
5. Made of gates: U1, U2, U3, U9 to U19 and U23 to U27 (19 chips). Macros in the quick build: U4 to U8 and U20 to U22 (8 chips), and in each of U11, U12, U13, U14, U16 and U23 one part that stands for the outside world. With every gate U4 to U8 and U20 to U22 are circuits, too, except for their arrays of cells.
6. 0 V is the middle value: a wire that nobody drives reads as the trit 0, which is "nothing" for the memory ("an empty address reads as 0"). Pulling to +5 V would make every empty address read as the trit +.
