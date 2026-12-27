# 2. Processes and the scheduler

**Level:** College.
**You need:** [Chapter 1](01-power-on.md), and the idea of a process from [Part 2, chapter 3](../2-using/03-run-step-stop.md) (the `PS` command). Reading C is enough; the kernel is written in Tern C.

An operating system has to let many programs share one processor and one memory and still feel alone. This chapter shows how TernDOS does the first half: **who runs now**. The second half, who may touch which memory, is [chapter 4](04-memory-and-protection.md).

## 1. The simple story

Think of one cook and several dishes. The cook cannot cook two dishes at once, but can work on one for a short while, put it aside, work on the next, and come back. If the turns are short, every dish seems to be cooking all the time. A **process** is a dish: a program that is running, with everything the cook needs to pick it up again. The **scheduler** is the rule for whose turn it is. A **time slice** is the length of a turn.

TernDOS has a very plain rule: everyone gets 90 milliseconds of machine time in turn. Whoever has nothing to do is skipped. If nobody wants a turn, the processor sleeps.

## 2. The process table

Every process is one line of the table `proctab`, 27 lines (`NPROC` in `os/kernel/kernel.h`). Line 0 is `IDLE`, line 1 is `SYSTEM`. The command `PS` prints the table. This is a real run, one second after start:

```text
C:\>PS
  Pid Parent Screen State      Address     Size   CPU time  Name
    0      0      1 ready            0        0       0.06  IDLE
    1      0      1 sleeping         0        0       0.30  SYSTEM
    2      1      1 waiting     741766    54756       0.12  COMMAND
    3      1      2 sleeping    686362    54751       0.00  COMMAND
    4      1      3 sleeping    630958    54751       0.01  COMMAND
    5      2      1 running     618565    12355       0.03  PS
```

Read it line by line.

