# Not built, and why

What was thought about and not done. One list, the most useful first in each group, with what it would take. Longer texts about JPG and JavaScript follow below it. The machine runs at 5 MHz; one simple instruction takes one cycle at best, a multiplication 20.

Numbers marked *measured* come from this machine. All others are estimates, good for the order of size and not more.

## The list

### What a user would notice

| Not done | What it would take |
|---|---|
| [JPG pictures](#jpg-pictures) | A reader of about 600 to 900 lines; everything around it is there |
| Checks for pointers and array parameters in Tern C | A pointer would have to carry the length of what it points at, which changes how every function is called |
| Sound with more than three simple voices | More oscillators and an envelope in U14, and a way for programs to set them |
| Programs for other languages than English | Every text of the system and the page gathered in one place, and translators |
| Real use on a telephone or tablet | A keyboard of its own on the page and layouts for a narrow screen; today you can look, but hardly work |
| Stepping back over serial port, network, keyboard and disk | Each device would have to record what it held before every step |
| A deadlock of semaphores or conditions found while other threads still run | The kernel would have to know who is able to signal each of them |
| [JavaScript](#javascript) in the browser | An interpreter, a tree of the page and rules of safety: the largest single piece of work there is |

- **Left out on purpose:** web servers that answer only over a protected connection cannot be reached from this version.

### Speed of the machine

| Not done | What it would take |
|---|---|
| The processor goes on from its caches while the disk, the network or the block mover has the bus | U1 would have to stop only when it needs the bus, not as soon as it is asked for it; both engines and their timing would change |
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
| The Verilog on a real FPGA | A board with enough room (at least 18,400 LUTs were estimated before the later chips) and the work of placing, routing and timing |
| A test with a real screen reader | Someone who uses one, and an hour of their time |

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
