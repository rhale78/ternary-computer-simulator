# Not built, and why

What was thought about and not done. One list, the most useful first in each group, with what it would take. Longer texts about JPG and JavaScript follow below it. The machine runs at 5 MHz; one simple instruction takes one cycle at best, a multiplication 20.

Numbers marked *measured* come from this machine. All others are estimates, good for the order of size and not more.

## The list

### What a user would notice

| Not done | What it would take |
|---|---|
| [JPG pictures](#jpg-pictures) | A reader of about 600 to 900 lines; everything around it is there |
| Checks for pointers and array parameters in Tern C | A pointer would have to carry the length of what it points at, which changes how every function is called |
| More mathematics (asked for on 2026-12-27; cube root, log2 and log3 are there since 2026-12-31) | Functions for matrices are there since 2026-12-31, too (`matrix.h`, `use matrix`). In this order: an order "multiply and add" in the math chip U25 for them; the square root in U25, digit by digit like a quotient; last `sin`, `cos` and `log` in hardware, only if measurements ask for it |
| `on release(key)` in Tercet | Since 2026-12-31 a program can ask which keys are down (`dos_held`, `HELD`, `held`). An event for the release would need the kernel to hand releases to programs that want them |
| A download that only has to be started (asked for on 2026-12-27) | The package can be made since 2026-12-31 (`node tools/package.mjs`). Offering it for download is still to be decided, see [COMPLIANCE.md](COMPLIANCE.md) |
| Trying it without installing anything (asked for on 2026-12-27) | Built on 2026-12-31: [the simulator in a web page](simulator/in-the-browser.md). It is not published anywhere yet |
| Games (asked for on 2026-12-27) | See [below](#games) |
| Two gamepads, and sticks that say how far (asked for on 2026-12-27; one gamepad works since 2026-12-31) | A second one could go on bank A. How far a stick is pushed needs several pins for each direction, or a chip of its own |
| Better sound (asked for on 2026-12-27; an envelope of 16 trits and one trit for left, both, right are there since 2026-12-31) | Next: nine voices (VOICE with two trits). More wave shapes (2027-01-02): a second trit in WAVE gives nine, and the three of today keep their numbers; sine, sawtooth, narrow pulses, a short noise that sounds like metal. Recorded sound (the owner, 2027-01-02, for later): U14 reads it out of memory by itself, one tryte for each sample, and a microphone goes the other way. That needs a converter in each direction, and a lesson could show both. Volumes below 0, which turn a wave over. Names of notes such as `C#4` in BASIC, C and Tercet; `ENVELOPE` and `SIDE` for BASIC, TB and Tercet, and a choice in `MUSIC` |
| Breadboard for the pins (asked for on 2026-12-27) | Since 2026-12-31 the Lab has parts that join a circuit with J10, and the sample `TRUTH` prints its truth table. Still open: a motor and other parts that move, voltages and currents (would need a solver of their own), an answer in the same cycle instead of 30 times in a second, a lab in the courses |
| Subscript and superscript; sprites with three depths (asked for on 2026-12-27; italic, struck through and pictures with "transparent" are there since 2026-12-31) | Subscript, normal, superscript is one trit more and needs a third tryte for each cell: every program that writes cells itself would have to change. Sprites behind, level with or in front of the background; edges and changes between two pictures as darker, same, brighter |
| Programs for other languages than English | Every text of the system and the page gathered in one place, and translators |
| Real use on a telephone or tablet | A keyboard of its own on the page and layouts for a narrow screen; today you can look, but hardly work |
| Stepping back over serial port, network, keyboard and disk | Each device would have to record what it held before every step |
| A deadlock of semaphores or conditions found while other threads still run | The kernel would have to know who is able to signal each of them |
| [JavaScript](#javascript) in the browser | An interpreter, a tree of the page and rules of safety: the largest single piece of work there is |

- **Left out on purpose:** web servers that answer only over a protected connection cannot be reached from this version.

### Speed of the machine

| Not done | What it would take |
|---|---|
| [Lists of orders and larger buffers in the chips](#disk-and-network-caches-buffers-lists-of-orders) | U12 and U16, both engines and the drivers. A larger disk cache was measured and is not worth it |
| Guessing where `RET` goes (asked for on 2026-12-27; **measured on 2026-12-31, not built**) | Every `RET` leaves 3 empty slots. Counted in seven real programs (`dir`, `cc`, `tct`, `TIDE`, `BASIC`, `WIN`, `SORTS`): 1.1 to 3.6 % of the instructions are a `RET`. A stack of 3 addresses in U1 would guess 81 to 99 % of them, one of 9 addresses 97 to 99.9 %. Even if all were right, that saves **0.4 to 3.4 % of the cycles**, mostly 1 to 2 %, for 162 flip-flops more and a change in both engines. Where the cycles of these programs go: work 32 to 41 %, waiting for instructions 12 to 25 %, waiting for data 11 to 15 %, all jumps together 10 to 16 %, bus shared 1 to 5 %, load-use 3 to 6 %, multiplying and dividing 1 to 4 % (`SORTS` 30 %). Better instruction caches come first |
| Quotient and remainder from one division, both halves of a product from one multiplication (asked for on 2026-12-27) | `MulDiv` has both in `low` and `high` at the end and gives one of them. Two results need a second register to write, or a special register that keeps the other half for the next instruction. 20 cycles instead of 40; `printf` divides for every digit. The compiler has to notice `a / b` beside `a % b` |
| A multiplier that does all 18 trits at once (asked for on 2026-12-27) | 18 rows of trit products and adders that pass the carries on side by side, in two or three pipeline steps. Many more transistors, so an option of the build like the carry-select adder, not the standard. Division stays at 20 cycles. The clock period must be measured again |
| Faster division (asked for on 2027-01-01; **measured, not built**) | 70 to 99 % of the dividends have at most nine trits, so half of the 20 steps only move zeros. With a second way in for short numbers, such a division would need 11 cycles, for about 40 gates. But most programs divide for less than 1 % of their time (`PACK` 3 %, `cc` 1 %), so they would gain 0 to 1.4 %. Most divisions are by 2, which ternary cannot shift; a chain like that of the adder could halve in one cycle |
| SHA-256 in the binary coprocessor (2027-01-01) | U27 is there ([binary-chip.md](hardware/binary-chip.md)) and makes CRC-32. SHA-256 still takes 33,000 cycles for each 64 bytes, three quarters of the time of `HASH`. In gates it would be about 64 cycles, and a block would take 400 with the way there. The price: some 1,000 flip-flops and 2,000 gates, 80,000 transistors or 18 % of the board, for one command. With memory cells instead of flip-flops and four cycles for a round it may be a third of that |
| Smaller storage cells (asked for on 2026-12-27) | The 3,360<!--=board.flops--> flip-flops of the board have 48 to 63 transistors each and make up almost half of all transistors. The page guard can be built that way since 2027-01-02 (**Large page guard**). Next the registers as memory cells with their own read and write lines, then a smaller flip-flop. Timing, transistor simulation, drawings and all counts in the texts change |
| **A better fill of the instruction cache** (asked for on 2026-12-27 for data; **measured on 2027-01-01, not built: the owner said no**) | A miss reads three trytes from the beginning of the instruction, though the first one or two are often there already. Read from the first **missing** tryte on, and straight code misses in two of three instructions instead of all. Measured with the large caches: `tree` 13 % faster, `cc` and `grep` 9 %, `asm` 7 %, `basic` 3 %, `fc` and `sort` 2 %, no memory cell and no bus transaction more. In the data cache the same rule gives at most 1 %. It takes about 20 flip-flops and some selectors in Fetch, and both engines. **The price is in the texts:** nearly every cycle count of the book, the labs and the answer keys changes, because every program runs through new code |
| **A mark of the owner in the page guard** (the owner, 2027-01-01: on the list; **measured the same evening, not built**) | After a switch to another program each page is looked up again. One trit in each of the 27 entries could say to which of three programs it belongs, for about 27 flip-flops and a comparison in each entry (an estimate); three whole lists would cost a fifth of the board. Measured, as a part of the time in which the processor is awake: `WIN` with nothing to do and three programs in a pipe 0.0 %, `WIN` with `DIAG` at work 0.5 %. The worst case, two programs of 28 pages that do nothing but take turns, 39.6 %, and there the mark would not help: 56 pages do not fit into 27 places. **Without hardware** the kernel could note the pages of a program and enter them all at the switch, as a wish of the program. That would help in the worst case, and no program of the system comes near it |
| **81 entries in the page guard as the standard** (an option since 2027-01-02, off: [processor.md](hardware/processor.md#usual-and-large-page-guard)) | `PACK` saves 11.8 % of its cycles, `SORT` 3.6, `CC` 3.4, `GREP` nothing, and the board has fewer transistors with it, because the entries are memory cells. Most cycle counts of programs under TernDOS would change, and the book and five courses explain nine sets and count with 27 pages |
| Counters inside the processor | The bus watcher U26 is there since 2026-12-31: it counts, and it notices who touches one of three places ([watch-chip.md](hardware/watch-chip.md)). What it cannot see from outside: hits and wrong guesses, loads that the data cache answers, and the very instruction that did it. That would take registers in U1 and an instruction to reach them, because all nine special registers are in use |
| More shared libraries (five since 2027-01-02, [spec 14](spec/14-shared-libraries.md)) | Packing, pictures and Tercet still stand in several programs each. Four more plans have room, nine is the limit of the header. The programs with index checks (`WIN`, `BROWSE`, `WEB` and others) would need a library with checks of its own |
| A second processor (asked for on 2026-12-27) | A second T18 on the board, two caches that must agree, a start signal and an interrupt from one to the other, and a kernel that runs threads on both. Large |
| Two trytes at once, memory that corrects itself, a watchdog (asked for on 2026-12-27) | Add and compare both trytes of a word in one instruction; check trits for each word ([codes](book/6-deep/10-codes.md)); a counter that resets the machine when no program winds it up |
| Full pipeline speed and breakpoints for mapped programs | A table of pages beside each cache, as real processors have, and a debugger that translates the addresses |

### Looking inside

| Not done | What it would take |
|---|---|
| A film of `SWP` in the view Processor | Recording the films anew; a first try made 8 web tests fail, which have to be looked at |
| A block view of the address translation | A drawing in `web/src/explorer/blocks` with its test |
| Cache banks as gates | Writing them as the memory chips of **Video: every gate** are written; the drawing gets very large and the gates slower |
| `DIAG` seeing a change of the picture in the middle of a frame, or the monitor wires | A port that tells where the beam is |

### Proof and testing

| Not done | What it would take |
|---|---|
| A test on macOS | A Mac, the SDK, and a day with the whole test run |
| The Verilog on a real FPGA | A board with enough room (at least 18,400 LUTs were estimated before the later chips) and the work of placing, routing and timing. The export has two bits for a trit, so no pin needs a negative voltage. Real ternary wires outside would need converters: two comparators for each input, a switch to three voltages for each output |
| A note on the supply of a real board | The drawing has 7805 and 7905. For more current: two isolated 5 V supplies in series with the middle as 0 V. Two capacitors alone do not hold the middle when + and - draw different currents |
| A test with a real screen reader | Someone who uses one, and an hour of their time |

## Disk and network: caches, buffers, lists of orders

Asked for by the owner on 2026-12-27 for a later round. **Measured and partly built on 2027-01-01.** The time was not where the plan below looked for it:

| Measured | Before | After | What was done |
|---|---|---|---|
| `NET COPY` of a text, for each tryte | 184 cycles | 57 | three characters of six trits in a word, larger blocks, a faster check, less copying and fewer system calls ([network.md](hardware/network.md)) |
| `NET COPY` of a program | 152 | 69 | the same without the packing |
| Reading and writing a file of 180,000 trytes | 278 ms | 147 ms | the disk pauses for 81 cycles after a burst and not 162, and not at all within a sector while the processor sleeps ([disk.md](hardware/disk.md)) |
| `TIDE /?`, `BASIC /?` | 173, 263 ms | 139, 229 ms | the same |
| `CC LIFE.C` | 4,823 ms | 4,726 ms | the same. Only 1 % of it is waiting for the disk |

During a `NET COPY` the wire was busy for 7 % of the time (35 % now), and both processors worked for 97 %. So steps 3 to 5 of the table below would make chips faster that already wait for the programs. They are worth building to **show** how a modern card works, not for speed.

**What is there already**

| Part | Today |
|---|---|
| Disk cache | in the kernel (`os/kernel/disk.c`): 81 sectors, 59,049 trytes, written late. Whole sectors of a file go past it, straight into the memory of the program |
| Buffer in the disk controller U12 | one sector |
| Buffer in the network chip U16 | one frame to send, three received ones; behind it nine datagrams for each open port, in the kernel |
| Memory to device and back | U12 and U16 take the bus and fetch or bring their trytes themselves. U19 moves blocks from memory to memory |

**On a PC.** The first ones had one DMA controller (the 8237) that moved trytes for several devices. Today nearly every device has its own: a drive or a network card is master of the bus and reads its orders from lists in memory. The TERN-1 is built like the second kind, but without the lists: each order is written into registers, for one piece of memory.

**What could be added, the most useful first**

| Step | What it is | What it would take |
|---|---|---|
| 1. Larger cache: **measured on 2026-12-31, not worth it** | 243 or 400 sectors instead of 81 | `CC LIFE.C`: 4,902 ms with 81, 4,816 with 243, 4,823 with 400. `TCT HILO.TCT`: 4,500, 4,361, 4,367. `TREE C:\`: 549, 548, 535. Copying the C samples: 663, 636, 635. So 0 to 4 % |
| 2. Reading ahead | Who reads a file from the front gets the next sectors before asking | Would gain even less for the same reason: the time goes into the programs and not into the disk |
| 3. Lists of orders | The chip reads its next orders from a ring in memory, each with an address and a length. The network chip puts received frames into free places of the kernel by itself | U12 and U16 in gates and in the fast engine, the drivers, `DIAG`, the block diagrams. Fewer interrupts, and nothing gets lost while the kernel is busy |
| 4. More room in the chips | For example nine received frames instead of three, and several sectors in U12 | More memory cells and wider counters |
| 5. Disk to network without the memory | For `NET COPY` and servers | An order that both chips understand. The frame needs its header and check in front and behind, so the gain has to be measured first |

**What to know before starting.** The disk of the TERN-1 has no motor and no head: the platter gives a whole sector in one cycle, and only the way over the bus takes time (811 to 1,470 cycles for a sector). So a cache *inside the controller* would save nothing here. A cache in *memory* saves the bus and the order. To show why real drives have a buffer, the disk would first need an option with the times of a real one: moving the head, waiting for the sector. Measure `NET COPY` and the start of a large program before and after each step.

## Courses: what is missing for all of computer science

Asked for by the owner on 2026-12-27. The path for homeschooling explains how a computer works; it is not yet a course on all of computer science. In this order:

| Step | What |
|---|---|
| 1 | **Binary beside ternary** in the homeschool path: a part "the same in binary" in each unit where it fits, and units of their own about bits and bytes, hexadecimal, two's complement and codes for text |
| 2 | **Algorithms and data structures:** searching, sorting, lists, trees, tables, how the time grows; in Tercet and Python side by side, measured on the TERN-1 |
| 3 | **Databases; ethics and privacy; artificial intelligence** with the digit demo; working on a program with others: tests and versions |
| 4 | **Processors of today** for the architecture course: out-of-order execution, guessing ahead and the attacks on it, several cores, with a small model instead of a change to the T18 |

No teacher and no child has tried the courses yet. That is worth more than any new unit.

## Games

Asked for by the owner on 2026-12-27. Own programs, own names, own pictures, own music and own levels. The idea of a kind of game is free for all; the program, the pictures, the levels, the music and the name of a known game are not, and a copy that looks the same can be a problem even with new code.

| Game | What it shows | Needs |
|---|---|---|
| Small ones: **done on 2026-12-31** as `TILES`, `CARAVAN`, `MOLES` and `ICICLES` in `C:\SAMPLES` | the first programs with a loop, for lessons | |
| A platformer: **done on 2026-12-31** as `TUMBLE`, five rooms without scrolling | sprites, gravity as a trit | |
| A maze seen from inside: **done on 2026-12-31** as `WARREN`, about 26 pictures a second | rays, tables for sine, dividing by distance; fast drawing | |
| Two players over the network: **done on 2027-01-01** as `POISE`, a pair of scales with trits for weights | messages, waiting, what happens when one gets lost | |

Falling blocks: courts have protected the look of the best known one, so not the same field, pieces and colours. No code of Doom: it is under the GPL, which does not go with the MIT licence of this repository, and its levels and pictures are not free.

## JPG pictures

**What it is:** the usual format for photos. `image.h` reads PNG, GIF and BMP; a JPG is recognized and refused with a sentence that says so.

**What it would take**

- A reader for the ordinary kind (baseline): Huffman codes, the zigzag order, the tables that say how coarse each part is, and the step that turns 8 x 8 numbers back into 8 x 8 points (an inverse cosine transform). Then brightness and two colour differences become red, green and blue. About 600 to 900 lines, twice the reader for PNG, which has 416.
- Many pictures of the web are of the progressive kind. It sends the whole picture coarsely first and refines it. All numbers of the picture have to stay in memory until the end: about 1.5 to 3 numbers for each point, so 1.5 to 3 million trytes for a picture of a million points.
- Tests with damaged and hostile files, as for the other formats.

**What it would cost at 5 MHz**

| Step | Cycles for each point, estimated |
|---|---|
| Unpacking the codes | 20 to 60 |
| Back from 8 x 8 numbers to points, about 180 multiplications for a block | 120 to 180 |
| Colours | 80 to 120 |
| Together | 220 to 360 |

A picture of 432 x 288 points would take 5 to 9 seconds. That is about as long as a PNG of this size (*measured*: 6 to 15 seconds, depending on what is in it). A photo of a telephone with 12 million points would take about 10 minutes or more. There is a short cut: only the mean of each block, one point for 64, needs no transform and is enough for a small view.

Three-valued numbers give no advantage here. The format is made of bits, bytes and powers of two.

**Why not now:** the owner decided against it for this round. PNG, GIF and BMP cover drawings, icons and screenshots, and VIEW, Paint and the browser had to learn what to do with pictures at all first. Of the entries on this page it is the one with the best relation of use to work: everything around it (`image_read`, limits, scaling, colours) is there, so only the reader is missing.

**Until then:** save the photo as PNG or BMP on another computer, best not larger than 648 x 486.

## JavaScript

**What it is:** the language of scripts in web pages. `BROWSE` and `WEB` skip scripts.

**What it would take**

- The language: a reader for its grammar, a machine that runs it, functions with their surroundings, objects with prototypes, exceptions, regular expressions, text functions, and a memory that cleans up after itself. The smallest engines that others have written have ten thousand lines and more; the whole browser here has about 6,000, `TB` about 3,000.
- Its numbers. JavaScript demands binary floating point with 64 bits, and pages rely on it, for example on whole numbers up to 2^53 and on `&` and `>>` with 32 bits. The TERN-1 has neither. Each addition would be a small program of some hundred cycles. Taking ternary numbers instead would be faster and wrong.
- The page as objects (the DOM), events, timers, and loading in the background. Today the browser reads the text of a page once and lays it out line by line; it keeps no tree. That would have to be written anew, with style sheets, because scripts ask for places and sizes.
- Safety. A script is a program of a stranger. It needs limits on time and memory, a rule for which server it may talk to, and an answer for everything it may read. The browser is safe today mostly because it does so little.

**What it would cost at 5 MHz:** an interpreter would do some ten thousand simple steps in a second. Many pages of today bring a million letters of script or more. Reading those once, at 100 to 200 cycles for a letter, takes 20 to 40 seconds, before anything runs. Memory would do for small scripts; the pages that need scripts are not small.

**Why not now:** it is the largest single piece of work one could add, and the result would still not open the pages people would try first. It would also end two promises that are easy to keep now: nothing is fetched that the user did not ask for, and a page cannot find out anything.

**What helps instead:** pages that work without scripts work here. For programs on the TERN-1 itself there are Tern C, Tercet and TB.

