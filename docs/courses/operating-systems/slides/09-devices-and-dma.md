# Week 9: Devices, drivers and DMA

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

A disk, a screen, a keyboard: the kernel talks to each through ports, and each answers with an interrupt. Who carries the data from a disk to memory? Three answers, and what each costs.

> **Notes.** Reading: [Consoles, windows, pins, network](../../../book/5-inside/06-consoles-windows-pins-network.md), [the disk controller](../../../hardware/disk.md) and [the block mover](../../../hardware/block-mover.md). Lab: [Lab 9](../labs/09-devices-and-dma.md).

## Try it first

Copy a file of about 100,000 trytes (`c:\bin\basic.exe`, 99,677). There are two ways: a program that reads blocks and writes them, or the command `COPY`. Time them by the cycles they take.

```text
H:\>copy c:\bin\basic.exe c:\b2.exe
        1 file copied
H:\>echo done
done
H:\>
```

Which do you think is faster? By how much?

> **Notes.** The lab has the measurement. The answer, in the test run: the program takes about 3.5 million cycles, `COPY` about 410,000: about 8.5 times fewer.

## A device is ports and a line

| Part | What it is |
|---|---|
| **ports** | numbers the processor reads and writes with `IN` and `OUT`: the registers of the device |
| **a line** | the device raises it when it has finished: an interrupt |
| **a driver** | the part of the kernel that knows the ports |

The disk: `COMMAND` (1 read, 2 write, 3 copy), `SECTOR`, `ADDRESS`, `COUNT`, `STATUS`. Write `COMMAND` and the transfer begins by itself.

```asm
        OUT SECTOR, A       ; where on the disk
        OUT ADDRESS, B      ; where in memory
        OUT COUNT, C        ; how many sectors
        OUT COMMAND, D      ; go
```

> **Compare with binary.** Memory-mapped registers on ARM and port instructions on x86 are two ways to the same thing. The T18 has port instructions (`IN` and `OUT`) and no memory-mapped devices except the video memory. An ordinary program cannot use them: they are forbidden.

## Three ways to move data

| Way | Who moves each word | The processor meanwhile |
|---|---|---|
| **programmed** | the processor: `IN`, `ST`, `IN`, `ST` | busy |
| **DMA** (direct memory access) | the device, by itself, into memory | free; it is told by an interrupt |
| **copied by the device** | the disk controller, sector to sector | free; the data never comes to memory |

TERN-1 has all three: the program loop (`slowcopy`), the **block mover** `U19` that moves blocks inside memory by itself, and the **disk controller's copy command** (`COMMAND` 3), which `COPY` uses.

## The block mover

`os/bare/DMA.ASM` fills, copies and searches blocks of video memory without the processor touching each tryte:

```text
$ tern run --bare dma.asm
The program has ended after 6,109 instructions and 79,079 cycles.

A         1,599,213  000 0+0 000 +-+ -0+ 0+0  0307S3
B                 3  000 000 000 000 000 0+0  000003
C                 0  000 000 000 000 000 000  000000
```

The program draws a window, copies it and finds it again. It writes orders to ports of the mover (1 copies, 4 fills, -5 looks for a different tryte) and asks `STATUS` until the mover is done. The count above is for the whole program, including the loops that wait. Open `dma.asm` and count which instructions touch the pixels: none of them copies a pixel.

> **Notes.** Compare the instructions with the pixels: the processor does very little. Do not claim more than the counts say.

## The cost of sharing the bus

The block mover and the processor use the same memory bus. While the mover has the bus, the processor goes on with what its caches hold, and waits as soon as it needs the bus (the chain `HOLD` gives the order: disk U12, network U16, mover U19). So DMA makes the processor free when it does something else than use the bus. That is why TernDOS lets another program run while a large block is moved.

The disk controller gives the bus back often: while it reads and writes a sector, a program that runs meanwhile has the bus for about half of the cycles (the hardware page of the disk has the count). During a copy on the disk the data never goes over the bus at all.

## What the driver does

```text
in the kernel:  the process asks for a sector and sleeps
on the disk line: irq.c calls disk_interrupt(), which wakes that process
```

While the disk works, another process runs. A program that waits for the disk costs no processor time. That is the point of **interrupt-driven** I/O against **polling** (looping on `STATUS`).

## What you can do now

- say what ports, a line and a driver are
- compare programmed I/O, DMA and a copy done by the device, with numbers
- say why DMA competes with the processor for the bus
- say what an interrupt-driven driver does while the device works

Next week: you change the kernel.
