# The TernDOS kernel

This page explains how the kernel in `os/kernel/` works: processes, the scheduler, interrupts and system calls, sleeping, locks, memory, consoles, pipes, and what happens when a program goes wrong. It is written so that you can read it next to the source. File names and function names are real; numbers come from `kernel.h` and the other source files.

| File | Contents |
|---|---|
| `kernel.h` | Constants, `struct proc`, `struct console`, `struct file`, every function shared between files |
| `trap.asm` | Vector table, `_start`, trap entry and exit, `page_missing` (the page guard), `context_switch`, `irq_off`/`irq_restore`, `cpu_idle`, block moves, the math chip |
| `main.c` | `kmain`, the `SYSTEM` process, the shell supervisor |
| `irq.c` | `trap()`, interrupt dispatch, timer set-up, faults, `end_program` |
| `sched.c` | Process table, scheduler, sleep and wake, locks, `proc_exit`, `proc_kill`, `proc_wait` |
| `mem.c` | The two memory arenas, the block table and `page_owner` |
| `exec.c` | The program loader (`.EXE` files) and `spawn` |
| `syscall.c` | The 114 system calls and their dispatch table |
| `thread.c` | Several threads in one program, and what they wait for: mutexes, semaphores, conditions |
| `shared.c` | Mutexes with a name, which programs share |
| `library.c` | Shared libraries: loads them from `C:\STORE` and gives each program its variables |
| `block.c` | The block mover U19 for programs (system calls 74 and 75) |
| `file.c` | Open files, handles, paths, pipes, devices |
| `tfs.c`, `disk.c`, `host.c` | The TFS file system, the sector cache, drive H |
| `console.c`, `line.c`, `kbd.c` | Text screens, line editing, keyboard and mouse |
| `pins.c` | The pins and counters of the header J10 for ordinary programs: who owns which, and sleeping until one changes or ends |
| `walltime.c` | Date and time in the clock chip U23, and its one alarm for all programs that wait for a time |
| `voice.c` | The sound chip for programs: `dos_beep`, and who plays which of the three voices, so that they fall silent when that program ends |
| `net.c` | The network: frames to and from the controller, ports of programs, answers to PING (see [network.md](../hardware/network.md)) |
| `serial.c` | The serial port: the device `COM1`, its queues and its owner; the clock of the sender is a counter of U17 (see [04-os.md](../spec/04-os.md)) |
| `serialip.c` | TCP/IP over the serial line: frames, hello, addresses ([13-internet.md](../spec/13-internet.md#over-the-serial-line)) |
| `inet.c`, `inetwire.c` | TCP/IP, the part that cannot be in a program: IP datagrams, ICMP, who has which port ([below](#tcpip-in-the-kernel)) |
| `zend.asm` | Last file of the kernel: marks `kernel_end` |

## Processes

A **process** is a running program. The kernel keeps them in `proctab`, an array of `NPROC` = 27 `struct proc`. Slot 0 is always the `IDLE` process and slot 1 is always `SYSTEM`; every other slot holds a program started from disk (or is free, state 0).

A process has:

- a **process number** (`pid`). `IDLE` is 0, `SYSTEM` is 1, programs get 2, 3, 4 and so on; after 9841 the counter wraps back to 2 and skips numbers still in use;
- a **parent** pid. A process whose parent ends is "orphaned": its parent becomes 0, and if it had already ended its slot is freed;
- a **state** (below), a **console** number (0 to 2), a **name** (up to 17 characters; the file name without directory and extension);
- the **leader** of its program, which for a program with one thread is the process itself (see [Threads](#threads));
- a **kernel stack** of `KSTACK` = 2187 trytes, and the saved stack pointer `ksp` of that stack while the process is not running;
- for a program: `base` (where its memory block starts), `size` (the block's length), `stackfloor` (lowest address its stack may reach), and a **handle table** of `NHANDLE` = 27 entries that point into the system-wide open-file table (`NFILE` = 81 entries);
- a **current directory** (`cwd`, up to `PATHMAX` = 162 trytes, always including the drive letter), a kill flag, a `nobreak` flag (set by `dos_breakmode(0)`), a `background` flag, the number of timer ticks it has used, and its exit code.

### States

| Number | Name in `PS` | Constant | Meaning |
|---|---|---|---|
| 0 | (slot unused) | | free |
| 1 | `ready` | `PROC_READY` | can run, waits for the processor |
| 2 | `running` | `PROC_RUNNING` | has the processor (exactly one process) |
| 3 | `sleeping` | `PROC_SLEEPING` | waits for an event: a key, a disk transfer, a lock, a timer, a pipe |
| 4 | `waiting` | `PROC_WAITING` | waits for another process to end (`dos_wait`) |
| 5 | `ended` | `PROC_ENDED` | finished; its exit code waits to be fetched by the parent |

```mermaid
stateDiagram-v2
    [*] --> ready: spawn (proc_start_user)
    ready --> running: schedule()
    running --> ready: slice used up, or yield
    running --> sleeping: sleep_on / sleep_ticks / lock
    running --> waiting: dos_wait
    sleeping --> ready: wakeup / timer / wake_one
    waiting --> ready: the awaited process ends
    running --> ended: dos_exit, crash, kill
    ended --> [*]: parent reads the code (dos_wait)
```

A process that ends with a living parent stays in state `ended` until the parent fetches the exit code with `dos_wait`; after that the slot is free. If nobody is waiting, the slot is reused: `find_slot` first takes a free slot and, when there is none, the oldest ended process that nobody is waiting for. Without a parent (parent 0) an ending process goes straight to state 0.

**The last slot is reserved.** `find_slot` refuses to give away the last usable slot unless the caller is `SYSTEM` or a child of `SYSTEM`, which means a shell (`current->base == 0 || current->parent == 1`). So when 26 programs have filled the table, the user can still start `PS` at a prompt. (`KILL` is built into the shell. It needs no slot and no memory, so it also works when a program has taken all of the memory.) A program that starts another program is refused the last slot with `E_MANYPROG` ("Too many programs are running").

### The life of a process

```
 spawn(path, argv, flags, handles)             [exec.c, under load_lock]
   |  check a slot is available (proc_room), make the full path
   |  open the file, read and check the header
   |  find a block in the user heap, copy the image, apply relocations,
   |  flush the instruction cache
   |  proc_new: take a slot, a kernel stack, a pid; copy cwd from the parent
   |  give_handles: stdin/stdout/stderr (inherited, or from the handles array)
   |  copy the arguments to the top of the block
   |  proc_start_user: build a trap frame on the kernel stack, state = ready
   v
 ready --> running (first schedule: context_switch "returns" into trap_exit,
 |         which loads the registers from the frame and executes RETI: the program
 |         starts at its entry with A = argc, B = argv, SP = top of its block)
 |  runs, makes system calls, is interrupted, sleeps, wakes ...
 v
 proc_exit(code)                                [sched.c]
   end the other threads of the program and wait until they are gone (see Threads);
   close all handles; leave graphics mode if it was in it; forget a half-typed
   console line; orphan the children; check the memory labels (mem_repair);
   free the process's memory; tell the debugger; state = ended; wake the waiters;
   if the parent is SYSTEM, wake SYSTEM at once; schedule() and never return
```

## Threads

A program begins with one thread, the **main thread**. It can start more with `thread_start` ([`thread.h`](c-library.md#threadh)). A thread is an ordinary slot of `proctab` with a number, a state, a kernel stack and a time slice of its own. So the scheduler, sleeping, locks and blocking system calls work for threads without a special case. What makes it a thread is the field `leader`: it points to the slot of the main thread.

| Each thread has its own | All threads share (kept in the slot of the leader) |
|---|---|
| number, state, exit code, processor time | program, variables, memory from `dos_alloc` |
| registers, kernel stack | handles and current directory |
| a stack in the memory of the program, 2187 trytes unless it asks for another size | `nobreak`, pins, network ports, graphics mode |
| `errno`: the kernel puts the word away and back at every switch | parent and pid: `dos_getpid()` gives the same number in every thread |

The kernel writes `this_program` (`current->leader`) where it means the program and `current` where it means the thread. `page_missing` compares pages with `running_pid`, the pid of the leader, so all threads may use the same pages.

**Stacks.** `mem_stack` takes the stack of a thread from the user heap, in whole pages, with one page more below it. That page belongs to nobody. A thread that uses more stack than it has gets there first and is stopped with `stack overflow at offset N in thread 7`. A function with more than 720 trytes of local variables touches every page on its way down before it does anything else (both C compilers write that), so it cannot jump over the page. Programs compiled before 2026-12-25, 16:00, and assembly code can; then the check at the next trap finds it, a tick later at most.

**The end.** `thread_exit`, or a return from the function of the thread, ends one thread. Its slot keeps the exit code until `thread_join` fetches it. Everything else ends the program with all its threads: a return from `main`, `exit()`, a crash in any thread, Ctrl+C, `KILL`. `proc_exit` does it in this order:

1. The first thread that wants to end the program decides the exit code (`ending` in the leader). All others are marked `killed`, and those in an interruptible sleep are woken.
2. A thread that is in the middle of a disk transfer or holds a lock of the kernel finishes that first. It ends at its next return to program code, like every killed process.
3. The leader waits until `threads`, the number of the others, is 0. Only then are handles closed and memory freed, so no thread can still write into memory that already belongs to another program.

### Mutexes, semaphores, conditions

Each is a single word in the memory of the program.

| Thing | Value of the word |
|---|---|
| mutex | 0: free. Otherwise the thread that has it: its number, or 1 for the main thread; negative as soon as others wait |
| semaphore | how many may still pass; negative: how many wait |
| condition | how many wait |

As long as nobody has to wait, a lock costs **no system call**. The library changes the word itself: 133<!--=kernel.lock--> cycles for `mutex_lock` and `mutex_unlock` together, where the cheapest system call takes 203<!--=kernel.call--> (measured with `LOCKCOST`). Only a thread that has to wait, or one that has to wake another, calls the kernel (`MUTEXLOCK` and so on). The kernel hands a mutex directly to the thread that has waited longest. Nobody can snatch it in between.

**How can a thread change a word without being interrupted?** The T18 has one instruction for that, `SWP`, and a simple lock needs no more (the sample `SPIN.C`). But `SWP` always writes, and the word of a mutex must stay as it is when somebody else has it, because it says who that is. What the library needs is "write only if the word is still the old one", and that takes several instructions: `__swap_if` in `os/lib/swap.asm` loads the word, compares and stores. The timer can strike between any two of them. The library tells the kernel where this piece of code begins and ends, and `before_user()` helps: when a thread was interrupted inside it and another thread has run since, it goes on at the **first** instruction of the piece, not where it was. So either nothing came in between, or the word is read again. This is called a restartable sequence. It costs nothing while there is no interrupt.

**Deadlock.** The kernel knows which mutex a sleeping thread waits for (`wait_at`), and the word of the mutex says who has it. `PS` and the view "Operating system" follow that from thread to thread. If they come back to the one they began with, none of them can ever go on, and they say so. The kernel does nothing about it.

Semaphores and conditions have no owner, so nobody can say who should come and wake a thread that waits for one. But when **all** threads of a program wait, for whatever it is, nobody is left who could. `stands_still` in `thread.c` finds that, `thread_info` returns 2 for such a program, and `PS` and the view say it. A deadlock with semaphores that leaves one thread of the program running is not found.

**Who has a mutex.** Every thread needs a name that costs nothing to look up. So `schedule()` writes it into a word of the program (`me`) at every switch, as it does with `errno`. Only the owner can unlock a mutex: for all others `mutex_unlock` and `cond_wait` are refused with `E_DENIED`.

**The owner ends without unlocking.** Then the mutex goes to the next thread, and `mutex_lock` returns 1 there instead of 0: what the mutex guards may be half changed. There are two cases:

1. Others wait already. The kernel knows them, and `thread_leaves` hands the mutex on when its owner ends.
2. Nobody waits. Then the kernel does not know the mutex at all, because taking it cost no system call. The word keeps the number of a thread that is gone. The next `mutex_lock` finds it taken and asks the kernel, and the kernel sees that the owner is no longer there.

Until 2026-12-25 the name was an address on the stack of the thread. The next thread often gets the same stack, and then a dead owner looked alive. Programs compiled before that still work as they did.

### Mutexes with a name

A `mutex_t` lies in the memory of one program and dies with it. A **mutex with a name** is for several programs: `mutex_open("backup", 0)` gives every program that asks for this name a handle of the same mutex. It lies in a table of the kernel (`shared` in `shared.c`), so taking and giving it are always system calls.

**It is tied to its programs.** The handle is an entry in the handle table, like that of a file, so it closes by itself however the program ends. What happens then to a mutex that the program had locked depends on how it was opened:

| Opened with | The program that has it ends or closes it | Meant for |
|---|---|---|
| `0` | it is unlocked. The next thread gets it, and `mutex_take` returns 2 there: what it guards may be half changed | nearly everything |
| `MUTEX_STAYS` | it stays locked, also when no program has it open any more. Any program may unlock it with `mutex_give`, and so does the command `MUTEX /U name` | work that must not be begun again before somebody has looked at it, such as a copy that was cut short |

One program that opens it with `MUTEX_STAYS` is enough; it then holds for all until the mutex disappears. A mutex disappears from the table when nobody has it open and it is not locked. Nothing outlives a restart of the computer.

`PS`, the command `MUTEX` and the view "Operating system" show who has which one. They also find deadlocks that go across several programs. A thread that waits with a time limit is not part of a deadlock, because it goes on by itself.

## The scheduler

The scheduler is **round-robin** with a time slice. `SLICE` = 9 timer ticks and `HZ` = 100, so a slice is 90 ms.

- `schedule()` (in `sched.c`) gives the processor to the next process and returns when it is the caller's turn again. It must be called with interrupts off. It turns the current process from running to ready (if it was running), picks `pick_next()`, marks it running, sets `stack_low`, `stack_high` and `kstack_top` (the stack that the next trap entry will use), and calls `context_switch`.
- `pick_next()` first looks at the processes that were woken (`woken`, a stack: the last one first) and returns the first that is ready and still has slice left. This makes a process that waits for a key or a disk transfer run as soon as the event happens, and go on when another one that was woken has interrupted it. A process leaves the stack when it sleeps again, has used up its slice, or yields. Otherwise `pick_next()` walks the table starting behind the process that ran last, skips slot 0, and returns the first ready process, giving it a fresh slice. If none is ready it returns `IDLE`.
- `IDLE` (slot 0, pid 0) is the code that started the kernel. Its loop is `irq_off(); if (need_resched) schedule(); else cpu_idle();`. `cpu_idle` executes `EI` and `HLT` and returns after the interrupt.
- `need_resched` is a flag, set by the timer when the running process has used its slice, and by `wake()` when it makes a process ready. It is acted on **at one place only**: when the processor is about to go back to program code (`before_user()` at the end of `trap()`), and in `con_write` between chunks.

### The kernel is not preemptive

A timer interrupt that arrives while the kernel runs for a process (in a system call, say) is handled, ticks are counted, `need_resched` is set, and the interrupt returns to the kernel code that was running. **The kernel does not switch processes there.** Only programs are preempted, and only on their way back from a trap. A process inside the kernel gives up the processor in exactly two ways: by sleeping (`sleep_on`, `sleep_ticks`, `lock`, waiting for a disk transfer) and by calling `yield()`.

This keeps the kernel simple: code between two sleeping points runs without interruption by other processes, so most data structures need no locking against each other. Interrupt handlers still run between any two instructions, which is why the shared data they touch (the key queue, the tick counter, `need_resched`, the sleeping state) is handled with interrupts turned off (`irq_off()` returns the old flags, `irq_restore(f)` puts them back).

Because of this a runaway **program** cannot hang the machine (it loses the processor when its slice ends), but a runaway **kernel loop** would.

## Kernel stacks and the context switch

Every process has its own kernel stack, allocated once (`kalloc(KSTACK)`) and kept by its slot when the process ends. The first tryte of the stack holds the number 12345. If the stack grows down far enough to overwrite it, `schedule()` finds the mark gone when it leaves the process and stops the machine with **"Kernel stack overflow in process"** and the pid. The check is made only for processes other than `IDLE`.

```
 high addresses  +--------------------------+  <- kstack + KSTACK   (kstack_top while the process runs)
                 |  struct trapframe        |  built by trap_entry, or by proc_start_user
                 |  ... kernel call frames  |
                 |  saved Y, X, FP          |  pushed by context_switch
                 |  (ksp points here)       |
 low addresses   +--------------------------+  <- kstack
                 | 12345  (the stack mark)  |
```

`context_switch(int *save_sp, int new_sp)` in `trap.asm`:

1. pushes `FP`, `X`, `Y` on the old process's stack (the registers that C code expects to survive a call; the other registers are free to change);
2. stores `SP` into `*save_sp`;
3. loads `SP` from `new_sp`;
4. pops `Y`, `X`, `FP` and executes `RET`.

Changing `SP` changes the process: the `RET` returns into whatever the new process was doing when it called `context_switch`. A process that has never run has a stack that was laid out by hand to look as if it had called `context_switch` once (`proc_start_kernel`, `proc_start_user`):

- a **kernel process** (`SYSTEM`) returns into `kthread_entry`, which enables interrupts and calls the C function in `X`;
- a **program** returns into `trap_exit` with a ready-made trap frame above it: `efl` = 9 for a trusted program (only the interrupt trit set) and 36 for an ordinary one (the interrupt trit and the mode trit +), `epc` = entry address, `a` = `argc`, `b` = `argv`, `sp` = address of the arguments at the top of its block, all other registers 0.

## Interrupts and traps

Everything that interrupts normal execution arrives through one door, the **trap**. The processor has 81 vector slots of nine trytes (-40..40, slot 0 at -729,000) in the first 729 trytes of the kernel. All slots but three (-4, 34 and 35) hold the same instruction, `JMP.L trap_entry`; the hardware leaves the cause number in the `CAUSE` register.

| Cause | Meaning |
|---|---|
| -1 | illegal instruction |
| -2 | division by zero |
| -3 | an instruction that an ordinary program may not use: HLT, RETI, EI, DI, MTS, IN, OUT |
| -4 | the page guard has no entry for the page |
| -5 | a store to a page that is only for reading |
| 33 | `INT 33`, a system call |
| 34 | `INT 34`, one calculation on the [math chip](../hardware/math-chip.md#who-uses-it). It has a handler of its own, `math_order`, a dozen instructions with interrupts off |
| 35 | `INT 35`, one calculation on the [binary coprocessor](../hardware/binary-chip.md#who-uses-it), in `binary_order` |
| -10 - n | hardware interrupt line n: 0 timer, 1 keyboard, 2 disk, 3 mouse, 4 host bridge, 6 network, 9 alarm of the clock |

Every slot holds the same jump except 34, 35 and -4; the last one jumps to `page_missing` in `trap.asm` (see "Memory protection"). (`irq.c` has no case for line 4; the host bridge works by a request block that runs at once, see [file-system.md](file-system.md).)

### Step by step: a system call

Assume a program calls `dos_getpid()`.

1. The library function `__syscall(SYS_GETPID, 0, 0, 0, 0)` is compiled inline: it loads `A` = 4 and `B`..`E` = arguments, and executes `INT 33`.
2. The processor saves the return address in `EPC` and the flags in `EFL`, turns interrupts off, sets `CAUSE` = 33 and jumps to slot 33's address in the table, which jumps to `trap_entry`.
3. `trap_entry` has to know whose stack `SP` is. The processor has set the mode trit of `EFL` to the mode of what was interrupted, so `trap_entry` reads that trit. **Only when it is - (the highest trit of `EFL` is negative, `EFL` below -13) was the processor in kernel code.** A program with a damaged stack pointer, or one that jumped to a negative address, is still treated as a program. For a program, `SP` is loaded from `kstack_top`, the top of this process's kernel stack; for the kernel the same stack simply continues.
4. `trap_entry` pushes a `struct trapframe` (ten words and the flags; lowest address first: `efl`, `epc`, `e`, `d`, `c`, `b`, `a`, `x`, `y`, `fp`, `sp`), clears `FP` to end the chain of frames for a debugger, and calls `trap(frame, cause)` in `irq.c`. Since 2027-01-01 a system call of a program does not go there: `trap_entry` does steps 5 to 7 itself and calls `trap()` only when a check fails. That saves a third of the time.
5. `trap()` for a program first checks that the **stack pointer is inside the program's block** between `stackfloor` and the end of the block; otherwise it ends the program with "stack overflow". Then it checks that `epc` is not negative ("jump out of its memory").
6. For cause 33 it turns interrupts on and calls `syscall(a, b, c, d, e)` (`syscall.c`), which checks `1 <= a <= 109` and that `calls[a]` is not `NULL` (else `E_INVALID`) and calls the function in `calls[]`. The result goes into the `a` field of the frame. Interrupts go off again.
7. Because the call was made from a program, `before_user()` runs: if the process was killed, it ends here; while `need_resched` is set, `schedule()` is called, which may switch to another process and come back later.
8. `trap_exit` pops the frame back into the registers, `SP` last (back onto the program's stack), and `RETI` returns to the instruction after `INT 33` with the result in `A`.

### Step by step: a timer interrupt

1. The timer counts processor cycles and raises line 0 every `tick_cycles`. `set_timer` computes that as `clock kHz × 10`, at least 10,000 cycles, so a tick is 10 ms of machine time at any clock speed. It is recalculated once a second, because the user may change the clock. While a program waits to show its second picture (`flipping`), `beam_watch` in `irq.c` cuts the time until the next tick in two, so that the end of the first part falls into the pause of the beam; `split` is the second part. The ticks come at the same times as without that, and `tick_left` hides it from `now_millis`.
2. `trap_entry` and `trap()` as above (a program that was interrupted is subject to the same stack check).
3. `interrupt()` acknowledges line 0 and calls `timer_tick`: `ticks++`, charge the tick to the running process, wake every sleeper whose `wake_at <= ticks`, count down the slice, and set `need_resched` when the slice reaches 0. Then `kbd_tick()` (when the key queue is full and Ctrl or Alt is held, it throws the typed-ahead keys away) and `sound_tick()` (ends the bell of `\a` after its 10 ticks).
4. If the interrupt came from a program, `before_user()` may switch process. If it came from the kernel, nothing switches. The one exception is the idle loop: `cpu_idle` is `EI; HLT`, and an interrupt can arrive between those two instructions. `trap()` recognises `EPC == idle_hlt` and moves the return address past the `HLT`, so a wake-up that happened just then is not missed.

### Other interrupts

- **Keyboard** (line 1): `kbd_interrupt` reads the key event and either handles it as a hot key (Alt+F1..F3 switch consoles; Ctrl+C stops programs) or puts it into the queue of the active console and wakes a reader.
- **Disk** (line 2): `disk_interrupt` does `wakeup(&disk_lock->held)`: the process that started the transfer is sleeping on that address.
- **Mouse** (line 3): `mouse_interrupt` stores position, buttons and wheel in the active console.
- **Counters and pins** (lines 7 and 8): `counters_interrupt` and `pins_interrupt` switch the question off that led here and wake those who wait. What has happened stays in the chip until the waiting program looks. So one wait costs one interrupt, however fast a counter runs or a contact bounces.

## Sleeping and waking

A process that must wait calls `sleep_on(channel, interruptible)`. The **channel** is any address that both sides know (a lock, a pipe, a key queue, a process). The call stores the channel in the process, sets the state to `sleeping` (or `waiting` for `proc_wait`), and calls `schedule()`. It returns 0 when woken normally and `E_INTR` (-11) when the process was woken because it was killed.

`wakeup(channel)` makes every process sleeping on that channel ready. `wake_one(channel)` wakes the first process behind the running one in table order, so that waiters take turns; locks use it. A woken process is remembered in `woken` and gets the processor first. A window manager also gets a new slice with every mouse event that is for it, so a window follows the hand even when the manager has just had its turn.

The rule that avoids **lost wake-ups**: test the condition and call `sleep_on` with interrupts off. An interrupt handler can only change the condition when interrupts are on, so the wake-up cannot slip in between the test and the sleep. For example (`kbd_read` in `kbd.c`):

```c
int f = irq_off();
while (c->key_count == 0) {
    if (!wait) { irq_restore(f); return 0; }
    if (sleep_on(c->keys, 1) < 0) { irq_restore(f); return E_INTR; }
}
```

`sleep_ticks(n)` sleeps until `ticks` reaches `ticks + n`: it sets `wake_at` and sleeps on itself; `timer_tick` wakes it. `dos_sleep(ms)` rounds up to whole ticks (10 ms) and waits at least one tick for any positive value.

`interruptible` sleeps are the ones a kill may break (waiting for a key, a pipe, a timer, `dos_wait`). Waiting for a lock or a disk transfer is not interruptible: the process must finish what it holds.

### Waiting for a time of day

`dos_wait_until` (call 106, `wait_until` in `walltime.c`) waits for a date and a time, not for a number of ticks. The [clock chip U23](../hardware/clock.md) has one alarm, and many programs may wait:

1. Who comes looks at the clock. When the time has come already, the call returns.
2. If its time is earlier than the alarm, or there is none, it sets the alarm. Then it sleeps on `alarm_on`.
3. When the time has come, the chip raises interrupt line 9. `alarm_interrupt` acknowledges it, in the chip and in the interrupt controller U24, and wakes **all** who wait. (Until 2026-12-26 no line was free, and the timer interrupt looked once a second.)
4. Each of them starts again at 1. Whoever is too early sets the alarm again and sleeps on.

Step 4 makes it right when somebody sets the clock. Forward: the chip compares with "reached" and goes off. Back: who wakes compares for itself.

## Locks

The kernel has **nine named locks** in `locktab` (each line 27 trytes). A lock is a sleeping mutex: `lock(l)` returns when the caller owns it; `unlock(l)` releases it and wakes one waiter. Each line records who holds it, since when, and counters (`acquired`, `contended`, `waiters`) for diagnostics.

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

Between the test `if (l->held)` and the assignment `l->held = 1` nobody else can run, because the kernel is not preempted. Only the sleep in the loop lets others in, and after waking the test is made again.

| # | Name | Macro | What it protects |
|---|---|---|---|
| 0 | `filesystem` | `tfs_lock` | All TFS structures: the FAT in memory, the table of open nodes, directory operations, the cache's idea of which sector belongs to which file |
| 1 | `disk` | `disk_lock` | The disk controller: one transfer at a time; its `held` field is also the channel the disk interrupt wakes |
| 2 | `hostbridge` | `host_lock` | The single request block used for drive H |
| 3 | `sound` | `sound_lock` | The loudspeaker; `dos_beep` holds it while it sleeps for the length of the tone |
| 4 | `loader` | `load_lock` | The static header, relocation buffer and path buffer in `exec.c` while a program loads |
| 5, 6, 7 | `screen1`, `screen2`, `screen3` | `con_lock(n)` | One console's text page while a piece of text is drawn |
| 8 | `spare` | | not used |

**Why does a non-preemptive kernel need locks?** Because kernel code can sleep in the middle of an operation, and then another process runs kernel code on the same data. Examples:

- Reading a file sector goes to the disk, and the process **sleeps** until the transfer ends. Without `filesystem`, another process could meanwhile delete the file, or allocate the same free cluster.
- `con_write` draws text in chunks of 2187 trytes; between chunks it may `yield()` and let another process write to the same screen. `screenN` keeps one chunk of text unbroken.
- `spawn` reads the file header into a shared buffer and then sleeps in `file_read`.

`tfs_read` shows the care that needs to be taken: for whole sectors that go straight to a program's memory it **releases `filesystem` while the disk works**, because the clusters of an open file cannot be given to another file, and takes it again afterwards.

Locks are not used against interrupt handlers; those are kept out by turning interrupts off. A lock taken twice by the same process is a kernel bug, not a deadlock to wait out, so it panics.

## Memory management

### The arenas

`mem.c` manages three **arenas**:

| Arena | Range | Used for |
|---|---|---|
| `kernel_heap` | from just above the kernel image to -2 | `kalloc`: cleared blocks for the kernel (kernel stacks, the cache, tables, pipe buffers); `kalloc` panics when it cannot get memory |
| `user_heap` | 365 to 797,161 | programs and their data (`alloc` calls), in whole pages of 729 trytes |
| `upper_heap` | 2,391,485 to 7,174,453 | the same in the upper RAM |

A request goes to `user_heap` first, and to `upper_heap` only when it does not fit there (`more` in `struct arena`). With the [large caches](../hardware/processor.md#small-and-large-caches), the standard, a program is as fast there as in the RAM. The small ones do not keep the upper RAM, and then it is 1.8 to 2.7 times slower. The kernel does not know which ones the processor has. `mem_init` asks `is_memory` whether there is memory at all; without it `upper_heap` stays empty and everything works as before 2026-12-26. `is_memory` is written in assembly: a compiler may believe that it knows what it has just stored.

Memory in the user arena is given out in whole pages of 729 trytes (`grain` in `struct arena`), because 729 trytes is what the page guard of the processor can tell apart. A request for `n` trytes is rounded up so that `n` and the label (`HEADER`) fit. The table `page_owner` has one tryte for each page of the RAM, pages 0 to 1,093, and behind them one for each page of the upper RAM, pages 3,281 to 9,841 (`OWNER_AT` finds the place): the pid of the owner, 0 for a free page, 1 for a page that everybody may use. `mem.c` keeps it up to date (`set_pages`), and `page_missing` in `trap.asm` reads it. Page 0 is the addresses up to 364 and belongs to nobody; the arena starts at 365, the first address of page 1.

Blocks are tracked in a **table of 2916 `struct block` entries inside the kernel**, not in headers beside the data, so a program that overwrites memory around its blocks cannot damage the allocator. The last 1458 entries (`FOR_KERNEL`) are not given to programs: `alloc` then answers 0. With the upper RAM there are more pages than entries, and `kalloc` stops the machine when it gets nothing. Each block records address, size, owner pid, and links to its neighbours. Freed blocks are joined to free neighbours at once. Each block also gets a four-word **label** in front of it that is used only by debuggers; `mem_repair` rewrites labels that a program damaged and reports it.

- **Programs are placed at the high end** of the user heap (`mem_alloc_high`): the first one near 797,161 and the next ones below it. That is why `PS` shows addresses around 743,953 and 690,736.
- **`dos_alloc`** takes memory from the **low** end (first fit). It does **not clear** the memory. The owner is recorded, so when a process ends everything it allocated is freed (`mem_free_owner`).
- **`dos_free`** frees a block only for its owner. It refuses with `E_DENIED` while another thread is in the middle of a system call that reads or writes any part of the block, because freed memory may go to another program at once: `bad_source` and `bad_buffer` note every address that a call was given (`thread_note`), and the note goes when the call returns. It also refuses the block of the program itself, into which the kernel writes at every change of threads.
- **`dos_fence`** (call 107, `mem_fence`) takes the last page of a block away from its owner until the block is freed: `page_owner` says 0 there, as it does for the first page of a stack. The page guard then stops a program at the instruction that goes too far. The [strict heap](c-library.md#heaph) is made of this.
- `mem_info` returns the figures for `dos_meminfo`: total (5,579,766 trytes in both user arenas), free, largest free block, the kernel's use, and since 2026-12-26 the size of the upper RAM and what is free of it.

When a process ends, `mem_repair` checks its labels. If any was overwritten it prints `<NAME> wrote outside the memory it was given.` on its console. Example run (a program that allocated 100 trytes with `dos_alloc` and wrote past them):

```
H:\>OVER 100
block at 14224
free 609444 largest 609436
H:\>OVER 109
block at 14224
free 609444 largest 609436
H:\>OVER 800
block at 14224
free 609444 largest 609436
OVER wrote outside the memory it was given.
```

(`OVER 100` writes 100 trytes into the 100-tryte block: no complaint. `OVER 109` writes 109: no complaint either, because the block fills a whole page and nobody else uses the rest of it. `OVER 800` goes past the page. The next page belongs to `OVER` as well, `printf` keeps its buffer there, so the page guard lets it through, but the label of that block is gone.) The guard looks at the first tryte of a word only. A word on the last tryte of a page therefore reaches one tryte of the next page, even if that belongs to somebody else. Because every block begins with its label, this is always the first tryte of a label: nothing secret, and nothing the kernel believes. The library's `malloc` works on chunks it gets from `dos_alloc`, so overruns inside a `malloc`ed block are not seen by the kernel.

### The loader

A program on disk is an **`.EXE` file**: a 27-tryte header, the image, and a relocation table. The program is linked as if it began at address 0.

| Offset | Field | Meaning |
|---|---|---|
| 0 | `magic` | the two trytes `T` `X` |
| 2 | `version` | 1 |
| 4 | `entry` | offset of the first instruction (0 in the samples) |
| 6 | `image` | trytes of code and initialised data that are in the file |
| 8 | `bss` | trytes of zeroed variables that follow the image |
| 10 | `stack` | trytes of stack (the default is 6561; `.equ __stack` overrides it) |
| 12 | `relocations` | number of words in the relocation table |
| 14 | `text` | trytes of code (the rest of the image is data) |
| 16 | `trusted` | 1 for a trusted program (`.equ __trusted, 1`), else 0 |
| 18 | `windows` | 1 for a program with windows of its own, else 0 |
| 20 | | 1 for a program built with checks; the kernel does not look at it |
| 22 | | reserved (5 trytes) |

`HELLO.EXE`, dumped with `DUMP C:\SAMPLES\HELLO.EXE 0 18` (shortened to the header words):

```
       0         84        88         1         0         0         0 TX····
       6       2374         0        88         0      6561         0 ··X···
      12         56         0      2129         0         0         0 8·····
```

(`TX`, version 1, entry 0, image 2374, bss 88, stack 6561, 56 relocations, 2129 trytes of code.) `spawn_locked` in `exec.c`:

1. `read_header` rejects a file with the wrong magic or version, negative sizes, an entry outside the image, or more relocations than image trytes (`E_FORMAT`), or sizes above 797,161 (`E_NOMEM`).
2. The block size is `image + bss + variables + stack + extra`, where `variables` is for the shared libraries of the program (0 without any), and `extra` the space for the arguments (at most 19,683 trytes of strings and pointers, else `E_INVALID`).
3. The block is allocated at the high end, the image is read into it, then the relocation table is read in chunks of 351 words. Each relocation names a word in the image; the loader adds the block's address to it. Out-of-range relocations give `E_FORMAT`.
   Then come the shared libraries, see below.
4. `flush_caches()`: the instruction cache must not hold old contents of that memory.
5. The arguments are copied to the **top of the block**: the pointer array, then the strings. `SP` starts just below that, and the stack grows down toward `stackfloor = base + image + bss + variables`.
6. A process slot is taken, `stdin`/`stdout`/`stderr` handles are set up (see Files), and `proc_start_user` makes it ready.

```
 base                                                              base + size
  |  image (code+data)  |  bss  |  stack (grows down  <---------)  | args |
  |                     |       ^ stackfloor                  ^ SP at start  |
```

The entry in `crt0.asm` pushes `B` (argv) and `A` (argc) and calls `__libc_start`, which splits the argument list at the environment marker and calls `main`; see [c-library.md](c-library.md).

### Shared libraries

Most programs in `C:\BIN` do not have the C library in them. They name the one they were built with, and `library.c` puts it into memory **once** for all of them. The rules and both file formats are in [14-shared-libraries.md](../spec/14-shared-libraries.md). What the kernel does:

1. `library_bind()` looks for the library (name, version and checksum) among those in memory (`libraries`, 27 entries). If it is not there, `read_library()` reads `C:\STORE\name\version\checksum.LIB` into a block at the low end, adds up the checksum, relocates the shared part and gives the block to the owner `LIBRARY`. A file that is missing or is another one gives `E_LIBRARY`.
2. It copies the first values of the variables into the block of the program, behind its `bss`, and adds the addresses there.
3. The loader adds the address of the library to every call in the program (`adjust()` in `exec.c`).
4. `bindings` keeps which process uses which libraries and where its variables are. When another program gets the processor, `schedule()` writes that address into the **base word** of each of its libraries, the first word of the code. The code finds its variables through that word.

A library that nobody uses any more stays, because the next program will want it. `library_forget()` frees such libraries when a program cannot be loaded or `dos_alloc` finds nothing.

A program may read and run the code of every library. The kernel itself reads for a program only from libraries that the program uses (`library_used()`): another one could be gone, and its memory somebody else's, before a long system call ends.

### Block moves

`kcopy` and `kfill` in `trap.asm` are the memcpy and memset of the kernel. Small blocks go through the processor, large ones to the block mover U19 (see [the machine](../spec/02-machine.md)): the kernel writes the addresses and the length to its ports and reads STATUS until the chip is ready. It does not ask for the interrupt that the chip can give at the end: a sector is moved in 0.4 ms, and to fall asleep and wake up costs a good part of that. Interrupts stay on meanwhile. Measured in cycles, with two wait states:

| Trytes | `kcopy`, processor | U19 | `kfill`, processor | U19 |
|---|---|---|---|---|
| 72 | 280 | 302 | 146 | 205 |
| 90 | 388 | 371 | 178 | 256 |
| 324 | 1,052 | 905 | 594 | 556 |
| 729 | 2,373 | 1,880 | 1,331 | 1,126 |
| 1,458 | 4,608 | 3,635 | 2,610 | 2,152 |

So U19 wins from 90 trytes for a copy and from about 300 for a fill, and the kernel uses it from 162 and from 486. (Until 2026-12-31 it emptied both caches, and the limits were 729 and 2,916.) Scrolling the screen by one line took 10,800 cycles with it and 13,800 without (since 2027-01-01 the picture [slides](#consoles-keyboard-mouse) instead, in 1,900). Reading and writing files takes as long as before, within 0.5 %. U19 fills with one tryte, so a screen of blank cells, whose two trytes differ, stays with the processor.

Programs reach the chip through `dos_blockmove` (`block.c`). The kernel copies the request, looks at the owner of every page that a row touches, and refuses all of it when one is wrong. When the whole span from the first row to the last belongs to the program, one look is enough. Rows count one by one only when a whole page fits between two of them, so a program cannot make the check take long. A long move goes in pieces of 19,683 trytes, about 10 ms. Between two of them other processes may run, and then the pages are looked at again.

**Asleep while the chip works** (since 2026-12-31). The processor runs on from its caches while U19 has the bus, so there is something to gain now. If a piece has at least 4,374 trytes and another process is ready to run, the kernel gives the order with the wish for interrupt line 10 and puts the caller to sleep. Measured: a program that copies 1.2 million trytes and one that counts to 700,000 take 1,320 ms one after the other. Side by side both were ready after 1,330 ms before, and after 887 ms now, and the copies take no longer than alone. The counting itself runs at full speed while the chip works. What is lost is the change of process, about 10,000 cycles for each piece, because the chip has the bus and the code of the kernel has to be fetched. So pieces are three times as large when somebody else is ready. If nobody else is ready, the kernel waits in its loop as before, because changing the process twice costs more than it brings. While the order runs (`moving`):

- the next order waits for its end, and `kcopy` and `kfill`, which find the chip busy, do their work with the processor;
- no thread can give the memory back: the kernel knows which parts a sleeping system call works on (`thread_uses`). Memory that the system itself gives back, such as the page of a closed window, waits for the chip (`block_settle`).

Whoever has slept looks again at the pages of the next piece, because others have run meanwhile, and it ends there if Ctrl+C was pressed.

A search never sleeps, because its answer stands in the ports only until the next order. Until it is read (`answer_waits`), an interrupt handler that has to copy something does it with the processor.

`dos_blockfind` (system call 75) has the chip search and compare. The pages of both blocks are checked in the same way, only that a program may also look where it may read: a comparison must not tell it what another program has in its memory. The answer comes from two ports, SOURCE - FOUND. Nobody else uses the chip until the kernel has read them. It costs about 1,000 cycles before the first tryte.

**Two blocks whose pages meet in the page guard.** Until 2026-12-26 the remainder of the page number divided by 27 chose the one entry for a page. Two pages 19,683 trytes apart, or a multiple of that, therefore pushed each other out: a loop from one to the other trapped into `page_missing` at almost every access, and a copy cost 35 cycles a tryte. Now such pages have three places, and a loop over two blocks finds both. Measured with a simple loop in C over 2,187 trytes: 30,000 cycles for blocks 19,683 trytes apart, 27,800 for others. Before, the C library sent such copies to U19 from 243 trytes on; now the loop is the faster way there too (243 trytes: 800 cycles against 3,230), see [c-library.md](c-library.md#large-blocks).

## Files, handles and pipes

Details of the disk are in [file-system.md](file-system.md). The kernel's view:

- A **handle** is an index (0..26) into the process's handle table; it points at an entry of the system-wide table of `NFILE` = 81 `struct file`. `dup` and inherited handles share one entry (a reference count), so they also share the position.
- A file has a **kind**: console, `NUL`, disk file (TFS), host file (drive H), pipe read end, pipe write end. The names `CON`, `NUL` and `COM1` (the serial port) are devices in any directory.
- **Pipes**: there are `NPIPE` = 9. A pipe is a ring buffer of `PIPESIZE` = 2187 trytes allocated with `kalloc`. A reader sleeps (interruptibly) while the buffer is empty and a writer exists; it gets end-of-file (0 trytes) when the last writer closes. A writer sleeps while the buffer is full; writing to a pipe with no reader fails with `E_FAILED`. For this reason a program that creates a pipe for a child must close its own copy of the write end, or the reader never sees the end (see `CAPTURE` in [writing-programs.md](writing-programs.md)).
- **Standard handles**: when a program starts, handles 0, 1 and 2 are copied from the parent (`-1` or `NULL` in the handle array means "inherit"). A program started by the kernel itself (a shell) gets the console.
- **Seek** on the console returns `E_DENIED` (-5), on a pipe or `NUL` `E_INVALID` (-13). The library's `isatty` uses this difference.

## Consoles, keyboard, mouse

There are **three consoles**, each with a text page of 80 × 25 cells at `VRAM + 75452 + 4374·n`. A cell is one word: the character plus 19683 times the attribute. Graphics mode has one 243 × 162 picture at `VRAM + 19683`, fine graphics one of 648 × 486 at `VRAM - 88573`; the console that is in such a mode shows the picture instead of its text. While its fine picture is not on the screen, the kernel keeps its 27 colours (`con_colour`). The **active** console is the one on the screen; Alt+F1, Alt+F2 and Alt+F3 switch (`con_switch`). Each process belongs to one console (its children inherit it); output written by a process on an inactive console goes to that console's page, which is shown when it becomes active.

**The picture slides** (since 2027-01-01). To move 24 lines up by one, 3,840 trytes have to be copied, about 8,000 cycles. But the video chip begins to read wherever `START` points, so a scroll can be a new number in that register and one empty line. `slide()` in `console.c` does that: the page of a screen moves through the free 59,049 trytes in front of the text pages, 19,683 for each screen, and only every 97 lines or so the screen is copied back to the beginning of that room. A line costs 1,900 cycles instead of 10,900.

It must not slide for everybody:

- A program that has asked for the address of its page (`dos_coninfo`) may write there by itself. The page goes back to its place (`con_home`) when it asks, and as long as such a program runs on that screen, nobody lets it slide (`writers` in `struct console`).
- While any screen shows graphics, or has a window manager, nothing slides: the program with the picture may use that memory.
- The first three lines are moved by copying. For so few the way there and back would take longer.

A program that only wants to know how large the screen is calls `dos_consize`, which leaves `page` 0.

Text output (`con_write` → `put_text`) understands:

- control characters `\n`, `\r`, `\b`, `\t`, `\a` (bell: 880 Hz for 10 ticks) and ESC;
- an **ANSI subset**: `ESC [ n A/B/C/D` (cursor moves), `G`, `H`/`f` (position), `J` (clear screen), `K` (clear line), `s`/`u` (save and restore cursor), `?25l`/`?25h` (hide/show cursor), and `m` (SGR) with codes 0, 1, 2, 3 (italic), 4, 5, 7, 9 (struck through), 22 to 25, 27, 29, 30-37, 39, 40-47, 49, 90-97, 100-107.

**Line editing is in the kernel.** When a program reads from the console handle, `line.c` collects a whole line (up to `LINEMAX` = 243 trytes) with editing keys (arrows, Home, End, Insert, Delete, Backspace, Esc to clear, Up/Down for history of the last `HISTORY` = 16 lines), echoes it, and hands the program the line when Enter is pressed. Ctrl+Z on an empty line gives end-of-file and shows `^Z`. Ctrl+C gives `E_INTR`. Programs that read single keys (`dos_readkey`, `con_key`) bypass this; they read from a queue of `KEYQ` = 81 key events per console. When the queue is full the keyboard interrupt **stalls** (stops accepting keys) until the reader takes one; pressing Ctrl or Alt while stalled frees the queue so that Ctrl+C is not lost.

**Ctrl+C** (`stop_programs`, in `kbd.c`) marks as killed (`killed` = 2, which also prints `^C`) the programs of the active console that are not background programs and not parents of a running foreground child (the child is the one to stop), and never `SYSTEM`. Ctrl+C also throws away the keys typed ahead on that console. A program that called `dos_breakmode(0)` gets the key as an ordinary key event instead (code 67 with the Ctrl modifier); the interactive shell does this for itself.

The **mouse** belongs to the active console: `dos_mouse` returns the position and buttons, and the buttons read 0 for a program whose console is not the active one. `wheel` counts movement since the last question. As soon as a program has asked for the mouse once, its console keeps the last nine changes of the buttons, each with its place and time, until the program asks for them, so a click that was over before the program looked is not lost. What is older than five seconds is dropped, and so is everything when another program begins to ask. On a screen whose window manager shows graphics all of the mouse goes to the manager. `dos_mousetime()` returns that time for the state that `dos_mouse` told last. So WIN can tell two slow clicks from a double click also when it was busy meanwhile.

There is one picture memory. `painter` in `console.c` is the console whose picture is in it. A window manager with graphics asks `dos_picture()` before it draws; `win_lend` in `window.c` makes a program that wants to show graphics wait until the manager has stopped.

A program in graphics mode can have **two pictures** (`con_flip`, call 102): `doubled` is its console, `shown` the place of the picture on the screen. The second one lies in the room of the fine picture, so `second_picture` refuses it while another console shows graphics, and `con_reserved` keeps the others from opening one afterwards. `con_flipped` changes START, called by `beam_watch` while the beam is below the picture. The kernel knows where the beam is from the cycle counter of the processor, `CYC`, modulo the 83,349 cycles of a frame. `CYC` starts again after 3^18 cycles, 77 seconds at 5 MHz, so every tick looks whether it has. The rules are in the [contract](../spec/04-os.md#two-pictures).

### Kernel messages: panic

`panic(message, value)` (in `console.c`) stops the machine. It writes **"Kernel panic: message value"** and **"The system has stopped."** in white on dark red at the cursor of the active screen, writes `PANIC: message value` to the debug (log) port, and halts. Examples: "Kernel stack overflow in process", "Lock taken twice by process", "An ended process came back", and any fault while the processor was in kernel code.

## TCP/IP in the kernel

The kernel does what must work whatever program is running, and nothing more. The state machine of TCP is in the C library ([c-library.md](c-library.md#ineth)).

| Part | What it does |
|---|---|
| `inetwire.c` | unpacks a datagram, checks version, lengths, sums and addresses, and decides which way an address leads. It has no memory of its own, and the tests run it with the same cases as the gateway on the host |
| the process `TCPIP` | takes datagrams from a queue of nine and works on one after the other. The interrupt handler only puts them there. It starts when a cable is found (within a quarter of a second) or when a program opens the first port |
| ports | 27 in the computer. A server has one that listens and one more for each connection |
| messages | 54 in all, at most 9 at a port. When few are left a port may have 2, then 1, so that one program that does not read cannot starve the others |

It answers an echo request itself. A UDP datagram for a port nobody has gets "port unreachable", a TCP segment a reset. What is damaged, a fragment, or comes from an address that does not fit its station is dropped without an answer and counted; `NETSTAT` shows the counters.

A connection has to end properly even when its program does not. The program tells the kernel each state (`dos_inetstate`), and the kernel looks at the numbers of the segments it passes on. When the handle closes while the connection is open, the kernel sends the reset. In TIME_WAIT it keeps the port for 30 seconds and answers a late FIN, although the program has long gone.

With `IPCONFIG /ROUTE ON` the same process is a router: `pass_on` in `inet.c` carries datagrams between the serial line and the network, one less to live each time ([13-internet.md](../spec/13-internet.md#from-the-line-to-the-network-and-back)). `way_to` decides which link leads to an address, and the source of everything that arrives is checked with the same function: it must come from where the answer would go.

**What a stranger can do.** Every length is compared with what has arrived before anything is read. Every queue ends. No answer is ever sent to an error message, to everybody, or to an address that cannot be true, so two computers cannot keep each other busy with errors. `InetKernelTests` sends 1,500 random and damaged frames and a flood, and then checks that the shell still answers.

## When a program crashes

A fault in a program is not a fault in the system. `trap()` finds out whether the kernel or a program was running (see above); for a program `end_program` is called:

1. The console is "rescued" (`con_rescue`: default colours, an interrupted escape sequence forgotten, the cursor visible again; a program stopped half-way may have left white on white or a hidden cursor). This is skipped for background programs.
2. A newline is printed if the cursor is not in column 0.
3. The message `NAME was stopped: why at offset N` is printed. The offset is relative to the program's image, the number that its `.SYM` file uses; if the address is outside the image the message says `at address N`.
4. `proc_exit(E_FAILED)`: the exit code is -1. All the usual cleanup runs (handles closed, memory freed).

The `why` text is one of:

| Cause | Message | Notes |
|---|---|---|
| illegal instruction | `illegal instruction` | the processor decoded something that is not an instruction |
| divide | `division by zero` | |
| stack pointer outside the block, or outside the stack of the thread | `stack overflow` | checked at every trap. Below the stack of a thread lies a page that belongs to nobody, so there the page guard notices it at once. In another thread than the main one the message ends with `in thread N` |
| program counter negative | `jump out of its memory` | |
| ordinary program used HLT, RETI, EI, DI, MTS, IN or OUT, and `use_port` did not do it for it | `forbidden instruction` | a second line says that the source needs `asm(".equ __trusted, 1");` |
| page 0 | `null pointer` | trap -4; `page_missing` found nothing to allow |
| any other page that is not the program's | `memory that is not its own` | trap -4 |
| store to memory of the system (a negative address) | `store into memory of the system` | trap -5 |
| any other vector | `unknown trap` | |

Runs of the system (the program `CRASH` was written for this page: `CRASH ill` jumps into its own data, `CRASH neg` jumps to -5000, `CRASH stack` recurses without end):

```
H:\>CRASH div
CRASH was stopped: division by zero at offset 79
H:\>ECHO %ERRORLEVEL%
-1
H:\>CRASH ill
CRASH was stopped: illegal instruction at offset 268
H:\>CRASH neg
CRASH was stopped: jump out of its memory at address -5000
H:\>CRASH stack
CRASH was stopped: stack overflow at offset 29
```

**Two details matter for anyone writing programs.** First, the stack check happens when a trap occurs, and a trap occurs at least every 10 ms (the timer), so a runaway recursion is caught within a tick, not at the first byte over the limit. Between going below `stackfloor` and the next trap the program may have written over its own variables; the message is reliable, the damage is possible. Second, the offset in the message is the program's `epc`, the place where it was when the fault happened, which for an overflow is wherever the next trap found it, not necessarily the faulting call.

A program that is **killed** (`KILL`, `dos_kill`, or Ctrl+C) ends at `before_user()` with exit code `E_INTR` (-11). The shell reports it in the background-job message `[7] CRASH has ended with code -11`. A process cannot be torn away inside the kernel, because it might hold a lock: it is marked `killed`, woken if it sleeps interruptibly, and ends itself at the next return to program code. `SYSTEM` and `IDLE` cannot be killed (`E_DENIED`).

## Limits

| Limit | Value | Source |
|---|---|---|
| Processes and threads together | 27 (slots 0..26), the last one for shells. With three shells one program can have 20 threads besides the main one, and `PS` still starts | `NPROC` |
| Handles per process | 27 | `NHANDLE` |
| Open files in the system | 81 | `NFILE` |
| Different disk files open at once | 54 | `NNODE` |
| Pipes | 9 | `NPIPE` |
| Pipe buffer | 2187 trytes | `PIPESIZE` |
| Network: open ports, datagrams waiting at each, packets | 9, 9, 45 | `NPORT`, `QUEUE`, `NPACKET` in `net.c` |
| Disk cache | 81 sectors | `NBUF` |
| Argument + environment strings of one program | 19,683 trytes | `ARGS_MAX` |
| Path length | 162 trytes | `PATHMAX` |
| Program memory | everything above address 364 | `USER_LOW`, `USER_HIGH` |
| Key queue per console | 81 events | `KEYQ` |
| Line editor | 243 trytes, 16 lines of history | `LINEMAX`, `HISTORY` |
| Memory blocks tracked | 2916, the last 1458 only for the kernel (`FOR_KERNEL`) | `mem.c` |
| Mutexes with a name | 27, names of 1 to 15 characters | `shared.c` |

### Memory protection

The T18 has a page guard (`processor.md`), and the kernel uses it. `_start` in `trap.asm` turns it on by adding 243 (the GUARD trit) to CFG. The guard holds 27 entries, a program can use many more pages, so the kernel fills the guard when an access is refused. It does not choose the place: the processor does (three places for each page, which take turns). `page_missing` runs only for a page that is in none of them, so no page is entered twice. With the [large page guard](../hardware/processor.md#usual-and-large-page-guard) the same code runs, only less often.

1. A load or store of an ordinary or trusted program reaches a page that is not in the guard. The processor traps to vector -4 and leaves the vector number and the page in `CAUSE`.
2. Slot -4 jumps to `page_missing` in `trap.asm`. It reads the page from `CAUSE` and looks it up. It uses only `A` and `B`, which it saves in `SCR0` and `SCR1`.
3. If the page may be used, it writes an entry with `MTS CAUSE` and returns with `RETI`. The instruction runs again and succeeds. The program notices nothing but the time.
4. Otherwise it jumps to `trap_entry`, and `trap()` ends the program (see "When a program crashes").

What `page_missing` allows:

| Page | Ordinary program | Trusted program |
|---|---|---|
| its own (`page_owner` is its pid), shared (`page_owner` is 1), video memory | read and write | read and write |
| system (negative addresses) | read only | read and write |
| the code of shared libraries (`page_owner` is -2, `LIBRARY`) | read only | read and write |
| page 0 (up to address 364) | trap, "null pointer" | read and write |
| any other page | trap, "memory that is not its own" | read and write |

A trusted program is one whose `.EXE` header says so (see "The loader"); `p->trusted` is set by `spawn_locked` in `exec.c`. Nobody checks the claim: a program that wants to do damage writes `.equ __trusted, 1` and does it. The protection is against mistakes.

Other places that follow the same rules:

- **The guard is emptied** (`guard_clear`) whenever a block of the user arena is freed or given to another owner, and when **another program** gets the processor (`guarded_pid` in `schedule()`), because its entries are those of the program that has run. Until 2027-01-01 it was emptied at every `context_switch`. A program that sleeps and wakes up with nobody in between, or whose threads take turns, now finds its pages there; 25 pages cost about 300 cycles to look up again.
- **A program that is being loaded** belongs to nobody (`BEING_LOADED`) until `mem_give` hands it to its process. Until 2027-01-01 its memory was open to everybody for that time.
- **Ports.** An ordinary program may not use IN and OUT. The handler of vector -3 (`use_port` in `irq.c`) does the harmless ones for it and continues after the instruction: IN of ports 28 to 38, 41 to 49, 69 to 76, 97, 101, 103, and OUT to the palette ports 43 and 44. Any other forbidden instruction ends the program.
- **System calls** refuse (`E_INVALID`) a buffer that the program may not use itself (`has_pages` in `syscall.c`), and a name that lies in pages of another one (`bad_name`, called by `make_path` and `file_open`), because the guard does not look at what the kernel does. A trusted program may pass any buffer. Buffers below address 365 or beyond the end of video memory are refused for everybody.
- **Window pages.** The page of a window that another program has closed stays in use until the window manager has asked about the window and heard that it is gone (`UNNOTICED` in `window.c`). The manager still paints from the page until then.
- **The label of a block** is still checked when a process ends, as before: a program that wrote past the end of its `alloc` block is told so. Inside a page the guard cannot tell blocks apart.

What stays unprotected: a program can still damage anything that is its own, and a trusted program can damage anything. A kernel bug can still end in a **kernel panic**. The sample `os/samples/OUTSIDE.C` writes through a pointer to address 400,000, where nothing belongs to it, and is stopped with `memory that is not its own`.

## Where to change things

| You want to... | Look at |
|---|---|
| add a system call | `sys.h` (number), `syscall.c` (function and `calls[]` table), `dos.h` and `dos.c` (the C function), `docs/spec/04-os.md` |
| change the time slice or table sizes | the constants at the top of `kernel.h` (check that `proc` and `console` structures that other code assumes the size of, such as `locktab` lines of 27 trytes, still match) |
| add a device | `irq.c` `interrupt()`, a port in `kernel.h`, a lock if its operations can sleep |
| change the boot message | `system_process` in `main.c` |
| change what the shells start with | `look_after_shell` in `main.c` and `os/command/main.c` |
