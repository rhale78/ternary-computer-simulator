# 13. Pin tables of the twenty-seven chips

**Level:** College (reference).
**You need:** chapters 10 to 12.
**You will have:** every pin of every chip of the board with its direction, its width and a sentence about what it does, for looking things up.

## How this chapter was made

The tables were **printed**, not typed: `tools/book-schematics/tables.mjs pins` reads the structural Verilog of `tern export verilog TERN1` (the files of the elaborated board) and prints one table per chip module. The pin names and the sentences are the ones of the design itself: they are the same words that the web page shows when you point at a pin of a chip. Widths are in **trits** (the Verilog uses two bits per trit, so a 27-trit bus is `[53:0]` there). "only - and +" means the wire is a two-level wire that never rests at 0. "in/out" means the wire is shared (tri-state).

Where a module serves several chips, the heading says so: U9 and U24 are the same module, and so are U4, U5 and U6.

Reading the tables: a pin with width 18 named `A` is the address; `D` of 27 trits is the data bus; `SEL_*` are the device selects of U2 (chapter 11); `ROW0` to `ROW2` are the row addresses that U3 hands to the three banks (chapter 10). The pin `POWER` of U25, the math chip, comes from the switch SW4: at - the chip is as good as pulled out of its socket.

To regenerate: `tern export verilog TERN1 -o artifacts/book-schematics/verilog`, then `node tools/book-schematics/tables.mjs pins artifacts/book-schematics`.

## The tables

### U1: module `T18`

| Pin | Direction | Trits | What it does |
|---|---|---|---|
| READY | in | 1 | + in the last cycle of a bus transaction. The clock edge that ends this cycle takes the data. U3 drives it, after the wait states. (only - and +) |
| IRQ | in | 1 | Interrupt request, from U9: + when an enabled line waits. The processor takes it between two instructions if its flag I is +. (only - and +) |
| VEC | in | 4 | The vector number of the interrupt, from U9. It counts only while IRQ is +. |
| HOLD | in | 1 | + asks for the bus. It comes from U12, U16 or U19. The program goes on as long as its caches have what it needs. (only - and +) |
| STOP | in | 1 | + asks the processor to stop between two instructions. It comes from the debug connector J2. (only - and +) |
| CFLUSH | in | 1 | + empties both caches at the next clock edge, because the host bridge may have written anywhere. U2 drives it. (only - and +) |
| CDROP | in | 1 | + while another chip writes over the bus. The caches drop what they have of the trytes at A. U2 drives it. (only - and +) |
| CFG | in | 5 | Five switches of the board, copied into the register CFG during a reset: pipelining, forwarding, prediction, instruction cache, data cache. |
| D | in/out | 27 | The data wires of the bus, three trytes. The processor drives them only while RW is -, and reads them otherwise. |
| A | in/out | 18 | The address on the bus: a place in memory or the number of a port. The processor lets go of it while HLDA is +, and reads along what another chip writes. |
| SIZE | in/out | 1 | How much moves at once: - one tryte, 0 a word, + three trytes. While another chip writes, it tells the bus listener how much to drop. |
| RST | in | 1 | Reset, from U2. At + every register goes back to its first value with the next clock edge. - is normal work. (only - and +) |
| RW | out | 1 | The direction on the bus: + read, - write, 0 nothing is going on. The leader of the bus drives it, which is mostly the processor. |
| SPACE | out | 1 | What the address means: + a place in memory, - the number of a port. The processor drives it. (only - and +) |
| CODE | out | 1 | + while the processor reads an instruction. For a load or a store it is -. The Z80 had such a pin, too, and called it M1. (only - and +) |
| HLDA | out | 1 | + when the processor has let go of A, RW and SIZE, so that another chip can drive them. It answers HOLD, as soon as no transaction is under way. (only - and +) |
| STOPPED | out | 1 | + when the pipeline is empty and nothing moves on the bus. It answers STOP. (only - and +) |
| LENT | out | 1 | + while the processor does not use the bus itself: another chip has it, or the debug connector has stopped everything. (only - and +) |
| HALTED | out | 1 | + while the processor sleeps after HLT. It lights the lamp D3. An interrupt wakes it. (only - and +) |
| RETIRE | out | 1 | + in every cycle in which an instruction finishes. Counting them gives the number of instructions done. (only - and +) |
| CLK | in | 1 | The clock, 5 million cycles a second, made by U2. It steps through -, 0, +, 0. Every flip-flop takes its new value on the way to +. |

### U2: module `SystemController`

