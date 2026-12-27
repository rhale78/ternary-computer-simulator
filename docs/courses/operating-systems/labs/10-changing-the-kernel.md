# Lab 10: Changing the kernel

**Kind:** Worksheet
**Level:** College.
**Time:** 180 minutes

**Never change `os/` itself.** Copy it: `cp -r os myos` (or copy the folder). Build with `tern build myos -o mysystem` (about 30 seconds). Keep a built original, `tern build os -o original`, to compare.

## 1. A change that shows

In `myos/kernel/main.c`, find the greeting. Change `TernDOS 1.0` to `TernDOS 1.0 (your name)`.

1. The line before and after (file and line): ______
2. Build and run `tern run mysystem/disk.tfs --seconds 3`. Paste the top of the screen: ______

## 2. A constant

In `myos/kernel/kernel.h` change `SLICE` from 9 to 3 and build a second disk, `slice3`.

3. Run `burn 3000 & burn 3000 & burn 3000` on `original` and on `slice3`. The times: ______ ______
4. Is the difference what you expected from lab 3? ______ What could explain the rest? ______

## 3. A system call

Add call 109, `SYS_TICKS`, that returns the ticks since power-on:

- `myos/lib/sys.h`: the number
- `myos/kernel/syscall.c`: the function, the table, the limit
- a program that calls `__syscall(109, 0, 0, 0, 0)` (see `code/ticks.c`)

5. Run `ticks` on `original`. What does it print, and why? ______
6. Run it on your build. Output: ______
7. The program sleeps 500 ms. By how many ticks did the number grow? ______ Is that what you expected (1 tick = 10 ms)? ______

## 4. Your own change

Choose one: (a) a call `SYS_UPTIME` that returns seconds; (b) a bigger or smaller `NPROC`; (c) a different order of the ready queue; (d) a new message in an error path. Describe what you did, and show that it works.

8. What did you change (file, line, before, after)? ______
9. How do you know it works? (paste output) ______
10. What did it break, if anything? ______

## 5. What went wrong

11. Which error did you make first, and how did you find it? ______
12. What is the first thing you do when a new kernel does not start? ______

## Hand in

The sheet and `git diff`-style listing of your change (or the changed lines).
