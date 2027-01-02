# 1. Power on: BIOS and boot

**Level:** College.
**You need:** [Assembly 3](../3-programming/asm-3-interrupts-and-big-numbers.md) (ports, `MTS`, interrupts), and [the bare machine](../3-programming/bare.md).

Between the moment you press the power button and the moment you see `C:\>` there are four programs: the **BIOS** in ROM, the **boot sector** of the disk, the **kernel**, and the **shell**. Each one is small, each one hands the machine to the next. This chapter follows all four.

## 1. The simple story

A computer has to start from nothing. Memory is empty; the disk holds the system but the processor cannot read a disk file yet. So the machine has a tiny program built into ROM that does not need anything: it checks that the machine works, reads **one sector** from the disk, and jumps to it. That sector has just enough code to load the rest. That is the boot, and it is the same story in every computer ever built; only the details differ.

```mermaid
flowchart LR
    R["reset: PC = centre of ROM"] --> B["BIOS (ROM)<br/>test, show, load sector 0"]
    B --> S["boot sector (sector 0)<br/>load kernel sectors"]
    S --> K["kernel<br/>_start, kmain"]
    K --> Y["SYSTEM process<br/>mount C:, start shells"]
    Y --> C["COMMAND.EXE<br/>C:\>"]
```

## 2. What a reset does

