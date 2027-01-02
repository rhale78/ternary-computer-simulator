# 3. Traps and system calls

**Level:** College.
**You need:** [Chapter 2](02-processes-and-scheduling.md), and [Assembly 3](../3-programming/asm-3-interrupts-and-big-numbers.md) (`INT`, `RETI`, `EPC`, `EFL`, `CAUSE`).

A program cannot read a disk, draw on the screen or start another program. It is not allowed to use the instructions that would do it. When it needs something, it asks the kernel, and the kernel does it for the program. The way to ask is a **system call**. The way the processor changes hands, from the program to the kernel and back, is a **trap**. Everything that interrupts a program, whether on purpose (a system call), by accident (a divide by zero), or from outside (a key press), goes through the same door.

## 1. The simple story

Imagine a bank with a glass wall. You stand on one side, the clerk on the other, and there is one slot in the glass. You cannot reach the money. You write what you want on a slip, push it through the slot, and wait. The clerk reads the slip, checks that you are allowed, does it, and pushes the result back. The slot is the trap. The slip is the registers: the number of the service in `A`, the arguments in `B` to `E`.

In TernDOS the slot is a single instruction, `INT 33`.

## 2. The door: 81 slots

The processor has a **vector table**: 81 slots of 9 trytes each. A **vector** is a number from -40 to 40 that says why the processor was interrupted. When something happens, the processor does these things itself, in hardware, before a single instruction of the kernel runs:

1. Puts the address of the instruction to return to into the special register `EPC`.
2. Puts the flags into `EFL`.
3. Puts the number of the reason into `CAUSE` (for a page fault also the page, see [chapter 4](04-memory-and-protection.md)).
4. Turns interrupts off, and sets the mode to -1 (kernel).
5. Jumps to slot number `IVEC + 9 × vector`.