| Pin | Direction | Trits | What it does |
|---|---|---|---|
| XI | in | 1 | The wave of the crystal X1 comes in here. The simulator steps it through -, 0, +, 0. |
| BUTTON | in | 1 | The reset button SW3: + while it is pressed. A resistor pulls it to - otherwise. (only - and +) |
| A | in | 18 | The address on the bus: which place in memory, or which port. The processor drives it, or the chip that has borrowed the bus (U12, U16 or U19). |
| SPACE | in | 1 | What the address means: + a place in memory, - the number of a port. The processor drives it. (only - and +) |
| RW | in | 1 | The direction on the bus: + read, - write, 0 nothing is going on. The leader of the bus drives it, which is mostly the processor. |
| DROP_DISK | in | 1 | + while the disk controller U12 writes into memory. (only - and +) |
| FLUSH_HOST | in | 1 | + when the host bridge U13 may have written into memory. (only - and +) |
| DROP_NETWORK | in | 1 | + while the network controller U16 writes into memory. (only - and +) |
| DROP_BLOCKS | in | 1 | + while the block mover U19 writes into memory. (only - and +) |
| XO | out | 1 | The inverted wave, back to the other end of the crystal. This push keeps it swinging. |
| CLK | out | 1 | The clock for all chips of the board: -, 0, +, 0, five million times a second. Every flip-flop takes its new value on the way to +. |
| RESET | out | 1 | Reset for all chips: + while the button is pressed and for two more cycles. (only - and +) |
| SEL_PINS | out | 1 | + while the processor uses a port of the pins U18, -4 to 4. - lets the chip sleep. (only - and +) |
| SEL_INTERRUPTS | out | 1 | + while the processor uses a port of the interrupt controller U9, 5 to 13. - lets the chip sleep. (only - and +) |
| SEL_TIMER | out | 1 | + while the processor uses a port of the timer U10, 14 to 22. - lets the chip sleep. (only - and +) |
| SEL_KEYBOARD | out | 1 | + while the processor uses a port of the keyboard side of U11, 23 to 31. - lets the chip sleep. (only - and +) |
| SEL_MOUSE | out | 1 | + while the processor uses a port of the mouse side of U11, 32 to 40. - lets the chip sleep. (only - and +) |
| SEL_VIDEO | out | 1 | + while the processor uses a port of the video chip U8, 41 to 49. - lets the chip sleep. (only - and +) |
| SEL_DISK | out | 1 | + while the processor uses a port of the disk controller U12, 50 to 58. - lets the chip sleep. (only - and +) |
| SEL_HOST | out | 1 | + while the processor uses a port of the host bridge U13, 59 to 67. - lets the chip sleep. (only - and +) |
| SEL_CLOCK | out | 1 | + while the processor uses a port of the clock U23, 68 to 76. - lets the chip sleep. (only - and +) |
| SEL_SOUND | out | 1 | + while the processor uses a port of the sound side of U14, 77 to 85. - lets the chip sleep. (only - and +) |
| SEL_SERIAL | out | 1 | + while the processor uses a port of the serial port U15, 86 to 94. - lets the chip sleep. (only - and +) |
| SEL_SYSTEM | out | 1 | + while the processor uses a port of the system side of U14, 95 to 103. - lets the chip sleep. (only - and +) |
| SEL_NETWORK | out | 1 | + while the processor uses a port of the network controller U16, 104 to 112. - lets the chip sleep. (only - and +) |
| SEL_COUNTERS | out | 1 | + while the processor uses a port of the counters U17, 113 to 121. - lets the chip sleep. (only - and +) |
| SEL_BLOCKS | out | 1 | + while the processor uses a port of the block mover U19, -13 to -5. - lets the chip sleep. (only - and +) |
| SEL_INTERRUPTS2 | out | 1 | + while the processor uses a port of the second interrupt controller U24, 122 to 130. - lets the chip sleep. (only - and +) |
| SEL_MATH | out | 1 | + while the processor uses a port of the math chip U25, 140 to 148. - lets the chip sleep. (only - and +) |
| SEL_WATCH | out | 1 | + while the processor uses a port of the bus watcher U26, 149 to 157. - lets the chip sleep. (only - and +) |
| SEL_BINARY | out | 1 | + while the processor uses a port of the binary coprocessor U27, 131 to 139. - lets the chip sleep. (only - and +) |
| REG | out | 2 | A strong copy of the two lowest address trits for all chips with ports. It says which of its nine ports is meant. |
| PORT_RW | out | 1 | A strong copy of RW for all chips with ports. Without it every one of them would load the wire RW, and the memory would have to wait for that. |
| CFLUSH | out | 1 | + empties both caches of the processor: when FLUSH_HOST is +, or during a reset. (only - and +) |
| CDROP | out | 1 | + while U12, U16 or U19 writes: the caches of the processor drop the trytes at the address on the bus. (only - and +) |

### U3: module `MemoryController`

| Pin | Direction | Trits | What it does |
|---|---|---|---|
| A | in | 18 | The address on the bus: which place in memory, or which port. The processor drives it, or the chip that has borrowed the bus (U12, U16 or U19). |
| RW | in | 1 | The direction on the bus: + read, - write, 0 nothing is going on. The leader of the bus drives it, which is mostly the processor. |
| SIZE | in | 1 | How much moves at once: - one tryte, 0 a word (two trytes), + three trytes. The leader of the bus drives it. |
| SPACE | in | 1 | What the address means: + a place in memory, - the number of a port. The processor drives it. (only - and +) |
| WAITS | in | 2 | Extra cycles for each transaction, less 4: -4 means none, 4 means eight. The switches SW2 set it. |
| FROM_BANKS | in | 27 | Three trytes from the memory chips, one from each bank: -, 0 and +. A bank that is not selected gives 0. |
| D | in/out | 27 | The data wires of the bus. The chip drives them during a read of memory, with the first tryte on the lowest nine wires. |
| RST | in | 1 | Reset, from U2. At + every register goes back to its first value with the next clock edge. - is normal work. (only - and +) |
| ROW0 | out | 13 | The place inside bank - of the memory chips. |
| ROW1 | out | 13 | The place inside bank 0 of the memory chips. |
| ROW2 | out | 13 | The place inside bank + of the memory chips. |
| TO_BANKS | out | 27 | Three trytes for the memory chips, turned so that each one lies on the wires of its bank. |
| RAM | out | 3 | Wakes the RAM banks U4, U5 and U6, one wire each: + when a wanted tryte lies there. (only - and +) |
| ROM | out | 3 | Wakes the three banks of the ROM U7, one wire each: + when a wanted tryte lies there. (only - and +) |
| VIDEO | out | 3 | Wakes the three banks of the video memory in U8, one wire each: + when a wanted tryte lies there. (only - and +) |
| UPPER | out | 3 | Wakes the upper RAM banks U20, U21 and U22, one wire each: + when a wanted tryte lies there. (only - and +) |
| READ | out | 1 | + during a read of memory. The selected chips then drive their outputs. (only - and +) |
| WRITE | out | 1 | + in the last cycle of a write to memory. The selected chips store at the clock edge. (only - and +) |
| READY | out | 1 | + in the last cycle of each transaction, for memory and ports alike. This chip counts the wait states and drives it. (only - and +) |
| CLK | in | 1 | The clock, 5 million cycles a second, made by U2. It steps through -, 0, +, 0. Every flip-flop takes its new value on the way to +. |

