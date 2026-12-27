# 5. Threads and locks

**Level:** Advanced.
**You need:** [Chapters 2 to 4](02-processes-and-scheduling.md), and the thread section of [Part 3, C 3](../3-programming/c-3-files-and-the-system.md), where the race `THREAD1` lost about 36,000 of 600,000 additions and the promise was made that the exact reason a lock costs time would be given here.

Two lines of one problem run through this chapter. How can two threads **share** data without damaging it? And what does it **cost** to make that safe? The first answer is a lock. The second answer is a number that you can measure, and this chapter measures it.

## 1. The simple story

Two cooks share one salt shaker. If both reach for it at once, it is knocked over. So there is a rule: **only the cook who holds the spoon may use the shaker**. A cook who wants the shaker looks at the spoon. If it is on its hook, he takes it. If another cook has it, he waits. When a cook is done, he puts the spoon back, and tells the next cook who waited.

The spoon is a **mutex** (mutual exclusion). Taking it must be one single action: if "look whether the hook is empty" and "take the spoon" were two actions, two cooks could both look, both see an empty hook, and both take a spoon. That is the whole difficulty, and the rest of this chapter is how a processor with no special instruction makes it one action.

## 2. A thread is a process slot

A TernDOS program starts with one thread. It may start more with `thread_start`. In the kernel a thread is **an ordinary line of `proctab`**: it has a number, a state, a kernel stack, a time slice. The scheduler ([chapter 2](02-processes-and-scheduling.md)) does not know the difference. Sleeping, waking, locks and blocking system calls work for threads with no special case. What makes a slot a thread is one field, `leader`, which points to the slot of the program's first thread.

| Each thread has its own | All threads share (kept in the slot of the leader) |
|---|---|
| number, state, exit code, processor time | the program, its variables, memory from `dos_alloc` |
| registers, kernel stack | handles and the current directory |
| a stack in the program's memory (2,187 trytes unless it asks for another size) | `nobreak`, pins, network ports, graphics mode |
| `errno`, which the kernel puts away and back at every switch | parent and pid |

The kernel uses two names for the running thing: `current` (this thread) and `this_program` (`current->leader`). The page guard compares pages with `running_pid`, the pid of the leader ([chapter 4](04-memory-and-protection.md)), so all threads use the same pages. A thread slot costs a slot of the 27, and the last slot is kept for shells.

**Stacks.** `mem_stack` takes the stack of a thread from the user heap, in whole pages, **with one more page below it that belongs to nobody**. A thread that uses more stack than it has touches that page, and the guard stops it at once: `stack overflow at offset N in thread 7`.

**The end.** `thread_exit`, or a return from the thread's function, ends one thread: its slot keeps the exit code until `thread_join` fetches it. Everything else ends the whole program with all its threads: a return from `main`, `exit()`, a crash in any thread, Ctrl+C, `KILL`. `proc_exit` does it in order:

