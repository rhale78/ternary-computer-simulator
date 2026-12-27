# Week 10: Changing the kernel

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

An operating system is a program. This lesson changes one: you copy the source of the kernel, add a system call, change the time slice and the greeting, build a new disk and watch the change work.

> **Notes.** Reading: [the kernel page](../../../os/kernel.md), the table of files and the section Where to change things. Lab: [Lab 10](../labs/10-changing-the-kernel.md). The project starts or is due. **Never change the `os/` folder of the repository in this lesson**: the tests and the other students use it. All work is in a copy.

## Try it first

Ask the machine for a system call that does not exist yet:

```text
H:\>ticks
ticks: -13, then -13
H:\>
```

`-13` is `E_INVALID`: the kernel has no call 109. By the end of this lesson it has.

## The plan

1. **copy** the folder `os/` to your own place
2. **change** the sources
3. **build** a disk from the copy: `tern build myos -o mysystem`
4. **run** it: `tern run mysystem/disk.tfs`
5. **test** that what you changed works, and that the rest still does

```text
$ tern build myos -o mysystem
mysystem: ROM 10810 trytes, 11451 sectors free on the disk
```

A build takes about 30 seconds. The kernel, the shell, all programs and the library are compiled again, by the compiler of TernDOS' own source.

## Where to change what

| You want | Look at |
|---|---|
| a system call | `lib/sys.h` (the number), `kernel/syscall.c` (the function and the table `calls[]`), and in a program `__syscall(n, ...)` |
| the time slice, table sizes | the top of `kernel/kernel.h` |
| the greeting | `system_process` in `kernel/main.c` |
| a device | `kernel/irq.c` and a port |

Rules: change **one thing at a time**, build, test, and keep what worked. A kernel that does not start gives no message to tell you why: the POST codes of week 1 are the only trace.

## Change 1: a new system call

```diff
--- lib/sys.h
@@ -115,2 +115,3 @@
 #define SYS_FILECOPY   108             /* the disk copies from one open file of drive C to another, see dos_filecopy */
+#define SYS_TICKS      109             /* the ticks since power-on, added in the course */

--- kernel/syscall.c
@@ -98,2 +98,3 @@
 static int sys_getpid(void) { return this_program->pid; }
+static int sys_ticks(void) { return ticks; }

@@ -804,3 +805,3 @@

-static call calls[SYS_FILECOPY + 1] = {
+static call calls[SYS_TICKS + 1] = {
     NULL,               (call)sys_exit,     (call)sys_spawn,    (call)sys_wait,
@@ -837,3 +838,4 @@
     (call)wait_until,
-    (call)sys_fence,    (call)sys_filecopy
+    (call)sys_fence,    (call)sys_filecopy,
+    (call)sys_ticks
 };
@@ -842,3 +844,3 @@
 {
-    if (number < 1 || number > SYS_FILECOPY || calls[number] == NULL) return E_INVALID;
+    if (number < 1 || number > SYS_TICKS || calls[number] == NULL) return E_INVALID;
     int result = calls[number](b, c, d, e);
--- kernel/main.c
@@ -18,3 +18,3 @@
     tfs_info(&d);
-    con_puts(c, "\e[96mTernDOS 1.0\e[0m  for the TERN-1\n");
+    con_puts(c, "\e[96mTernDOS 1.0\e[0m  for the TERN-1 (course copy)\n");
     con_number(c, m.free);
--- kernel/kernel.h
-#define SLICE     9         /* ticks a program may run before the next one gets a turn */
+#define SLICE     3         /* ticks a program may run before the next one gets a turn */
```

Five edits in two files for the call: a number, a function that returns `ticks`, an entry in the table, the size of the table, and the limit in `syscall`. Then the program calls it with `__syscall(109, 0, 0, 0, 0)`.

> **Notes.** The last hunk shown is the change for the second experiment. Point out that the table is an array **indexed by the number**; a wrong place in the table is a call to a wrong function.

## The result

```text
H:\>ticks
ticks: 395, then 446
H:\>
```

The kernel answers with the ticks since power-on (here 395, and 51 ticks later: half a second of `dos_sleep(500)` is 50 ticks and a bit). The banner of the system says `(course copy)`: change 2.

## Change 3: the time slice

`SLICE` 9 to 3 ticks. Three programs that only compute, started together, with the original and with the changed kernel:

| Kernel | The three programs took (ms) | Average |
|---|---|---|
| original, slice 9 | 1,704, 1,876, 1,710 | 1,763 |
| slice 3 | 1,806, 1,872, 1,782 | 1,820 |

A shorter slice: three percent more time for the same work (more switches), and a quicker answer for the one who types. Nothing more dramatic.

> **Notes.** The table is from the lab's own runs on this version. Remind them of the arithmetic of week 3: a switch is about 1,168 cycles, a slice of 3 ticks is 150,000 cycles: 0.8 %. The 3 % are larger than that; there are more things in a switch than the registers. Ask what.

## What can go wrong

| You see | Probably |
|---|---|
| the build stops with `file(line): error:` | a typing mistake: the compiler tells where |
| the machine starts and the screen stays at the BIOS | the kernel did not start: look at your change to `main.c`, `kernel.h`, the vector table |
| every call gives `-13` | your number is not in the table, or the limit in `syscall` was not changed |
| the system starts but programs stop | the size of a table that other code assumes |

Keep the **old** disk. When the new one does not start, go back to the last change that worked.

> **Compare with binary.** Nothing here is ternary; this is how Linux kernel work looks as well: copy, change, build, boot, test. What differs is the size: a kernel that builds in half a minute and fits on one disk can be read from the first line to the last.

## What you can do now

- copy and build the kernel and run the result
- add a system call and use it from a program
- change a constant and measure the effect
- say what can go wrong and how to find it

> **Notes.** After this lesson: the exam and the project. The project asks for a change of your own.