### U4, U5, U6: module `RamBank`

| Pin | Direction | Trits | What it does |
|---|---|---|---|
| ROW | in | 12 | Which tryte of this bank: the address without its lowest trit. U3 drives it. |
| SELECT | in | 1 | + when the wanted tryte lies in this chip. At - the chip neither answers nor stores. U3 drives it. (only - and +) |
| READ | in | 1 | + during a read: the selected chip puts its tryte on Q. U3 drives it. (only - and +) |
| WRITE | in | 1 | + in the last cycle of a write: the selected chip stores D at the clock edge. U3 drives it. (only - and +) |
| D | in | 9 | The tryte to store. U3 has already turned it to the right bank. |
| Q | out | 9 | The tryte that was read. The chip drives it only while SELECT and READ are +, and lets go otherwise. |
| CLK | in | 1 | added by the export: memory blocks are not wired to the clock in the design |

### U20, U21, U22: module `UpperRamBank`

| Pin | Direction | Trits | What it does |
|---|---|---|---|
| ROW | in | 13 | Which tryte of this bank: the address without its lowest trit. U3 drives it. |
| SELECT | in | 1 | + when the wanted tryte lies in this chip. At - the chip neither answers nor stores. U3 drives it. (only - and +) |
| READ | in | 1 | + during a read: the selected chip puts its tryte on Q. U3 drives it. (only - and +) |
| WRITE | in | 1 | + in the last cycle of a write: the selected chip stores D at the clock edge. U3 drives it. (only - and +) |
| D | in | 9 | The tryte to store. U3 has already turned it to the right bank. |
| Q | out | 9 | The tryte that was read. The chip drives it only while SELECT and READ are +, and lets go otherwise. |
| CLK | in | 1 | added by the export: memory blocks are not wired to the clock in the design |

### U7: module `Rom`

| Pin | Direction | Trits | What it does |
|---|---|---|---|
| ROW0 | in | 8 | Which tryte of bank - (addresses whose lowest trit is -). U3 drives it. |
| ROW1 | in | 8 | Which tryte of bank 0 (addresses whose lowest trit is 0). U3 drives it. |
| ROW2 | in | 8 | Which tryte of bank + (addresses whose lowest trit is +). U3 drives it. |
| SELECT | in | 3 | One wire for each bank, lowest first: + when the wanted tryte lies there. U3 drives them. (only - and +) |
| READ | in | 1 | + during a read: the selected banks answer. U3 drives it. (only - and +) |
| Q0 | out | 9 | The tryte read from bank -. Driven only while it is selected and READ is +. |
| Q1 | out | 9 | The tryte read from bank 0. Driven only while it is selected and READ is +. |
| Q2 | out | 9 | The tryte read from bank +. Driven only while it is selected and READ is +. |

### U8: module `VideoController`

| Pin | Direction | Trits | What it does |
|---|---|---|---|
| ROW0 | in | 10 | Which tryte of bank - (addresses whose lowest trit is -). U3 drives it. |
| ROW1 | in | 10 | Which tryte of bank 0 (addresses whose lowest trit is 0). U3 drives it. |
| ROW2 | in | 10 | Which tryte of bank + (addresses whose lowest trit is +). U3 drives it. |
| BANK_SELECT | in | 3 | One wire for each bank of the video memory, lowest first: + when the wanted tryte lies there. U3 drives them. (only - and +) |
| READ | in | 1 | + during a read of video memory. U3 drives it. (only - and +) |
| WRITE | in | 1 | + in the last cycle of a write to video memory: the selected banks store BANK_D at the clock edge. U3 drives it. (only - and +) |
| BANK_D | in | 27 | Three trytes for the video memory, one for each bank. U3 has already turned them to the right banks. |
| Q0 | out | 9 | The tryte read from bank -. Driven only while it is selected and READ is +. |
| Q1 | out | 9 | The tryte read from bank 0. Driven only while it is selected and READ is +. |
| Q2 | out | 9 | The tryte read from bank +. Driven only while it is selected and READ is +. |
| SELECT | in | 1 | + while the processor uses a port of this chip. U2 finds that out from the address. At - the chip takes no notice of the bus. (only - and +) |
| REG | in | 2 | Which of the nine ports of this chip is meant, from -4 to 4: a copy of the two lowest address trits, made by U2. |
| RW | in | 1 | The direction on the bus: + read, - write, 0 nothing is going on. The leader of the bus drives it, which is mostly the processor. |
| READY | in | 1 | + in the last cycle of a bus transaction. The clock edge that ends this cycle takes the data. U3 drives it, after the wait states. (only - and +) |
| D | in/out | 18 | Data wires of the bus, lowest trit first. On a write the chip listens. On a read of its ports it drives them, and otherwise it lets go, and resistors pull them to 0. |
| RED | out | 3 | Red part of the dot that is drawn now, from -13 (dark) to 13 (bright). U8 drives it, the monitor shows it. |
| GREEN | out | 3 | Green part of the dot that is drawn now, from -13 (dark) to 13 (bright). U8 drives it, the monitor shows it. |
| BLUE | out | 3 | Blue part of the dot that is drawn now, from -13 (dark) to 13 (bright). U8 drives it, the monitor shows it. |
| SYNC | out | 1 | Keeps the monitor in step: 0 while a line is drawn, - in the pause at the end of a line, + in the pause at the end of a picture. |