`IVEC` is another special register. The kernel sets it, at the start of `_start`, to -729,000: slot 0 is at that address, and the 81 slots fill the first 729 trytes of the kernel image ([chapter 1](01-power-on.md#5-the-kernel-starts)). Each slot has room for one three-tryte jump and six unused trytes. This is the whole table, from `os/kernel/trap.asm`:

```asm
        .macro SLOT
        JMP.L trap_entry
        .space 6
        .endm

vectors:
        SLOTS9                      ; -40 to -32
        SLOTS9                      ; -31 to -23
        SLOTS9                      ; -22 to -14
        SLOTS9                      ; -13 to -5
        JMP.L page_missing          ; -4
        .space 6
        SLOTS4                      ; -3 to 0
        SLOTS4                      ; 1 to 4
        SLOTS9                      ; 5 to 31, three times
        ...
        JMP.L math_order            ; 34
        .space 6
        ...                         ; 35 to 40
```

Every slot jumps to the same place, `trap_entry`. The hardware has already left the number in `CAUSE`, so one entry point is enough. Two slots have a way of their own: 34, the math chip ([below](#the-vectors-in-use)), and -4, because a page that is not in the guard is not an error but an everyday event ([chapter 4](04-memory-and-protection.md)), and the shortest path matters.

### The vectors in use



| Vector | Cause | Who raises it |
|---|---|---|
| -1 | illegal instruction | the decoder |
| -2 | division by zero | `DIV`, `MOD` |
| -3 | forbidden instruction | an ordinary program used `HLT`, `RETI`, `EI`, `DI`, `MTS`, `IN` or `OUT` |
| -4 | page not in the guard | a load or store |
| -5 | store to a read-only page | a store |
| -10 to -18 | hardware line 0 to 8 | timer, keyboard, disk, mouse, host bridge, serial, network, counters, pins |
| -19 to -27 | hardware line 9 to 17 | the second interrupt controller U24: clock alarm (9), block mover (10), math chip (11); the rest is free |
| 1 to 40 | `INT n` | a program |

The kernel handles three software vectors: 33 for system calls, 35, which lets the binary coprocessor U27 calculate with 32 bits, and 34, which lets the math chip U25 calculate one floating point number (a handler of its own, `math_order` in `trap.asm`, a dozen instructions with interrupts off; the C library uses it for every `+ - * /` on `float` numbers when the chip is there). Another `INT n` ends in `fault()` and gives `unknown trap` (read from `fault()` in `irq.c`; not run). The hardware lines are numbered `-10 - line`: line 0 (the timer) is vector -10, and line 9 (the alarm of the clock) is vector -19.

## 3. One door, two kinds of visitor

`trap_entry` is the code that every slot jumps to. It has a problem to solve first: **whose stack is `SP`?** If the trap came from a program, `SP` points into the program's memory, which the kernel must not trust (it may be damaged, or aimed at somewhere strange). If the trap came from the kernel itself, `SP` is a kernel stack and should simply be continued.

The processor helps: in `EFL`, the mode of the interrupted code is the highest trit. The mode of a kernel is -1, of a trusted program 0, of an ordinary program +1. So the test is one comparison:

```asm
trap_entry:
        MTS   SCR0, A
        MTS   SCR1, SP
        MFS   A, EFL
        CMP   A, -13                ; flags may be used freely, the old ones are in EFL
        JLT   .kernel
.program:
        LD    SP, [kstack_top]      ; start at the top of its own kernel stack
.kernel:
        MFS   A, SCR1               ; build a struct trapframe, highest field first
        PUSH  A                     ; sp
        PUSH  FP
        PUSH  Y
        PUSH  X
        MFS   A, SCR0
        PUSH  A                     ; a
        PUSH  B
        PUSH  C
        PUSH  D
        PUSH  E
        MFS   A, EPC
        PUSH  A                     ; epc
        MFS   A, EFL
        PUSH  A                     ; efl
        MOV   A, SP
        MFS   B, CAUSE
        MOV   FP, 0                 ; ends the chain of frames for a debugger
        PUSH  B
        PUSH  A
        CALL  trap                  ; void trap(struct trapframe *frame, int cause)
        ADD   SP, 4
```

Read the first four lines again. The kernel has just been entered and has no free register: every one may hold a value of the program, and all of them must be saved. But saving needs a register to hold what is to be saved. The way out is two special registers, `SCR0` and `SCR1` ("scratch"), which exist only for this: the first instruction parks `A` in `SCR0`, the second parks `SP` in `SCR1`. Now `A` is free to read `EFL`. This is the same problem as the first instruction of every interrupt routine in every processor, and it needs the same help from the hardware.

**The mode test** `CMP A, -13; JLT .kernel` deserves a second look. `EFL` is a number made from trits: the interrupt flag I is trit 2 (value 9) and the mode M is trit 3 (value 27). With M = -1 the number lies between -40 and -14, so any `EFL` below -13 was kernel code. With M = 0 or + it is -13 or more, and it was a program. (That is why the first stack of a new program, [chapter 2](02-processes-and-scheduling.md#3-starting-a-process), has `efl` = 9 for a trusted program, only I set, and 36 for an ordinary one, I and M = +.) A program with a **damaged stack pointer**, or one that jumped to a negative address, is still treated as a program: the test looks at the mode, not at where `SP` points.

The 11 pushes build a **trap frame**, a C structure, on the kernel stack:

```c
struct trapframe { int efl, epc, e, d, c, b, a, x, y, fp, sp; };
```

(lowest address first). The frame is both the saved state of the program and the place where the kernel changes it: the result of a system call is written into the `a` field, and a `RETI` at the end puts it back into `A`.

`trap_exit` is the same in reverse: `POP` the frame back into the special registers and general registers, `SP` last (so that the stack changes only when everything else is back), then `RETI`, which loads the program counter from `EPC` and the flags, interrupt trit included, from `EFL`. This is also how a **new** process starts: its first stack holds a frame that was made by hand ([chapter 2](02-processes-and-scheduling.md#3-starting-a-process)).

## 4. A system call, step by step

Take the plainest one, `dos_getpid()`. The library function is, in C, one line: `return __syscall(SYS_GETPID, 0, 0, 0, 0);`. Compiled by `tern cc -S` from `os/lib/dos.c`:

```asm
dos_getpid:
        MOV   E, 0
        MOV   D, 0
        MOV   C, 0
        MOV   B, 0
        MOV   A, 4
        INT   33
        RET
```

Seven instructions. The service number goes in `A` (4 is `SYS_GETPID` in `os/lib/sys.h`), the four arguments in `B`, `C`, `D`, `E`. Then `INT 33`. From here:

| Step | Who | What |
|---|---|---|
| 1 | hardware | `EPC` = the address after `INT 33`; `EFL` = the flags; `CAUSE` = 33; interrupts off; mode -1; jump to slot 33, which jumps to `trap_entry` |
| 2 | `trap_entry` | the mode in `EFL` says "program", so `SP` is loaded from `kstack_top`: the top of this process's kernel stack. The trap frame is pushed there |
| 3 | `trap_entry` | the trap came from a program. First two checks that apply to every trap from a program: `SP` must lie between `stackfloor` and `stacktop` of the program, else `stack overflow`; `EPC` must not be negative, else `jump out of its memory` |
| 4 | `trap_entry` | cause 33 and from a program: **interrupts on**, `f->a = syscall(f->a, f->b, f->c, f->d, f->e)`, interrupts off |
| 5 | `syscall()` | checks the number, calls `calls[number](b, c, d, e)` |
| 6 | `before_user()` | the process may be killed, or its turn may be over; if so this is where it ends or another process runs |
| 7 | `trap_exit` | the frame is popped; `RETI` returns to the instruction after `INT 33` with the result in `A` |

Until 2027-01-01 steps 3, 4 and 6 were in the C function `trap()`, which still does them for everything that is not a plain system call. When one of the checks of step 3 fails, `trap_entry` calls it, and it writes the message. In assembly the registers need not be read from the frame again, and a third of the time was saved.

The **table of calls** is an array of function pointers, filled in the order of the numbers, number 0 empty. The last number is 108:

```c
int syscall(int number, int b, int c, int d, int e)
{
    if (number < 1 || number > SYS_FILECOPY || calls[number] == NULL) return E_INVALID;
    int result = calls[number](b, c, d, e);
    if (sharing) thread_done();
    return result;
}
```

A call that is not in the table does not trap; it **returns** `E_INVALID`, -13, as an ordinary value. The program gets an error code, not a crash. This is the general rule of the system call interface: **errors are small negative numbers** (`E_FAILED` -1 up to `E_DAMAGED` -16, listed in [chapter 15](15-index.md#error-codes)), and a call that succeeds returns zero or a positive number.

A note on the numbers. The last call is `SYS_FILECOPY`, 108, and the check in the source is written with that name. The numbers 46 to 52 are the window calls (they exist but have their own page, [chapter 6](06-consoles-windows-pins-network.md)), and 75 is `blockfind`, 76 to 90 the thread calls, 93 to 97 those of TCP/IP, 98 to 101 the serial port, and 103 the route that datagrams take.

**Where the cost is.** The `LOCKCOST` program ([code/LOCKCOST.C](code/LOCKCOST.C), a trusted program that reads the cycle counter) times 1,000 calls of `dos_getpid()` and subtracts the empty loop. Real output of this build:

```text
H:\>LOCKCOST
empty loop      3047 cycles for 1000 rounds
lock + unlock   136630 cycles, 133 per round beyond the loop
dos_getpid()    206398 cycles, 203 per round beyond the loop
```

A system call that does nothing costs **203<!--=kernel.call--> cycles**, about 40 microseconds at 5 MHz. (It was 400 until 2027-01-01.) The seven instructions of the library function are a small part. The rest is the trap itself: the hardware entry, 11 pushes and 11 pops of the frame, the checks, `syscall()` and its table, and `RETI`. This run does not say how the 203 divide among them. (The second line, the lock, is explained in [chapter 5](05-threads-and-locks.md). These counts were measured with the processor's default features, pipeline and caches on, see [Assembly 4](../3-programming/asm-4-the-pipeline.md).)

## 5. Faults: when the visitor misbehaves

The same door takes the accidents. `trap()` calls `fault()` for every vector that is not an interrupt and not a system call. If the trap came from the kernel itself, a fault is a bug and `panic()` stops the machine. If it came from a program, `end_program` prints the reason and ends the process. The text comes from the vector:

| Vector | Message |
|---|---|
| -1 | `illegal instruction` |
| -2 | `division by zero` |
| -3 | `forbidden instruction` (and a second line telling that the source needs `asm(".equ __trusted, 1");`) |
| -4 | `memory that is not its own`; or `null pointer` when the page is 0; or `stack overflow` when the page is the guard page below a thread's stack |
| -5 | `store into memory of the system` |
| anything else | `unknown trap` |

The message ends with `at offset N`, where N is `epc` minus the start of the program: the same number that the `.SYM` file of the program uses, so a name can be found with `tern dis`. A real run, a program that writes to address 400,000 where nothing belongs to it (`os/samples/OUTSIDE.C`):

```text
C:\>OUTSIDE
My own variable, at 630408: 42
And now one at 400000 ...
OUTSIDE was stopped: memory that is not its own at offset 198
```

Before the message the kernel calls `con_rescue` on the console, which restores default colours and a visible cursor (a program stopped half way may have left white on white), and prints a new line if the cursor is not in the first column.

### The harmless forbidden instruction

One case in `fault()` is not a failure. An ordinary program is not allowed to use `IN` and `OUT`, so reading a port traps to vector -3. But a few ports are harmless: the keys held down, the mouse position, the clock, a random number, the speed, the palette. Making every program ask the kernel for them with a system call would be slow, so the kernel **does the instruction for the program**:

```c
static int use_port(struct trapframe *f)
{
    char *code = (char *)f->epc;
    ...
    if (op == -32 && may_read(port)) a[-rd] = __in(port);
    else if (op == -33 && may_write(port)) con_colour(port, a[-rd]);
    else return 0;
    f->epc += in_register ? 1 : 2;
    return 1;
}
```

`use_port` reads the **machine code** of the instruction that trapped (at `f->epc`), takes it apart (opcode, register, port), checks the port against two lists (`may_read`, `may_write`), does the `IN` for the program, puts the result in the register of the program's trap frame, and moves `epc` forward past the instruction. When `trap_exit` runs, the program continues as if `IN` had worked. This is **trap and emulate**, the same idea that virtual machines use for instructions they do not allow. Any other port gets `return 0`, and `fault` ends the program with `forbidden instruction`.

The doc page lists the allowed ports as "IN of ports 28 to 38, 41 to 49, 69 to 76, 97, 101, 103 and OUT to the palette ports 43 and 44". The code expresses them as named constants (`PORT_KEYSTATUS` to `PORT_FRAME`, `PORT_WEEKDAY` to `PORT_DAY`, `PORT_RANDOM`, `PORT_SECRET`, `PORT_KHZ`), with two ports left out of the first range (`PORT_WHEEL` and `PORT_MOUSEEVT`, because reading them changes the state of the device). The table in [chapter 15](15-index.md#ports) lists the ports by number.

## 6. before_user()

At the end of `trap()`, when the trap came from a program, and at the end of a system call, when one of the two conditions holds, the kernel runs this:

```c
void before_user(struct trapframe *f)
{
    while (current->killed || need_resched) {
        if (current->killed) {
            irq_on();
            ... proc_exit(E_INTR, 1);
        }
        schedule();
        /* Another thread may have run now. One that was interrupted in the exchange ... goes back and reads it again. */
        if (f->epc > this_program->swap && f->epc < this_program->swapped) f->epc = this_program->swap;
    }
}
```

This is where three things meet: **kill** (the process ends here, not earlier), **preemption** (`schedule()` is called here and nowhere else when the kernel is running for a program), and the **restartable sequence** of [chapter 5](05-threads-and-locks.md). It is the one place in the kernel where "the kernel is about to return to a program" and therefore the one place where it is safe to stop or switch it: the kernel stack of the process holds nothing but the trap frame, no half-done kernel operation, no lock.

## 7. The timer

The timer is device U10, at port 18. The kernel sets it so that one **tick** is 10 ms of machine time at any clock speed: `set_timer` computes `clock kHz × 10` cycles, at least 10,000. It is called again at every tick and changes the timer only when the number has changed, because the user may change the clock speed in the web page (the reference page says "once a second"; the source in this tree checks at each tick). Each tick is hardware line 0, vector -10.

`timer_tick` does, in order: `ticks++`; charge the tick to the running process; wake every sleeper whose `wake_at` has been reached; count down the slice and set `need_resched` when it reaches 0; then two small things for the keyboard (if the key queue is full and Ctrl or Alt is held, throw away the typed-ahead keys) and for the sound (end the bell after 10 ticks). The other interrupt lines are handled in `interrupt()` in `os/kernel/irq.c`:

| Line | Vector | Handler | What it does |
|---|---|---|---|
| 0 | -10 | `timer_tick` | as above |
| 1 | -11 | `kbd_interrupt` | reads the key event; hot keys (Alt+F1 to F3 switch screens, Ctrl+C stops programs) or puts it into the queue of the active console and wakes the reader |
| 2 | -12 | `disk_interrupt` | `wakeup(&disk_lock->held)`: the process that started the transfer sleeps on that address |
| 3 | -13 | `mouse_interrupt` | stores position, buttons, wheel in the active console |
| 4 | -14 | none | the host bridge is not interrupt driven: a request block is handled at once, see [chapter 7](07-file-system.md) |
| 5 | -15 | `serial_interrupt` | the serial port; the line is switched on only while a program has the port open |
| 6 | -16 | `net_interrupt` | the network ([chapter 6](06-consoles-windows-pins-network.md)) |
| 7 | -17 | `counters_interrupt` | switches the question off and wakes those who wait |
| 8 | -18 | `pins_interrupt` | same |
| 9 | -19 | `alarm_interrupt` | the alarm of the clock, the first line of the second interrupt controller |

(`irq_init` enables the lines timer, keyboard, disk, mouse, network, counters, pins and the alarm.) Two interrupt lines show a pattern worth knowing. The **disk** interrupt uses a lock's `held` field as the channel to sleep and wake on: the address is only a name. The **counters and pins** interrupts do not carry the event with them. They switch the question off and wake the waiting programs; what has happened *stays in the chip* until a waiting program looks. So one wait costs one interrupt, however fast a counter runs or a contact bounces.

## Exercises

1. A program executes `INT 33` with `A` = 9999. What happens, and does the program stop?
2. Why does `trap_entry` need `SCR0` and `SCR1`? What would go wrong if it began with `PUSH A`?
3. The vector table is in the first 729 trytes of the kernel. Which register tells the processor where it is, and who sets it?
4. `use_port` moves `epc` forward by 2, or by 1, after emulating an instruction. What are the two cases?
5. The timer interrupt arrives while a program is in the middle of a system call, inside the kernel. Does the kernel switch to another process at once? What happens to the request?

**Answers**

1. `syscall()` finds `number > SYS_FILECOPY` and returns `E_INVALID` (-13) in `A`. The program continues; it has only been told no. It stops only if it ignores the error and does something wrong later.
2. `PUSH A` needs `SP` to be the kernel's stack, and at that moment `SP` may still be the **program's** stack (damaged, or in the wrong place). `A` is also not yet saved, so it cannot be used to load `SP`. The scratch registers give two places to park values without touching either stack: `A` in `SCR0`, `SP` in `SCR1`, then `A` is free to read `EFL` and decide which stack to use.
3. `IVEC`. The kernel sets it in `_start` (`MTS IVEC, A` with `A` = -729,000).
4. An instruction of the form with the port in the next tryte is two trytes long (opcode tryte, then the port number), so `epc` goes forward by 2. The form with the port in a register is one tryte, so by 1. (The code tests trit 8 of the first tryte.)
5. No. The interrupt is handled (`ticks` counted, the slice counted down, `need_resched` set) and returns to the kernel code that was running. The switch happens only in `before_user()`, after the system call has finished and the kernel is about to return to the program. The request is not lost or cut: it finishes first.

Next: [4. Memory and protection](04-memory-and-protection.md).
