# 02. The TERN-1 machine

This is a contract for the devices, the gate-level board, the BIOS and the kernel.

## Memory map

Addresses are signed 18-trit words. Trits 17..15 must be 0. Trit 14 selects the upper RAM, and where it is 0, trit 13 selects the region.

| Trit 14 | Trit 13 | Region | Centre | Range | Size |
|---|---|---|---|---|---|
| 0 | 0 | RAM | 0 | -797,161 .. +797,161 | 3^13 = 1,594,323 trytes |
| 0 | - | ROM | -1,594,323 | centre ± 9,841 | 3^9 trytes |
| 0 | + | VRAM | +1,594,323 | centre ± 88,573 | 3^11 trytes |
| + | any | upper RAM | +4,782,969 | 2,391,485 .. 7,174,453 | 3^14 = 4,782,969 trytes |
| - | any | nothing | | | |

- Unmapped reads return 0. Unmapped writes, and writes to ROM, are ignored.
- By convention negative RAM belongs to the kernel and positive RAM to programs. Address 0 is never handed out, so NULL stays invalid.
- Memory is three 9-trit banks. The lowest address trit picks the bank, so any three consecutive trytes, at any address, can move in one bus cycle over a 27-trit data bus.
- **Upper RAM** (since 2026-12-26) is ordinary memory: programs run in it, the disk, the network, the host bridge and the block mover reach it. The large caches, the standard since 2027-01-01, keep it like all other memory. The small ones (`CpuOptions.LargeCache` false, `05-circuits.md`) do not: they serve only transactions that lie wholly within trits 17..14 = 0, so with them every access to the upper RAM costs a bus transaction. After power on it holds 0.
- A machine may be built without the upper RAM. Its addresses then behave like all others without memory. Software finds out by writing a pattern and reading it back. Such a machine must have the small caches: the large ones take a store to the upper RAM for one that memory keeps, and would show a value that is nowhere.

## Interrupt lines

| Line | 0 | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 |
|---|---|---|---|---|---|---|---|---|---|
| Device | timer | keyboard | disk | mouse | host bridge | serial port | network | counters | pins |
| Type | pulse | level | pulse | level | pulse | level | level | level | level |

These nine belong to U9. Since 2026-12-26 a second controller, U24, stands behind it with nine more:

| Line | 9 | 10 | 11 | 12 | 13 to 17 |
|---|---|---|---|---|---|
| Device | alarm of the clock | block mover has finished | math chip has finished | bus watcher: a place was touched | free, tied to "no" |
| Type | level, held while RANG is on | pulse, only when the order asked for it (trit 3 of CONTROL) | pulse, only when the order asked for it (9 added to COMMAND) | level, held until HIT is written | |

Vector = -10 - line, for all eighteen: -10 to -27. The lowest line number wins, so a line of U24 waits until no enabled line of U9 is pending.

## Ports

Each device owns nine ports, centred: port = 9k + r with r from -4 to +4.

### k=-1, block mover (base -9)
U19, the DMA controller. It copies, fills, searches and compares blocks and rectangles in memory by itself. While it does, it has the bus, and the processor goes on with what its caches hold (see "Sharing the bus").

| Port | Name | Meaning |
|---|---|---|
| -9 | CONTROL | write: trit 0 starts a transfer: + upwards, - downwards; 0 does nothing. Trit 1: what the other side is, 0 (or -) the block at DESTINATION, + VALUE. Trit 2: 0 writes, + looks for the first tryte that is equal to the other side, - for the first that is different. So 1 copies up, -1 copies down, 4 fills, 13 searches VALUE, -5 searches anything else, -8 compares, 10 finds the first place where two blocks agree. Trit 3: + (add 27) pulses interrupt line 10 when the transfer is finished. A refused start gives no pulse. Read: STATUS, + busy, 0 ready, - the last start was refused, because COUNT or ROWS was not positive or because it should look downwards |
| -8 | SOURCE | upwards: the first tryte of the first row. Downwards: the address behind its last tryte |
| -7 | DESTINATION | the same for the place it goes to |
| -6 | COUNT | trytes in a row |
| -5 | ROWS | rows, one tryte. Reset 1. A transfer leaves 1 behind, so a program that only moves single blocks never writes it |
| -10 | VALUE | the tryte to fill with or to look for. Copies and comparisons use the same register for what they carry, so VALUE must be written again after them. Fills and searches leave it as it is |
| -11, -12 | SOURCE STEP, DESTINATION STEP | added to the address after each row but the last: the distance from the end of one row to the beginning of the next. Reset 0. Negative when the rows are walked downwards |
| -13 | FOUND | read only. 0: nothing found. 1 to 3: what was looked for is that many trytes before SOURCE (and before DESTINATION when two blocks were compared). Every start that is not refused sets it to 0 |

While a transfer runs, writes to all of these ports are ignored. SOURCE and DESTINATION are the working registers: afterwards they stand where the last row ended.

**What it moves.** A move carries up to three trytes: a read and a write for a copy, a write for a fill. The first move of each row takes the one or two trytes that are over when COUNT is divided by three, all others take three. Any addresses will do, there is no alignment. RAM, video memory and ROM as a source; writes to ROM and to addresses without memory are ignored as for the processor. Overlapping blocks are copied right upwards when the destination is below the source, and downwards when it is above. A copy upwards to a place three or more trytes above its source repeats what lies between them.