### U9, U24: module `InterruptController`

| Pin | Direction | Trits | What it does |
|---|---|---|---|
| RST | in | 1 | Reset, from U2. At + every register goes back to its first value with the next clock edge. - is normal work. (only - and +) |
| LINE | in | 9 | Nine interrupt lines, the most important one first. + asks for an interrupt. The chips of the board drive them. (only - and +) |
| REG | in | 2 | Which of the nine ports of this chip is meant, from -4 to 4: a copy of the two lowest address trits, made by U2. |
| SELECT | in | 1 | + while the processor uses a port of this chip. U2 finds that out from the address. At - the chip takes no notice of the bus. (only - and +) |
| RW | in | 1 | The direction on the bus: + read, - write, 0 nothing is going on. The leader of the bus drives it, which is mostly the processor. |
| READY | in | 1 | + in the last cycle of a bus transaction. The clock edge that ends this cycle takes the data. U3 drives it, after the wait states. (only - and +) |
| IRQ_IN | in | 1 | + when the controller behind this one has a request. U9 gets it from U24; at U24 it is tied to -. (only - and +) |
| VEC_IN | in | 4 | The vector number that belongs to IRQ_IN. It is passed on when no line of this chip is active. |
| SECOND | in | 1 | Tells the chip its place: - for U9, which has the lines 0 to 8, + for U24, which has 9 to 17. (only - and +) |
| D | in/out | 9 | Data wires of the bus, lowest trit first. On a write the chip listens. On a read of its ports it drives them, and otherwise it lets go, and resistors pull them to 0. |
| IRQ | out | 1 | + while an enabled line waits, here or in the controller behind. U24 leads to U9, and U9 to the processor. (only - and +) |
| VEC | out | 4 | The vector number of the request that comes first: -10 for line 0, -11 for line 1, and so on. |
| CLK | in | 1 | The clock, 5 million cycles a second, made by U2. It steps through -, 0, +, 0. Every flip-flop takes its new value on the way to +. |

### U10: module `Timer`

| Pin | Direction | Trits | What it does |
|---|---|---|---|
| RST | in | 1 | Reset, from U2. At + every register goes back to its first value with the next clock edge. - is normal work. (only - and +) |
| REG | in | 2 | Which of the nine ports of this chip is meant, from -4 to 4: a copy of the two lowest address trits, made by U2. |
| SELECT | in | 1 | + while the processor uses a port of this chip. U2 finds that out from the address. At - the chip takes no notice of the bus. (only - and +) |
| RW | in | 1 | The direction on the bus: + read, - write, 0 nothing is going on. The leader of the bus drives it, which is mostly the processor. |
| READY | in | 1 | + in the last cycle of a bus transaction. The clock edge that ends this cycle takes the data. U3 drives it, after the wait states. (only - and +) |
| D | in/out | 18 | Data wires of the bus, lowest trit first. On a write the chip listens. On a read of its ports it drives them, and otherwise it lets go, and resistors pull them to 0. |
| TICK | out | 1 | + for one cycle each time the count is over. This is interrupt line 0, the heartbeat of the operating system. (only - and +) |
| CLK | in | 1 | The clock, 5 million cycles a second, made by U2. It steps through -, 0, +, 0. Every flip-flop takes its new value on the way to +. |

### U11: module `InputController`

| Pin | Direction | Trits | What it does |
|---|---|---|---|
| RST | in | 1 | Reset, from U2. At + every register goes back to its first value with the next clock edge. - is normal work. (only - and +) |
| REG | in | 2 | Which of the nine ports of this chip is meant, from -4 to 4: a copy of the two lowest address trits, made by U2. |
| SEL_KEYBOARD | in | 1 | + while the processor uses a port of the keyboard, 23 to 31. U2 drives it. (only - and +) |
| SEL_MOUSE | in | 1 | + while the processor uses a port of the mouse, 32 to 40. U2 drives it. (only - and +) |
| RW | in | 1 | The direction on the bus: + read, - write, 0 nothing is going on. The leader of the bus drives it, which is mostly the processor. |
| READY | in | 1 | + in the last cycle of a bus transaction. The clock edge that ends this cycle takes the data. U3 drives it, after the wait states. (only - and +) |
| D | in/out | 18 | Data wires of the bus, lowest trit first. On a write the chip listens. On a read of its ports it drives them, and otherwise it lets go, and resistors pull them to 0. |
| CLK | in | 1 | The clock, 5 million cycles a second, made by U2. It steps through -, 0, +, 0. Every flip-flop takes its new value on the way to +. |
| IRQ_KEYBOARD | out | 1 | + as long as a key waits in the queue. This is interrupt line 1. (only - and +) |
| IRQ_MOUSE | out | 1 | + after the mouse has changed, until a program reads EVENTS. This is interrupt line 3. (only - and +) |

### U12: module `DiskController`