- `IDLE` and `SYSTEM` have address 0 and size 0: they are part of the kernel, not programs with a block of memory.
- Three `COMMAND` processes, one for each of the three screens (Alt+F1 to Alt+F3). Their parent is `SYSTEM`, which started them ([chapter 1](01-power-on.md#5-the-kernel-starts)).
- Process 2 is `waiting`, and process 5, `PS`, has process 2 as its parent and is `running`. A shell that starts a program waits for it (`dos_wait`). The shells on the other screens are `sleeping`: they wait for a key.
- The addresses go down: 741,766, then 686,362, then 630,958, then 618,565. Programs are placed from the **high end** of memory, each new one just below the last. The sizes are about 54,750 trytes for a shell and 12,355 for `PS`.
- `CPU time` is in seconds, counted in timer ticks of 10 ms.

The states, exactly:

| State | Number | Meaning |
|---|---|---|
| ready | 1 | could run now; waits for its turn |
| running | 2 | has the processor (exactly one process at a time) |
| sleeping | 3 | waits for an event: a key, a time, a lock, a disk transfer |
| waiting | 4 | waits for another process to end (`dos_wait`) |
| ended | 5 | is finished; the slot keeps the exit code until the parent has fetched it |

The number 0 is "slot is free". The same numbers come back in `struct procinfo` (`state`), so the table above is not a view that only the kernel has: a program can read it with `dos_procinfo` (system call 10), which is how `PS` is written.

```mermaid
stateDiagram-v2
    [*] --> ready: spawn
    ready --> running: schedule()
    running --> ready: slice used up, or yield
    running --> sleeping: sleep_on / sleep_ticks
    sleeping --> ready: wakeup
    running --> waiting: dos_wait
    waiting --> ready: the child ends
    running --> ended: exit, killed, crash
    ended --> [*]: the parent has called dos_wait
```

## 3. Starting a process

The life of a process, from `docs/os/kernel.md`: someone calls `dos_spawn(path, argv, flags, handles)` (system call 2). The kernel, in `spawn_locked` (`os/kernel/exec.c`), does six things in order. [Chapter 4](04-memory-and-protection.md#4-the-loader) shows them one by one, because most of them are about memory. For this chapter only the last one matters: a **process slot** is taken, `proc_start_user` builds a first stack for it, and it is marked `ready`.

That first stack is the most instructive part of the kernel. A process that has never run has no past to return to. So the kernel **writes a past for it**: a stack that looks as if the process had been running and had called `context_switch` once, with a ready-made *trap frame* above it that says: the program counter is the entry of the program, `A` holds `argc`, `B` holds `argv`, the flags say "ordinary program", all other registers are 0. When the scheduler later switches to the new process, the very same code that resumes any process, `context_switch` and `trap_exit`, "returns" into a program that has never started. There is no special case for starting.

## 4. The context switch

A process has two stacks. One is in its own block of memory (the stack of the program). The other is a **kernel stack** of 2,187 trytes (`KSTACK`) that belongs to the process slot. When a program traps into the kernel, `trap_entry` switches to this kernel stack, so the kernel never runs on memory that a program could damage.

To give the processor to another process, the kernel calls `context_switch(&old->ksp, next->ksp)` in `os/kernel/trap.asm`. In words:

1. Push `FP`, `X` and `Y` on the old kernel stack. These are the registers that C code expects to survive a function call. The others (`A` to `E`) are free to change in any call, so they need no saving.
2. Store `SP` into `old->ksp`.
3. Load `SP` from `next->ksp`.
4. Pop `Y`, `X`, `FP`, and `RET`.

Step 3 is the whole trick. Before it, `RET` would return to the caller of `context_switch` in the old process. After it, the stack is another one, and the same `RET` returns **to whatever call of `context_switch` the new process made last**. Four instructions and the processor is running another process. The measure of a context switch is the work around it (finding the next process, saving the registers of the trap), not this part.

Each kernel stack starts with the number 12,345 at its lowest address. `schedule()` looks at that number each time it leaves a process. If it has been overwritten, the stack has overflowed, and the kernel stops with `Kernel stack overflow in process N`. This is a canary, a cheap test that costs one load and one compare per switch, and it is the only protection the kernel has against itself.

## 5. The scheduler

`schedule()` in `os/kernel/sched.c` has this shape:

```c
void schedule(void)
{
    struct proc *old = current;
    if (old->state == PROC_RUNNING) old->state = PROC_READY;
    note_run(old);
    need_resched = 0;
    struct proc *next = pick_next();
    next->state = PROC_RUNNING;
    if (next == old) return;
    if (old->pid && *(int *)old->kstack != 12345) panic("Kernel stack overflow in process", old->pid);
    current = next;
    ...
    context_switch(&old->ksp, next->ksp);
}
```

The middle lines (left out here) keep a few words up to date: which thread's `errno` is in place, the top of the next kernel stack (`kstack_top`, where the next trap entry will start), and the pid that the page guard compares pages with ([chapter 4](04-memory-and-protection.md)).

`pick_next()` makes the decision. It is plain round robin with one refinement:

1. **The woken first.** A process that has just been woken, by a key, a disk interrupt or the end of a sleep, goes on a small stack called `woken`. If the one on top is ready and has slice left, it runs now. This makes a program that waits for a key answer at once, even if some other program is in the middle of its turn. When the woken one sleeps again, or has used its slice, or yields, it is removed, and the interrupted one continues. The refinement has a limit: a process that wakes often cannot take the whole turn away, because the slice counts down while it runs.
2. **Round robin.** Otherwise the process whose turn it is (`turn`) goes on if it is ready and has slice left. If not, `pick_next()` walks the table starting behind it, skips slot 0, gives each process it passes a fresh slice of `SLICE` = 9 ticks, and returns the first one that is ready. With `HZ` = 100 a tick is 10 ms, so a turn is **90 ms**.
3. **Windows.** If nobody is ready, the scheduler first lets the window system bring its pictures up to date ([chapter 8](08-win-inside.md)). That costs nothing, because nobody else wanted the time.
4. **IDLE.** If there is still nothing to do, it returns `&proctab[0]`. This is why the idle process was made out of the code that started the kernel: it is the answer to "nobody is ready", and no special case has to be written for it.

The idle process runs `irq_off(); if (need_resched) schedule(); else cpu_idle();`, and `cpu_idle` is `EI` followed by `HLT`: interrupts on, and then the processor sleeps until the next interrupt. A processor in `HLT` does no work. In the simulator the Fast engine lets time pass until the next timer or disk event ([chapter 11](11-the-simulator.md)).



> **And in binary?** TernDOS schedules the way the first time-sharing systems did: a ready queue, a time slice of nine timer ticks, and a switch when the slice is gone. A modern operating system does the same thing with more care: several processors, each with its own queue, slices that grow and shrink with how much a process used its last one (Linux's scheduler tries to give every process a fair share of the time), and a kernel that can itself be interrupted, so that a long job in the kernel does not keep a key press waiting. TernDOS leaves out the last one on purpose ([section 6](#6-the-kernel-is-not-preemptive) says why). Nothing of this depends on the base of the numbers.

### The clock that drives it### The clock that drives it

`need_resched` is set by the timer: every 10 ms of machine time it raises interrupt line 0, `timer_tick` counts the slice down, and when the slice reaches zero it sets `need_resched`. The flag is also set when `wakeup` makes some process ready. **Nothing happens at once.** The flag is looked at in exactly one place, `before_user()`, which runs when the processor is about to go back to program code ([chapter 3](03-traps-and-system-calls.md#6-before_user)).

## 6. The kernel is not preemptive

This sentence is the most important design decision of the kernel, and it is easy to read past it:

> A timer interrupt that arrives while the kernel is working for a process is handled, and `need_resched` is set, but **the kernel does not switch processes there**.

A program can be taken off the processor at any instruction. The kernel cannot. Code in the kernel runs until it **sleeps** (`sleep_on`, `sleep_ticks`, `lock`, waiting for the disk) or calls `yield()`. These are the only two ways to give up the processor inside the kernel.

What this buys: between two sleeping points, kernel code runs alone. A function that walks the process table, changes a list, or allocates a block does not need a lock against other processes. Most of the kernel can be read as if there were one process, and that is why it is small.

What it costs:

| Cost | Why |
|---|---|
| A kernel loop that never ends hangs the machine | the timer cannot take the processor away from kernel code. A runaway **program** loses it after 90 ms, a runaway **kernel loop** never does |
| Latency | a long kernel operation delays every other process, so long operations must call `yield()` or sleep (the console writer yields between chunks of 2,187 trytes) |
| Interrupt handlers still run anywhere | the data they share with the rest (the key queue, the tick counter, the state of sleeping) is changed with interrupts off: `irq_off()` returns the old flags, `irq_restore(f)` puts them back |

Because the kernel can still sleep **in the middle of an operation**, it needs locks after all, nine of them, one for each thing that must not be shared across a sleep: the file system, the disk, the host bridge, the sound, the loader, the three screens, and one for all windows together. A lock is a sleeping mutex:

```c
void lock(struct lock *l)
{
    if (l->held) {
        if (l->owner == current->pid) panic("Lock taken twice by process", current->pid);
        l->contended++;
        l->waiters++;
        current->lock = 1 + (l - locktab);
        while (l->held) sleep_on(l, 0);
        current->lock = 0;
        l->waiters--;
    }
    l->held = 1;
    l->owner = current->pid;
    ...
}
```

The test `if (l->held)` and the assignment `l->held = 1` are not separated by any sleep, so nobody can run between them. This is a lock that is **correct only because the kernel is not preemptive**. In a preemptive kernel the same code would have a race. It is an honest trade: a simple lock now, against a kernel that must never be made preemptive without rewriting every lock.

## 7. Sleeping and waking

A process that must wait calls `sleep_on(channel, interruptible)`. The channel is **any address** that both sides know: a lock, a pipe, a key queue, a process. The call records the channel, sets the state to `sleeping` and calls `schedule()`. `wakeup(channel)` makes every process asleep on that channel ready.

The danger is the **lost wake-up**: a process tests "is there a key?", finds none, and just before it goes to sleep the keyboard interrupt puts a key in and calls `wakeup`. Nobody is asleep yet, so the wake-up is lost, and the process sleeps with a key waiting. The rule that avoids it is in `kbd_read`:

```c
int f = irq_off();
while (c->key_count == 0) {
    if (!wait) { irq_restore(f); return 0; }
    if (sleep_on(c->keys, 1) < 0) { irq_restore(f); return E_INTR; }
}
```

The test and the sleep happen with interrupts off. The interrupt that would change the condition cannot arrive between them. The interrupts are switched on again by the scheduler when another process runs.

The same rule has a hole at the other end: `cpu_idle`, `EI` and then `HLT`, has an instruction gap where an interrupt can come after `EI` but before `HLT`, and the processor would then sleep with the news already in. `trap()` checks for this: if the interrupt came while the program counter was exactly at `idle_hlt`, it moves the return address past the `HLT`. This one `if` is the whole fix.

An **interruptible** sleep is one that a kill may end: waiting for a key, a pipe, a timer or a child. Waiting for a lock or a disk transfer is not interruptible: the process holds something that must be finished first.

## 8. How a process ends

There are four ways: the program returns from `main` or calls `exit`; the program is **killed** (`KILL`, `dos_kill`, or Ctrl+C); the program **crashes** ([chapter 4](04-memory-and-protection.md#6-when-a-program-crashes)); or the kernel decides its parent is gone. All four end in `proc_exit`. A process cannot be torn out of the middle of the kernel, because it might hold a lock. So `dos_kill` only marks it `killed`, wakes it if it sleeps in an interruptible way, and the process ends itself at the next return to program code, in `before_user()`. Its exit code is -11 (`E_INTR`). `IDLE` and `SYSTEM` cannot be killed (`E_DENIED`).

Here is a real run. `SLEEP 60 &` starts a process in the background that does nothing for a minute. `PS` shows it, `KILL 5` ends it, and `PS` shows the slot as `ended` until the shell has fetched its exit code:

```text
C:\>SLEEP 60 &
[5] started
C:\>PS
  Pid Parent Screen State      Address     Size   CPU time  Name
    ...
    5      2      1 ready       575554    54833       0.09  COMMAND
    6      2      1 running     563161    12355       0.03  PS
C:\>KILL 5
C:\>PS
    ...
    5      2      1 ended       575554    54833       0.09  COMMAND
    7      2      1 running     563161    12355       0.05  PS
[5] SLEEP has ended with code -11
```

(Lines of `IDLE`, `SYSTEM` and the three shells are left out.) Three things to see. The process is called `COMMAND` and has the size of a shell: `SLEEP` is a command of the shell itself, and the background copy that runs it is a second shell. That is an inference from this table, not something the shell page says. The state of pid 5 is `ready` where you may expect `sleeping`; this run does not say why (a guess: it had not yet gone to sleep). And the second `PS` has pid 7: pid 6 was the first `PS`, and the numbers keep counting up.

## Exercises

1. A process uses 9 ticks of its slice and then is ready again. How long is that in machine time, and how many such slices fit in one second?
2. Why does `context_switch` not save `A` to `E`?
3. In `lock()`, the test `if (l->held)` and the assignment `l->held = 1` can be separated by an interrupt. Why is that not a race?
4. `PS` shows `COMMAND` at address 741,766, then 686,362. Which one was started first, and how can you tell?
5. Name a thing a **preemptive** kernel could do that this one cannot, and a thing this kernel gets for free that a preemptive one pays for.

**Answers**

1. 9 ticks × 10 ms = 90 ms of machine time. In one second, a little over 11 slices (1,000 / 90 = 11.1).
2. `context_switch` is an ordinary C function that is called. The compiler's rule for a call is that `A` to `E` may change (the caller does not rely on them), and that `FP`, `X` and `Y` must be preserved. So saving the three is enough. The registers of the *program* were already saved earlier, in the trap frame.
3. The interrupt handler runs, sets `need_resched`, and returns to the kernel code. It does not switch processes; only a sleep does. Nobody else can run between the test and the assignment. A timer interrupt does not change `held`.
4. The higher address was started first: programs are placed from the high end downwards. The process with 741,766 is `COMMAND` on screen 1 (pid 2), the first shell.
5. A preemptive kernel can take the processor away from a long kernel operation, so a runaway loop in the kernel does not hang the machine, and latency is bounded. This kernel gets, for free, data structures that need no lock against other processes between two sleeps; a preemptive kernel pays for that with locks, or by switching interrupts off, around every shared list.

Next: [3. Traps and system calls](03-traps-and-system-calls.md).