**Looking.** A search reads SOURCE, a comparison reads SOURCE and then DESTINATION, with the same moves as a fill and a copy. Nothing is written. The move with the first hit ends the transfer. Its pointers go on behind it as always, so the place is SOURCE - FOUND. ROWS then holds how many rows were left, the one with the hit included, and must be written before the next order; without a hit it is 1 as after every transfer. Only trytes that belong to the row count.

**Taking turns.** A burst is 27 moves, or what is left. Then the processor has the bus for 27 cycles, and the next burst is asked for. Cycles in which another chip has the bus do not count (since 2026-12-26, see "Sharing the bus"). U19 asks with HOLD, waits until the transaction on the bus is over (HLDA), and takes the wires one cycle after that, so two chips never drive them at the same time. In that cycle and while it only counts, RW is 0. U19 alone never keeps the bus longer than 1 + 27 · (2 · (1 + W) + 2) cycles: 217 at two wait states, and 164 for a single row (W = wait states). An interrupt waits that long at most, and only if the caches do not have the vector and the handler.

| Step | Cycles |
|---|---|
| Asking | until the transaction that is under way ends: 0 to 1 + W, twice that for SWP |
| Change of drivers | 1 per burst |
| Beginning of a row | 1, and 1 more to go on from the row before |
| Move | 2 · (1 + W) for a copy or a comparison, 1 + W for a fill or a search |

**Caches.** While a chip writes, CDROP is +, and the processor reads the address along: both caches drop the trytes that are written, and keep everything else (since 2026-12-31; before, every write emptied them). Searches and comparisons leave the caches alone.

A program asks STATUS, or it asks for interrupt line 10 with the order. For a short transfer that is enough. During a long one the program goes on, and the interrupt tells it the end. The ports need kernel mode like all others; the chip itself checks no addresses, so the kernel has to.

### k=0, pins (base 0)
General-purpose input and output, U18: 18 pins on the header J10, in two banks of nine. Bank A has the ports 0 to 3, bank B the ports -1 to -4.

| Port A | Port B | Name | Meaning |
|---|---|---|---|
| 0 | -1 | PINS | read: the level on each pin, trit i is pin i. Write: the output latch, trit i goes to pin i where that pin is an output |
| 1 | -2 | DIRECTION | trit i: + output, 0 or - input. Reset 0 |
| 2 | -3 | CHANGED | read: trit i is + when input i went up since it was acknowledged, - when it went down (the latest change counts). Write: every trit that is not 0 acknowledges its pin |
| 3 | -4 | ENABLE | trit i: + asks for an interrupt on any change of input i. Reset 0. Line 8 is held while an enabled pin has an unacknowledged change |

Port 4 is unused and reads 0. An input nobody drives is pulled to 0. Inputs pass two flip-flops before the chip looks at them, because the outside world does not know the clock; PINS shows an input two cycles late and an output at once. When a pin turns from an output into an input, the step from its own level to the one outside counts as a change like any other. A reset makes every pin an input, clears the latches and forgets the changes. The board carries only numbers down here, on purpose: `OUT 0, A` is the first thing a program without an operating system can do.

### k=1, interrupt controller (base 9)
| Port | Name | Meaning |
|---|---|---|
| 9 | PENDING | read: trit i is + when line i is latched. Write: every + trit acknowledges its line |
| 10 | ENABLE | trit i + enables line i. Reset 0 |
| 11 | CURRENT | read: the winning line, or -1 |

A level line latches again at once if its device still asserts it.

### k=2, timer (base 18)
| Port | Name | Meaning |
|---|---|---|
| 18 | COUNT | read: cycles left |
| 19 | RELOAD | period in CPU cycles |
| 20 | CONTROL | + runs, 0 stops. Starting loads COUNT from RELOAD |

Counts CPU cycles. At 0 it reloads and pulses line 0.

### k=3, keyboard (base 27)
| Port | Name | Meaning |
|---|---|---|
| 27 | DATA | read pops one event as a word, 0 when empty |
| 28 | STATUS | events waiting |
| 29 | MODS | live modifiers: shift 1, ctrl 3, alt 9 |

Event word: low tryte = Unicode character (0 if none), high tryte = key code + 243·shift + 729·ctrl + 2187·alt + 6561·released. Key codes (1..121): Backspace 8, Tab 9, Enter 13, Shift 16, Ctrl 17, Alt 18, CapsLock 20, Esc 27, Space 32, PgUp 33, PgDn 34, End 35, Home 36, Left 37, Up 38, Right 39, Down 40, Ins 45, Del 46, 0-9 = 48-57, A-Z = 65-90, F1-F12 = 96-107, `-` 108, `=` 109, `[` 110, `]` 111, `\` 112, `;` 113, `'` 114, `` ` `` 115, `,` 116, `.` 117, `/` 118.

### k=4, mouse (base 36)
| Port | Name | Meaning |
|---|---|---|
| 36, 37 | COL, ROW | text cell, 0..79 and 0..24 |
| 38 | BUTTONS | left 1, right 3, middle 9 |
| 39 | WHEEL | movement since the last read; reading clears it |
| 40 | EVENTS | changes since the last read; reading clears it and drops line 3 |
| 35, 34 | PX, PY | graphics pixel, 0..242 and 0..161, or 0..647 and 0..485 in video mode 2; when MODE changes, the pointer stays at the same place of the picture |