1. The first thread that wants to end the program decides the exit code (`ending` in the leader). All the others are marked `killed`, and those in an interruptible sleep are woken.
2. A thread in the middle of a disk transfer, or holding a lock of the kernel, finishes that first. It ends at its next return to program code ([chapter 3](03-traps-and-system-calls.md#6-before_user)).
3. The leader waits until `threads`, the count of the others, is 0. Only then are handles closed and memory freed. No thread can still write into memory that already belongs to another program.

## 3. The race, once more, with real numbers

Two **processes** (not threads) on one counter, the sample `LOCKS`, run on this build:

```text
C:\>LOCKS
Two processes count to 18000 together.

without a lock    11996  6004 additions are lost
interrupts off    18000  correct
Peterson's lock   18000  correct

The kernel has the same problem and the same cure: see System in the web page.
```

Without a lock, 6,004 of 18,000 additions were lost, a third. Why so many? Each process does `counter = counter + 1`, three steps for the processor (load, add, store), and the sample puts a "thinking" delay between the load and the store to make it likely that the time slice ends there. When it does, the other process runs for a full slice, adds a few thousand, and the first one then stores its old number plus one over all of them. The second line, "interrupts off", is the textbook answer: `DI` before and `EI` after, so the timer cannot strike. It works, and the sample says "only the kernel should do this": an ordinary program is **not allowed** `DI`, so the sample's source declares itself trusted. The third line is **Peterson's algorithm**, a lock built from nothing but ordinary memory: two flags and a turn variable. It is correct, and for two processes only.

None of these is what you want in a program with many threads. A general lock needs an instruction that reads and writes **in one step**. The T18 has one since 2026-12-26: `SWP`, which exchanges a register with a word in memory, and which you meet in section 3b. It is not a compare-and-swap, and for the locks of the library that matters, so the library does without it. Section 4 shows how.

## 3b. SWP: the exchange in one step

`SWP A, [X]` puts the register into the word and gives back what was there, in one step. An interrupt comes before it or after it, never in the middle, and no other chip gets the bus between the read and the write (the contract is in `docs/spec/01-isa.md`). That is all a **spin lock** needs. The sample `SPIN.C` shows it; the compiler makes `SWP` of `__swap(&door, 1)`:

```c
while (__swap(&door, 1) != 0) {
    in_vain++;                  /* the door was 1 already: nobody has changed anything */
}
```

Everybody writes a 1, but only one of them gets a 0 back, and that one is inside. A real run of `SPIN` on the machine (two threads add 1 to one counter, 18,000 times each):

```text
look, then close    counter  31095, 3416 ms: 4905 lost
exchange            counter  36000, 2503 ms, 188060 times in vain: correct
exchange and yield  counter  36000, 1696 ms,      8 times in vain: correct
```

The first race looks at the door and closes it in two steps, and loses 4,905 of 36,000 additions. The second is correct, but the thread that waits runs round in circles, 188,060 times, and it keeps the processor away from the one inside. With one processor that is a waste; on a computer with several processors a short spin is often the best lock there is. The third lets others run first (`thread_yield`) when the door is closed: it is correct and nearly twice as fast. The numbers change a little from run to run, because the timer strikes in other places.

Why does the library not use `SWP` for its mutex? `SWP` **always writes**. The word of a mutex holds the name of the thread that has it, and it must stay when somebody else tries. `__swap_if` writes only when the word has the right value, and that is a compare-and-swap, which `SWP` is not.

> **And in binary?** Every processor has such an instruction. The x86 has `XCHG` (which is also atomic when it is given a memory operand), and later `LOCK CMPXCHG`, which is the compare-and-swap; ARM first had `SWP`, as this machine, then the pair `LDREX` and `STREX`, and now `CAS`. The T18 has the older kind, as the 8086 had it. The difference between ternary and binary is none: an atomic instruction is about the bus, not about the base. A lock word often has three states (free, taken, taken with somebody waiting), which fits a trit, but the library keeps the name of the thread in it instead, and that carries more.

## 4. The lock for a mutex: a compare-and-swap made without an instruction

Here is the compare-and-swap of the library, `os/lib/swap.asm`, in full:

```asm
__swap_if: LD    B, [SP+2]            ; the address of the word
        LD    C, [SP+4]            ; old
        LD    D, [SP+6]            ; new
__swap_first:
        LD    A, [B]
        CMP   A, C
        JNE   __swap_other
        ST    [B], D
__swap_done:
        MOV   A, 1
        RET
__swap_other:
        MOV   A, 0
        RET
```

`int __swap_if(int *word, int old, int new)`: if the word is `old`, it becomes `new`, and the function returns 1; else returns 0. As written, it has **the very bug the chapter began with**: a timer interrupt between the `LD A, [B]` and the `ST [B], D` lets another thread change the word, and then the store writes over its change. The file comment says so, in plain words: "A timer interrupt between the LD and the ST would be fatal: two threads could both find a lock open and both take it."

The cure is not in the code. It is in the kernel, and it is four lines. Remember `before_user()` ([chapter 3](03-traps-and-system-calls.md#6-before_user)), which runs when the kernel is about to go back to a program:

```c
        schedule();
        /* Another thread may have run now. One that was interrupted in the exchange of thread.asm has read a value that
           may be an old one, so it goes back and reads it again. */
        if (f->epc > this_program->swap && f->epc < this_program->swapped) f->epc = this_program->swap;
```

`this_program->swap` is the address of `__swap_first`, and `swapped` of `__swap_done`; the library told the kernel at `thread_start` ([os/lib/thread.c](../../../os/lib/thread.c): `t.swap = __swap_first; t.swapped = __swap_done`). When the kernel has switched threads, and then comes back to this one, it looks at **where the thread was stopped**. If `epc` is strictly between the two addresses, the thread is somewhere after the load and before the store is done, so what it holds in `A` may be old. The kernel **moves `epc` back to `__swap_first`**. The thread starts again at the load, reads the word again, and either finds it changed (and then the compare fails and nothing is written) or finds it as before (and nothing has happened in between).

This is a **restartable sequence**. It works because of three facts:

- Nothing is changed before the `ST`, so starting again does no harm.
- Behind the `ST` the exchange is done, so `epc` equal to `__swap_done` is not restarted.
- Only the kernel switches threads, and only in `before_user()`, so there is **one** place to check.

It costs nothing while no interrupt happens, and one compare when a thread is switched. It has one more limit: it is correct on one processor. Two processors would need real hardware help, and this machine has one.

## 5. The cost, measured

With the cure in place, a lock is two calls of `__swap_if` and a few compares, **in the program, with no system call**:

```c
static int lock_word(int *m)
{
    ...
    if (*m == 0 && __swap_if(m, 0, me)) {
        return 0;
    }
    return __syscall(SYS_MUTEXLOCK, (int)m, 0, 0, 0);
}

static int unlock_word(int *m)
{
    if (*m == me && __swap_if(m, me, 0)) {
        return 0;
    }
    return __syscall(SYS_MUTEXFREE, (int)m, 0, 0, 0);
}
```

The fast path: the word is 0 (free), `__swap_if` puts the thread's name `me` in it, done. The slow path, a system call, is taken only when someone else has it, or someone waits for it. Here is the measurement, from `code/LOCKCOST.C` ([source](code/LOCKCOST.C)), run on this build:

```text
H:\>LOCKCOST
empty loop      3047 cycles for 1000 rounds
lock + unlock   167979 cycles, 164 per round beyond the loop
dos_getpid()    403078 cycles, 400 per round beyond the loop
```

| Operation | Cycles per round | Notes |
|---|---|---|
| lock + unlock, uncontended | **164** | two calls of the library, two `__swap_if` |
| `dos_getpid()` | **400** | the cheapest system call: one `INT 33` ([chapter 3](03-traps-and-system-calls.md#4-a-system-call-step-by-step)) |

So an uncontended lock costs **less than half of one system call**, and had it called the kernel each time, a lock and an unlock together would have cost about 800. This is the answer to the question left open in Part 3: *each lock and unlock has a cost of its own*, 164 cycles when nobody else wants the lock. It is not the whole answer for `RACE`, where the locked loop took twice as long for a tenth of the additions. There the two threads fight for the lock. Whenever the owner is interrupted while holding it, the other thread finds it taken, takes the slow path, and sleeps in the kernel, and the owner must call the kernel again to hand it on. So the cost depends on **how often the threads meet at the lock**. A lock that is almost never contended is nearly free. This build's run does not separate the two costs in `RACE`; the numbers above are for the uncontended case only.

## 6. The slow path: sleeping on a word

The value in a mutex word says who has it:

| Value of the mutex | Meaning |
|---|---|
| 0 | free |
| n > 0 | held by thread n (1 for the main thread); nobody waits |
| -n | held by thread n, and **somebody waits** |

A thread that finds the mutex taken calls `SYS_MUTEXLOCK`, and in `mutex_lock` (`os/kernel/thread.c`):

```c
int mutex_lock(int *m, int trying)
{
    if (bad_buffer(m, 2)) return E_INVALID;
    if (*m && holder_of(this_program, *m)) {
        if (trying) return E_DENIED;
        if (*m > 0) *m = -*m;                       /* so that its holder asks us when it lets go */
        return wait_for(WAITS_MUTEX, m);
    }
    int ended = *m != 0;
    *m = name_of(current);
    return ended;
}
```

It makes the word **negative**. That is the whole signal to the owner: the fast `unlock_word` tests `*m == me`, which is now false, and so the owner calls `SYS_MUTEXFREE` instead of a swap. The kernel's `hand_on` then picks the thread that has waited longest and gives it the mutex **directly**:

```c
static void hand_on(int *m, int ended)
{
    int count;
    struct proc *p = first_waiting(WAITS_MUTEX, m, &count);
    *m = p == NULL ? 0 : count > 1 ? -name_of(p) : name_of(p);
    if (p) hand_over(p, ended);
}
```

The word goes from the old owner straight to the new one, and **never passes through 0**. A third thread cannot take it in between. That is a fairness rule (the longest waiter first) and a safety rule at the same time.

Notice how little the kernel keeps. A mutex that nobody waits for is **not known** to the kernel at all: it is a word in the program's memory. This has one consequence that the kernel documents carefully. If an owner ends without unlocking, and nobody waits, the word keeps the number of a thread that is gone. The next `mutex_lock` finds the word non-zero and asks the kernel, and the kernel sees that the owner no longer exists. It gives the mutex to the asker and returns **1** instead of 0, "what the mutex guards may be half changed". If others did wait, `thread_leaves` hands the mutex on when its owner ends.

A bug that this design once had shows why the thread name is a plain number. Until 2026-12-25 (the dated comment in `thread.c` says) the name was an address on the thread's stack. The next thread got the same stack, so a dead owner looked alive. Now `schedule()` writes the running thread's number into a word of the program, `me`, at every switch, as it does for `errno`. The library reads `me` as a plain variable. Programs compiled before still work as they did (`holder_of`).

**Semaphores and conditions** work in the same way, each a single word (`semaphore`: how many may still pass, negative how many wait; `condition`: how many wait). The kernel runs them in `thread.c` with the same sleeping and waking as everything else ([chapter 2](02-processes-and-scheduling.md#7-sleeping-and-waking)). Because the kernel is not preemptive, none of this needs a lock: between two sleeps, kernel code runs alone.

## 7. Deadlock

Two threads, two mutexes. Thread A holds `x` and wants `y`. Thread B holds `y` and wants `x`. Both sleep for ever. This is a **deadlock**, and the kernel cannot prevent it, but it can see it. It knows which mutex a sleeping thread waits for (`wait_at`), and the word of the mutex says who has it. Follow that from thread to thread: if you come back to the one you began with, none can go on. `PS` and the "Operating system" view in the web page do that, and say so. The kernel does nothing more. A thread that waits **with a time limit** is not part of a deadlock, because it goes on by itself.

Semaphores and conditions have no owner, so no one can say who should wake a waiter. One thing can still be said: when **all** threads of a program wait, for whatever, nobody is left who could. `stands_still` finds that, `thread_info` returns 2 for such a program, and `PS` reports it. A deadlock with semaphores that leaves one thread of the program running is not found. (The reference page states all this. The deadlock output of `PS` and the `LOCKS.C`-like samples `PHILO` and `THREADS` were not run for this chapter.)

## 8. Mutexes with a name

A `mutex_t` lies in the memory of one program and dies with it. A **mutex with a name** is for several programs: `mutex_open("backup", 0)` gives every program that asks for this name a handle on the same mutex. It lives in a table of the kernel (`shared.c`, 27 entries, names of 1 to 15 characters), and since it cannot be a word in a program's memory, **every take and give is a system call**. The handle is an entry in the handle table, like a file, so it closes by itself however the program ends. That is the rule for a mutex locked by a program that dies:

| Opened with | The program that has it ends or closes it | Meant for |
|---|---|---|
| `0` | it is unlocked, the next thread gets it, and `mutex_take` returns 2 there: what it guards may be half changed | nearly everything |
| `MUTEX_STAYS` | it stays locked, also when no program has it open any more; any program may unlock it with `mutex_give`, and so does `MUTEX /U name` | work that must not be restarted before somebody has looked at it, such as a cut-short copy |

A mutex disappears from the table when nobody has it open and it is not locked. Nothing outlives a restart of the computer.

## Exercises

1. In `__swap_if`, between which two instructions is the danger? What is held in `A` after the interrupt, and why can it be wrong?
2. Thread A is interrupted exactly **at** `__swap_done` (after the `ST`). The kernel switches to thread B and later back. Where does A continue?
3. A mutex word has the value -4. What do you know?
4. `lock + unlock` costs 164 cycles, `dos_getpid()` 400. Roughly how many cycles would the same 1,000 lock/unlock rounds cost if each took two system calls?
5. Why can the kernel's own `lock()` do `if (l->held) ... l->held = 1` without a swap?

**Answers**

1. Between `LD A, [B]` (reading the word) and `ST [B], D` (writing it). After the interrupt another thread may have changed the word. `A` still holds the value read before, and `CMP A, C` was made with it. The `ST` then writes `new` over the other thread's change.
2. At `__swap_done`, not at `__swap_first`. The test is `epc > swap && epc < swapped`: `epc` equal to `swapped` fails the second comparison. The store was done, so the exchange is complete.
3. The word is held by thread 4, and at least one thread waits for it. When thread 4 unlocks, the fast path will not work (`*m == me` is false because `*m` is -4), so it will call `SYS_MUTEXFREE`.
4. About 2 × 400 = 800 per round, so about 800,000 cycles for 1,000 rounds, against 164,000 measured. (An estimate: the cost of a system call that really locks is larger than that of `dos_getpid`, because it does work.)
5. Because the kernel is not preemptive: nothing else runs between the test and the assignment unless the code sleeps, and it does not. A program is preemptible, so it needs the swap and the restart.

Next: [6. Consoles, windows, pins and the network](06-consoles-windows-pins-network.md).