After reset the processor has all registers 0, interrupts off, mode -1 (kernel), and `PC` at -1,594,323, the middle of the ROM ([instruction set page](../../toolchain/instruction-set.md#registers-and-flags)). Nothing else. The first instruction of `os/bios/bios.asm` runs.

## 3. The BIOS

`bios.asm` is 373 lines. It does six things in order, and after each one it writes a **POST code** to port 100, the "power-on self-test" port, so that a machine that dies still says how far it got. A negative code is the test that failed.

| POST | Step | What it does |
|---|---|---|
| 1 | the processor | adds 1 to the largest word and checks that it wrapped to the smallest, with the carry set; checks that a number and its negation add to 0; checks that `12345 * 678 / 678` is `12345` |
| 2 | first memory | one word at the stack's address is written and read back |
| 3 | the screen | clears it, draws the name of the machine in large letters, and a strip of all 27 colours |
| 4 | all memory | writes a pattern into one word of every block of 729 trytes, reads it back, writes the inverted pattern, reads it back, and restores what was there |
| 5 | the disk | asks the disk controller whether there is a disk, and how big it is |
| 6 | the boot sector | reads sector 0 to address -790,000 and checks it |
| 7 | the jump | clears the instruction cache, then `JMP.L` to the sector |

Look at what the first test does. It is a test of **balanced ternary arithmetic**:

```asm
        MOV   A, 193710244              ; the largest word: every trit is +
        ADD   A, 1                      ; one more must carry and wrap to the smallest
        JCC   cpu_bad
        CMP   A, -193710244
        JNE   cpu_bad
        MOV   B, A
        NEG   B, B
        ADD   A, B                      ; a number and its trits inverted cancel out
        JNE   cpu_bad
```

The largest word is 18 trits all `+`. Adding one must give a carry (`JCC` jumps if the carry is clear, which is a fault) and wrap to 18 trits all `-`. Then `NEG` turns every trit around and the sum of a number and its negation must be zero. A processor that fails either test cannot run anything else.

The memory test, in the same file, is written so that it can run over **its own stack**: for each block it saves the word, writes the pattern, reads it back, writes the inverse, reads it back, and writes the saved word back. The RAM is 1,594,323 trytes = 2,187 blocks of 729, and the test shows its progress every 27 blocks. The **upper RAM**, 4,782,969 trytes more, comes after it with 6,561 blocks. (A computer without it has no memory there. The BIOS finds that out with the first word, and the count ends at 1,594,323.) On a machine run for 0.3 s of machine time you can catch the test in the middle:

```text
$ tern run artifacts/out/disk.tfs --seconds 0.3
                   █████  █████  ████   █   █         ██
                     █    █      █   █  ██  █          █
                     █    ████   ████   █ █ █  ████    █
                     █    █      █  █   █  ██          █
                     █    █████  █   █  █   █         ███
             ▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄
             Processor       5,000 kHz, T18, 18 balanced trits
             Memory          708,588 trytes
[1,161,992 instructions, 1,500,000 cycles, 0.36 s]
```

708,588 trytes had been tested after 1.5 million cycles (the last line is the simulator's own count: instructions, cycles, and the real time the run took). A second later, the same machine:

```text
$ tern run artifacts/out/disk.tfs --seconds 1.2
...
             Processor       5,000 kHz, T18, 18 balanced trits
             Memory          6,377,292 trytes  OK
             Drive C:        19,683 sectors
[4,534,795 instructions, 6,000,000 cycles, 0.52 s]
```

The BIOS shows the disk size, waits half a second so that you can read the screen, and reads sector 0. Who presses Esc or F2 in that time gets its start menu or its settings instead ([the BIOS](../../os/bios.md)).

## 4. The boot sector

Sector 0 is 729 trytes. The BIOS puts it at -790,000 and checks three things before it jumps: the letters `T` at offset 9 and `F` at offset 10, and that the first tryte is not zero (a disk with no boot code starts with a zero). A disk that fails the check gets one of three messages (` This disk holds no system. `, ` The disk cannot be read. `, ` There is no disk in the drive. `). The BIOS then writes POST -5 and waits for a key, and tries again after it.

The boot sector has two parts: **code** at offset 0 (`os/boot/boot.asm`), and the **parameter block** at offset 9, filled in by the program that formats the disk. The code only reads that block. Here is the real sector, read from the disk by the program `SECDUMP` ([code/SECDUMP.C](code/SECDUMP.C), a trusted program that talks to the disk controller directly; it is 54 lines):

```text
H:\>SECDUMP 0 0 54
   0:  6156    44     0     0     0     0     0     0     0
   9:    84    70     1     0     0     1     1     0    54
  18:     0   298     0   299     0    55     0    66     0
  27: -1089   -37  -360   -37    84    69    82    78    68
  36:    79    83     0     0     0     0     0     0     0
  45:     0     0   405    20 -2673   100  5103 -2655   -40
```

Read it as the table in the file-system reference does ([file-system.md](../../os/file-system.md#layout-of-drive-c)):

| Offset | Value | Meaning |
|---|---|---|
| 0 | `6156 44 0` | `JMP.L begin`: a three-tryte jump over the block |
| 9 | `84 70` | the letters `T` and `F`: the signature |
| 11 | 1 | version |
| 13 | `0 1` | total sectors: 0 + 1 × 19,683 = 19,683 |
| 15, 17 | 1, 54 | the FAT starts at sector 1 and takes 54 sectors |
| 19, 21 | 298, 299 | the root directory is at 298, the first data cluster is 299 |
| 23 | 55 | the kernel begins at sector 55 |
| 25 | **66** | the kernel takes 66 sectors in this build |
| 27 | `-1089 -37` | load address: -1,089 + (-37) × 19,683 = -729,360 |
| 29 | `-360 -37` | entry address: -728,631 (load address + 729: just past the vector table) |
| 31 | `84 69 82 78 68 79 83` | the label `TERNDOS` |

A word is two trytes, **low tryte first**. In balanced ternary there is no sign bit and no "high word of -1": the load address is the pair (-1089, -37), both negative, because the whole number is negative. This is one of the first things that surprises people who read a raw dump.

`boot.asm` then does the following, in 25 lines:

1. Writes POST code 20.
2. If the kernel sector count is 0, shows `This disk holds no system.` and halts.
3. Writes the first kernel sector, the load address and the count to disk ports 55, 56, 57, and 1 (read) to port 54. **One transfer** brings in the whole kernel, because the kernel lies in consecutive sectors.
4. Waits: `IN A, 58` gives the status: positive while busy, 0 when ready, negative when the transfer failed. `TST A` followed by `BR3 failed, wait` is the whole loop. One trit says it all: this is why `BR3` exists.
5. Clears the instruction cache (adds 6,561 to `CFG`: a `+` in trit 8 of `CFG` empties the instruction cache), writes POST 21, and jumps to the entry address.

The BIOS and boot code are small enough that the whole chain is about 450 lines of assembly.

## 5. The kernel starts

The kernel's first instructions are in `os/kernel/trap.asm`. The file is assembled first because the kernel begins with the **vector table**: 81 slots of 9 trytes, slot 0 at -729,000, all of them the same instruction (`JMP.L trap_entry`) except two: slot -4 goes to `page_missing` ([chapter 4](04-memory-and-protection.md)), and slot 34, the math chip, goes to `math_order`.

```asm
_start: DI
        MOV   SP, BOOT_STACK
        MOV   A, 30
        OUT   100, A                ; POST code: kernel entered
        MOV   X, bss_start          ; C promises that uninitialised variables are zero
        MOV   Y, kernel_end
        MOV   A, 0
.clear: ST    [X]+, A
        CMP   X, Y
        JLT   .clear
        MOV   A, IVEC_CENTRE
        MTS   IVEC, A
        MFS   A, CFG                ; the page guard; the other features stay as the board has them
        ADD   A, 243
        MTS   CFG, A
        MOV   SP, boot_stack_top    ; this stack becomes the one of the idle process
        CALL  kmain
```

It clears its own variables, tells the processor where the vector table is, **turns the page guard on** (adding 243, the sixth trit of `CFG`), and calls `kmain`, in C:

```c
void kmain(void)
{
    mem_init();
    sched_init();
    con_init();
    post(31, "TernDOS kernel\n");
    disk_init();
    net_init();
    irq_init();
    post(32, "interrupts on\n");
    struct proc *p = proc_new("SYSTEM", 0);
    p->parent = 0;
    proc_start_kernel(p, system_process);

    /* From here on this is the idle process: it runs when nobody else wants to, and sleeps in HLT. */
    for (;;) {
        irq_off();
        if (need_resched) schedule();
        else cpu_idle();
    }
}
```

Read this like a story. `kmain` sets up memory, the scheduler and the consoles, announces itself on the POST port, brings up the disk, the network and the interrupts, and creates a process called `SYSTEM` that will do the rest. Then `kmain` itself **becomes the idle process**: a loop that schedules if somebody is ready and otherwise goes to sleep with `EI; HLT` until the next interrupt. The code that started the kernel becomes process 0. That is a classic trick, and it means the kernel never has to ask "what if no process can run?".

`SYSTEM` (`system_process` in `os/kernel/main.c`) is process 1. It posts 33, mounts drive C: (`tfs_mount`), prints the banner, posts 34, and goes into a loop that, four times a second, starts a shell on any of the three consoles that has none, syncs the disk if needed, and sleeps. The process that does everything the kernel has to do **in the background** is an ordinary kernel process with its own stack, and it may sleep; the idle process may not.

The first shell is started with the argument `/P`, which makes it run `AUTOEXEC.BAT` ([Part 2, chapter 5](../2-using/05-batch-and-redirection.md)). The shell is `C:\COMMAND.EXE`, a plain program. If a console's shell ends, `SYSTEM` starts a new one a quarter of a second later.

## 6. The POST codes in one table

| Code | Who | Meaning |
|---|---|---|
| 1 to 7 | BIOS | processor, first memory, screen, all memory, disk, boot sector, jump |
| -1 to -7 | BIOS | the same step failed |
| 20, 21 | boot sector | started, kernel loaded |
| 30 | kernel `_start` | kernel entered |
| 31, 32 | `kmain` | kernel started, interrupts on |
| 33, 34 | `SYSTEM` | mounting C:, starting shells |
| 0 | `SYSTEM` | written each time round its loop: still alive |

The code appears in the web page's status and in the logic of a program that watches port 100. A stuck machine with POST 4 is stuck in the memory test; with POST 21 it loaded the kernel and the kernel did not come up. This is useful: nothing else tells you what a dead computer was doing.

## Exercises

1. In the boot sector dump, what is the kernel's load address, and why is the entry address 729 larger?
2. The BIOS memory test writes the pattern `0t1T0101T01T0101T01` and then its negation. Why test both?
3. Why does `kmain` turn itself into the idle process, rather than creating one?
4. A disk's boot sector has `kcount` = 0. What does the machine show, and which program says it?
5. How fast does the memory test go, in trytes per second of machine time, judged from the 0.3 s screen? (Only a rough figure: the logo and the colour strip were drawn in that time too.) (The count was 708,588 trytes after 1,500,001 cycles at 5 MHz.)

**Answers**

1. -1,089 + (-37) × 19,683 = -729,360. The first 729 trytes of the kernel are the vector table (81 slots of 9), so the first instruction is at the load address + 729 = -728,631.
2. A bit that is stuck at one value would pass a test of one pattern. Negating turns every `+` into `-` and back, so those trits are tested at two different values; a trit that is stuck at one of them shows up. A `0` stays `0` when negated, so the places where the pattern has a `0` are tested with `0` only.
3. The idle process is "the code that was already running". It already has a stack and needs no setup, and the scheduler can always return to it. Slot 0 of the process table is always idle, so `pick_next` can say "if nobody is ready, take slot 0" without a special case.
4. `This disk holds no system.` in white on dark red at line 22, printed by `boot.asm`. (The BIOS prints the same sentence when the signature is wrong; both are in the sources.)
5. 708,588 trytes in 0.3 s of machine time (1.5 million cycles at 5 MHz) is about 2.4 million trytes per second of machine time, counting the time spent on the logo. At that rate the 1,594,323 trytes of the RAM would be done in a bit more than 0.6 s of machine time; the run at 1.2 s shows `OK`, with the upper RAM, which has only one word of each block tested and no pause for the eye.

Next: [2. Processes and the scheduler](02-processes-and-scheduling.md).
