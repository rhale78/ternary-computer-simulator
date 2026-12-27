# Project: change the kernel and show it

**Kind:** Worksheet
**Level:** College.
**Time:** about 12 hours, over weeks 8 to 10

You change a **copy** of the TernDOS kernel, build a disk, and show with a program that the change does what you say. You hand in a short report. The folder `os/` of the repository is never changed.

## Choose one theme

| Theme | What you build |
|---|---|
| **Uptime** | System calls `SYS_UPTIME` (seconds since power-on) and `SYS_PROCCOUNT` (how many processes exist), and a program `UP` that prints both |
| **Fair share** | A change so that a process that has been running for a long time gets a shorter slice than a new one. Show it with three `BURN` programs of different lengths |
| **Quota** | A limit on how many processes one parent may start (for example 5). A program that starts more is refused with a clear error. Show it with a loop that starts `BURN` |

You may propose your own theme if it fits in the same size; ask first and write the agreement in the report.

## What to do

1. Copy `os/`, build the original, keep it (`tern build os -o original`).
2. Make the change in small steps. After each step, build and run; keep the last disk that worked.
3. Write a test program for your change (C or assembly). Run it on **both** disks: the original must show the old behaviour, yours the new.
4. Check that the rest still works: `PS`, `MEM`, `COPY`, and `RACE` give the same kind of output as on the original.
5. Write the report.

## The report (two to four pages)

1. **The change.** Which files, which lines, before and after (copy the changed lines).
2. **The test.** The program, its output on the original and on your disk (paste real output).
3. **What it costs.** One number you measured: cycles, time, or size. Say how you measured it.
4. **What it breaks, or could.** At least one thing, honestly.
5. **Comparison with a binary machine.** What of your work would be the same in a kernel for a binary processor, and what is particular to TERN-1? Say if the particular part helps or hurts.
6. **What you would do next.**

## Rules

- Own work; you may talk about ideas. Sources (book, hardware pages) are named.
- Nothing that needs the internet.
- Hand in the report and the changed files (not the whole of `os/`).

## Grading

See the [rubric](rubric.md).