### k=5, video (base 45)
| Port | Name | Meaning |
|---|---|---|
| 45 | MODE | 0 text 80x25, 1 graphics 243x162, 2 fine graphics 648x486 |
| 46 | START | offset in trytes from the VRAM centre to the first visible cell or pixel |
| 47 | CURSOR | cell index 0..1999 |
| 48 | SHAPE | - hidden, 0 underline, + block |
| 49 | FRAME | read: 60 Hz frame counter |
| 44, 43 | PALINDEX, PALDATA | colour -13..13, then its 9-trit value (3 trits each of red, green, blue) |
| 42 | BORDER | colour |

**Text cell** = 2 trytes: character, then attribute. The character is a Unicode code point up to 9841, which covers Latin, Greek, Cyrillic, arrows, box drawing (2500h) and blocks (2580h). Attribute = fg + 27·bg + 729·style. A colour is 9·red + 3·green + blue with each part -, 0 or + (off, half, full), so -13 is black, 0 is grey, 13 is white, -12 is dark blue. Style trits: 0 = underline (+) or struck through (-, a line in row 8), 1 = blink (+) or italic (-, rows 0 to 5 one dot to the right, rows 9 to 15 one to the left), 2 = bold (+) or dim (-). The two on the - side came on 2026-12-31.

**Graphics pixel** (mode 1) = 1 tryte: 3 trits each of red, green, blue. Rows are 243 trytes.

**Fine graphics** (mode 2): 648 x 486 square pixels, 27 colours out of 19,683. A tryte holds three pixels, each one colour -13..13 of the palette; the lowest three trits are the leftmost pixel. Rows are 216 trytes, a picture is 104,976 trytes, and 72,171 trytes of video memory are left over for a program. START works in trytes as in the other modes. Text colours and the palette after a reset are the same in all modes.

**Beam.** The picture on the four monitor wires. A frame is 1/60 s, counted from the CPU clock: with the board's 5 MHz crystal it has 83,349 = 3 · 27,783 cycles (59.99 frames a second). It is drawn in 525 lines of 158.76 cycles; the first 486 carry the picture, and in each line the first 80 percent do. The computed beam position belongs to the cycle on show, so stepping the clock moves it. RED, GREEN and BLUE have three trits each; the monitor turns them into one of 27 brightness steps. SYNC is one trit: 0 while the picture is drawn, - in the pause at the end of a line (horizontal pulse), + in the pause at the end of a frame (vertical pulse). During both pauses the colour wires are at -13, black. Text is drawn as 720 x 400 pixels (cells of 9 x 16) and mode 1 as 3 x 3 blocks of lines, stretched over the same 486 lines. The dots go by faster than the CPU clock, so a wire shows the dot at the start of the cycle; the view of the video signals computes all dots of a line. The frame counter in port 49 keeps following real time.

The place of the beam is a function of the cycle count alone (`VideoBeam` in the machine, one table of glyphs for the machine and the page). So a snapshot keeps it, and a reset, which sets the count to 0, starts a new frame at the first dot. Cursor and blinking characters are on for 16 frames and off for 16. A half bright dot of a character lies halfway between its two colours, in whole steps of each wire, the darker one of a tie. Simplified: the border (port 42) is painted by the page and is not on the wires; a pulse fills its whole pause, without the rest in front of it and behind it that a real cable has; during the vertical pulse there are no horizontal ones.

