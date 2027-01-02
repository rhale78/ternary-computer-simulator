# The TernDOS file system

TernDOS has two drives. **C:** is a disk image in the format called **TFS** (TernDOS File System), described in detail below. **H:** is a folder of the computer that runs the simulation, reached through the *host bridge*. Programs see both through the same system calls; the differences are listed in the section on drive H.

TFS is a close relative of FAT: a table (the file allocation table, FAT) says, for every block of the disk, which block comes next in the same file. It is small enough to read in an afternoon, and this page contains everything you need to read a TFS disk by hand. The code is `os/kernel/tfs.c` (the file system), `os/kernel/disk.c` (the sector cache) and `src/TernarySim.Storage/TfsVolume.cs` (the same format on the host side, used by `tern build` and `tern disk`).

## Sizes and words

Everything on the disk is trytes. A **sector** is 729 trytes (3^6). A **cluster**, the unit in which files get disk space, is exactly one sector, so the two words are interchangeable and sector number = cluster number. A **word** is two trytes, **low tryte first**: a word is `low + 19683 × high`, each tryte in -9841..9841. Small numbers have a high tryte of 0; negative numbers do not have a high tryte of -1 (the representation is balanced, not two's complement): -1 is low -1, high 0.

The disk image that `tern build` makes has 19,683 sectors (14,348,907 trytes), 3^9 sectors.

## Layout of drive C:

| Sectors | Content |
|---|---|
| 0 | Boot sector: boot code at offset 0, the **parameter block** at offsets 9..46 |
| 1 .. 54 | The **file allocation table**: one word per cluster, 54 sectors (19,683 words) |
| 55 .. 297 | Reserved for the kernel (room for 243 sectors). The kernel took 48 of them on 25 December 2026, 55..102; the rest of the area is unused but reserved |
| 298 | The first cluster of the **root directory** |
| 299 .. 19,682 | Data clusters: files and the rest of directories |

```
 sector:  0     1 ......... 54   55 ......... 297   298   299 ........... 19682
        +-----+---------------+------------------+-----+----------------------+
        | boot|      FAT      |  kernel + spare  | root|  data clusters       |
        +-----+---------------+------------------+-----+----------------------+
```

### The parameter block (sector 0)

Dump of sector 0, trytes 0..53, from a running system (decimal, nine to a row; the program that printed it is described under "Reading the disk yourself"):

```
  0:  6156    44     0     0     0     0     0     0     0
  9:    84    70     1     0     0     1     1     0    54
 18:     0   298     0   299     0    55     0    27     0
 27: -1089   -37  -360   -37    84    69    82    78    68
 36:    79    83     0     0     0     0     0     0     0
 45:     0     0   405    20 -2673   100  5103 -2655   -40
```

| Offset | Size | Field | Value here | Meaning |
|---|---|---|---|---|
| 0..8 | | start of the boot code | | `6156 44 ...` is the first instruction, a jump over the block |
| 9 | 2 trytes | signature | 84 70 = `T` `F` | the BIOS and `tfs_mount` check it |
| 11 | word | version | 1 | |
| 13 | word | total sectors | 19683 (low 0, high 1) | |
| 15 | word | first FAT sector | 1 | |
| 17 | word | FAT sectors | 54 | |
| 19 | word | first cluster of the root directory | 298 | |
| 21 | word | first data cluster | 299 | |
| 23 | word | first kernel sector | 55 | |
| 25 | word | kernel sector count | 27 | |
| 27 | word | kernel load address | -729,360 (low -1089, high -37) | where `boot.asm` puts the kernel |
| 29 | word | kernel entry address | -728,631 (low -360, high -37) | where it jumps: load address + 729, after the vector table |
| 31 | 16 trytes | volume label | 84 69 82 78 68 79 83 = `TERNDOS`, then zeros | |
| 47 .. | | the rest of the boot code | | |
| 700 .. 728 | | settings of the ROM | 0 | begin with `SE` when somebody has saved some ([bios.md](bios.md#settings)) |

`tfs_mount` accepts a disk when offsets 9 and 10 hold `T` and `F` and the version is 1 (otherwise `E_FORMAT`). `TfsVolume.InstallBoot` keeps offsets 9..46 and the settings when it writes the boot code.

## The file allocation table

The FAT is an array of words indexed by cluster number. The word for cluster *n* is at tryte offset 2*n* from the start of the FAT, so in **FAT sector 1 + ⌊2*n* / 729⌋ at offset 2*n* mod 729**.

| Value | Meaning |
|---|---|
| 0 | the cluster is free, and it held no file that was deleted |
| *m* > 0 | the file continues in cluster *m* |
| -1 | this is the last cluster of its file or directory |
| -3 | reserved: never used for data. Clusters 0..297 hold this value |
| below -3 | the cluster is free, and it held a deleted file: *-m* means that the file went on in cluster *m*, or at the end of the chain it is the negated number of the deletion (see [Undeleting](#undeleting)) |

A dump of FAT sector 1: every word is -3, which prints as the pair `-3 0` (low tryte -3, high tryte 0):

```
  0:    -3     0    -3     0    -3     0    -3     0    -3
  9:     0    -3     0    -3     0    -3     0    -3     0
```

Because 729 is odd, **a word can straddle two sectors**: when 2*n* mod 729 = 728, the low tryte is the last one of one FAT sector and the high tryte is the first of the next (cluster 364 is the first such cluster). The kernel avoids the problem by reading the whole FAT into one array in memory (`fat`), and `fat_set` marks both sectors changed. A program that reads the FAT sector by sector, as `RAWSEC` in the examples does, must take care of it.

**Allocation.** `take_cluster(prev)` gives a file its next cluster: the one right after the file's last cluster if that is free (so files are mostly contiguous and can be read with one disk transfer), else the next free one found by a circular search starting at `next_free` (initially the first data cluster). The new cluster is marked -1 and the previous one points at it. **Freeing** a file writes 0 into every word of its chain, but not at once: the chain is *released* first, and its clusters can be used again only when the directory on the disk no longer leads to them (see [the power cut](#the-cache-and-the-power-cut)). `DIR` counts released clusters as free. When only released clusters are left, `take_cluster` writes the cache to the disk and then uses them. A directory never gets a cluster whose word straddles two sectors, as long as there is another one.

## Directories

A directory is a file whose content is a list of **27-tryte entries**, 27 entries to a sector (27 × 27 = 729). The root directory starts at cluster 298; every other directory starts at the cluster named in its entry. A directory that fills its sector gets another cluster through the FAT like any file. There are no `.` and `..` entries on the disk: the kernel resolves them in the path (`make_path`).

| Offset | Size | Field | Meaning |
|---|---|---|---|
| 0 | 16 trytes | `name` | the name as typed, one character per tryte, terminated by 0 unless it is exactly 16 long |
| 16 | 1 tryte | `attr` | attributes, see below |
| 17 | word | `cluster` | first cluster of the file or directory; 0 for a file that has no data yet |
| 19 | word | `size` | size in trytes; 0 for a directory |
| 21 | word | `date` | the decimal number `YYYYMMDD` |
| 23 | word | `time` | the decimal number `HHMMSS` |
| 25 | 2 trytes | reserved | 0; in a deleted entry the number of the deletion, as a word |

- **End and deleted entries.** If the first tryte of an entry is **0**, no entry after it in this directory is in use (the search stops there). If it is **negative**, the entry was deleted: -1 for a removed directory or a file that was moved away, and for a deleted file the first letter with its sign turned. The slot is reused by the next new entry (the search remembers the first free slot).
- **Names.** 1 to 16 characters: letters, digits and `_ - . ~ ! # $ % & ( ) @ ^ { }`. Comparison ignores case; the case you typed is kept. No spaces, no `\ / : * ? " < > |`. A bad name gives `E_INVALID`, and so do `CON`, `NUL` and `COM1`, which are devices in every directory (the list is `DEVICE_NAMES` in `os/lib/sys.h`). `COM1.TXT` is an ordinary name. A file called `COM1` from before 2026-12-26 can still be renamed and deleted, but not opened.
- **Attributes** are a sum of trit values: **directory 1, read-only 3, hidden 9, system 27**. Each is one trit (the trits 0, 1, 2, 3 of the tryte), so a read-only hidden file has `attr` 12, and a directory has `attr` 1. `dos_setattr` accepts only read-only, hidden and system; negative trits are turned to 0 (`(attr | 0) @ 39`), and the directory bit is kept as it was. `ATTRIB` shows and sets them; `DIR /A` lists hidden files too.
- **Dates and times** are stored as decimal numbers in one word, `20261224` for 24 December 2026 and `14059` for 01:40:59. They are read from the machine's clock when an entry is created and when a changed file is written or closed. The value `20261224` as a word is low 7417, high 1029 (7417 + 1029 × 19683); `HHMMSS` never exceeds 235,959, so it too may need the high tryte.
- **An empty file** has `cluster` 0 and `size` 0 and uses no data cluster; the first write allocates one.
- **A directory** has `attr` 1 and a `size` of 0 and always has at least one cluster (a fresh one is zero-filled, so its first entry is the end mark).
- **Order.** Entries are stored in the order of creation, with deleted slots refilled. `dos_readdir` returns them in that order; `DIR` sorts directories first, then names.

## A worked example: HELP.TXT from entry to sectors

The file is `C:\HELP\HELP.TXT`, which holds 1,420 trytes. The numbers below are from a real disk of 24 December 2026 (the help has grown since then); every step reads one sector.

**1. The root directory** is cluster 298. Entry 3 reads (decoded; `HELP` is a directory, attr 1):

```
slot  3: HELP             attr  1 cluster   541 size      0 date 20261224 time 2431
```

**2. The directory HELP** starts at cluster 541. Its FAT word says where its next sector is: cluster 541 is at tryte 1082 of the FAT, which is sector 1 + 1 = **2**, offset 1082 - 729 = **353**; the word there is 590. So the directory has two sectors, 541 and 590 (27 + 19 = 46 entries, the 46 help files).

**3. The entry of HELP.TXT** is entry 22 of sector 541, at offset 22 × 27 = 594. The raw trytes 594..620 are:

```
594:    72    69    76    80    46    84    88    84     0       H E L P . T X T and the end of the name
603:     0     0     0     0     0     0     0     0   584       zeros to 16 trytes | attr 0 | cluster 584 (low)
612:     0  1420     0  7417  1029  2431     0     0     0       cluster high 0 | size 1420, 0 | date 7417 1029 | time 2431 0 | reserved 0 0
```

Reading it: name `HELP.TXT`; `attr` 0 (an ordinary file); **first cluster 584**; **size 1420** trytes; date 7417 + 1029 × 19683 = 20,261,224 = 24 December 2026; time 2431 = 00:24:31.

**4. The chain.** Cluster 584 is at FAT tryte 1168: sector 1 + ⌊1168 / 729⌋ = **2**, offset 1168 - 729 = **439**. The word there is low 585, high 0: **the file goes on in cluster 585**. Cluster 585 is at offset 441 of the same sector: low -1, high 0 = **-1, the end**. So the file has two clusters, 584 and 585: 2 × 729 = 1458 ≥ 1420 > 729, which is what the size needs (`ceil(1420 / 729)` = 2).

**5. The data.** Sector 584 holds the first 729 trytes of the file; its first trytes are `84 101 114 110 68 79 83 32 99 ...` = `TernDOS c...` (the help text starts with "TernDOS commands."). Sector 585 holds the remaining 1420 - 729 = **691** trytes; tryte 690 is the last one of the file, 10 (a newline), and everything after it, 691..728, is 0:

```
681:    32    82    69    68    73    82    69    67    84        " REDIRECT"
690:    10     0     0     0     0     0     0     0     0        newline, then the unused rest of the sector
```

The file's text ends with `... HELP REDIRECT` and a newline, which is what `TYPE C:\HELP\HELP.TXT` shows.

```mermaid
flowchart LR
    R["root dir<br/>cluster 298<br/>slot 3: HELP, cluster 541"] --> D1["HELP dir, sector 541<br/>slot 22: HELP.TXT<br/>cluster 584, size 1420"]
    D1 -- "FAT[541] = 590" --> D2["HELP dir, sector 590"]
    D1 --> C1["data, sector 584<br/>729 trytes"]
    C1 -- "FAT[584] = 585" --> C2["data, sector 585<br/>691 trytes + padding<br/>FAT[585] = -1 (end)"]
```

### Reading the disk yourself

The host command `tern disk ls image [path]` lists a directory, `tern disk get image path` prints a file, and `tern disk check image` runs the same consistency check on the host that `CHKDSK` runs inside the machine (see below). To see raw sectors of a running system, a program can talk to the disk controller itself: write the sector number to port 55, the memory address to port 56, the sector count to port 57 and the command (1 = read, 2 = write) to port 54, then wait until port 58 stops reading 1 (busy; 0 means success). `RAWSEC`, the small program used to produce the dumps above, does this in about 40 lines of Tern C; it was a scratch program for this page and is not part of the system disk.

## Opening, reading, writing

`tfs.c` keeps one **node** for each file that is open (`NNODE` = 54), holding the entry's place, the first cluster and the size. Two programs that open the same file share one node, so they agree about its size. The directory entry is brought up to date when the file is changed (the first write, and every write that changes the size or first cluster), and again when the last user closes the file; at that point the date and time are stamped. A file that is being **replaced** is the exception: its entry stays as it was until the last user closes it.

| Operation | Rule |
|---|---|
| `O_READ` | the file must exist |
| `O_CREATE` | a missing file is created (with `cluster` 0); an existing file starts again with no clusters, and its old chain is kept until the last close (see below). A file that someone else has open is not emptied: `E_DENIED`. Read-only files: `E_DENIED` |
| `O_RDWR` | the file must exist |
| `O_APPEND` | created if missing; every write goes to the end |
| delete, rename, replace | `E_DENIED` while the file is open |
| a directory as a file | `E_ISDIR` |

Reading goes sector by sector. A part of a sector is read through the cache; a **whole sector that is not cached and whose destination is in RAM is read straight into the program's memory**, and several clusters that lie side by side are read in one transfer. In that case `tfs_read` gives up the file-system lock while the disk works, since the clusters of an open file cannot be given to another file in the meantime. Writing a whole sector is done the same way. Writing past the end after a seek **fills the gap with zeros** (it checks first that the disk has room).

### Replacing a file

A program that saves opens the file with `O_CREATE` (`fopen(path, "w")`), writes and closes. The new content goes into **new clusters**, beside the old ones. Until the last close the entry leads to the old content, so `DIR` shows the old size, and the disk holds the old file. The close puts the new start and size into the entry, which is one sector, and releases the old chain.

| What happens | What is in the file afterwards |
|---|---|
| all is written and closed | the new content |
| the disk has no room for all of it | the old content; the write returns fewer trytes or `E_DISKFULL`, and so does `dos_close`. A program that makes room and writes the rest is fine |
| the program is killed, ended with Ctrl+C or stopped by an error | the old content |
| the program calls `dos_discard(handle)` instead of `dos_close` | the old content. A file that was not there before is deleted |
| the power fails | the old content or the new one |

The price: replacing a file needs room for both copies for a moment. On a full disk even a shorter new version is refused; delete something first. `COPY`, `EDIT`, `FILES`, output with `>`, and every C and BASIC program get this without doing anything. `dos_replace(from, to)` puts a finished file into the place of another one and needs no room: the entry of `to` changes in one sector. FILES moves files with it. Two ways to change a file work in place instead and need no room for a copy: `O_RDWR` overwrites sector by sector, and `O_APPEND` adds to the end. After a power cut each sector of such a file is the old one or the new one.

Drive H: gives the same promises (since 2026-12-24). The bridge writes the new content to a second file beside the old one, `SAVE????????.$$$`, which `DIR` does not show, and puts it into the place of the old one when the last handle is closed. A text that was changed or added to with `O_RDWR` or `O_APPEND` is saved the same way; `.EXE`, `.PIC` and binary files are changed in place in these modes. Three differences: when the simulator itself or the computer stops in the middle, the `SAVE` file stays behind until the folder is looked at again after the next start, which removes it; when another program on the computer has the old file open, Windows does not give its name away, so the finished content is copied into it instead (if the computer stops during that copy, the complete content is in `KEEP????????.$$$`, which nothing removes); and a file that is replaced gets the access rights of its folder. Programs see every line end as `\n`; a text whose lines end with CR LF, as Windows writes them, keeps that kind when it is changed or replaced. `CC` puts the assembly text for `ASM` into `NAME.$$$` beside the source, on both drives. It names that file with `dos_temporary`, so it goes when `CC` ends, also with Ctrl+C.

`CHKDSK` and the host check agree on what a consistent disk is:

| Report | Meaning |
|---|---|
| `X: its chain leads to cluster n, which is no data` | a FAT pointer to a reserved or out-of-range cluster |
| `X: cluster n belongs to another file, or the chain is a circle` | two files share a cluster |
| `X: cluster n is in use but marked as free` | an entry points to a cluster whose FAT word is 0 |
| `X: a directory without a cluster`, `X: its size is n`, `X: n trytes need m clusters, but it has k` | a damaged entry |
| `n clusters are marked as used but belong to no file` | lost clusters |
| `the kernel counts n free clusters, the disk has m` | |

### Copying a file

`COPY`, `FILES` and WIN let the disk do the work (since 2026-12-26). They call `dos_filecopy(from, to, count)`, and the [disk controller](../hardware/disk.md#a-copy-on-the-disk) copies whole sectors from one place of the disk to another. The content never comes into memory, so another program keeps nine tenths of its speed meanwhile.

The kernel (`tfs_copy` in `os/kernel/tfs.c`) has to take care of four things:

1. What the cache holds of the old file and has not written yet goes to the disk first. The disk can only copy what it has.
2. What the cache holds of the new place is forgotten. It is old now.
3. The chain in the FAT grows as with `dos_write`. The disk takes one order for sectors that lie side by side in both files, so a file in many pieces takes more orders.
4. The entry in the directory changes after the content is there.

One order has 162 sectors at most, 24 milliseconds. Between two orders others get the file system, and the program can look for Esc or Ctrl+C.

The call answers 0 when the disk cannot do it: for drive H, a pipe, or a place that is not the beginning of a sector. Joining two files with `COPY A+B C` often ends in the middle of a sector. Then the program reads and writes, as programs always did.

## Undeleting

Balanced ternary makes this simple: deleting a file **turns signs**, and undeleting turns them back.

```
before        entry:  A . T X T   cluster 300          FAT[300] =  301   FAT[301] =  907   FAT[907] = -1
deleted       entry: -A . T X T   cluster 300, no. N   FAT[300] = -301   FAT[301] = -907   FAT[907] = -N
```

DOS wrote a mark over the first letter of the name and zeros over the chain, so its `UNDELETE` had to ask for the letter and to guess that the file lay in one piece. Here nothing is lost, and a file in many pieces comes back as well.

- **The number** *N* of the deletion proves that the chain is still the one of this file. Another file may have taken the clusters and may have been deleted too; then the chain ends with another number. *N* grows with every deletion and has the clock in it (`next_number()`), and it is always larger than any cluster number.
- **How long it works.** Until a new file takes the place of the entry (always the first free one in the directory) or one of the clusters. For clusters, the kernel goes on behind the last one that was used, and starts again at the front only when it has reached the end of the disk.
- **What does not come back:** removed directories and what was in them, the old content of a file that was replaced, a file that was deleted on the Files page of the web interface, and everything on H.
- **A power cut** in the middle leaves the file deleted or whole; it can leave lost clusters, which `CHKDSK` counts, and then this file cannot come back any more.

`dos_deleted` lists what was deleted in a directory, and `dos_undelete` brings one back. The code is `delete_locked`, `is_whole` and `undelete_locked` in `os/kernel/tfs.c`.

## The cache and the power cut

**Everything is written late.** Reads and writes of directories and of partial sectors go through a **cache of 81 sectors** (`NBUF`). A changed sector is marked dirty and stays in memory. The whole FAT is in memory from mounting on and is written back in whole sectors that were changed. Nothing reaches the disk until one of these happens:

1. **A flush by the system process.** `SYSTEM` wakes four times a second (`sleep_ticks(HZ / 4)`) and calls `tfs_sync` when something is dirty and *either* nothing was written for half a second (`ticks - disk_last_write > HZ / 2`) *or* the last flush was more than five seconds ago.
2. **`dos_sync()`**, which `CHKDSK` calls first, and `dos_reboot()` (power off and restart).
3. **Eviction.** When the cache is full and a new sector is needed, the clock algorithm (second-chance: the hand goes round and takes the first buffer that was not used since it last passed) writes that one buffer back if it is dirty. If it is a sector of a directory, everything is written, in the order below.
4. **Whole sectors written straight from a program** (see above) go to the disk at once.

The order matters, because the power can fail between any two sectors (`tfs_settle`):

1. **the FAT**: chains exist before anything leads to them;
2. **the content of files**: an entry never promises trytes that are not there;
3. **directories**: now old entries go and new ones come, one sector at a time;
4. only then are the **released chains** freed. Until then nobody can overwrite what an entry on the disk still leads to.

Three operations need more than that. A new cluster of a directory is written empty before the FAT links it. A file that moves to another directory gets its new entry on the disk before the old one goes. And at the start `tfs_mount` ends every chain that runs into a free cluster, which a file leaves behind when it grew across two sectors of the FAT and only one was written.

### What a power cut does

The simulation stops, and the disk image keeps whatever was written. A file that a program has just written exists for every program from that moment, but the directory sector that names it stays dirty in the cache until the system process writes it, half a second after the last write. A cut before that loses the file; the disk stays in order. `PowerCutTests` cuts the power after every single sector that real programs write and checks every file each time.

You cannot see such a cut with `tern run --write`: at its end it runs three more seconds of machine time so that the cache gets written.

A program that reads the disk below the cache shows the same thing (the first lines of the output are left out; the long lines wrap at column 80 as on the screen):

```
C:\>ECHO hello > LOST.TXT
C:\>RAWSEC -n 298 D | FIND "slot"
(shortened: slots 0 to 6)
slot  7: BIN              attr  1 cluster  1079 size      0 date 20261224 time 1
4059
slot  8: empty, end of directory
C:\>DIR /B LOST.TXT
LOST.TXT
```

`RAWSEC -n` reads sector 298 straight from the controller without calling `dos_sync` first. The system, through its cache, lists `LOST.TXT`; the directory on the disk still ends at slot 8. Run once more with `RAWSEC -n -w` (which sleeps one second before it reads), the disk shows the entry: `slot  8: LOST.TXT  attr  0 cluster  1920 size      7 date 20261224 time 14731` (the time wrapped on the screen as `1` and `4731`).

What can happen, in the order of how harmless it is:

1. **The last half second to five seconds of work is lost** (a file is missing, or it has its old content). After a quiet half second everything is on the disk.
2. **Lost clusters**: the FAT was written, the entry was not. `CHKDSK` reports "n clusters are marked as used but belong to no file". They cost room and nothing else.
3. **A file that was growing** (a new one, or `O_APPEND`) has more clusters than its size needs. Its content up to that size is right. `CHKDSK` reports "n trytes need m clusters, but it has k".
4. **A file that was being moved** to another directory has both names. Copy it, then delete both.
5. One gap is left: an existing file whose last cluster has a word that straddles two sectors (cluster 364 and every 729 after it) and which grows to a cluster above 9841 takes two writes for that one word. A cut between them leaves a wrong link *behind* the end of the file.

`tests/TernarySim.SystemImage.Tests/Kernel/PowerCutTests.cs` cuts the power after every single sector that real programs write, on nearly full disks, and looks at every file each time.

`CHKDSK` only reports. To repair a disk, copy what you need to another place and delete the damaged files (the message says so).

## Drive H: and the host bridge

Drive H is a folder on the real computer that runs the simulation, chosen when the machine is started (`tern run image --share folder`, or the share in the web page). Without a share the machine has no drive H: the shell answers `Drive H: is not there. It is a shared folder, and this simulation was started without one` (while `VOL H:` still describes what H is). The kernel does not know the host's file system: it fills in a **request block** in memory (operation, handle, two pointers, a length, a result), writes its address to the host-request port and writes 1 to the go port. The device performs the whole request before the next instruction and puts the result in the block. `host_call` (`os/kernel/host.c`) takes the `hostbridge` lock around this and flushes the caches afterwards, because the device wrote to memory behind the back of the processor's cache.

Differences from drive C:

| | C: | H: |
|---|---|---|
| names | up to 16 trytes, limited characters | any host name. A host name that does not fit, because it is longer than 16 characters or has a space, is listed under a short alias: `A very long file name.txt` appears as `A_ver~7pkfz6.txt`, and that alias can be used to open it. The characters after the `~` depend on the full name only, so the alias never moves to another file. If two files share one, using it gives `E_DENIED` until one of them is renamed on the host |
| characters refused | | `: < > " \| ? *`, the device names `CON PRN AUX NUL COMn LPTn`, names that end in a dot or a space, symbolic links; a path cannot leave the shared folder (`..` at the top of H stops there: `H:\..\out.txt` is `H:\out.txt`) |
| file content | trytes | bytes, in one of [four forms](#forms-of-files-on-drive-h). A tryte that does not fit into the form is refused with `E_UNFIT`, and the old file stays |
| size | exact | for a text file the bridge does not know the length, so `dos_seek(h, 0, SEEK_END)` finds it by reading the file |
| `O_APPEND` | | opened read-write and read to the end |
| open files | 54 | 81 handles in the bridge |
| attributes | `dos_setattr` | `dos_setattr` changes the attributes of the host file. `E_DENIED` when the host has no such attribute: only Windows has all three |
| free space | `dos_diskinfo` | `E_FAILED`; `DIR` leaves the free-space figure out, `VOL H:` says "Drive H is a folder on the computer that runs this simulation" |
| rename | within the drive | within the drive; between C: and H: `E_INVALID` (copy instead) |
| delete a directory | `dos_rmdir` | `dos_rmdir` works for an empty one; `dos_delete` on a directory gives `E_DENIED` |
| dates | from the machine's clock | from the host file |

### Forms of files on drive H

| Form | On the computer | In the machine | Taken for |
|---|---|---|---|
| text | UTF-8 | one character per tryte, 0 to 9841 | everything else, when it holds valid UTF-8 without a 0 byte, or begins with the mark of UTF-16 |
| bytes | as they are | one byte per tryte, 0 to 255 | `.BIN .DAT .BMP .PNG .WAV .ZIP .GZ .TAR .JPG .GIF .PDF`, and every old file that is no text |
| raw | two bytes per tryte, the lower one first | any tryte | `.EXE`, `.PIC` (pictures of WIN), `.PAK` (archives of [PACK](pack-format.md)), `.TFS` (disks) and `.TRYTES` (ROMs), both from [BOOTABLE](bios.md#a-disk-of-its-own). Their size on the host is twice the size on H: |
| trits in bytes | 9 bytes for 5 trytes, and a head with a check sum | any tryte | `.TRB` |

- The content counts only for files that are there already (`O_READ`, `O_RDWR`, `O_APPEND`). For a new file there is only the name.
- A program asks for a form with `O_TEXT`, `O_BYTES` or `O_TRITS`, added to the mode, and `dos_form(handle)` tells which one it got. `O_BYNAME` means: as the name says, and bytes when it says nothing. `dos_opencopy` uses that for the copy of a file of bytes. `COPY` has the switches `/A`, `/B` and `/T`.
- A `.TRB` file whose head, length or check sum is wrong is not opened: `E_DAMAGED`. With `O_BYTES` it can still be looked at.
- Texts and `.TRB` files are read into memory when they are opened and written when they are closed. All open ones together may have 64 million trytes.
- When a text is read, characters above 9841 become `?`, and so does what is no UTF-8 if a program insists on text.

The format of `.TRB` is in [../spec/12-binary.md](../spec/12-binary.md).

A run (the folder held `note.txt`, `README.TXT` and the file with the long name):

```
C:\>DIR H:\
A_ver~7pkfz6.txt             1   2026-12-24  01:43
note.txt                    18   2026-12-24  01:43
README.TXT               2,001   2026-12-24  01:43
C:\>H:
H:\>VOL
Drive H is a folder on the computer that runs this simulation
H:\>COPY C:\README.TXT H:
        1 file copied
C:\>ECHO q > H:\bad:name.txt
H:\bad:name.txt: Access denied
```

(The first listing is shortened to the files.) A program on H: runs like one on C: (`COPY C:\SAMPLES\HELLO.EXE H:` and then `H:\HELLO` printed the greeting).