| Pin | Direction | Trits | What it does |
|---|---|---|---|
| RST | in | 1 | Reset, from U2. At + every register goes back to its first value with the next clock edge. - is normal work. (only - and +) |
| REG | in | 2 | Which of the nine ports of this chip is meant, from -4 to 4: a copy of the two lowest address trits, made by U2. |
| SELECT | in | 1 | + while the processor uses a port of this chip. U2 finds that out from the address. At - the chip takes no notice of the bus. (only - and +) |
| READY | in | 1 | + in the last cycle of a bus transaction. The clock edge that ends this cycle takes the data. U3 drives it, after the wait states. (only - and +) |
| HOLD_IN | in | 1 | + when a chip farther from the processor asks for the bus. This one passes the wish on through HOLD_OUT. At U12 nobody is farther away, and the pin is tied to -. (only - and +) |
| HLDA_IN | in | 1 | The answer to HOLD_OUT: + when the processor has let go of the bus and no chip between here and the processor is using it. (only - and +) |
| LENT | in | 1 | + while the processor has let go of the bus, no matter for whom. The chip counts its pauses only while this is -. (only - and +) |
| RW | in/out | 1 | The direction on the bus: + read, - write, 0 nothing is going on. The leader of the bus drives it, which is mostly the processor. |
| D | in/out | 27 | Data wires of the bus, lowest trit first. On a write the chip listens. On a read of its ports it drives them, and otherwise it lets go, and resistors pull them to 0. |
| HALTED | in | 1 | From the processor: + while it sleeps after HLT. Then nobody needs the bus, and the disk keeps it until the sector is over. (only - and +) |
| A | out | 18 | The address on the bus: which place in memory, or which port. The processor drives it, or the chip that has borrowed the bus (U12, U16 or U19). |
| SIZE | out | 1 | How much moves at once: - one tryte, 0 a word (two trytes), + three trytes. The leader of the bus drives it. |
| HOLD_OUT | out | 1 | + asks for the bus: for this chip itself, or because HOLD_IN is +. It leads towards the processor. (only - and +) |
| HLDA_OUT | out | 1 | The answer passed on, away from the processor: + when the bus is free and this chip does not use it either. (only - and +) |
| IRQ | out | 1 | + for one cycle when a transfer has ended, also when an order was refused. This is interrupt line 2. (only - and +) |
| DROP | out | 1 | + while this chip writes into memory. The processor then reads the address along, and its caches drop these trytes. It goes to U2. (only - and +) |
| ACTIVE | out | 1 | + while a transfer runs. It lights the lamp D2 and the lamp of the drive. (only - and +) |
| CLK | in | 1 | The clock, 5 million cycles a second, made by U2. It steps through -, 0, +, 0. Every flip-flop takes its new value on the way to +. |

### U13: module `HostBridge`

| Pin | Direction | Trits | What it does |
|---|---|---|---|
| RST | in | 1 | Reset, from U2. At + every register goes back to its first value with the next clock edge. - is normal work. (only - and +) |
| REG | in | 2 | Which of the nine ports of this chip is meant, from -4 to 4: a copy of the two lowest address trits, made by U2. |
| SELECT | in | 1 | + while the processor uses a port of this chip. U2 finds that out from the address. At - the chip takes no notice of the bus. (only - and +) |
| RW | in | 1 | The direction on the bus: + read, - write, 0 nothing is going on. The leader of the bus drives it, which is mostly the processor. |
| READY | in | 1 | + in the last cycle of a bus transaction. The clock edge that ends this cycle takes the data. U3 drives it, after the wait states. (only - and +) |
| D | in/out | 18 | Data wires of the bus, lowest trit first. On a write the chip listens. On a read of its ports it drives them, and otherwise it lets go, and resistors pull them to 0. |
| IRQ | out | 1 | + for one cycle when a request to the shared folder is done. This is interrupt line 4. (only - and +) |
| FLUSH | out | 1 | + when a request is carried out, because the folder may have written into memory. The caches then forget their copies. It goes to U2. (only - and +) |
| CLK | in | 1 | The clock, 5 million cycles a second, made by U2. It steps through -, 0, +, 0. Every flip-flop takes its new value on the way to +. |

### U14: module `SystemPort`

| Pin | Direction | Trits | What it does |
|---|---|---|---|
| RST | in | 1 | Reset, from U2. At + every register goes back to its first value with the next clock edge. - is normal work. (only - and +) |
| REG | in | 2 | Which of the nine ports of this chip is meant, from -4 to 4: a copy of the two lowest address trits, made by U2. |
| SEL_SOUND | in | 1 | + while the processor uses a port of the sound, 77 to 85. U2 drives it. (only - and +) |
| SEL_SYSTEM | in | 1 | + while the processor uses a system port, 95 to 103. U2 drives it. (only - and +) |
| RW | in | 1 | The direction on the bus: + read, - write, 0 nothing is going on. The leader of the bus drives it, which is mostly the processor. |
| READY | in | 1 | + in the last cycle of a bus transaction. The clock edge that ends this cycle takes the data. U3 drives it, after the wait states. (only - and +) |
| D | in/out | 18 | Data wires of the bus, lowest trit first. On a write the chip listens. On a read of its ports it drives them, and otherwise it lets go, and resistors pull them to 0. |
| LEFT | out | 1 | The sound for the left loudspeaker, as quick steps of +, 0 and -. The loudspeaker is slow and hears only their average. |
| RIGHT | out | 1 | The same for the right loudspeaker. |
| CLK | in | 1 | The clock, 5 million cycles a second, made by U2. It steps through -, 0, +, 0. Every flip-flop takes its new value on the way to +. |

### U15: module `SerialPort`

