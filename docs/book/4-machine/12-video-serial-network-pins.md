# 12. Pictures, wires and pulses: video, serial, network, pins and counters

**Level:** College (the first section of each part is School).
**You need:** chapters 10 and 11.
**You will have:** the signal that carries the picture to the monitor, one character on the serial wire drawn trit by trit, the check of a network frame (with the remainder worked by hand in Part 6), and the pins and counters that a program can use to touch the real world.

## The picture: video signal and beam

### The simple story

A screen is drawn one dot at a time by a **beam** that sweeps left to right along a line, jumps back, and does the next line, until the whole picture is done; then it jumps to the top and starts again. The video controller U8 does not hold a "picture"; it tells, in every clock cycle, what colour the beam has now. The monitor only listens.

The monitor connector j5 has **four wires**: RED, GREEN, BLUE with three trits each, and SYNC with one. Three trits per colour give 27 brightness steps, so the three wires together carry one of 27 × 27 × 27 = 19,683 shades in each dot. SYNC says where the beam is:

| SYNC | Meaning |
|---|---|
| 0 | the picture is being drawn |
| − | the pause at the end of a line (horizontal pulse) |
| + | the pause at the end of a frame (vertical pulse) |

During both pauses the colour wires are at −13, black.

### The numbers

![One frame in time (drawn from the specification)](schematics/wave-video-frame.svg)

| What | Value | How it follows |
|---|---|---|
| frame | 83,349 cycles = 3 × 27,783 | 1/60 s of a 5 MHz clock: 59.99 frames a second |
| lines per frame | 525 | |
| line | 158.76 cycles (about 31.75 µs) | 83,349 / 525 |
| lines with picture | the first 486 | |
| picture part of a line | the first 80 % | the rest is the pause |

Check: 525 × 158.76 = 83,349. The screen modes use the 486 picture lines as their height:

| Mode | Size | Notes |
|---|---|---|
| 0 text | 80 × 25 characters (720 × 400 pixels, cells 9 × 16) | stretched over 486 lines |
| 1 graphics | 243 × 162 | blocks of 3 × 3 |
| 2 fine graphics | 648 × 486 | 27 colours out of 19,683; **a tryte holds three pixels**; 104,976 trytes |

The picture memory has 177,147 trytes, so mode 2 leaves 72,171 trytes for a program. The place of the beam is a function of the **cycle count alone**: stepping the clock moves the beam, a snapshot keeps it, a reset starts a new frame at the first dot.

**Is the picture memory packed?** Yes: no mode leaves a trit unused. A text cell is two trytes (9 trits for the character, 3 for the front colour, 3 for the back, 3 for the style). A pixel of mode 1 is one tryte (3 trits red, 3 green, 3 blue). A pixel of mode 2 is a third of a tryte: three pixels share one, each a colour of the palette in three trits. There are no gaps between the rows either.

