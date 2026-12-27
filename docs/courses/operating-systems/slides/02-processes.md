# Week 2: Processes

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

A program is a file. A process is a program that is running: it has memory, open files, a place in the table, a state. The kernel has 27 places; this lesson is about what is in them.

> **Notes.** Reading: [Processes and scheduling](../../../book/5-inside/02-processes-and-scheduling.md), and [the kernel page](../../../os/kernel.md), sections Processes and The life of a process. Lab: [Lab 2](../labs/02-processes.md).

## Try it first

Start a program in the background and look at the process table while it runs:

```text
H:\>cc burn.c
burn.EXE: 3428 trytes
H:\>burn 3000 &
[7] started
H:\>ps
  Pid Parent Screen State      Address     Size   CPU time  Name
    0      0      1 ready            0        0       0.26  IDLE
    1      0      1 sleeping         0        0       0.30  SYSTEM
    2      1      1 waiting     741766    54756       0.24  COMMAND
    3      1      2 sleeping    686362    54751       0.00  COMMAND
    4      1      3 sleeping    630958    54751       0.01  COMMAND
    7      2      1 ready       620023    10285       0.09  BURN
    8      2      1 running     607630    12355       0.03  PS
H:\>process 7: 3000 rounds took 684 ms
```

Which line is the program? Which state is it in? Which is the shell, and what does it wait for?

> **Notes.** The `&` sends the program to the background. The shell prints its number. Have them find the pid in the first column and the parent in the second: the parent of the program is the shell (pid 2).

## What a process has

| Part | Where it is |
|---|---|
| a number (`pid`) and a parent | the table `proctab`, 27 entries |
| a **state** | `ready`, `running`, `sleeping`, `waiting`, `ended` |
| memory: code, data, stack | a block of its own |
| open files (handles 0 to 26) | the table of open files |
| a current folder | the process |
| a kernel stack | for when it is inside the kernel |

Slot 0 is `IDLE`, slot 1 `SYSTEM`. The last free slot is kept back from programs that start programs, so that you can still run a command when such a program has filled the table. A command that you type at a prompt may take it.

## The states

```mermaid
stateDiagram-v2
    [*] --> ready: spawn
    ready --> running: schedule
    running --> ready: slice used up, or yield
    running --> sleeping: waits for a key, a disk, a lock, a time
    running --> waiting: waits for another process to end
    sleeping --> ready: the event comes
    waiting --> ready: the other one ends
    running --> ended: exit, crash, kill
    ended --> [*]: the parent has read the exit code
```

Exactly one process is `running` at a time: there is one processor.

> **Notes.** An ended process stays in the table until the parent has read its exit code with `dos_wait`. Ask what happens when nobody ever reads it (the slot is reused when the table is full).

## The life of a program

1. the shell calls `spawn("burn.exe")`
2. the kernel checks that there is a slot and memory, opens the file, reads the header
3. it copies the code into a block, fixes the addresses (the **relocations**), clears the caches
4. it makes a process, a kernel stack and a first trap frame that looks as if the program had just been interrupted
5. state `ready`. The scheduler picks it. The first `RETI` starts the program, with `A` = number of arguments and `B` = the address of them
6. `EXIT`: handles closed, memory freed, state `ended`, the parent woken

> **Compare with binary.** This is `fork` and `exec` of a Unix, or `CreateProcess` of Windows, in one call. TernDOS has only `spawn`, which makes a new process from a file. It is simpler to write, and it cannot make a copy of a running process.

> **Notes.** The honest limit: no `fork`. Programs that need children use `spawn` with arguments. This keeps the loader small.

## Exit codes and waiting

```text
H:\>asm mypid.asm
mypid.EXE: 9 trytes
H:\>mypid
H:\>echo %ERRORLEVEL%
6
H:\>
```

A process ends with a code. 0 is "all went well". (`mypid` ends with its own pid as the code, which is why 6 is printed.) The parent can wait for it; the shell puts it in `%ERRORLEVEL%`.

A program that is **killed** (Ctrl+C, `KILL`) or that **crashes** also ends, and the parent sees it:

```text
H:\>rec
start
REC was stopped: stack overflow at offset 6
H:\>echo %ERRORLEVEL%
-1
H:\>
```

> **Notes.** `rec.c` is in the code folder. It calls itself without end and the kernel stops it: "stack overflow". We come back to that in week 5.

## Orphans and the table

A process whose parent has ended is **orphaned**: its parent becomes 0. A job in the background that is still running when the shell ends goes on. When the table is full, the oldest ended process that nobody waits for is thrown out.

At most 27 processes (about 20 more threads). On a real system the table is much bigger; the idea is the same, and so is the problem: a program that starts programs without end fills it (a "fork bomb").

## What you can do now

- read the output of `PS`
- say what the five states are and what moves a process between them
- follow `spawn` from the file to the first instruction
- say what an exit code is and who reads it

Next week: who gets the processor, and for how long.
