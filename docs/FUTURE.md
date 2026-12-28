# Not built, and why

What was thought about and not done. One list, the most useful first in each group, with what it would take. Longer texts about JPG and JavaScript follow below it. The machine runs at 5 MHz; one simple instruction takes one cycle at best, a multiplication 20.

Numbers marked *measured* come from this machine. All others are estimates, good for the order of size and not more.

## The list

### What a user would notice

| Not done | What it would take |
|---|---|
| [JPG pictures](#jpg-pictures) | A reader of about 600 to 900 lines; everything around it is there |
| Checks for pointers and array parameters in Tern C | A pointer would have to carry the length of what it points at, which changes how every function is called |
| More mathematics (asked for on 2026-12-27) | In this order: `cbrt`, `log2` and `log3` in `os/lib/math.c`, and in Tercet and `TB`; functions for matrices, with an order "multiply and add" in the math chip U25; the square root in U25, digit by digit like a quotient; last `sin`, `cos` and `log` in hardware, only if measurements ask for it. For `log3` and `cbrt` the exponent of a float already counts powers of three |
| Keys that are held, and their release (asked for on 2026-12-27) | U11 reports a release; the kernel drops it (`os/kernel/kbd.c`). It would keep a table of the keys that are down, for programs to ask, and give releases to those that want them. A lost window or console must count as "all released". Then `on release(key)` in Tercet and a function in `TB` |
| A download that only has to be started (asked for on 2026-12-27) | Today .NET SDK and Node.js have to be installed and the first start builds everything. One ZIP for Windows and one for Linux with the server, the page, the book and the system disk already built; the notices of the packages inside; a check on a computer without any tools |
| Exercises that check themselves (asked for on 2026-12-27) | A program on TERN-1 that runs what the student wrote, compares with what is expected and says in plain words what is wrong. No data leaves the computer |
| Trying it without installing anything (asked for on 2026-12-27) | The machine inside a web page. Nobody has tried whether the engine runs there and how fast. First a small trial with the fast engine and a disk that is only read |
| Games (asked for on 2026-12-27) | See [below](#games) |
| Gamepad (asked for on 2026-12-27) | The browser knows gamepads. Ports for sticks and buttons (one trit for each direction: left, middle, right), a call of the kernel, `STICK` and `STRIG` in BASIC and `TB`, a value to watch in Tercet. After held keys. The page asks for nothing until somebody plugs one in and presses a button |
| Pages that are made by programs (asked for on 2026-12-27) | `HTTPD` shows the files of one folder today. New: a program in one special folder is run, gets the question of the browser, and what it writes is the page, for example a clock in Tercet. Only programs of that folder, never a command line put together from the address; limits for time and length; `POST` for forms. Later, only if wanted: a way for the browser of the PC to see the page, on this computer only, which needs its own look at safety |
| Better sound (asked for on 2026-12-27) | In this order: an envelope for each voice, written as a row of trits (+ louder, 0 stay, - softer) with a speed; nine voices; one trit for each voice that says left, both or right, and a second speaker wire; more wave shapes; recorded sound that U14 reads out of memory by itself. U14 in gates and in the fast engine, the page that makes the tones, `dos_voice`, `PLAY`, `MUSIC`. The voices are most of the 33,450 transistors of U14 today, 7,555 each |
| Breadboard for the pins (asked for on 2026-12-27) | A view where a student puts parts on a breadboard (lamps, buttons, resistors, motor, gates of the library), joins them with wires to J10, and drives them with a program through U18 and U17. First parts with levels only; voltages and currents would need a solver of their own. Circuits are saved with the disk; lessons and a lab for the courses |
| Recognizing a drawn digit (asked for on 2026-12-27) | A small net with weights of -1, 0 and +1, trained on a PC, run by TERN-1; draw in Paint, get a guess, watch the weights add, subtract or skip. Uses the instruction for ternary weights, but works without it. Before it goes public: look again at [COMPLIANCE.md](COMPLIANCE.md), and at the licence of the training pictures |
| More functions for text (asked for on 2026-12-27) | Tern C: trim, replace, simple patterns. Tercet: patterns. `TB`: replace and split. One matcher for patterns in the library, used by all |
| More text styles, pictures with "transparent" (asked for on 2026-12-27) | In the text cell free today: - of the trits for underline and blink, and all character codes below 0. That is room for struck through and italic without more memory. Subscript, normal, superscript is one trit more and needs a third tryte for each cell. For pictures: one trit for a dot, black, white or transparent, nine dots in a tryte | Also: sprites behind, level with or in front of the background; edges and changes between two pictures as darker, same, brighter
| Programs for other languages than English | Every text of the system and the page gathered in one place, and translators |
| Real use on a telephone or tablet | A keyboard of its own on the page and layouts for a narrow screen; today you can look, but hardly work |
| Stepping back over serial port, network, keyboard and disk | Each device would have to record what it held before every step |
| A deadlock of semaphores or conditions found while other threads still run | The kernel would have to know who is able to signal each of them |
| [JavaScript](#javascript) in the browser | An interpreter, a tree of the page and rules of safety: the largest single piece of work there is |

- **Left out on purpose:** web servers that answer only over a protected connection cannot be reached from this version.

### Speed of the machine

| Not done | What it would take |
|---|---|
| [Larger disk cache, reading ahead, lists of orders, larger buffers in the chips](#disk-and-network-caches-buffers-lists-of-orders) | The first two only the kernel; the others U12 and U16, both engines and the drivers |
| The processor goes on from its caches while the disk, the network or the block mover has the bus | U1 would have to stop only when it needs the bus, not as soon as it is asked for it; both engines and their timing would change |
| Guessing where `RET` goes (asked for on 2026-12-27) | Every `RET` leaves 3 empty slots, because the address comes from memory. A small stack of return addresses in U1: `CALL` puts one on it, `RET` goes on there and compares with the real one. A wrong guess (a trap, a change of thread, a program that changes its stack) must only cost time. Both engines, a switch in CFG, the films and the pages about the pipeline. Count the `RET`s of real programs first |
| An instruction for sums with weights of -1, 0 and +1 (asked for on 2026-12-27) | Some models of artificial intelligence use such weights: each value is added, subtracted or left out, so no multiplier is needed. The adder can already do this with a factor of one trit. Small form: one value for each instruction, with the weight taken from the lowest trit of a word that moves on. Large form: several values at once, with more adders. Needs a number in the instruction set, the assembler, a function in Tern C, a sample and a comparison with `MUL` |
| Quotient and remainder from one division, both halves of a product from one multiplication (asked for on 2026-12-27) | `MulDiv` has both in `low` and `high` at the end and gives one of them. Two results need a second register to write, or a special register that keeps the other half for the next instruction. 20 cycles instead of 40; `printf` divides for every digit. The compiler has to notice `a / b` beside `a % b` |
| A multiplier that does all 18 trits at once (asked for on 2026-12-27) | 18 rows of trit products and adders that pass the carries on side by side, in two or three pipeline steps. Many more transistors, so an option of the build like the carry-select adder, not the standard. Division stays at 20 cycles. The clock period must be measured again |
| Smaller storage cells (asked for on 2026-12-27) | The 2,788 flip-flops of the board have 48 to 63 transistors each and make up 48 % of all transistors. First the page guard (634 of them) and the registers as memory cells with their own read and write lines, then a smaller flip-flop. Timing, transistor simulation, drawings and all counts in the texts change |
| A word at the end of a page (asked for on 2026-12-27, first of all) | The page guard looks only at the first tryte of a word, so a program can read or write one tryte behind its last page. The repairs are compared in [the book](book/6-deep/13-open-problems.md), problem 2 |
| A better fill of the data cache (asked for on 2026-12-27) | A miss brings three trytes and a word has two, so walking over a row of words misses each time. Problem 1 of the same chapter has the counts for other rules |
| Counters for performance and stops on data (asked for on 2026-12-27) | Hits, misses, stalls and wrong guesses as registers a program can read; a few addresses with one trit each: read, both, write. A trap when one is touched |
| Stops on data for Tercet and TIDE (asked for on 2026-12-27) | After the entry above: a watch on something that is changed through a pointer, by another thread or by a chip uses one of the few addresses; all others stay with the compiler, where a variable without a watch costs nothing |
| A BIOS with services (asked for on 2026-12-27) | A page for settings, a choice of what to start, and about ten calls (text, key, sector, time) for programs without TernDOS. The ROM has 19,683 trytes. TernDOS keeps its own drivers |
| Libraries that are loaded once (asked for on 2026-12-27) | Each program carries its own copy of `gui.h` and the others. One copy for all needs code that can lie anywhere or at a fixed place, a table of entries with a version, data for each program, and changes in the compiler, linker, loader and page guard |
| A second processor (asked for on 2026-12-27) | A second T18 on the board, two caches that must agree, a start signal and an interrupt from one to the other, and a kernel that runs threads on both. Large |
| Two trytes at once, memory that corrects itself, a watchdog (asked for on 2026-12-27) | Add and compare both trytes of a word in one instruction; check trits for each word ([codes](book/6-deep/10-codes.md)); a counter that resets the machine when no program winds it up |
| No pause of the disk while the processor sleeps | A wire from U1 that says it is asleep, and U12 reading it |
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

Asked for by the owner on 2026-12-27 for a later round.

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
| 1. Larger cache | Several hundred sectors in the upper memory, with a size the user can set | Kernel only. The search is by index already; the time to write everything back grows, and so does what a power cut can take |
| 2. Reading ahead | Who reads a file from the front gets the next sectors before asking | Kernel only: notice the pattern, order the next sectors without waiting, throw them away when the guess was wrong |
| 3. Lists of orders | The chip reads its next orders from a ring in memory, each with an address and a length. The network chip puts received frames into free places of the kernel by itself | U12 and U16 in gates and in the fast engine, the drivers, `DIAG`, the block diagrams. Fewer interrupts, and nothing gets lost while the kernel is busy |
| 4. More room in the chips | For example nine received frames instead of three, and several sectors in U12 | More memory cells and wider counters |
| 5. Disk to network without the memory | For `NET COPY` and servers | An order that both chips understand. The frame needs its header and check in front and behind, so the gain has to be measured first |

**What to know before starting.** The disk of the TERN-1 has no motor and no head: the platter gives a whole sector in one cycle, and only the way over the bus takes time (about 2,200 cycles for a sector). So a cache *inside the controller* would save nothing here. A cache in *memory* saves the bus and the order. To show why real drives have a buffer, the disk would first need an option with the times of a real one: moving the head, waiting for the sector. Measure `NET COPY` and the start of a large program before and after each step.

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
| Snake, bricks and paddle, sliding numbers, mines | the first programs with a loop, for lessons | nothing |
| A platformer | sprites, scrolling, gravity | held keys; pictures with "transparent" |
| A maze in three dimensions, seen from inside | rays, tables for sine, dividing by distance; fast drawing | held keys; first in 243 x 162 |
| Two players over the network | messages, waiting, what happens when one gets lost | the above |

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