| Pin | Direction | Trits | What it does |
|---|---|---|---|
| REG | in | 2 | Which of the nine ports of this chip is meant, from -4 to 4: a copy of the two lowest address trits, made by U2. |
| SELECT | in | 1 | + while the processor uses a port of this chip. U2 finds that out from the address. At - the chip takes no notice of the bus. (only - and +) |
| RW | in | 1 | The direction on the bus: + read, - write, 0 nothing is going on. The leader of the bus drives it, which is mostly the processor. |
| READY | in | 1 | + in the last cycle of a bus transaction. The clock edge that ends this cycle takes the data. U3 drives it, after the wait states. (only - and +) |
| D | in/out | 9 | Data wires of the bus, lowest trit first. On a write the chip listens. On a read of its ports it drives them, and otherwise it lets go, and resistors pull them to 0. |
| RX | in | 1 | Incoming wire, one trit after the other. The socket drives it with what the other computer sends. |
| SENSE | in | 1 | What is plugged into the socket J9: - nothing, 0 a loopback plug, + a cable. |
| RST | in | 1 | Reset, from U2. At + every register goes back to its first value with the next clock edge. - is normal work. (only - and +) |
| TX | out | 1 | Outgoing wire, one trit after the other. The controller drives it, the socket passes it to the other computer. |
| IRQ | out | 1 | + while a received tryte waits and the program has asked for interrupts. This is interrupt line 5. (only - and +) |
| RATE | out | 9 | Clock cycles for each trit on the wire. The socket needs it to keep the same speed. |
| CLK | in | 1 | The clock, 5 million cycles a second, made by U2. It steps through -, 0, +, 0. Every flip-flop takes its new value on the way to +. |

### U16: module `NetworkPort`

| Pin | Direction | Trits | What it does |
|---|---|---|---|
| REG | in | 2 | Which of the nine ports of this chip is meant, from -4 to 4: a copy of the two lowest address trits, made by U2. |
| SELECT | in | 1 | + while the processor uses a port of this chip. U2 finds that out from the address. At - the chip takes no notice of the bus. (only - and +) |
| READY | in | 1 | + in the last cycle of a bus transaction. The clock edge that ends this cycle takes the data. U3 drives it, after the wait states. (only - and +) |
| HOLD_IN | in | 1 | + when a chip farther from the processor asks for the bus. This one passes the wish on through HOLD_OUT. At U12 nobody is farther away, and the pin is tied to -. (only - and +) |
| HLDA_IN | in | 1 | The answer to HOLD_OUT: + when the processor has let go of the bus and no chip between here and the processor is using it. (only - and +) |
| LENT | in | 1 | + while the processor has let go of the bus, no matter for whom. The chip counts its pauses only while this is -. (only - and +) |
| RW | in/out | 1 | The direction on the bus: + read, - write, 0 nothing is going on. The leader of the bus drives it, which is mostly the processor. |
| D | in/out | 27 | Data wires of the bus, lowest trit first. On a write the chip listens. On a read of its ports it drives them, and otherwise it lets go, and resistors pull them to 0. |
| RX | in | 1 | Incoming wire, one trit after the other. The socket drives it with what the other computer sends. |
| RX_ON | in | 1 | Incoming carrier: + as long as a frame of another computer arrives. Only then RX counts. (only - and +) |
| STATION | in | 3 | The number of this computer on the network, 1 to 13, or 0 without a cable. The socket J7 gives it. |
| RST | in | 1 | Reset, from U2. At + every register goes back to its first value with the next clock edge. - is normal work. (only - and +) |
| TX | out | 1 | Outgoing wire, one trit after the other. The controller drives it, the socket passes it to the other computer. |
| TX_ON | out | 1 | Outgoing carrier: + as long as this chip sends a frame. (only - and +) |
| A | out | 18 | The address on the bus: which place in memory, or which port. The processor drives it, or the chip that has borrowed the bus (U12, U16 or U19). |
| SIZE | out | 1 | How much moves at once: - one tryte, 0 a word (two trytes), + three trytes. The leader of the bus drives it. |
| HOLD_OUT | out | 1 | + asks for the bus: for this chip itself, or because HOLD_IN is +. It leads towards the processor. (only - and +) |
| HLDA_OUT | out | 1 | The answer passed on, away from the processor: + when the bus is free and this chip does not use it either. (only - and +) |
| IRQ | out | 1 | + while a frame waits or the sender is at rest, as the program has asked for it. This is interrupt line 6. (only - and +) |
| DROP | out | 1 | + while this chip writes into memory. The processor then reads the address along, and its caches drop these trytes. It goes to U2. (only - and +) |
| CLK | in | 1 | The clock, 5 million cycles a second, made by U2. It steps through -, 0, +, 0. Every flip-flop takes its new value on the way to +. |

### U17: module `Counters`

| Pin | Direction | Trits | What it does |
|---|---|---|---|
| RST | in | 1 | Reset, from U2. At + every register goes back to its first value with the next clock edge. - is normal work. (only - and +) |
| REG | in | 2 | Which of the nine ports of this chip is meant, from -4 to 4: a copy of the two lowest address trits, made by U2. |
| SELECT | in | 1 | + while the processor uses a port of this chip. U2 finds that out from the address. At - the chip takes no notice of the bus. (only - and +) |
| RW | in | 1 | The direction on the bus: + read, - write, 0 nothing is going on. The leader of the bus drives it, which is mostly the processor. |
| READY | in | 1 | + in the last cycle of a bus transaction. The clock edge that ends this cycle takes the data. U3 drives it, after the wait states. (only - and +) |
| D | in/out | 18 | Data wires of the bus, lowest trit first. On a write the chip listens. On a read of its ports it drives them, and otherwise it lets go, and resistors pull them to 0. |
| IN | in | 3 | Three inputs from the header J10, one for each counter. A counter can count the steps to + on its input. |
| OUT | out | 3 | Three outputs to the header J10, one for each counter: + while its count is above COMPARE, - while it is not, 0 while it stands still. |
| IRQ | out | 1 | + while a counter that may interrupt has come to its end and nobody has acknowledged it. This is interrupt line 7. (only - and +) |
| CLK | in | 1 | The clock, 5 million cycles a second, made by U2. It steps through -, 0, +, 0. Every flip-flop takes its new value on the way to +. |

### U18: module `GeneralPins`