> **And in binary?** The same pictures take more room in the usual binary formats. Mode 2 with one byte for each pixel needs 314,928 bytes, and the ternary picture holds the same 27 colours in 104,976 trytes, which is 1.5 million bits of information against 2.5 million. That is not magic of base three. It fits because the numbers were chosen to fit: 27 colours are exactly three trits. A binary format with 32 colours in 5 bits is just as tight, only that three such pixels do not fill two bytes evenly, and a format with 4 bits for each pixel is smaller than both, but has only 16 colours ([video.md](../../hardware/video.md#is-the-video-memory-packed)).

> **A fact about how this book was made.** The drawing is made from the numbers of the specification, not from a captured signal. In the quick build the video controller U8 is a macro, a program, so it has no gates to draw. With **every gate** it is a circuit, with counters that follow the beam, and a test compares whole lines of every mode with the program, dot by dot.

## The serial wire: one character

### The simple story

Inside the machine a tryte moves on nine wires at once. Over a distance, nine wires cost money, so the serial port sends the nine trits **one after another** on a single wire, with a second wire for the answer.

A **character** is 12 trit times long:

| Slot | Trit | Value |
|---|---|---|
| 0 | start | always +: the rising edge that the receiver looks for |
| 1 to 9 | data | the nine trits of the tryte, lowest first |
| 10 | check | chosen so that the sum of the nine data trits and the check trit is 0 modulo 3 |
| 11 | stop | always 0: the wire is at rest again |

At rest the wire is at 0. That is smart: a **cut wire is at 0 forever**, and nobody can take it for a character, because a character begins with +.

### One character, drawn

The tryte 5 is `1TT` (9 − 3 − 1), lowest trit first: `T T 1 0 0 0 0 0 0`. The sum of the data trits is −1, so the check trit is +1 (−1 + 1 = 0).

![The tryte 5 on the wire, and −42 (computed)](schematics/wave-serial-character.svg)

```
slot    S   d0  d1  d2  d3  d4  d5  d6  d7  d8  C   stop
trit    +   T   T   +   0   0   0   0   0   0   +   0
```

The picture was computed from these rules, not captured from a running wire.

### What the third level buys

Nine trits have 19,683 values, more than 14 bits (16,384). A binary line that sends 14 bits plus start, parity and stop takes 17 bit times. This line takes 12 trit times. The price is the noise margin: with the same voltages at the ends, the middle level leaves half as much room between neighbours (Part 6, chapter 11).

### The speed and the five ports

| What | Value |
|---|---|
| trit time after reset | RATE = 81 clock cycles |
| character | 12 trit times = 972 cycles |
| speed | 5 MHz / 81 = 61,728 trits a second = 5,144 trytes a second |
| ports | 90 DATA, 91 STATUS, 92 RATE, 93 CONTROL, 94 ERRORS |
| interrupt | line 5, when switched on |

The receiver has **no clock wire**. It waits for a rising edge, counts half a trit time to be in the middle of the start trit, and then looks at the middle of every following trit. The running sum starts at −, so the start trit brings it to 0 and a good character leaves it at 0 again; a character is kept only if that sum is 0 and the stop trit is 0.

A check trit finds **any one** wrong trit in a character (a wrong trit changes the sum by 1 or 2, never by a multiple of 3). Part 6, chapter 10 shows what it cannot find.

## The network: whole frames

### The simple story

The serial port joins two computers and asks the processor for attention with every tryte. The network controller U16 joins up to **thirteen** and takes a *whole message* off the processor's hands. A message is a **frame**: up to 363 trytes and a check tryte.

| Tryte | Content |
|---|---|
| 0 | the station it is for (0 for everybody) |
| 1 | the station it comes from (the chip writes this itself) |
| 2 and on | data |
| last | the check tryte, made by the chip |

A frame goes out one trit per clock cycle (5 million trits a second, about 556,000 trytes). No start trit is needed: a wire TX_ON is + exactly as long as the frame lasts. To send, a program writes ADDRESS and LENGTH and then 1 to COMMAND; the chip copies the frame at that moment. To receive, when LENGTH is not 0, it writes ADDRESS and −1 to COMMAND. Ports 106 to 112.

### The check

The check is nine flip-flops in a row. In every cycle the trits move one place on; the one that falls out is added to the new trit from the wire and fed back at two places. Mathematicians call that the remainder of a division by x⁹ − x⁴ + 1, with coefficients modulo 3.

![The nine flip-flops of the check (hand-drawn from the code)](schematics/diagram-network-check.svg)

The sender puts the remainder behind the frame with the signs turned round; the receiver sends the whole frame through the same nine flip-flops and must find them all 0 at the end. They **start at 1**, not at 0: otherwise a dead wire full of zeros would pass for a frame.

The serial check finds any single wrong trit in a character. This check looks at the whole frame and **also notices trits that have changed places**. Part 6, chapter 10 shows the algebra and worked remainders.

## Pins and counters

### U18: 18 pins

U18 has 18 pins A0 to A8 and B0 to B8 that a program can set or read, each on its own. They end at the header j10, where the Pins view plugs in a bench with switches and lamps. Four registers per bank of nine (trit i of a port is pin i):

| Port A | Port B | Register | Meaning |
|---|---|---|---|
| 0 | −1 | PINS | read the levels, write the output latch |
| 1 | −2 | DIRECTION | + output, otherwise input |
| 2 | −3 | CHANGED | which way each input moved last (+ rose, − fell, 0 nothing new); write the word back to acknowledge |
| 3 | −4 | ENABLE | + lets a change ask for an interrupt (line 8) |

What a third level buys:

| Place | Two levels | Three levels |
|---|---|---|
| an output | on, off | +, − or nothing: one wire turns a motor left, right or not at all |
| CHANGED | two flags ("rose", "fell") | one trit |

Two details worth knowing. **Write the level first and the direction afterwards**, so the wire never shows a wrong level. **Each input goes through two flip-flops in a row**, because the world outside does not know the clock: a wire may move just as a flip-flop looks at it and leave it between two levels for a moment (*metastability*). So the chip sees a change two cycles late. The simulation has no such moments, because it settles every net in zero time; the circuit is built as a real one has to be.

### U17: three counters

Three counters measure time, count pulses and make pulses while the processor does something else. Registers: 116 ENDED, 117 CHANNEL (−1, 0 or 1: which counter the next four ports talk to), 118 COUNT, 119 RELOAD, 120 COMPARE, 121 MODE.

A counter goes from RELOAD down to 1 and begins again, so a period is exactly RELOAD steps. The output OUT is + for the first RELOAD − COMPARE of them: with RELOAD 90 and COMPARE 60, a third of the time (a **pulse-width modulation**: a way of making a "dimmer" from a switch). Three counters are chosen by one trit; a binary design needs two bits and has a code left over.

## Exercises

1. A frame takes 83,349 cycles. How many frames per second at 5 MHz? How long is one line in microseconds?
2. Write the tryte 14 as nine trits, lowest first, and work out the check trit of its serial character.
3. A cut wire reads 0. Why is that safe on the serial line? Would it be safe if the start trit were 0?
4. (College) What is the duty cycle of a counter with RELOAD 90 and COMPARE 60? RELOAD 27 and COMPARE 0?
5. (College) A serial line at RATE 81 sends 5,144 trytes a second. At RATE 9 how many trytes a second, and what limits the lowest RATE?
6. (College) Frame check register: why starts it at 1 and not at 0? Say it in terms of the remainder of a sequence of zeros.

## Answers

1. 5,000,000 / 83,349 = 59.99 frames a second. A line is 83,349 / 525 = 158.76 cycles = 31.75 µs.
2. 14 = 27 − 9 − 3 − 1 = `1TTT`. Nine trits, lowest first: `T T T 1 0 0 0 0 0`. The sum is −1 − 1 − 1 + 1 = −2, so the check trit c must satisfy −2 + c ≡ 0 (mod 3): c = 2 ≡ −1. The check trit is `T`.
3. A character starts only with a +, and a cut wire stays at 0, so it never gives a start: the receiver sees nothing. If the start trit could be 0, a cut wire would look like characters and the receiver could not tell a cable that is cut from one that is talking.
4. OUT is + for RELOAD − COMPARE of RELOAD steps. For RELOAD 90 and COMPARE 60 that is 30 of 90 steps, one third. For RELOAD 27 and COMPARE 0 it is 27 of 27 steps: always +.
5. 81 / 9 = 9 times as fast: 5,144 × 9 = 46,296 trytes a second (5 MHz / 9 cycles per trit / 12 trits). The chip accepts RATE from 2 cycles; how fast a cable can really be driven depends on how fast its driver charges the wire, and the receiver tolerates only about 4 percent difference between the two clocks over twelve trits.
6. Zeros through a register that starts at 0 leave it at 0, so a dead wire would give "all 0" at the end: a valid check. Starting at 1 means that the remainder after any number of zeros is not 0, so a dead wire of zeros fails the check.
