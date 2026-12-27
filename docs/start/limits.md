# Limits

**Level:** all
**Time:** 5 minutes
**You will have:** what TernarySim does not do, what it simplifies, and where it does something else than a real computer.

## What it is

| Statement | The honest version |
|---|---|
| "A ternary computer" | A simulation. There is no ternary chip, and nobody has built this board |
| "Down to the transistors" | Transistors are switches with three voltages (−5 V, 0 V, +5 V), not analog parts. There is no noise, no heat, no exact delay. The circuit settles in zero time; delays are worked out afterwards with a simple model ([timing](../hardware/timing.md)) |
| "Every chip is made of gates" | Not all. RAM, ROM, the video chip and the memories of the caches behave as code. **Video: every gate** in **Hardware** makes real circuits of the video chip and of the selecting part of RAM and ROM; the memory cells stay code. So does what a chip is connected to: the keys, the disk platter, the speaker, the sockets. Block diagrams of all of it are drawn, and the page says so. The processor, the bus and every other chip, also those for keyboard and mouse, disk, sound, serial port and network, are real circuits |
| "What you see is what runs" | Programs run on the **fast engine**, which computes instructions. The circuits you look at are computed gate by gate for real moments of the running program, not for every moment. The line at the bottom of the page says which. At a slow clock, or when you step, everything on the screen comes from the circuits |

## How fast

| Engine | Clock cycles per second | Compared with the real 5 MHz of the board |
|---|---|---|
| fast, exact timing | about 457 million | faster than the machine it plays |
| gates, ripple adders | about 71,000 | about 1/70 |
| transistors | about 46,000 | about 1/110 |
| transistors, with video and memory chips | about 38,000 | about 1/130 |

Measured with `tern bench` on 2026-12-27 on one computer, which was also busy with other work. Yours will differ. [The engines](../simulator/engines.md) have the method. A program that runs a second on TERN-1 takes minutes when you look at every gate.

## Where a real computer does otherwise

- **The processor** is a design of this project. No program of another computer runs on it. The whole machine, with its operating system, is code that was written here.
- **Memory** has more than 6 million trytes, which is a lot for a made-up machine and nothing for a real one.
- **The clock** of the board is 5 MHz. A real processor of today runs a thousand times faster, with thousands of times more transistors.
- **The pipeline and the caches** are real in the design, but small.
- **Mapped programs** (programs that run with a page map) are about 3.75 times slower, because one instruction at a time is checked.
- **Floating-point** numbers have their own format, not IEEE 754.

## What the privacy and security side is

- It answers only to your computer, unless you start it with `-Network`, and then others can only watch.
- This version has **no encryption**. Never type a real password into a program of the machine, and do not use it as a safe place for secrets. [SECURITY.md](../../SECURITY.md) says what follows from that.
- Programs in the machine can reach the internet only when you open the gateway, and only the addresses you put in its list. Schools can lock it with `-NoInternet`.

## What was not tested

- **macOS**: not at all.
- **A real screen reader**: not tested.
- **Telephones and tablets**: you can look, but hardly work.
- **Linux**: a large part of the tests, not all.
- **Languages other than English**: pages and programs are in English only.

## Things you might expect and will not find

- Sound beyond three simple voices.
- Pictures from JPG files: PNG, GIF and BMP only.
- Programs of other computers, or an old DOS.
- A promise of support: this is one person's project.

## Where things are written down

[SECURITY.md](../../SECURITY.md) · [COMPLIANCE.md](../COMPLIANCE.md) · [The book, part 6](../book/6-deep/README.md), which also lists open problems.