| Pin | Direction | Trits | What it does |
|---|---|---|---|
| RST | in | 1 | Reset, from U2. At + every register goes back to its first value with the next clock edge. - is normal work. (only - and +) |
| REG | in | 2 | Which of the nine ports of this chip is meant, from -4 to 4: a copy of the two lowest address trits, made by U2. |
| SELECT | in | 1 | + while the processor uses a port of this chip. U2 finds that out from the address. At - the chip takes no notice of the bus. (only - and +) |
| RW | in | 1 | The direction on the bus: + read, - write, 0 nothing is going on. The leader of the bus drives it, which is mostly the processor. |
| READY | in | 1 | + in the last cycle of a bus transaction. The clock edge that ends this cycle takes the data. U3 drives it, after the wait states. (only - and +) |
| D | in/out | 9 | Data wires of the bus, lowest trit first. On a write the chip listens. On a read of its ports it drives them, and otherwise it lets go, and resistors pull them to 0. |
| A | in/out | 9 | Nine free pins, bank A. A program decides for each one whether it is an output of this chip or an input from outside. |
| B | in/out | 9 | Nine free pins, bank B. A program decides for each one whether it is an output of this chip or an input from outside. |
| DRIVES_A | out | 9 | One wire for each pin of bank A: + while this chip drives it, - while it is an input. (only - and +) |
| DRIVES_B | out | 9 | One wire for each pin of bank B: + while this chip drives it, - while it is an input. (only - and +) |
| IRQ | out | 1 | + while a watched input has changed and nobody has acknowledged it. This is interrupt line 8. (only - and +) |
| CLK | in | 1 | The clock, 5 million cycles a second, made by U2. It steps through -, 0, +, 0. Every flip-flop takes its new value on the way to +. |

### U19: module `BlockMover`

| Pin | Direction | Trits | What it does |
|---|---|---|---|
| RST | in | 1 | Reset, from U2. At + every register goes back to its first value with the next clock edge. - is normal work. (only - and +) |
| REG | in | 2 | Which of the nine ports of this chip is meant, from -4 to 4: a copy of the two lowest address trits, made by U2. |
| SELECT | in | 1 | + while the processor uses a port of this chip. U2 finds that out from the address. At - the chip takes no notice of the bus. (only - and +) |
| READY | in | 1 | + in the last cycle of a bus transaction. The clock edge that ends this cycle takes the data. U3 drives it, after the wait states. (only - and +) |
| HOLD_IN | in | 1 | + when a chip farther from the processor asks for the bus. This one passes the wish on through HOLD_OUT. At U12 nobody is farther away, and the pin is tied to -. (only - and +) |
| HLDA_IN | in | 1 | The answer to HOLD_OUT: + when the processor has let go of the bus and no chip between here and the processor is using it. (only - and +) |
| RW | in/out | 1 | The direction on the bus: + read, - write, 0 nothing is going on. The leader of the bus drives it, which is mostly the processor. |
| D | in/out | 27 | Data wires of the bus, lowest trit first. On a write the chip listens. On a read of its ports it drives them, and otherwise it lets go, and resistors pull them to 0. |
| LENT | in | 1 | + while the processor has let go of the bus, no matter for whom. The chip counts its pauses only while this is -. (only - and +) |
| A | out | 18 | The address on the bus: which place in memory, or which port. The processor drives it, or the chip that has borrowed the bus (U12, U16 or U19). |
| SIZE | out | 1 | How much moves at once: - one tryte, 0 a word (two trytes), + three trytes. The leader of the bus drives it. |
| HOLD_OUT | out | 1 | + asks for the bus: for this chip itself, or because HOLD_IN is +. It leads towards the processor. (only - and +) |
| HLDA_OUT | out | 1 | The answer passed on, away from the processor: + when the bus is free and this chip does not use it either. (only - and +) |
| DROP | out | 1 | + while this chip writes into memory. The processor then reads the address along, and its caches drop these trytes. It goes to U2. (only - and +) |
| DONE | out | 1 | + for one cycle when a transfer is finished and the order asked for an interrupt. This is interrupt line 10. (only - and +) |
| CLK | in | 1 | The clock, 5 million cycles a second, made by U2. It steps through -, 0, +, 0. Every flip-flop takes its new value on the way to +. |

### U23: module `RealTimeClock`

| Pin | Direction | Trits | What it does |
|---|---|---|---|
| RST | in | 1 | Reset, from U2. At + every register goes back to its first value with the next clock edge. - is normal work. (only - and +) |
| REG | in | 2 | Which of the nine ports of this chip is meant, from -4 to 4: a copy of the two lowest address trits, made by U2. |
| SELECT | in | 1 | + while the processor uses a port of this chip. U2 finds that out from the address. At - the chip takes no notice of the bus. (only - and +) |
| RW | in | 1 | The direction on the bus: + read, - write, 0 nothing is going on. The leader of the bus drives it, which is mostly the processor. |
| READY | in | 1 | + in the last cycle of a bus transaction. The clock edge that ends this cycle takes the data. U3 drives it, after the wait states. (only - and +) |
| D | in/out | 18 | Data wires of the bus, lowest trit first. On a write the chip listens. On a read of its ports it drives them, and otherwise it lets go, and resistors pull them to 0. |
| RANG | out | 1 | + from the moment the alarm goes off until a program turns it off. This is interrupt line 9. (only - and +) |
| CLK | in | 1 | The clock, 5 million cycles a second, made by U2. It steps through -, 0, +, 0. Every flip-flop takes its new value on the way to +. |

### U25: module `MathChip`

