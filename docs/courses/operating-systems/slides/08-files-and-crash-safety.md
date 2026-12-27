# Week 8: Files and crash safety

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

A file system is a promise: what you saved is there tomorrow. The disk is slow, so the system writes late, and the power can go at any moment. This lesson is about the order in which things are written so that the promise holds.

> **Notes.** Reading: [The file system](../../../book/5-inside/07-file-system.md) and [the file system page](../../../os/file-system.md), the sections on replacing a file and on the cache and the power cut. Lab: [Lab 8](../labs/08-files-and-crash-safety.md).

## Try it first

You write a letter and press Save. The disk takes about 10 ms per sector, and the system keeps your change in memory for a while. What would you like to be true if the power fails right then? Write down two things.

> **Notes.** Typical: "my file is whole, old or new", "other files are not damaged", "the disk is not corrupted". These are the promises of this lesson.

## The layout of drive C

| Sectors | What |
|---|---|
| 0 | the boot sector with the parameters |
| 1 to 54 | the FAT: a table with one word for each cluster |
| 55 to 297 | room for the kernel (this build takes 66 sectors) |
| 298 | the root directory |
| 299 on | clusters: files and folders |

A **file** is a chain of clusters. The directory entry holds its name, size and the number of its first cluster; the FAT word of each cluster holds the number of the next.

```text
$ tern disk check disk.tfs
No problems found.
```

> **Compare with binary.** This is the FAT of MS-DOS in its idea, and its weaknesses: a table of links, no journal. What is different: a cluster is a sector of 729 trytes, and the numbers are in trits.

## A file in clusters

```text
        directory entry:  HELP.TXT  first = 1079  size = 5000
        FAT:              1079 -> 1080 -> 1081 -> 1082 -> end
```

To read: go along the chain. To grow: take a free cluster and link it. To delete: free the chain. Files are mostly contiguous because the next free cluster is taken first, so one disk transfer reads a whole file.

## Everything is written late

| Where | What |
|---|---|
| a cache of 81 sectors | directories and partial sectors; written when old, or full, or after half a second of quiet |
| the whole FAT in memory | written when changed |
| `SYSTEM` | wakes four times a second and flushes |

So at any moment the disk is **behind** the memory. A power cut loses the last half second to five seconds.

## The order that keeps it whole

The power can go between any two sectors. So the kernel writes in this order:

1. **the FAT**: chains exist before anything leads to them
2. **the content** of files: an entry never promises trytes that are not there
3. **directories**: old entries go and new ones come
4. only then the **released chains** are freed

If the cut comes after 1 or 2: some clusters are used and belong to nobody (**lost clusters**, which `CHKDSK` counts). Harmless, only room.
After 3: the new file is there.

> **Notes.** Walk the three cuts on the board. The thing to take away is *a pointer is written after what it points to*, and *a thing is freed after nothing points to it*. This is called **soft updates** or "ordered writes" in the literature.

## Replacing a file

When a program saves over a file, the new content goes into **new clusters**. The old file is untouched until the last close, when the entry is changed to the new clusters.

| What happens | The file afterwards |
|---|---|
| all written and closed | new |
| disk full | old |
| program killed | old |
| power fails | old or new |

The price: room for both copies for a moment.

## A power cut, measured

`code/powercut.c` is a trusted program that waits some milliseconds and then stops the processor (`DI`, `HLT`). Nothing that is still in memory reaches the disk, as with a real cut. Work on a **copy** of the image, and take a clean copy for every run:

```text
$ tern run cut.tfs --write --share code --type "cc h:powercut.c -o c:\powercut.exe" --type "echo hello > LOST.TXT" --type "powercut 300"
$ tern disk ls cut.tfs
```

| `powercut` after (ms) | `LOST.TXT` |
|---|---|
| 0, 100, 300, 500 | not there |
| 600, 650, 700, 800, 1000, 2000, 5000 | there |

The `echo` command ends at once, but the directory sector that names the file is still in the cache. In this measurement the file is not on the disk 500 ms after the command and is there after 600 ms: `SYSTEM` writes the cache after half a second without a write. The exact moment is not a promise of the system.

> **Notes.** The table is a real measurement of this version (time counted by `powercut` itself, from the end of the `echo`). Note how a student reads it: "the disk is not written when the command ends". That is exactly the point. Do not use `--seconds` for this: it counts from power-on, and `--write` lets the machine run on before it saves.

## What the check says

```text
Checking drive C: TERNDOS

     19683 sectors of 729 trytes, 14348907 trytes in all
       298 for the system: boot sector, allocation table, kernel
      7934 in 460 files and 4 directories
     11451 free, 8347779 trytes

No problems found.
H:\>
```

`CHKDSK` finds what the order allows: lost clusters, a file with more clusters than its size needs. It only reports. On the host `tern disk check image` does the same.

## What you can do now

- say what a FAT and a directory entry hold
- say why a disk is behind the memory, and what that costs
- give the order of the writes and what a cut in each place leaves
- say what replacing a file does, and what it costs
- read the report of `CHKDSK`

Next week: the devices, and who carries the data.