**The chip made of gates** (`CpuOptions.EveryGate`, [05](05-circuits.md)) puts the same dots on the wires. It fetches ahead, so a write to the video memory or to a register reaches the wires up to 5 cycles later than `VideoBeam` says, and after a change of MODE up to 3 cycles show dots of the old format. It has 11 address trits: a picture that runs over the end of the video memory goes on at its other end. Programs cannot see either; the screen of the page is painted from the video memory in both builds. How the modes fill their trytes: [video.md](../hardware/video.md#is-the-video-memory-packed).

### k=6, disk (base 54)
| Port | Name | Meaning |
|---|---|---|
| 54 | COMMAND | 1 read, 2 write, 3 copy on the disk. Writing starts the transfer |
| 55 | SECTOR | first sector |
| 56 | ADDRESS | RAM address. The whole transfer must lie in the RAM or in the upper RAM. For command 3: the first sector of the target |
| 57 | COUNT | sectors |
| 58 | STATUS | 0 ready, 1 busy, -1 bad request, -2 no disk |
| 53 | SIZE | total sectors |

A sector is 729 trytes. Drive C has 19,683 sectors. U12 moves them over the bus by itself, three trytes per transaction, and pulses line 2 at the end. While it is busy, writes to its registers are ignored, in the last cycle too. COMMAND keeps the lowest two trits of what was written.

**Working registers** (since 2026-12-26). SECTOR, ADDRESS and COUNT go on with the transfer: after it SECTOR and ADDRESS stand behind it and COUNT is 0. A program writes all three before every order. When a transfer ends with -1 because the disk did not work, the bad sector is SECTOR for a read and SECTOR - 1 for a write.

**Checks.** An order is refused, with -1 and a pulse in the cycle of the write, when COMMAND is not exactly 1, 2 or 3, COUNT is not positive, SECTOR is negative, the last sector is not on the disk, or the first and the last address do not lie in the same block of RAM. For a copy the target must be on the disk instead, and the two places must not overlap. The chip does not know whether the upper RAM is there.

| Step | Cycles |
|---|---|
| Preparing | 81 |
| Burst: 27 moves of three trytes | asking until the transaction that is under way ends, 1 to change the drivers, 27 · (1 + W) for the moves |
| Pause after a burst | 81 (27 on 2026-12-26, then 162 until 2026-12-31), in which the processor has the bus. So long is the way to the next burst, also across the border of two sectors. **No pause** (since 2027-01-01) between two bursts of the same sector when HALTED was + as the first of them began: in the cycle in which the chip takes the bus, or for a burst without a pause before it in the last cycle of the burst before |
| End | 1 cycle after the last burst; in this cycle the line is pulsed |

Nine bursts make a sector: at two wait states about 1,470 cycles, 738 of them without the bus for the processor, or 811 while it sleeps. So a program that needs the bus all the time keeps half of its speed, and one that runs from the caches keeps all of it. Until 2026-12-26 all trytes moved at once at the end of 81 + 27·count cycles. That was faster than the wires of the board allow: 243 transactions for a sector cannot take less than 729 cycles.

**Order of things.** A sector is read from the disk as a whole before its first burst, into a buffer of 243 rows in the drive. A sector is written to the disk as a whole with the last move of its ninth burst. Every transaction that writes RAM drops those trytes from the caches (CDROP). When the disk itself fails, the transfer ends with -1 one cycle after the sector was read or written; a sector that could not be read leaves the RAM alone.

**Copy on the disk** (command 3, since 2026-12-26). The chip copies COUNT sectors from SECTOR on to ADDRESS on, through its own buffer. It never asks for the bus, leaves RAM and caches alone, and pulses line 2 at the end. A sector takes nine parts of 81 cycles, 729 in all: getting ready 1, reading 3 (one row of the buffer per cycle), getting ready again 1, writing 3, and 1 for the way back. Only cycles in which the processor has the bus count, as in every pause. After COUNT sectors comes the one cycle for the end. The model reads a sector as a whole at the start of its 729 cycles and writes it as a whole with the last of them. SECTOR and ADDRESS go on by 1 for each sector. If a sector cannot be read, SECTOR is that sector and nothing was written for it; if one cannot be written, the bad one is ADDRESS - 1.

### k=7, host bridge (base 63): files on the local disk
Port 64 REQUEST = address of a request block. Writing 1 to port 63 runs it at once, pulses line 4 and empties the CPU caches. Any other word written there does nothing (until 2026-12-26 it emptied the caches). Port 63 reads 0. The chip is U13, made of gates except for the folder itself. Block layout, in words: +0 op, +2 handle, +4 p1, +6 n, +8 p2, +10 result (written by the device; negative is an error).

| op | Meaning |
|---|---|
| 1 | open p1 (path), n: 0 read, 1 create, 2 read and write, plus 9 · form. Forms: 0 as the name says, otherwise by the content; 1 as the name says, otherwise bytes; 2 text; 3 bytes; 4 trits in bytes. Result: handle |
| 2 | close handle |
| 3 / 4 | read / write n trytes at p1. Result: count |
| 5 | seek handle to n. Result: position |
| 6 | stat p1 into the 27-tryte directory entry at p2 |
| 7 | list directory p1, entry number n, into p2. Result 1, or 0 at the end |
| 8 / 9 / 10 | delete / make directory / remove directory p1 |
| 11 | rename p1 to p2 |
| 12 | the file p1 takes the name p2 and the place of a file that has it |
| 13 | p1 gets the attributes n (read-only 3, hidden 9, system 27). -5 when the host cannot store them |
| 14 | close a handle opened with mode 1 and forget what was written: the old file is back. n = 1: a file that was not there before is deleted, otherwise it is kept. Any other handle is just closed, with the result -1 |
| 15 | the form of a handle: 2 text, 3 bytes, 4 trits in bytes, 5 two bytes per tryte |

Paths are relative to one shared folder and can never leave it. Text files are UTF-8 on the host and one code point per tryte in RAM; binary files are one byte per tryte. Errors: -1 failed, -2 not found, -3 exists, -4 bad handle, -5 denied, -6 the disk is full, -15 a value that the file cannot hold, -16 trits in bytes that are damaged.

In the forms 0 and 1 the name comes first: `.EXE`, `.PIC` and `.PAK` hold any tryte as two little-endian bytes, `.TRB` holds trits in bytes ([12](12-binary.md)). In form 0 then `.BIN .DAT .BMP .PNG .WAV .ZIP .GZ .TAR .JPG .GIF .PDF` are bytes, and an old file (modes 0 and 2) with a 0 byte or with bytes that are no UTF-8 is, too, unless it begins with the mark of UTF-16. Everything else is text.

Paths come without the drive (`\GAMES\X.TXT`, not `H:\...`): anything with a colon, a device name such as `CON`, a link or a `..` above the shared folder is denied. On Windows the bridge also looks where an opened file really is, in case a link was put into the path a moment before. Modes 0 and 2 need an existing file; mode 1 creates it or begins it anew; an old file keeps its content until the handle is closed, and also when something that was written did not fit (then closing gives the error) or the machine is reset. A seek past the end stops at the end. Changed text files are saved when the handle is closed. The size reported for a text file is its length in bytes on the host. Host names that do not fit a directory entry are listed under a short alias that also works for opening them: `long file name.txt` becomes `long_~ckdjg3.txt`. The six characters after the `~` are computed from the full host name and nothing else, so an alias keeps meaning the same file when others are added or removed; once its file is gone it finds nothing. If an alias fits two files, or a file with exactly that name exists too, it is denied until the names on the host are clear again. Denied as well are the short names Windows itself gives to long ones (`REPORT~1.TXT`) and an alias whose host name ends in a space, because Windows would open another file.

### k=8, clock (base 72)
72 MILLIS since power on (read only), 73 second, 74 minute, 75 hour, 76 day, 71 month, 70 year, 69 weekday (0 = Sunday). 68 CONTROL. The chip is U23.

A write to CONTROL is five orders, one per trit: + on, - off, 0 no change. Trit 0 HOLD: the time stands still. Trit 1 ALARM BANK: ports 70, 71 and 73 to 76 lead to the alarm. Trit 2 ARMED. Trit 3 RANG. Trit 4, only +: forget the difference to the host. A read gives trits 0 to 3 as 1 or 0. A reset turns all off and leaves the time alone.

- The chip divides the clock of the board by 5,000,000 and counts with real carries, month lengths and leap years (every fourth year; meant for 1980 to 2099). When HOLD ends, a whole second begins.
- The alarm goes off when it is armed, nobody holds the clock, and the time is the alarm or later. Then RANG becomes + and ARMED 0 with the same clock edge. Interrupt line 9 is held while RANG is on. The alarm has no weekday.
- The host brings the time every second (the default; the chip then does not count itself), every five minutes, or never, and once on request. When a program has set the time, the difference to the host is kept and added from then on.
- Time, difference and setting outlive switching off and a new start of the server. The registers are part of a snapshot (version 10).
- What comes from the host reaches the circuits up to three cycles later than the fast engine.

### k=9, sound (base 81)
81 VOICE (-1, 0, 1), 82 FREQUENCY in Hz (0 is off), 83 VOLUME 0..13, 84 WAVE (- square, 0 triangle, + noise), 85 SIDE (- left, 0 both, + right), 80 ENVELOPE.

VOICE chooses the voice that the other three ports speak to. A negative FREQUENCY counts as 0, VOLUME stops at 0 and 13, and of VOICE and WAVE only the lowest trit counts. After a reset VOICE is 0, and each voice has frequency 0, volume 13 and wave 0.

**ENVELOPE** (2026-12-31). The lower 16 trits are steps of the volume, the lowest trit first: + one louder, 0 stay, - one softer, never beyond 0 and 13. The upper two trits are the speed s, -4 to 4: a step comes every 3^(11+s) cycles, the first one that long after the write (0.44 ms, 35 ms and 2.9 s for s = -4, 0 and 4). After each step the row moves down one place, and reading gives what is left. When all 16 are 0, nothing happens any more. VOLUME can be written meanwhile, and then the steps go on from there. After a reset ENVELOPE and SIDE are 0.

**The wires to the speakers** (2026-12-26). The browser makes the sound that you hear from these registers. U14 makes one, too, in gates, on its pins LEFT and RIGHT. Only the gates have it; no port shows it, and the fast engine does not compute it.
- Each voice has a phase of 14 trits. In 22 of 23 cycles FREQUENCY is added to it, so that it goes round once in 5,000,000 / FREQUENCY cycles; the error is 0.007 %. Above 2,391,484 Hz the numbers mean nothing.
- The upper four trits of the phase, q, make the wave: the square is 20 times the sign of q, the triangle 20 - |q|. The noise takes a new trit from a shift register of 11 trits once in each round, times 20.
- That times VOLUME is the sample of a voice. The voices that belong to a side are added up, and the sum is added to a counter of seven trits in every cycle; what is carried out of it is the level of that side's wire: +, 0 or -. So the average over some cycles is the sum / 2,187, and a loudspeaker, which is slow, hears only the average.
- The phases, the shift register and the counter are not part of a snapshot. They begin anew when the gates take over.

### k=10, serial port (base 90)
| Port | Name | Meaning |
|---|---|---|
| 90 | DATA | read takes the oldest received tryte out of the queue, 0 when it is empty. Write gives a tryte to the sender |
| 91 | STATUS | read: received trytes waiting (0..3) + 9 · sender + 27 · sense. Sender: + free, 0 sending but its holding register is free, - the holding register is full too. Sense: - nothing plugged in, 0 a loopback plug, + a cable |
| 92 | RATE | CPU cycles per trit, reset 81: 5 MHz / 81 = about 61,700 trits a second. Counts from the next trit on: what is being sent still arrives, what is being received is spoiled |
| 93 | CONTROL | trit 0 + : line 5 is held while a received tryte waits. Trit 1 + : loopback inside the chip; the outgoing wire rests and the incoming one is not heard |
| 94 | ERRORS | read: wrong check trits + 27 · lost trytes since the last read, each up to 13. Reading clears both |

One wire each way, with three levels. At rest it is 0. A character takes 12 trit times: the start trit +, nine data trits (lowest first), a check trit that makes the sum of data and check 0 modulo 3, and the stop trit 0. The receiver starts at the rising edge and samples the middle of every trit. A tryte with a wrong check is not put into the queue; one that finds the queue full is lost. A tryte written while the holding register is full replaces the one in it. A reset cuts both directions short and forgets what waits at the far end of the cable; the same goes for what arrives while the machine is off.

The kernel does not use line 5; programs ask STATUS. Three trytes arrive in about 2,900 cycles at the usual rate, so a program that expects more must not sleep, and holds off interrupts while they flow.

### k=11, system (base 99)
| Port | Name | Meaning |
|---|---|---|
| 99 | DEBUG | write one character to the host log |
| 100 | POST | power-on progress code |
| 101 | RANDOM | read: a random word |
| 102 | POWER | 1 off, 2 reset |
| 103 | CLOCK | read: nominal CPU clock in kHz |
| 97 | SECRET | read: a secret random word for keys, from the random numbers of the host; see below |
| 98 | EVENT | write the address of an event block for the debugger |

**SECRET** (2026-12-26). All 387,420,489 words are equally likely, and no word says anything about the others. RANDOM follows from a seed, so that a run can be repeated; SECRET does not. The device keeps the words it has given out (the last 4096, never in a snapshot): after steps back the same instruction reads the same word again, so stepping forward repeats the run exactly. As soon as the program goes another way, new words come. Loading a snapshot forgets them all, so no secret ever comes twice from one saved moment. TernDOS lets ordinary programs read the port. Like everything in the machine, a word that was read can be seen in registers and on the bus by whoever watches there.

Event block, in words: +0 kind (1 image loaded, 2 process ended, 3 now running), +2 pid, +4 load base, +6 path pointer, +8 image size.

### k=12, network controller (base 108)
| Port | Name | Meaning |
|---|---|---|
| 106 | CONTROL | trit 0 + : line 6 is held while a received frame waits. Trit 1 + : line 6 is held while the sender is at rest |
| 107 | STATION | read: the own station number, 1 to 13, or 0 without a cable |
| 108 | COMMAND | write + : copy LENGTH trytes at ADDRESS out of RAM and send them; nothing happens while a frame is going out or when LENGTH is not positive. Write - : copy the oldest received frame to ADDRESS and free its place; nothing happens when none waits. Both are ignored while a copy runs |
| 109 | ADDRESS | write: where in RAM. Ignored while a copy runs. It counts up with the copy, so a program sets it before every order |
| 110 | LENGTH | write: trytes to send, at most 363; ignored while a frame is going out or a copy runs. Read: trytes of the oldest received frame with its check, 0 when none waits |
| 111 | STATUS | read: frames waiting (0..3) + 9 when the sender is at rest, - 9 while it sends or its frame is still being copied, + 27 while a copy runs |
| 112 | ERRORS | read: damaged frames + 27 · lost frames since the last read, each up to 13. Reading clears both |

A frame is: station it is for (0 = all), station it comes from, data, check tryte. The chip fills in the second tryte and the check. It goes out lowest trit first, one trit per cycle, and a carrier wire is + as long as it lasts; 9 cycles of silence separate frames that come in. The check is the remainder of a division by x^9 - x^4 + 1 modulo 3, register preset to 1, sent negated with its last trit first. Only whole frames with a right check for the own station or for all are kept. The fourth one that arrives while three wait is lost. A reset forgets everything, also the frame on the wire. How TernDOS uses it: 04-os.md.

**Copies** (since 2026-12-26) go over the bus, three trytes per transaction, in the bursts and pauses of U19: at most 27 moves, then 27 cycles for the processor. The chip asks for the bus in the cycle after the order. The last move takes the one, two or three trytes that are left. The longest frame needs 121 moves, about 480 cycles at two wait states. Until the copy is over a program must leave the memory alone, so it waits until trit 3 of STATUS is 0. Only then the sender begins, and only then the place of a fetched frame is free and LENGTH shows the next one. Writes to RAM empty the caches. Until 2026-12-26 a copy took no time at all.

### k=13, counters (base 117)
U17, three independent 18-trit counters, in the tradition of the 8253. U10 stays the heartbeat of the operating system; these belong to programs.

| Port | Name | Meaning |
|---|---|---|
| 117 | CHANNEL | -1, 0 or +1: the counter the ports 118 to 121 talk to. Reset 0 |
| 118 | COUNT | read: what is left |
| 119 | RELOAD | the period, in steps of the source |
| 120 | COMPARE | the pin OUT of the counter is + while COUNT is greater than COMPARE, - while it is not, and 0 while the counter stands still |
| 121 | MODE | trit 0: + runs, 0 stands still; a start from standstill loads COUNT from RELOAD, and a + written while it runs changes only the other trits. Trit 1: 0 starts again at the end, + runs once and stops. Trit 2: what it counts: 0 CPU cycles, + rising edges on its pin IN, - the ends of the counter before it (0 follows -1, +1 follows 0, -1 follows +1). Trit 3: + asks for an interrupt at the end. Reset 0 |
| 116 | ENDED | read: trit 0, 1, 2 is + when counter -1, 0, +1 has come to its end. Write: every + trit acknowledges. Line 7 is held while a counter that may interrupt has an unacknowledged end |

COUNT behaves as in the timer U10: when the next value would no longer be positive RELOAD is loaded and the counter has ended, so the period is exactly RELOAD steps. The news of an end takes one cycle to a counter that counts the ends of this one. A period of 0 or less stands still. The pins OUT and IN of the three counters are on J10 beside the 18 pins; IN passes two flip-flops like every other input. With COMPARE a pin gives pulses of any width, and with a third level it can also say that it is off.

### k=15, binary coprocessor (base 135)
U27 (since 2027-01-01) calculates with 32 bits. Its registers are A, B and UPPER, and a ternary register NUMBER of 18 trits.

| Port | Name | Meaning |
|---|---|---|
| 135 | ORDER | write, the trits 0 to 2: 1 A and B, 2 or, 3 exclusive or, 4 not A, 5 A + B, 6 A - B, 7 A · B (the upper 32 bits go to UPPER), 8 A / B without signs (the rest goes to UPPER), 9 A to the left by B mod 32 places, 10 to the right, 11 to the right with the sign, 12 round to the left, 13 A and UPPER change places, -1 B = A, -2 NUMBER = A as two's complement, -3 NUMBER = the upper 16 bits of A, and A turns by 16 places. 0 and the others start nothing |
| 135 | STATUS | read. Trit 0: sign of A as two's complement. Trit 1: + the bit that left a sum or a shift, or a borrow. Trit 2: + a sum or difference has the wrong sign, or A does not fit into NUMBER. Trit 3: + at work, - finished or A written directly, 0 nothing since the reset. So STATUS is above 0 only while the chip works |
| 136 | NUMBER | write: A = the number as two's complement. Read: NUMBER |
| 137 | SECOND | write: B = the number |
| 138, 139 | HALF, SECOND HALF | write: a number from 0 to 65535 becomes the lower half of A or B, and the old lower half the upper one |
| 134 | BYTES | write: a word with two loose bytes, the first in the lower tryte. Both go into the CRC-32 in A, polynomial EDB88320 (hexadecimal) |
| 133, 132 | LOW, UPPER | read and write: the bits 0 to 15 and 16 to 31 of A as the trits 0 to 15 of a word, 0 or 1. Written, only + is a 1 |
| 131 | BITS | read only, always 32 |

- Cycles from the end of the write on: 2 and one for each step. Steps: 32 for 7, 8 and -2, 16 for -3, the number of places for a shift, 18 for a write to 136 and 137, 11 for 138 and 139, 0 for the rest. BYTES takes 12. Writing LOW and UPPER takes none.
- While the chip works, writes to all its ports are ignored.
- A number on its way in (134, 136 to 139) goes through NUMBER and UPPER. So fetch the upper half of a product, with order 13, before the next number.
- A / 0 is 4294967295, and the rest is A. There is no trap.
- There is no interrupt. A reset makes all registers 0. They are part of a snapshot (version 17); an older one loads with the chip at rest.

### k=16, math chip (base 144)
U25 (since 2026-12-27) calculates with floating point numbers: 18 trits, the upper 4 the exponent e, the lower 14 the mantissa m, value m · 3^e with m between a half and one and a half. This is the `float` of Tern C, and every result is trit by trit that of `os/lib/float.c`.

| Port | Name | Meaning |
|---|---|---|
| 144 | COMMAND | write, the trits 0 and 1: 1 A + B, -1 A - B, 2 compare (RESULT -1, 0, 1), 3 A · B, -3 A / B, 4 whole number A to float, -4 float A to whole number, cut towards 0, -2 the same, to the nearest. 0 starts nothing. 9 added: pulse interrupt line 11 at the end |
| 144 | STATUS | read. Trit 0: sign of RESULT. Trit 1: + too large, RESULT is the largest number; - too small, RESULT is 0. Trit 2: + divided by 0. Trit 3: + at work, - finished, 0 no order since the reset |
| 145, 146 | A, B | read and write. An order does not change them |
| 147 | RESULT | read only |
| 148 | MANTISSA | read only, always 14 |

- An order takes, from the end of its write on, 4 clock cycles (1, -1, 2), 16 (3), 34 (-3), 2 (4) or 6 (-4, -2). Then RESULT, STATUS and the pulse are there together.
- While the chip works, writes to all its ports are ignored. RESULT may show unfinished digits then.
- x / 0 is the largest number with the sign of x and trit 2 of STATUS; 0 / 0 is 0 with trit 2. A float too large for a whole number gives what float.c gives, and trit 1.
- A reset makes all registers 0.
- **The socket may be empty.** Then all five ports read 0 and writes are lost. The switch SW4 takes the power from the chip, which does the same; when it comes back the chip is as after a reset. Software asks MANTISSA, or finds STATUS 0 after an order.
- The registers, the step in progress included, are part of a snapshot (version 14). An older snapshot loads with the chip in its socket and all registers 0.

### k=17, bus watcher (base 153)
U26 (since 2026-12-31) reads along on the bus. It knows three places in memory and has nine counters.

| Port | Name | Meaning |
|---|---|---|
| 149 | CONTROL | trit 0: + it runs, else it stands still. Trit 1: + a touch asks for an interrupt. Writing + to trit 2 sets all counters to 0; that trit is not stored |
| 150 | SELECT | trit 0: the place that FROM, TO and KIND belong to, -, 0 or +. Trits 1 and 2: the number of the counter in COUNT, -4 to 4 |
| 151, 152 | FROM, TO | first and last address of the place |
| 153 | KIND | trit 0: + reads, - writes, 0 both. Trit 1: + the place is watched |
| 154 | HIT | read: 0 nothing, else trit 0 is +. Trit 1: the place. Trit 2: + it was read, - written. Trit 3: + another chip than the processor did it. Trit 4: + there were others after it. Any write acknowledges |
| 155 | ADDRESS | read only: where the transfer of HIT began. It stays after the acknowledge |
| 156 | COUNT | read only: the chosen counter |

- Counters: -4 finished instructions, -3 fetches, -2 loads and -1 stores of the processor over the bus, 0 transfers that touched a place, 1 IN and OUT, 2 cycles in which the processor waited for the memory, 3 cycles of sleep (HALTED), 4 cycles in which another chip had the bus. They wrap like CYC.
- A transfer touches a place when one of its trytes lies in it. A load that the data cache does not have moves three trytes; what the cache answers is no transfer. Fetches and ports touch nothing. FROM must not be greater than TO: the chip only asks whether the transfer begins before the end and ends behind the beginning. A transfer that goes on from the last address to the first is not noticed.
- When a transfer ends in cycle n, HIT shows it from cycle n + 2 on, and the latch of line 12 is set from n + 3 on. The line is held until the acknowledge. A touch that arrives together with the acknowledge stays as a new one.
- HIT keeps the first touch. When a transfer touches several places, the lowest one is noted, and it counts once.
- A reset makes all registers 0. They are part of a snapshot (version 16); an older one loads with the chip at rest.

## Bus signals

One transaction moves up to three trytes and takes 1 + W cycles, where W is the wait-state setting (default 2).

| Signal | Trits | Meaning |
|---|---|---|
| A | 18 | address |
| D | 27 | data, lane 0 = tryte at A |
| RW | 1 | + read, 0 idle, - write |
| SIZE | 1 | - tryte, 0 word, + three trytes |
| SPACE | 1 | + memory, - ports |
| READY | 1 | + when the transaction completes this cycle |
| IRQ | 1 | + when an enabled interrupt is pending |
| VEC | 4 | vector number offered with IRQ |
| HOLD, HLDA | 1 each | another chip asks for the bus; the processor has let go of A, RW and SIZE. The program goes on as long as the caches have what it needs, see below |
| STOP, STOPPED | 1 each | the debug connector J2 asks the processor to stop fetching; the pipeline is empty and nobody has the bus (since 2026-12-31, before that J2 used HOLD) |
| LENT | 1 | + while HLDA or STOPPED is +: the processor does not have the bus |
| RESET | 1 | + resets |
| CFLUSH | 1 | + empties the caches: after a request to the host bridge U13, which may have written anywhere, and during a reset |
| CDROP | 1 | + while U12, U16 or U19 writes: the caches drop the trytes at A, as many as SIZE says |

One trit per control function is the point: the binary 8086 needs separate read, write and idle encodings.

### Sharing the bus

Three chips can take the place of the processor: the disk controller U12, the network controller U16 and the block mover U19. They form a chain: U12, U16, U19, U1. Each chip has HOLD and HLDA twice, towards its neighbour on either side. Nobody stands in front of U12, so its HOLD_IN is tied to -.

- A request goes on towards the processor from chip to chip. The answer comes back the same way and stops at the chip that has the bus.
- Whoever stands farther from the processor goes first. A chip takes the wires one cycle after it sees HLDA, if nobody in front of it asks.
- A burst that has begun is never cut off. A burst is at most 27 moves.
- After its burst a chip waits before it asks again: U16 and U19 for 27 cycles, U12 for 81 (not within a sector while the processor sleeps), because its transfers are long and programs go on beside them. Only cycles in which the processor has the bus count (LENT is not +), so three busy chips still leave it its share. The 81 cycles in which U12 prepares are counted in the same way.
- An interrupt has to wait for at most one burst of each chip that is asking, or two of U12 when the processor slept, and only if its handler is not in the cache.

**When the processor lets go** (since 2026-12-31; before, it finished everything in the pipeline first and then stood still).

- HLDA goes to + in the first cycle with HOLD at + in which no transaction is under way. If an instruction and a chip want the bus in the same cycle, the chip goes first.
- SWP reads and writes without anybody in between, and so does an access to a word in two pages.
- While HLDA is +, instructions and data that are in the caches are used as always. The first fetch or access that needs the bus waits for the end of the loan. Stores, IN and OUT always need it.
- With STOP at + no new loan begins. One that has begun runs to its end, and only then STOPPED can go to +.

**What a program must not do.** What it sees of a tryte that a chip is moving at that moment, as data or as code, is not defined: the value from before or the one from after. The same goes for what the chip sees of a tryte that the program is writing. So a program does not touch the memory of a transfer between the order and its end (STATUS or the interrupt). Afterwards everything is as it should be, without emptying any cache. The simulator makes use of this rule: the fast engine carries out a whole loan at once.


## Clock

The clock is itself ternary and steps `-`, `0`, `+`, `0`. The master latch of every flip-flop is open at `-`, the slave latch at `+`, and both are closed at `0`. That gap replaces the two non-overlapping clocks a binary design needs. State changes on the way into `+`.