| Pin | Direction | Trits | What it does |
|---|---|---|---|
| POWER | in | 1 | From the switch SW4. At - the chip is as good as pulled out of its socket: it drives nothing, hears nothing and forgets everything. (only - and +) |
| RST | in | 1 | Reset, from U2. At + every register goes back to its first value with the next clock edge. - is normal work. (only - and +) |
| REG | in | 2 | Which of the nine ports of this chip is meant, from -4 to 4: a copy of the two lowest address trits, made by U2. |
| SELECT | in | 1 | + while the processor uses a port of this chip. U2 finds that out from the address. At - the chip takes no notice of the bus. (only - and +) |
| READY | in | 1 | + in the last cycle of a bus transaction. The clock edge that ends this cycle takes the data. U3 drives it, after the wait states. (only - and +) |
| RW | in | 1 | The direction on the bus: + read, - write, 0 nothing is going on. The leader of the bus drives it, which is mostly the processor. |
| D | in/out | 18 | Data wires of the bus, lowest trit first. On a write the chip listens. On a read of its ports it drives them, and otherwise it lets go, and resistors pull them to 0. |
| DONE | out | 1 | + for one cycle when a result is there and the order asked for an interrupt. This is interrupt line 11. (only - and +) |
| CLK | in | 1 | The clock, 5 million cycles a second, made by U2. It steps through -, 0, +, 0. Every flip-flop takes its new value on the way to +. |

### U26: module `BusWatcher`

| Pin | Direction | Trits | What it does |
|---|---|---|---|
| RST | in | 1 | Reset, from U2. At + every register goes back to its first value with the next clock edge. - is normal work. (only - and +) |
| REG | in | 2 | Which of the nine ports of this chip is meant, from -4 to 4: a copy of the two lowest address trits, made by U2. |
| SELECT | in | 1 | + when a program uses one of the ports 149 to 157. (only - and +) |
| RW | in | 1 | The direction on the bus: + read, - write, 0 nothing is going on. The leader of the bus drives it, which is mostly the processor. |
| READY | in | 1 | + in the last cycle of a bus transaction. The clock edge that ends this cycle takes the data. U3 drives it, after the wait states. (only - and +) |
| D | in/out | 18 | Data wires of the bus, lowest trit first. On a write the chip listens. On a read of its ports it drives them, and otherwise it lets go, and resistors pull them to 0. |
| A | in | 18 | The address on the bus. All other chips on it want to know whether they are meant; this one only reads along. |
| SIZE | in | 1 | How much moves at once: - one tryte, 0 a word (two trytes), + three trytes. The leader of the bus drives it. |
| SPACE | in | 1 | What the address means: + a place in memory, - the number of a port. The processor drives it. (only - and +) |
| CODE | in | 1 | From the processor: + while it reads an instruction. (only - and +) |
| LENT | in | 1 | + while another chip than the processor has the bus. A transfer then does not count for the processor, but a watched place notices it. (only - and +) |
| RETIRE | in | 1 | From the processor: + in every cycle in which an instruction finishes. (only - and +) |
| HALTED | in | 1 | From the processor: + while it sleeps after HLT. (only - and +) |
| IRQ | out | 1 | + while a watched place was touched, the program wants an interrupt for that, and nobody has acknowledged it. This is interrupt line 12. (only - and +) |
| CLK | in | 1 | The clock, 5 million cycles a second, made by U2. It steps through -, 0, +, 0. Every flip-flop takes its new value on the way to +. |

### U27: module `BinaryChip`

| Pin | Direction | Trits | What it does |
|---|---|---|---|
| RST | in | 1 | Reset, from U2. At + every register goes back to its first value with the next clock edge. - is normal work. (only - and +) |
| REG | in | 2 | Which of the nine ports of this chip is meant, from -4 to 4: a copy of the two lowest address trits, made by U2. |
| SELECT | in | 1 | + when a program uses one of the ports 131 to 139. (only - and +) |
| READY | in | 1 | + in the last cycle of a bus transaction. The clock edge that ends this cycle takes the data. U3 drives it, after the wait states. (only - and +) |
| RW | in | 1 | The direction on the bus: + read, - write, 0 nothing is going on. The leader of the bus drives it, which is mostly the processor. |
| D | in/out | 18 | Data wires of the bus, lowest trit first. On a write the chip listens. On a read of its ports it drives them, and otherwise it lets go, and resistors pull them to 0. |
| CLK | in | 1 | The clock, 5 million cycles a second, made by U2. It steps through -, 0, +, 0. Every flip-flop takes its new value on the way to +. |

## Exercises

1. How many trits wide is the address bus A on U1? How many wires is that in the Verilog netlist (two per trit)?
2. U3 has three row outputs ROW0, ROW1, ROW2 of 12 trits and one 27-trit data pair FROM_BANKS and TO_BANKS. Why is the data 27 trits wide and not 9 (one tryte)?
3. Which chips have an input named `REG`, and what do the two trits of it say? (Chapter 11.)
4. (College) Count the `SEL_*` outputs of U2. Does every k of the port table have one, and do two of them ever wake the same chip?

## Answers

1. 18 trits, 36 wires (`[35:0]`).
2. Three trytes move in one transaction, one in each bank, so the data is 3 × 9 = 27 trits.
3. The port chips (U8 to U19, U23 to U27; U9 and U24 are the same design): REG is a copy of the two low address trits (r from −4 to +4), which pick one of the nine ports of the device.
4. U2 has 19 `SEL_*` outputs (PINS, INTERRUPTS, TIMER, KEYBOARD, MOUSE, VIDEO, DISK, HOST, CLOCK, SOUND, SERIAL, SYSTEM, NETWORK, COUNTERS, BLOCKS, INTERRUPTS2, BINARY, MATH, WATCH). The ports come in groups of nine, k from −1 to 17, so there are 19 groups, and each has one. Two chips have two: the keyboard and the mouse (k = 3 and 4) share the chip U11, and sound and system (k = 9 and 11) share U14, but each still has its own select.
