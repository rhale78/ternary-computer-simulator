# Unit 17: The disk: sectors, files and who carries the data

**Level:** School (14 to 18).
**Time:** about 70 minutes, then 25 minutes for the worksheet.
**You need:** Stage 2 unit 15, unit 14.
**You will have:** a student who works out the size of the disk from its sectors, explains how a file is found, and says why a separate chip moves data without the processor.

```mermaid
flowchart LR
    P[processor] -- order: sector, address, count --> D[disk chip U12]
    D -- moves sectors over the bus --> R[RAM]
    D -. interrupt when ready .-> P
```

*Figure 1: The processor gives an order and goes on with something else. The chip does the moving and calls when it is done.*

## The aim

Between a program that says `COPY` and a bit on a disk there are layers. The student walks down them, with numbers that they can check.

## What to say and do

**1.** Run `CHKDSK`:

```text
C:\>CHKDSK
Checking drive C: TERNDOS

     19683 sectors of 729 trytes, 14348907 trytes in all
       298 for the system: boot sector, allocation table, kernel
      7934 in 460 files and 4 directories
     11451 free, 8347779 trytes

No problems found.
C:\>
```

Check the numbers. 19,683 × 729 = 14,348,907 trytes: both are powers of three (3⁹ sectors of 3⁶ trytes, so 3¹⁵ in all). 298 + 7,934 + 11,451 = 19,683: every sector is counted once.
2. A sector holds 729 trytes. A file of 1,000 trytes needs two sectors. How many trytes are wasted? 458. Ask: what does a file of 10 trytes cost? A whole sector. `DIR` shows the size of a file in trytes, not the sectors it takes.
3. The disk chip is **U12**. A program writes four things to its ports: the command, the first sector, the address in memory and the count. Then the chip works alone. The processor is free, and gets an interrupt when it is done ([disk](../../../hardware/disk.md)). Ask: "Why not let the processor move the data?" It would be busy for 0.44 milliseconds per sector doing nothing else.
4. The chip has a command to copy sectors inside the disk without going through memory. Another chip, **U19**, the block mover, copies memory by itself ([block mover](../../../hardware/block-mover.md)). The idea has a name: **DMA**, direct memory access.
5. How is a file found? The book follows a file from its name to its data, sector by sector ([The file system, sector by sector](../../../book/5-inside/07-file-system.md)). The short form: a table at the start says which sectors belong to which name, and the order in which they follow.
6. Ask: "What happens at a power cut in the middle of a write?" The book's section on the order of writing says what the system writes first, so that a cut leaves the disk correct or only a little untidy. Run `CHKDSK` after: *No problems found.*

> **Compare with binary.** Sectors of 512 bytes are usual on a binary disk. A power of the base is the natural size here; nobody would choose 729 for a binary machine. The idea of sectors, a table and DMA is the same everywhere.

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| Wrong total | The arithmetic with 729 | Use `CALC` |
| "The disk is the file" | A file is a list of sectors | Draw the table |
| DMA taken for magic | It is another small processor | Say who owns the bus at that moment |

## How to see that it was understood

Ask: "A file of 1,500 trytes. How many sectors? How many are wasted?" Three sectors; 3 × 729 − 1,500 = 687.

**Next:** [worksheet 17](17-the-disk-worksheet.md), then [unit 18](18-compilers.md).
