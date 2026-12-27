# Lab 8: Files and crash safety

**Kind:** Worksheet
**Level:** College.
**Time:** 120 minutes

You need a **copy** of the system disk (`copy mysys\disk.tfs cut.tfs`). Never cut the power on your only copy.

## 1. The layout

Run `tern disk check cut.tfs`.

1. The report: ______
2. The FAT starts at which sector and takes how many? ______
3. Where is the root directory? ______

## 2. A file as a chain

Run `tern disk ls cut.tfs BIN`.

4. A file of 99,677 trytes needs how many clusters (a cluster is one sector of 729 trytes)? ______
5. A file of 10 trytes needs how many? ______ How much room is wasted? ______

## 3. The power cut

Copy `code/powercut.c` of the course into a folder. It waits some milliseconds and then stops the processor, so that nothing still in memory reaches the disk. For each time `ms` in 100, 300, 500, 1000, 2000: copy the clean disk to `cut.tfs` again, then run

`tern run cut.tfs --write --share <folder> --type "cc h:powercut.c -o c:\powercut.exe" --type "echo hello > LOST.TXT" --type "powercut ms"`

and `tern disk ls cut.tfs`.

6. Fill the table: time, LOST.TXT there or not.

| `powercut` after (ms) | LOST.TXT there? |
|---|---|
| 100 | |
| 300 | |
| 500 | |
| 1000 | |
| 2000 | |

7. Between which two of your times did the file reach the disk? ______
8. The command itself ended at once. What was the file waiting for, and who writes it out? (Book or `os/kernel/` : find the cache flush.) ______
9. Run `tern disk check cut.tfs` on a disk that was cut early (100) and on one that was cut late (2000). What does it say each time? ______ Why is the early disk not damaged, only older? ______

## 4. Order of writes

10. Write the order of the four kinds of writes and, for each, what a cut **just after** it leaves: ______
11. A program deletes a file and the power goes after the **directory** is written but before the **FAT** is. What is left? ______
12. Same, but in the other order (FAT first, then the directory). What is left? ______ Which order does the kernel use for a delete, and why? ______

## 5. Replacing

13. The disk is full and a program replaces a file with a bigger one. What does the user have afterwards? ______
14. What does this cost in disk room while the replace goes on? ______

## Hand in

The sheet and the table.
