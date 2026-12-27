# Lab 1: From power-on to the prompt

**Kind:** Worksheet
**Level:** College.
**Time:** 90 minutes

You need the built system disk (`tern build os -o mysys` once; about 30 seconds) or the web page. Hand in this sheet, filled in.

## 1. Watch the start

Run `tern run mysys/disk.tfs --seconds 0.3`, then `--seconds 1`, then `--seconds 3`.

1. What is on the screen after 0.3 seconds? ______
2. After 1 second? ______
3. After 3 seconds? ______

## 2. Find the kernel on the disk

Run `tern disk ls mysys/disk.tfs`. The kernel is not in the list.

4. Why is it not in the list? ______
5. The book chapter on power-on gives the sector where the kernel begins and how many sectors it takes. Write both: ______
6. How many trytes is that (a sector has 729)? ______

## 3. Look at the processes

Run `tern run mysys/disk.tfs --type "ps" --seconds 5`.

7. Copy the table of `PS` here: ______
8. Which pid is `IDLE`? Which is `SYSTEM`? ______
9. How many shells are there? Which keys switch between them (book or `HELP`)? ______
10. Which process is `PS` itself, and what is its parent? ______

## 4. A stop in the chain

The BIOS tests all memory before it looks at the disk.

11. If you removed the disk, which step could still be done and which could not? (Use the table of POST codes in the book.) ______
12. Which link of the chain, from the picture of slide 3, knows what a **file** is? Which does not? ______

## 5. Say it in your words

13. Three jobs of an operating system, one line each: ______
14. What would a program have to do itself if there were no operating system? Give two things. ______

## Hand in

This sheet and the output of `tern disk ls` (first five lines).
