# 7. The file system, sector by sector

**Level:** Advanced.
**You need:** [Chapter 1](01-power-on.md) (the boot sector), [chapter 3](03-traps-and-system-calls.md) (system calls). Some feeling for a table of numbers; this chapter is mostly numbers, and each one is read from a real disk.

TFS, the TernDOS file system, is the disk layout that `C:` uses. It is small enough to understand completely, and this chapter does that: **from the name of a file to the sectors that hold it, and back, using nothing but a program that reads raw sectors.** After it you can open a disk image in your head. You will also know what a power cut does, and why.

## 1. The simple story

A school library has a card catalogue, a map of the shelves, and the shelves.

- The **catalogue** says: `README.TXT`, begins on shelf 895, 2,001 pages long.
- The **map** says, for every shelf, what comes after it: shelf 895 is followed by 896, 896 by 897, and 897 is the last.
- The **shelves** hold the pages.

To read the book you look up the card, go to shelf 895, and ask the map where to go next. That is a file system. TFS is exactly this, with these names: the catalogue is a **directory**, the map is the **FAT** (file allocation table), and a shelf is a **cluster**, which in TFS is the same as a **sector**: 729 trytes.

## 2. The layout of drive C:

| Sectors | Content |
|---|---|
| 0 | the boot sector and its parameter block ([chapter 1](01-power-on.md#4-the-boot-sector)) |
| 1 to 54 | the FAT: one word (2 trytes) for each cluster, so a sector holds 364 and a half words, and 19,683 clusters need 54 sectors |
| 55 to 297 | the kernel area. The kernel is 66 sectors in this build, 55 to 120; the rest is free for a longer one |
| 298 | the root directory |
| 299 to 19,682 | data clusters |

A first look at the kernel sector, read from the disk with `SECDUMP` ([source](code/SECDUMP.C)):

```text
H:\>SECDUMP 55 0 18
   0:  6156   763     0     0     0     0     0     0     0
   9:  6156   754     0     0     0     0     0     0     0
```

This is the first tryte of the kernel: `JMP.L trap_entry` (6,156 and the address trytes 763, 0, 0), then six unused trytes, then the same jump in the next slot at offset 9. The first sector of the kernel **is** the vector table ([chapter 3](03-traps-and-system-calls.md#2-the-door-81-slots)): 729 trytes, 81 slots of 9.

## 3. A file, from name to data

Everything below is read from the disk of this book's build, by `SECDUMP`, after `tern disk ls` had shown `README.TXT 2001`. The first step is the **root directory**, sector 298. A directory is a file of **27-tryte entries**, 27 to a sector:

```text
H:\>SECDUMP 298 0 729 > R298.TXT          (rows 108 to 135 shown)
 108:    82    69    65    68    77    69    46    84    88
 117:    84     0     0     0     0     0     0     0  2231
 126:     0  2001     0  7420  1029  4024     1     0     0
```

The entry starts at offset 108, slot 4 (108 / 27). Decode it field by field, with the table from the reference page ([file-system.md](../../os/file-system.md#directories)):

| Offset in entry | Trytes | Meaning |
|---|---|---|
| 0 to 15 | `82 69 65 68 77 69 46 84 88 84 0 ...` | `README.TXT`, one character per tryte, ASCII; 0 ends the name |
| 16 | 0 | attributes: 0 is an ordinary file (directory 1, read-only 3, hidden 9, system 27) |
| 17, 18 | `2231 0` | the first cluster: 2,231 + 0 × 19,683 |
| 19, 20 | `2001 0` | the size: 2,001 trytes |
| 21, 22 | `7420 1029` | the date as the decimal number `YYYYMMDD`: 7,420 + 1,029 × 19,683 = 20,261,227 = 27 December 2026 |
| 23, 24 | `4024 1` | the time as `HHMMSS`: 4,024 + 1 × 19,683 = 23,707 = 02:37:07 |
| 25, 26 | `0 0` | reserved |

A **word** is two trytes, **low tryte first**. That is why 7,420 and 1,029 together are a date: `low + high × 19683`. The low tryte is allowed to be **negative** (the load address in the boot sector, `-1089 -37`, is an example), because the tryte is balanced; the sum still comes out right. The date and the time are those of the build of this disk, so yours differ. It is a quiet piece of ternary arithmetic that works the same way everywhere in the system.

Next, the **FAT**. The word for cluster *n* is at tryte 2*n* of the FAT, which is sector 1 + ⌊2*n* / 729⌋ at offset 2*n* mod 729. For *n* = 2,231: 4,462 / 729 = 6.12, so sector **7**, offset 4,462 - 4,374 = **88**:

```text
H:\>SECDUMP 7 86 9
  86:    -1     0  2232     0  2233     0    -1     0  2235
```

Read them in pairs. Offset 86 is cluster 2,230: `-1`, the end of some other file. **Offset 88 is cluster 2,231: 2,232.** Cluster 2,232: 2,233. **Cluster 2,233: -1, the end.** (Cluster 2,234, at 94: 2,235.) So the chain is 2,231 → 2,232 → 2,233. Three clusters, and 3 × 729 = 2,187 ≥ 2,001 > 1,458: the size needs exactly that many.

Last, the **data**. Sector 2,231 begins:

```text
H:\>SECDUMP 2231 0 18
   0:    84   101   114   110    68    79    83    32    45
   9:    32    97    32   115   109    97   108   108    32
```

`84 101 114 110 68 79 83 32 45 32 97 32 115 109 97 108 108 32` is `TernDOS - a small `: the first line of `README.TXT`. And the last cluster holds 2,001 - 2 × 729 = **543** trytes:

```text
H:\>SECDUMP 2233 531 18
 531:   105   115    32   114   117   110   110   105   110
 540:   103    46    10     0     0     0     0     0     0
```

`is running.` and then 10, a newline, at offset 542, the 543rd tryte, and zeros after it. The file ends where the entry said it does.

```mermaid
flowchart LR
    R["root directory, sector 298<br/>slot 4: README.TXT<br/>cluster 2231, size 2001"] --> C1["sector 2231<br/>729 trytes"]
    C1 -- "FAT[2231] = 2232<br/>(FAT sector 7, offset 88)" --> C2["sector 2232<br/>729 trytes"]
    C2 -- "FAT[2232] = 2233" --> C3["sector 2233<br/>543 trytes + zeros<br/>FAT[2233] = -1"]
```

### The values of the FAT

| Value | Meaning |
|---|---|
| 0 | the cluster is free, and it held no deleted file |
| *m* > 0 | the file continues in cluster *m* |
| -1 | the last cluster of its file or directory |
| -3 | reserved. Clusters 0 to 297 have this value: the boot sector, the FAT, the kernel and the root |
| below -3 | the cluster is free, and it held a **deleted** file (see 6) |

Here is a good test that you understood: look at the very first FAT sector of the disk.

```text
H:\>SECDUMP 1 0 18
   0:    -3     0    -3     0    -3     0    -3     0    -3
   9:     0    -3     0    -3     0    -3     0    -3     0
```

The nine words shown, clusters 0 to 8, are all -3: they are reserved, because those sectors hold the boot sector, the FAT and the kernel. The reference page says this holds for clusters 0 to 297; the dump shows only the first nine.

**A word can straddle two sectors.** 729 is odd, so when 2*n* mod 729 is 728, the low tryte is the last one of one FAT sector and the high tryte the first of the next (cluster 364 is the first such cluster). The kernel avoids the problem by reading the whole FAT into memory when it mounts the disk (`fat`). A program that reads the FAT sector by sector, as `SECDUMP` does, has to know.

**Allocation.** `take_cluster(prev)` gives a file its next cluster: the one right after its last cluster if that is free, so that files tend to lie in one piece and can be read with a single disk transfer; otherwise the next free one in a circular search from `next_free`. The README above is in this state: 2,231, 2,232, 2,233.

## 4. How the file system is read and written

`os/kernel/tfs.c` (1,091 lines) keeps one **node** for each open file (`NNODE` = 54). Two programs that open the same file share one node, so they agree about its size.

**Reading** goes sector by sector. A whole sector that is not cached, and whose destination is in RAM, is read **straight into the program's memory**, and several clusters that lie side by side are read in one transfer. In that case `tfs_read` gives up the file-system lock while the disk works ([chapter 2](02-processes-and-scheduling.md#6-the-kernel-is-not-preemptive)), because the clusters of an open file cannot be given to another file meanwhile.

**The cache.** Reads and writes of directories and partial sectors go through a cache of 81 sectors (`NBUF`). A changed sector is marked **dirty** and stays in memory. When the cache is full, the **clock algorithm** (second chance) picks a victim: the hand goes round and takes the first buffer that has not been used since it last passed. The whole FAT lives in memory from mounting on, and is written back in whole sectors that changed.

**Everything is written late.** Nothing reaches the disk until one of these: the system process flushes (it wakes four times a second and calls `tfs_sync` after half a second without writes, or after five seconds since the last flush); a program calls `dos_sync()` (`CHKDSK` does, and `dos_reboot`); the cache evicts a dirty sector; or a whole sector goes straight from a program. This lateness is why a disk is fast, and it is what makes a power cut interesting.

**Who carries the data?** Here the disk is not just a place for trytes. The disk controller U12 moves a sector over the bus itself, 27 times three trytes at a time, and lets the processor have the bus in between (Part 4, chapter 11). A read or a write of a whole sector therefore costs the program almost nothing but the wait. And since 2026-12-26 the chip can do a third thing: **copy on the disk**. The sector goes into the buffer of the drive and out again to a new place, and not one tryte goes over the bus.

`COPY`, `FILES` and `WIN` use that. They call the system call `dos_filecopy(from, to, count)` (number 108), and the kernel (`tfs_copy` in `os/kernel/tfs.c`) has four things to see to:

1. What the cache holds of the old file and has not written yet goes to the disk first. The disk can only copy what it has.
2. What the cache holds of the new place is forgotten. It is old now.
3. The chain in the FAT grows, as with `dos_write`. The disk takes one order for sectors that lie side by side in both files, so a file in many pieces takes more orders.
4. The entry in the directory changes after the content is there. This is the rule of section 5 again: write what is pointed to before what points.

One order has at most 162 sectors, which is 24 milliseconds. Between two orders others get the file system, and the program can look for Esc or Ctrl+C. The call answers 0 when the disk cannot do it: for drive H, a pipe, or a place that is not the start of a sector (`COPY A+B C` often ends in the middle of a sector). Then the program reads and writes, as programs always did.

> **And in binary?** Every layer of a real computer does this somewhere. Disk drives have had DMA since the 1980s. Some file systems (Btrfs, XFS, APFS) copy a file by making a second name for the same blocks, a **reflink**, which copies nothing at all. On this machine the copy on the disk is a plain loop of the drive between two places. So there are three ways to move data: the program does it, a DMA chip does it, or the controller of the disk does it alone. The third costs everybody else the least.

## 5. The order of writing, and the power cut

The power can fail between any two sectors that are written. So the **order** matters. `tfs_settle` writes in this order:

1. **the FAT**: chains exist before anything leads to them;
2. **the content of files**: an entry never promises trytes that are not there;
3. **directories**: now old entries go and new ones come, one sector at a time;
4. only then are the **released chains** freed. Until then nobody can overwrite what an entry on the disk still leads to.

The principle is: *write what is pointed to before what points*. (The order on the disk matters in a second way: a disk controller refuses an order that would write over what it still has to read, so a copy on the disk never has the two places overlap.) If the power fails after step 1, the disk has clusters that nothing refers to (waste, harmless). After step 2, the same. Only after step 3 does the new file exist. At no point does an entry point at something that is not there.

**Replacing a file** uses the same idea. `fopen(path, "w")` does not overwrite the old file. The new content goes into **new clusters** beside the old ones. The entry still leads to the old content until the last close; the close puts the new start and size into the entry, which is one sector, and releases the old chain. That one-sector write is the moment the new file exists. After a power cut the file is the **old one or the new one**, never a mixture. This is the same trick that a database calls a shadow copy.

### Where the proof is

A file that you have just written is **not yet on the disk**: its directory sector is dirty in the cache until the system process flushes it, half a second after the last write. Every state the disk passes through on the way is consistent. A cut gives the old state or the new state, possibly with lost clusters. The test `PowerCutTests.cs` ([chapter 13](13-testing.md)) cuts the power after every single sector that real programs write, on nearly full disks, and checks each file each time.

You cannot see a cut with `tern run --write`: at its end the tool runs three more seconds of machine time, so that the cache is written ([command-line.md](../../simulator/command-line.md)).

What can still happen, in the order of how harmless it is (from the reference page):

1. **The last half second to five seconds of work is lost**: a file is missing or has its old content.
2. **Lost clusters**: the FAT was written, the entry was not. `CHKDSK` reports "n clusters are marked as used but belong to no file". They cost room and nothing else.
3. **A file that was growing** has more clusters than its size needs. Its content up to that size is right.
4. **A file that was being moved** to another directory has both names. Copy it, then delete both.
5. One known gap: an existing file whose last cluster has a word that straddles two sectors, and which grows to a cluster above 9,841, takes two writes for one word. A cut between them leaves a wrong link behind the end of the file.

`CHKDSK` only reports. The host command `tern disk check image` runs the same check outside the machine.

## 6. Deleting turns signs

Balanced ternary makes undelete simple. **Deleting a file turns signs, and undeleting turns them back.**

```text
before     entry:  A . T X T   cluster 300         FAT[300] =  301  FAT[301] =  907  FAT[907] = -1
deleted    entry: -A . T X T   cluster 300, no. N  FAT[300] = -301  FAT[301] = -907  FAT[907] = -N
```

The first letter of the name changes its sign, so the entry is "deleted" (a negative first tryte); every word of the chain changes its sign, so the cluster is "free" (anything below -3 is); and the last word becomes the negated **number of the deletion**, *N*. Nothing is lost: the sizes and the links are still there, only with a minus. Undelete turns every sign back. The number *N* proves that the chain is still the one of this file: if another file took one of the clusters and was deleted in turn, the chain ends with another number, and the kernel knows it is no longer whole (`is_whole` in `tfs.c`). The classic DOS wrote zeros over the chain, and its `UNDELETE` had to guess that the file lay in one piece. Here nothing is guessed, and a file in many pieces comes back as well.

It works until a new file takes the entry (always the first free one in the directory) or one of the clusters. It does not work for removed directories, the old content of a replaced file, anything deleted in the Files page of the web interface, or anything on H:.

## 7. Drive H: and the host bridge

Drive H: is a folder on the real computer. The kernel knows nothing of the host's file system. It fills a **request block** in memory (operation, handle, two pointers, a length, a result), writes its address to the host-request port (64), and writes 1 to the go port (63). The device does the whole request before the next instruction and leaves the result in the block. `host_call` in `os/kernel/host.c` takes the `hostbridge` lock around it and flushes the caches afterwards, because the device wrote to memory behind the back of the processor's cache. Text files are stored on the host as UTF-8, one character per tryte; `.EXE` and `.PIC` files two bytes per tryte, so their size on the host is twice that on H:.

## Exercises

1. Cluster 6,000 lies in which FAT sector, at which offset?
2. A file of 1,500 trytes has first cluster 700. What is the chain, if the disk is empty and the clusters are given in order? How many trytes does the last cluster hold?
3. A deleted directory entry has first tryte -69. What was the first letter, and was it a file or a directory that was removed?
4. In the `SECDUMP 7 86 9` output, what does `-1 0` at offset 86 say?
5. Why does `tfs_settle` write the FAT **before** the file content, and the content before the directory?

**Answers**

1. 2 × 6,000 = 12,000; 12,000 / 729 = 16.46, so FAT sector 1 + 16 = **17**; offset 12,000 - 16 × 729 = 12,000 - 11,664 = **336**.
2. ⌈1,500 / 729⌉ = 3 clusters, 700 → 701 → 702 (-1). The last holds 1,500 - 2 × 729 = **42** trytes.
3. -69 is the sign-turned first letter 69, which is `E`. A deleted **file** has the first letter with its sign turned; a removed directory, or a file moved away, has -1 as the first tryte ([file-system.md](../../os/file-system.md#directories)). So it was a file starting with `E`.
4. Cluster 2,230 (offset 86 = 2 × 2,230 - 4,374) is the last cluster of its file: it belongs to some other file that ends there, and has nothing to do with `README.TXT`.
5. So that **nothing ever points at something that is not there yet**. A chain in the FAT with no entry is waste; content with no chain is not found. An entry that leads to a chain of clusters that are not written would show garbage. Writing the pointed-to before the pointing makes every cut leave a consistent disk, possibly with lost clusters.

Next: [8. WIN from the inside](08-win-inside.md).
