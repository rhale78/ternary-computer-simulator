# Week 4: Traps and system calls

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

A program cannot touch the disk or the screen. It asks, and the kernel does it for it. The asking is a trap: a controlled jump from the program into the kernel. This lesson follows one call from `INT 33` to the answer, and measures it.

> **Notes.** Reading: [Traps and system calls](../../../book/5-inside/03-traps-and-system-calls.md), and [the kernel page](../../../os/kernel.md), Interrupts and traps. Lab: [Lab 4](../labs/04-traps-and-system-calls.md). If the students have had the assembly course this is a repeat from the kernel's side.

## Try it first

Time 100 ordinary function calls and 100 system calls with the cycle counter:

```text
H:\>callcost
100 ordinary calls: 1659 cycles
100 system calls:   46923 cycles
H:\>
```

How many times dearer is a system call? What could take so many cycles?

> **Notes.** About 28 times in the test run (469 cycles against 17 for each round, the loop included; a system call that does nothing costs about 400 cycles by itself, as the book measures it). The second number varies a little from run to run. Let them list what has to happen; the next slides are that list.

## Two kinds of mode

The processor has a **mode** trit in the flags: `-` kernel, `0` trusted program, `+` ordinary program. In the ordinary mode:

- `HLT`, `EI`, `DI`, `RETI`, `MTS`, `IN`, `OUT` are forbidden: trap -3
- the page guard decides which memory a program may touch (week 5)

A trap sets the mode to `-` and **turns interrupts off**, and `RETI` brings the old mode back. That is the only way up into kernel mode: through a door whose place the kernel set (the table of vectors).

> **Compare with binary.** User mode and kernel mode, a table of vectors, and an instruction that returns: all processors. Binary machines have several rings or exception levels; the T18 has three modes, and the middle one (trusted) is not a hardware ring so much as a flag that the kernel believes.

## What happens at `INT 33`

1. the processor saves the return address (`EPC`) and flags (`EFL`), sets `CAUSE` = 33, turns interrupts off, jumps to slot 33 of the table
2. `trap_entry` finds out whose stack: the program's stack pointer is a program's, so the kernel loads **its own** kernel stack for this process
3. it pushes all registers as a **trap frame**
4. `trap()` checks the stack pointer of the program is inside its block ("stack overflow" if not)
5. `syscall(a, b, c, d, e)` looks up number `a` in a table of 108 functions and calls it
6. the result goes into the frame, in `A`
7. `before_user()`: the process was killed? time to switch? then `trap_exit` pops the frame and `RETI`

```text
$ sed -n 98p os/kernel/syscall.c
static int sys_getpid(void) { return this_program->pid; }
```

That is the whole of `dos_getpid`: one line.

> **Notes.** Show the table of the calls (`calls[]`) in `os/kernel/syscall.c`. Ask which of the seven steps takes the most cycles: saving 11 words, the checks, the table lookup; it is not obvious, and the test of week 4 does not decide it.

## Which calls are there?

108 calls in groups: processes (1 to 11), files (12 to 27), screen and keys, windows, network, pins, threads and locks, blocks. A call that is not in the table (a number above 108 or `NULL`) returns `E_INVALID`, -13.

```text
H:\>asm bad.asm
bad.EXE: 9 trytes
H:\>bad
H:\>echo %ERRORLEVEL%
-13
H:\>
```

(`bad.asm` makes call 999.)

> **Notes.** `bad.asm` is in the lab's folder too (it is the program of lab 6 of the assembly course). The kernel refuses what it does not know and does not crash; that is the "never trust the caller" rule.

## What the kernel never trusts

Every pointer that a program gives is checked: a buffer below address 365, or one that reaches past video memory, or one that touches a page the program may not use, is refused with `E_INVALID`. A program cannot give the kernel an address and have the kernel write there for it.

This is called **confused deputy** defence: the kernel is trusted, so it must not do for a program what the program may not do itself.

> **Notes.** The name comes from a 1988 paper by Norm Hardy. A student who knows it will like it; if you cite it, cite it. The point is that a kernel which writes to an address a program gave it would let the program write anywhere.

## Library or system call?

`printf` is not a system call. It is code in the C library, in the program, which fills a buffer and, when it is full or at a new line, calls `write`. One system call per line, not per character.

| | Cost | Where |
|---|---|---|
| `printf` of one text | many instructions, one call at the end | the program |
| `write` | one trap | the kernel |

This is why a program that prints one character at a time with `putchar` and `fflush` is slow.

## What you can do now

- say what the mode trit and the table of vectors are for
- follow `INT 33` from the instruction to the answer
- say why a system call costs so much more than a function call
- say why the kernel checks every pointer
- tell a library function from a system call

Next week: the memory that the kernel gives and guards.
