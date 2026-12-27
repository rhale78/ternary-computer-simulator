# Lab 9: Devices, drivers and DMA

**Kind:** Worksheet
**Level:** College.
**Time:** 120 minutes

Files: `code/slowcopy.c` (copies a file block by block with `fopen`, `fread`, `fwrite`), `code/dma.asm`. Use `--until` and `--seconds` so every run ends by itself.

## 1. Who carries the data?

Copy `code/slowcopy.c` into a folder and compile it once onto a copy of the disk: `tern run copy.tfs --write --share <folder> --type "cc h:slowcopy.c -o c:\slowcopy.exe"`. Then run these three on that copy (`tern run copy.tfs`, without `--write`, so every run starts the same), with two `--type`:

- `rem` (nothing): cycles ______
- `copy c:\bin\basic.exe c:\b2.exe` and then `echo DO%ERRORLEVEL%NE`: cycles ______
- `slowcopy c:\bin\basic.exe c:\b3.exe` and then `echo DO%ERRORLEVEL%NE`: cycles ______

(Add `--until DO0NE --seconds 60` and read the footer. The typed line holds `DO%ERRORLEVEL%NE`, and only its output is `DO0NE`, so the run does not stop too early.)

1. Extra cycles of `copy`: ______ of `slowcopy`: ______
2. The ratio: ______
3. In `copy`, who moves the bytes from sector to sector? ______ In `slowcopy`? ______

## 2. The block mover

Run `tern run --bare dma.asm`.

4. Instructions and cycles: ______
5. The program fills, copies, and searches. For each order, which port number and which value? (Open `dma.asm`.) ______
6. How many instructions does the program need to **start** one order? ______ Does one of them touch a pixel? ______

## 3. Polling and interrupts

7. In `dma.asm`, how does the program know the mover is done? ______
8. In the kernel, how does a process that waits for the disk know? (Find `disk_interrupt` in `os/kernel/`.) ______
9. Which is better when the device takes **very** short time (a few cycles)? Which when it takes a long time? ______ Why? ______

## 4. The bus

10. While the mover works, the processor may have to wait. Why? ______
11. The book says that the disk controller gives the bus back. What does that make possible while a sector is read? ______

## 5. Your own driver idea

12. Describe in six lines how a keyboard driver works: the line, the port, the buffer, who reads it. (The source is `os/kernel/kbd.c` or a chapter of the book.) ______

## Hand in

The sheet.
